using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using SimHub.Plugins;
using SimHub.Plugins.OutputPlugins.ControlRemapper.Models;

namespace EnduranceManager.Commands;

// The command engine of Endurance Manager (black box on buttons, pit commands, Stream Deck); its origin is told in
// docs/identite-em.md. Not loaded by SimHub itself: CommandEngine.cs runs it inside the plugin. Its class
// name is the owner of its SimHub properties and actions (Identity.PropertyPrefix): a contract, not a label.
[PluginName("Endurance Manager · Commandes")]
[PluginDescription("Stand, voiture, caméra et poste LMU depuis Control Mapper et Stream Deck.")]
[PluginAuthor("Endurance Manager")]
public sealed class EnduranceManagerCommandsPlugin : IPlugin, IWPFSettingsV2, IWPFSettings
{
	public const string Version = "0.7.0";

	internal PitService Service;

	internal Settings Settings;

	internal ControlMapperBridge Mapper;

	internal MapperOutput Output;

	internal Preparer Preparer;

	internal KeyboardCombo Combo;

	private CommandsControl view;

	private Timer guard;

	private readonly HashSet<string> keyLabels = new HashSet<string>(StringComparer.Ordinal);

	private string lastLabel = "";

	private bool lastIsPit;

	private int lastCount;
	private long deckFlashTicks;

	internal volatile string LmuVersion;

	internal volatile string UpdateNotice;

	internal volatile string ApiStatus = "";

	private volatile bool lmuRunning = true;

	private int lmuPid;

	private readonly object streamDeckGate = new object();
	private HashSet<string> streamDeckRoles = new HashSet<string>(StringComparer.Ordinal);

	private DateTime streamDeckRead = DateTime.MinValue;

	private readonly object memoLock = new object();

	private PitMenu memoMenu;

	private readonly Dictionary<string, object> memo = new Dictionary<string, object>();

	public PluginManager PluginManager { get; set; }

	public string LeftMenuTitle => "Commandes EM";

	public ImageSource PictureIcon => null;

	internal string LastLabel => lastLabel;

	internal static string Documents => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Endurance Manager");

	internal static string BackupRoot => Path.Combine(Documents, "Sauvegardes commandes");


	private void Act(string name, Action<PluginManager, string> start)
	{
		this.AddAction(name, start);
	}

	private void Attach<T>(string name, Func<T> get)
	{
		this.AttachDelegate(name, get);
	}

	public void Init(PluginManager pluginManager)
	{
		PluginManager = pluginManager;
		PitCommands.NeededEnergy = () => PluginNumber("EnduranceManagerPlugin.Course.Strategie.VE.NecessaireArrivee_Pct");
		Settings = this.ReadCommonSettings("Settings", () => new Settings());
		if (Settings == null)
		{
			Settings = new Settings();
		}
		if (Settings.Shortcuts == null)
		{
			Settings.Shortcuts = new List<Shortcut>();
		}
		while (Settings.Shortcuts.Count < 16)
		{
			Settings.Shortcuts.Add(new Shortcut());
		}
		for (int i = 0; i < 16; i++)
		{
			if (Settings.Shortcuts[i] == null)
			{
				Settings.Shortcuts[i] = new Shortcut();
			}
		}
		if (Settings.Prepared == null)
		{
			Settings.Prepared = new List<PreparedKey>();
		}
		if (Settings.VisibleCommands == null)
		{
			Settings.VisibleCommands = (from f in Catalog.All
				where f.DefaultVisible
				select f.Id).ToList();
		}
		else if (Settings.CatalogVersion < 5)
		{
			Settings.VisibleCommands.AddRange(from f in Catalog.All
				where f.DefaultVisible && !Catalog.LegacyCommands.Contains(f.Id) && !Settings.VisibleCommands.Contains(f.Id)
				select f.Id);
		}
		Settings.CatalogVersion = 5;
		foreach (CommandFunction item in Catalog.All)
		{
			if (item.Kind != 0)
			{
				keyLabels.Add(item.Family + " - " + item.Label);
			}
		}
		Service = new PitService(new LmuTransport());
		Output = new MapperOutput(pluginManager);
		Preparer = new Preparer(Output, Settings, Save);
		Combo = new KeyboardCombo(Output, Settings);
		foreach (PitCommand item2 in PitCommands.Create())
		{
			PitCommand command = item2;
			Act(command.Name, delegate
			{
				Service.Enqueue(command);
			});
			if (Catalog.LegacyCommands.Contains(command.Name))
			{
				Act(Catalog.LegacyLabel(command.Name), delegate
				{
					Service.Enqueue(command);
				});
			}
		}
		foreach (CommandFunction item3 in Catalog.All.Where((CommandFunction f) => f.Kind != FunctionKind.Pit))
		{
			CommandFunction f2 = item3;
			Act(f2.Id, delegate
			{
				if (Mapper != null)
				{
					Mapper.FireAction(f2);
				}
			});
		}
		Act("Commands.Disable", delegate
		{
			Service.EnableWrites(value: false);
		});
		Act("Commandes.Suspendre", delegate
		{
			Service.EnableWrites(value: false);
		});
		Act("Commandes.Activer", delegate
		{
			Service.EnableWrites(value: true);
		});
		for (int j = 0; j < 16; j++)
		{
			int slot = j;
			Act("Custom." + (slot + 1).ToString("00"), delegate
			{
				RunShortcut(slot);
			});
			Attach("Custom." + (slot + 1).ToString("00") + ".Label", () => Settings.Shortcuts[slot].Label);
		}
		Show("Connected", () => Service.State.Connected);
		Attach("CommandsEnabled", () => Service.WritesEnabled);
		Show("Status", () => Service.State.Status);
		Show("LastReadUtc", () => Service.State.UpdatedUtc.ToString("O"));
		Attach("ReadOnly", () => Service.ReadOnlyReason != null);
		Attach("LmuVersion", () => LmuVersion ?? "");
		string[] array = new string[20]
		{
			"FL TIRE:", "FR TIRE:", "RL TIRE:", "RR TIRE:", "FUEL:", "VIRTUAL ENERGY:", "FUEL RATIO:", "DRIVER:", "STOP/GO:", "DAMAGE:",
			"REPLACE BRAKES:", "TIRES:", "R WING:", "GRILLE:", "F BRAKE DUCT:", "R BRAKE DUCT:", "FL PRESS:", "FR PRESS:", "RL PRESS:", "RR PRESS:"
		};
		foreach (string text in array)
		{
			string row2 = text;
			string text2 = row2.Replace(":", "").Replace(" ", "");
			Show("Pit." + text2, () => ReadValue(row2));
		}
		Show("Pit.VE.Percent", () => (int)Number("VIRTUAL ENERGY:"));
		Show("Pit.Fuel.Litres", () => Number("FUEL:"));
		Show("Pit.Ratio", () => Number("FUEL RATIO:"));
		string[] wheels = PitCommands.Wheels;
		foreach (string text3 in wheels)
		{
			string row = text3 + " TIRE:";
			Show("Pit.Tyre." + text3 + ".Compound", () => Compound(row));
			Show("Pit.Tyre." + text3 + ".Change", delegate
			{
				int num2 = Compound(row);
				return (num2 >= 0) ? ((num2 != 0) ? 1 : 0) : (-1);
			});
			Show("Pit.Tyre." + text3 + ".Name", () => CompoundName(row));
			Show("Pit.Tyre." + text3 + ".Badge", () => Badge(CompoundName(row)));
			Show("Pit.Tyre." + text3 + ".Used", () => UsedTyre(row));
			Show("Pit.Tyre." + text3 + ".Percent", () => Memo("p" + row, () => PitCommands.UsedPercent(Service.State.Menu, row)));
		}
		Show("Pit.Tyres.Name", () => CompoundName("TIRES:"));
		Show("Pit.Tyres.Badge", () => Badge(CompoundName("TIRES:")));
		Show("Pit.Tyres.Used", () => PitCommands.Wheels.All(w => UsedTyre(w + " TIRE:") == 1) ? 1 : 0);
		Show("Pit.Tyres.Percent", () => Memo("pTIRES", () => PitCommands.UsedPercent(Service.State.Menu, PitCommands.Wheels.Select(w => w + " TIRE:").ToArray())));
		Show("Pit.VE.Step", delegate
		{
			double num = Number("VIRTUAL ENERGY:");
			return (!(num < 0.0)) ? Math.Min(3, (int)(num / 25.0)) : (-1);
		});
		Show("Pit.Brakes.Replace", () => Yes("REPLACE BRAKES:"));
		Show("Pit.StopGo.Serve", () => Yes("STOP/GO:"));
		// Read the actual countdown from the selected LMU menu choice; never replace it with a guessed value.
		Show("Pit.StopGo.LapsLeft", () => StopGoDisplay.Laps(ReadValue("STOP/GO:")));
		Show("Pit.StopGo.DeckText", () => {
			string value = ReadValue("STOP/GO:");
			int laps = StopGoDisplay.Laps(value);
			if (laps < 0) return "";
			string status = Regex.IsMatch(value.Trim(), @"^(OUI|YES)\b", RegexOptions.IgnoreCase) ? "OUI" : "NON";
			// Two lines on the Stream Deck key (Nathan, 27/12/2026): the type, then laps · OUI/NON. OUI/NON stays on the last
			// lap too, so a press still shows its result; the key is all red then.
			return "SG\n" + laps.ToString(CultureInfo.InvariantCulture) + " T · " + status;
		});
		Attach("Last.Command", () => lastLabel);
		Attach("Last.Ok", () => (!lastIsPit) ? ((lastCount > 0) ? 1 : (-1)) : Volatile.Read(ref Service.LastOk));
		Attach("Last.Count", () => lastCount);
		Attach("Last.Result", () => (lastIsPit ? Volatile.Read(ref Service.LastOk) : ((lastCount > 0) ? 1 : (-1))) switch
		{
			0 => "REFUS", 
			1 => "OK", 
			_ => "—", 
		});
		Show("Deck.Ratio", () => {
			double ratio = Number("FUEL RATIO:");
			return ratio < 0 ? "—" : ratio.ToString("0.00", CultureInfo.GetCultureInfo("fr-FR"));
		});
		// Stream Deck (Nathan, 26/12/2026): the energy chosen in the menu and the laps it gives, from the plugin's clean-lap
		// average (5 laps). A dash until there is an average; rounded down.
		Show("Deck.VE.Laps", () => {
			double ve = Number("VIRTUAL ENERGY:");
			double? avg = PluginNumber("EnduranceManagerPlugin.Course.Energie.VE.ConsommationMoyenne5ToursClairs_Pct")
				?? PluginNumber("EnduranceManagerPlugin.Course.Energie.VE.ConsommationMoyenne5Tours_Pct");
			return ve < 0 || avg == null || avg <= 0 ? -1 : (int)Math.Floor(ve / avg.Value);
		});
		Show("Deck.VE.Text", () => {
			double ve = Number("VIRTUAL ENERGY:");
			if (ve < 0) return "—";
			double? avg = PluginNumber("EnduranceManagerPlugin.Course.Energie.VE.ConsommationMoyenne5ToursClairs_Pct")
				?? PluginNumber("EnduranceManagerPlugin.Course.Energie.VE.ConsommationMoyenne5Tours_Pct");
			// « T » for tours: « — TOURS » was cut on three lines over the key's tab on Nathan's MK.2 (27/12/2026).
			string laps = avg == null || avg <= 0 ? "— T" : ((int)Math.Floor(ve / avg.Value)).ToString(CultureInfo.InvariantCulture) + " T";
			return ve.ToString("0", CultureInfo.InvariantCulture) + " %\n" + laps;
		});
		Show("Deck.DriverSolo", () => {
			var menu = Service.State.Menu;
			var row = menu?.Rows.SingleOrDefault(r => (string)r["name"] == "DRIVER:");
			return row?["settings"] is JArray choices && choices.Count(PitMenu.IsAvailableChoice) == 1;
		});
		Show("Deck.Driver", () => DriverShort());
		// The driver in the menu, then « › » and the one a press picks (Nathan, 27/12/2026). Only the name when solo.
		Show("Deck.DriverAndNext", () => {
			string current = DriverShort();
			var row = Service.State.Menu?.Rows.SingleOrDefault(r => (string)r["name"] == "DRIVER:");
			if (!(row?["settings"] is JArray choices) || row["currentSetting"] == null || row["currentSetting"].Type != JTokenType.Integer) return current;
			var available = Enumerable.Range(0, choices.Count).Where(i => PitMenu.IsAvailableChoice(choices[i])).ToList();
			if (available.Count < 2) return current;
			int next = available[(available.IndexOf((int)row["currentSetting"]) + 1) % available.Count];
			return current + "\n› " + ShortDriver(PitMenu.Text(choices[next]), 7);
		});
		foreach (string item in new[] { "FL PRESS:", "R WING:", "GRILLE:", "F BRAKE DUCT:", "R BRAKE DUCT:" }) {
			string row = item;
			Show("Deck." + row.Replace(":", "").Replace(" ", ""), () => {
				string value = ReadValue(row);
				if (value == "Indisponible" || value == "Non proposé" || value == "N/A") return "—";
				// The key writes « KPA · 4 PNEUS » under the pressure (Nathan, 27/12/2026): no unit twice.
				if (row == "FL PRESS:") value = Regex.Replace(value, @"\s*kpa\s*$", "", RegexOptions.IgnoreCase);
				return value.Length > 8 ? value.Substring(0, 7) + "…" : value;
			});
		}
		Show("Deck.Flash", () => {
			long ms = (DateTime.UtcNow.Ticks - Interlocked.Read(ref deckFlashTicks)) / TimeSpan.TicksPerMillisecond;
			return ms >= 0 && ms < 1500 && ms % 500 < 250;
		});
		Show("Pit.Driver.Short", delegate
		{
			string text5 = ReadValue("DRIVER:");
			if (text5 == "Indisponible" || text5 == "Non proposé")
			{
				return "—";
			}
			string[] array2 = text5.Split(' ');
			string text6 = array2[array2.Length - 1];
			return (text6.Length <= 9) ? text6 : text6.Substring(0, 9);
		});
		Show("Pit.Damage.Short", delegate
		{
			string text4 = ReadValue("DAMAGE:").ToUpperInvariant();
			if (text4 == "INDISPONIBLE" || text4 == "NON PROPOSÉ" || text4 == "N/A")
			{
				return "—";
			}
			return (!text4.Contains("CARROSS") && !text4.Contains("BODY")) ? ((!text4.Contains("TOUT") && !text4.Contains("ALL")) ? ((!text4.Contains("NE PAS") && !text4.Contains("DON") && (!text4.Contains("NO") || text4.Contains("N/A"))) ? ((text4.Length <= 8) ? text4 : text4.Substring(0, 8)) : "AUCUNE") : "TOUT") : "CARROSS.";
		});
		Show("Pit.StopGo.Short", () => Yes("STOP/GO:") switch
		{
			0 => "NON", 
			1 => "OUI", 
			_ => "—", 
		});
		Show("Pit.Brakes.Short", () => Yes("REPLACE BRAKES:") switch
		{
			0 => "GARDER", 
			1 => "NEUFS", 
			_ => "—", 
		});
		Service.EnableWrites(value: true);
		Service.Start();
		Mapper = new ControlMapperBridge(pluginManager, Service, Settings, Output, CallApi, (CommandFunction f) => Combo.Run(f));
		Mapper.testCombo = (CommandFunction f) => Combo.Run(f, 10);
		Mapper.actionCombo = f => Combo.Run(f, 0, true);
		Mapper.comboReleased = role => Combo.Release(role);
		Mapper.Pressed = delegate(string label)
		{
			if (label == "Voiture - Appel de phares") Interlocked.Exchange(ref deckFlashTicks, DateTime.UtcNow.Ticks);
			lastLabel = label;
			lastIsPit = !keyLabels.Contains(label);
			Interlocked.Increment(ref lastCount);
		};
		Service.GameRunning = () => lmuRunning;
		Service.Wanted = () => Shown;
		Service.Seen = CheckMenu;
		guard = new Timer(delegate
		{
			CheckLmu();
		}, null, 0, 10000);
	}

	// Endurance Manager (23/11/2026). Whether LMU runs: told by Endurance Manager (its shared memory) when it is set, so
	// LMU's processes are looked at only when the game appears (for its version), no longer every 10 s.
	public Func<bool> LmuOpen;

	// The menu's values are read by a screen (Stream Deck, dash, its own screen): the menu is then read between two
	// commands (PitService.Wanted). Nobody shows them: nothing is read for them.
	private long shownTicks;

	public void Touch()
	{
		Interlocked.Exchange(ref shownTicks, DateTime.UtcNow.Ticks);
	}

	private bool Shown => DateTime.UtcNow.Ticks - Interlocked.Read(ref shownTicks) < TimeSpan.FromSeconds(3.0).Ticks;

	private void Show<T>(string name, Func<T> get)
	{
		Attach(name, delegate
		{
			Touch();
			return get();
		});
	}

	private void CheckLmu()
	{
		try
		{
			Func<bool> open = LmuOpen;
			int num;
			if (open != null && !open())
			{
				num = 0;
			}
			else if (open != null && lmuPid != 0)
			{
				num = lmuPid;
			}
			else
			{
				Process[] processesByName = Process.GetProcessesByName("Le Mans Ultimate");
				num = ((processesByName.Length > 0) ? processesByName[0].Id : 0);
				Process[] array = processesByName;
				foreach (Process process in array)
				{
					process.Dispose();
				}
			}
			lmuRunning = num != 0;
			if (num != 0 && num != lmuPid)
			{
				string text = LmuInstall.Version();
				if (text != null)
				{
					LmuVersion = text;
				}
			}
			lmuPid = num;
			CheckMenu(Service.State.Menu);
		}
		catch (Exception)
		{
		}
	}

	// A menu read (by the 10 s check, or before a command): lines LMU added that the engine does not know make the menu
	// read only until this LMU version is validated.
	private void CheckMenu(PitMenu menu)
	{
		try
		{
			if (menu != null && LmuVersion != null)
			{
				string[] array2 = menu.UnknownRows();
				if (Settings.ValidatedLmuVersion == null && array2.Length == 0)
				{
					Settings.ValidatedLmuVersion = LmuVersion;
					Save();
				}
				bool flag = Settings.ValidatedLmuVersion == LmuVersion;
				UpdateNotice = ((Settings.ValidatedLmuVersion != null && !flag) ? ("LMU a été mis à jour (" + Settings.ValidatedLmuVersion + " → " + LmuVersion + ").") : null);
				Service.ReadOnlyReason = ((array2.Length > 0 && !flag) ? ("ligne(s) inconnue(s) : " + string.Join(", ", array2)) : null);
			}
		}
		catch (Exception)
		{
		}
	}

	internal void AcknowledgeLmuVersion()
	{
		if (LmuVersion != null)
		{
			Settings.ValidatedLmuVersion = LmuVersion;
			Save();
			UpdateNotice = null;
			Service.ReadOnlyReason = null;
		}
	}

	private void CallApi(CommandFunction f)
	{
		Task.Run(async delegate
		{
			int num = default(int);
			_ = num;
			_ = 0;
			try
			{
				await Preparer.Put(f.ApiPath, CancellationToken.None);
				ApiStatus = f.Label + " : envoyé.";
			}
			catch (Exception ex)
			{
				ApiStatus = f.Label + " : " + ex.Message;
			}
		});
	}

	internal void SetCommandVisible(string id, bool visible)
	{
		if (visible && !Settings.VisibleCommands.Contains(id))
		{
			Settings.VisibleCommands.Add(id);
		}
		if (!visible)
		{
			Settings.VisibleCommands.RemoveAll((string n) => n == id);
		}
		Save();
		if (Mapper != null)
		{
			Mapper.RefreshRoles();
		}
	}

	internal IList<CheckLine> SelfCheck()
	{
		List<CheckLine> list = new List<CheckLine>();
		ControlMapperPluginSettings settings = Output.Settings;
		list.Add(new CheckLine
		{
			Ok = (settings != null),
			Text = ((settings != null) ? "Control Mapper chargé" : "Control Mapper absent : l'activer dans SimHub")
		});
		if (settings == null)
		{
			return list;
		}
		list.Add(new CheckLine
		{
			Ok = Output.Usable,
			Text = "Sortie Control Mapper : " + Output.Describe() + (Output.Usable ? "" : " — choisir vJoy ou le bridge pour les fonctions Voiture, Caméra et Poste")
		});
		if (settings.OutputMode == OutputMode.VJoy)
		{
			VJoyMapping vJoyMapping = settings.VJoyMapping;
			bool ok = vJoyMapping.IsVJoyInstalled && !vJoyMapping.VJoyIsMissing && !vJoyMapping.VJoyIsBusy;
			list.Add(new CheckLine
			{
				Ok = ok,
				Text = ((!vJoyMapping.IsVJoyInstalled) ? "vJoy non installé" : (vJoyMapping.VJoyIsMissing ? ("vJoy n°" + vJoyMapping.TargetVJoyId + " absent") : (vJoyMapping.VJoyIsBusy ? ("vJoy n°" + vJoyMapping.TargetVJoyId + " occupé par un autre programme") : ("vJoy n°" + vJoyMapping.TargetVJoyId + " piloté par SimHub, " + Output.ButtonLimit + " boutons"))))
			});
		}
		else if (settings.OutputMode == OutputMode.Bridge)
		{
			bool isConnected = settings.SimHubControllerRemapperBridgeMapping.IsConnected;
			list.Add(new CheckLine
			{
				Ok = isConnected,
				Text = (isConnected ? "Bridge SimHub connecté" : "Bridge SimHub non connecté")
			});
		}
		int num = ((Mapper != null) ? Mapper.RoleCount : 0);
		list.Add(new CheckLine
		{
			Ok = (Mapper != null && Mapper.Ready && num > 0),
			Text = num + " rôles EM dans Control Mapper"
		});
		ServiceState state = Service.State;
		list.Add(new CheckLine
		{
			Ok = state.Connected,
			Text = (state.Connected ? ("LMU joignable" + ((LmuVersion != null) ? (" (version " + LmuVersion + ")") : "")) : "LMU non joignable : lancer le jeu")
		});
		return list;
	}

	internal string BackupMapping()
	{
		string text = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
		Directory.CreateDirectory(text);
		Save();
		string[] array = new string[1] { "ControlMapperPlugin.GeneralSettingsV2.json" };
		foreach (string text2 in array)
		{
			string commonStoragePath = PluginManager.GetCommonStoragePath(text2);
			if (File.Exists(commonStoragePath))
			{
				File.Copy(commonStoragePath, Path.Combine(text, text2));
			}
		}
		string directoryName = Path.GetDirectoryName(PluginManager.GetCommonStoragePath("x.json"));
		if (directoryName != null && Directory.Exists(directoryName))
		{
			string[] files = Directory.GetFiles(directoryName, Identity.PluginType + "*.json");
			foreach (string text3 in files)
			{
				File.Copy(text3, Path.Combine(text, Path.GetFileName(text3)));
			}
		}
		string text4 = LmuInstall.UserDataPlayer();
		if (text4 != null)
		{
			string[] array2 = new string[3] { "direct input.json", "keyboard.json", "current controls.json" };
			foreach (string text5 in array2)
			{
				if (File.Exists(Path.Combine(text4, text5)))
				{
					File.Copy(Path.Combine(text4, text5), Path.Combine(text, "LMU " + text5));
				}
			}
		}
		return text;
	}

	internal static HashSet<string> ReadStreamDeckRoles(string elgatoRoot) => StreamDeckRolesReader.ReadInstalledRoles(elgatoRoot);

	internal HashSet<string> StreamDeckRoles()
	{
		// The web screen can now read on its HTTP worker; serialize access to the shared cache.
		lock (streamDeckGate)
		{
			if (DateTime.UtcNow - streamDeckRead < TimeSpan.FromSeconds(15.0))
			{
				return streamDeckRoles;
			}
			streamDeckRead = DateTime.UtcNow;
			string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elgato", "StreamDeck");
			return streamDeckRoles = ReadStreamDeckRoles(path);
		}
	}

	internal static DateTime? LastBackup()
	{
		try
		{
			return Directory.Exists(BackupRoot) ? Directory.GetDirectories(BackupRoot).Select(Directory.GetCreationTime).Cast<DateTime?>()
				.Max() : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	// A number another plugin publishes in SimHub (the main plugin's race figures), or null.
	private double? PluginNumber(string name)
	{
		object value = PluginManager?.GetPropertyValue(name);
		double d;
		switch (value)
		{
		case double x: d = x; break;
		case float x: d = x; break;
		case int x: d = x; break;
		case long x: d = x; break;
		case decimal x: d = (double)x; break;
		default: return null;
		}
		return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d;
	}

	// Reads the command ids whose ControlMapperRoleName is actually present inside an embedded .streamDeckProfile archive.
	private static List<string> ProfileCommands(byte[] carried, Assembly assembly)
	{
		using (Stream stream = assembly.GetManifestResourceStream("fonctions-du-profil.txt"))
		{
			return StreamDeckRolesReader.ProfileCommands(carried, stream);
		}
	}

	private byte[] LoadProfileAndTickCommands(string profileName)
	{
		Assembly assembly = typeof(EnduranceManagerCommandsPlugin).Assembly;
		byte[] carried;
		using (Stream stream2 = assembly.GetManifestResourceStream(profileName))
		{
			if (stream2 == null)
			{
				throw new InvalidOperationException("Profil Stream Deck absent de cette version.");
			}
			using (var memory = new MemoryStream()) { stream2.CopyTo(memory); carried = memory.ToArray(); }
		}
		List<string> list = ProfileCommands(carried, assembly).Where((string id) => !Settings.VisibleCommands.Contains(id)).ToList();
		if (list.Count > 0)
		{
			Settings.VisibleCommands.AddRange(list);
			Save();
			if (Mapper != null)
			{
				Mapper.RefreshRoles();
			}
		}
		return carried;
	}

	// One of the profiles carried (15 keys or XL, Complet or Essentiel) written in Documents, and the commands of its keys ticked. Opened: Stream
	// Deck asks to import it, always as one more profile; DeckInstall.cs updates the installed one instead.
	internal string ExportStreamDeckProfile(string profileName = "Endurance Manager Racing.streamDeckProfile", bool open = true, string folder = null)
	{
		byte[] carried = LoadProfileAndTickCommands(profileName);
		string text = folder ?? Documents;
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, profileName);
		// Never overwrite a different file under this name (a pilot's own copy): kept next to it, dated.
		if (File.Exists(text2) && !File.ReadAllBytes(text2).SequenceEqual(carried))
		{
			File.Copy(text2, Path.Combine(text, Path.GetFileNameWithoutExtension(profileName) + " (avant " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ").streamDeckProfile"));
		}
		File.WriteAllBytes(text2, carried);
		if (open)
		{
			Process.Start(text2);
		}
		return text2;
	}

	// Exports every dynamic button of the Essentiel profile as an individual SimHub .shsdb file (Mini, Neo, Plus, custom layouts).
	internal string ExportStreamDeckKeys(string profileName = "Endurance Manager Racing Essentiel.streamDeckProfile", bool open = true, string folder = null)
	{
		byte[] carried = LoadProfileAndTickCommands(profileName);
		string targetFolder = folder ?? Path.Combine(Documents, "Touches Stream Deck");
		StreamDeckKeyExporter.Export(carried, targetFolder);
		if (open)
		{
			Process.Start(new ProcessStartInfo(targetFolder) { UseShellExecute = true });
		}
		return targetFolder;
	}

	private T Memo<T>(string key, Func<T> compute)
	{
		PitMenu menu = Service.State.Menu;
		lock (memoLock)
		{
			if (!object.ReferenceEquals(menu, memoMenu))
			{
				memo.Clear();
				memoMenu = menu;
			}
			if (!memo.TryGetValue(key, out var value))
			{
				value = compute();
				memo[key] = value;
			}
			return (T)value;
		}
	}

	private double Number(string row)
	{
		return Memo("n" + row, () => NumberRaw(row));
	}

	private int Compound(string row)
	{
		return Memo("c" + row, () => CompoundRaw(row));
	}

	private string CompoundName(string row)
	{
		return Memo("m" + row, () => CompoundNameRaw(row));
	}

	private int Yes(string row)
	{
		return Memo("y" + row, () => YesRaw(row));
	}

	private string ReadValue(string name)
	{
		return Memo("v" + name, () => ReadValueRaw(name));
	}

	private double NumberRaw(string row)
	{
		PitMenu menu = Service.State.Menu;
		if (menu == null || !menu.Rows.Any((JObject r) => (string?)r["name"] == row))
		{
			return -1.0;
		}
		Match match = Regex.Match(menu.Value(row), "^\\s*([+-]?\\d+(?:[.,]\\d+)?)");
		if (!match.Success || !double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return -1.0;
		}
		return result;
	}

	// 1 when the menu puts a used tyre on this wheel, 0 otherwise, -1 without the menu.
	private int UsedTyre(string row)
	{
		return Memo("u" + row, () =>
		{
			PitMenu menu = Service.State.Menu;
			if (menu == null || !menu.Rows.Any((JObject r) => (string?)r["name"] == row)) return -1;
			JObject line = menu.Find(row);
			JArray choices = (JArray)line["settings"];
			return choices.Count > 0 && PitCommands.IsUsedTyre(choices[(int)line["currentSetting"]]) ? 1 : 0;
		});
	}

	private int CompoundRaw(string row)
	{
		PitMenu menu = Service.State.Menu;
		if (menu == null || !menu.Rows.Any((JObject r) => (string?)r["name"] == row))
		{
			return -1;
		}
		JObject jObject = menu.Find(row);
		JToken jToken = ((JArray)jObject["settings"])[(int)jObject["currentSetting"]];
		string text = ((jToken is JObject) ? ((string?)jToken["type"]) : null);
		if (text == null)
		{
			return 0;
		}
		return text switch
		{
			"Soft" => 1, 
			"Medium" => 2, 
			"Hard" => 3, 
			"Wet" => 4, 
			_ => 9, 
		};
	}

	private string DriverShort()
	{
		string name = ReadValue("DRIVER:");
		if (name == "Indisponible" || name == "Non proposé" || name == "—" || name == "N/A")
			name = PluginManager?.GetPropertyValue("EnduranceManagerPlugin.StreamDeck.Driver")?.ToString() ?? "";
		return ShortDriver(name, 8);
	}

	private static string ShortDriver(string name, int max)
	{
		var parts = (name ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0) return "—";
		string last = parts[parts.Length - 1];
		string shortName = parts.Length > 1 ? parts[0].Substring(0, 1) + ". " + last : last;
		return shortName.Length > max ? shortName.Substring(0, max - 1) + "…" : shortName;
	}

	private string CompoundNameRaw(string row)
	{
		PitMenu menu = Service.State.Menu;
		if (menu == null || !menu.Rows.Any((JObject r) => (string?)r["name"] == row))
		{
			return "—";
		}
		if (menu.Value(row).IndexOf("mixte", StringComparison.OrdinalIgnoreCase) >= 0 || menu.Value(row).IndexOf("mixed", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return "MIXTE";
		}
		return Compound(row) switch
		{
			0 => "GARDER", 
			1 => "SOFT", 
			2 => "MEDIUM", 
			3 => "HARD", 
			4 => "PLUIE", 
			_ => "AUTRE", 
		};
	}

	private static string Badge(string name)
	{
		return name switch
		{
			"SOFT" => "⚪ SOFT", 
			"MEDIUM" => "\ud83d\udfe0 MED", 
			"HARD" => "\ud83d\udd34 HARD", 
			"PLUIE" => "\ud83d\udd35 PLUIE", 
			_ => name, 
		};
	}

	private int YesRaw(string row)
	{
		PitMenu menu = Service.State.Menu;
		if (menu == null || !menu.Rows.Any((JObject r) => (string?)r["name"] == row))
		{
			return -1;
		}
		string text = menu.Value(row).Trim().ToUpperInvariant();
		if (!text.StartsWith("OUI") && !text.StartsWith("YES"))
		{
			return 0;
		}
		return 1;
	}

	private string ReadValueRaw(string name)
	{
		ServiceState state = Service.State;
		if (!state.Connected || state.Menu == null)
		{
			return "Indisponible";
		}
		try
		{
			return state.Menu.Value(name);
		}
		catch (InvalidOperationException)
		{
			return "Non proposé";
		}
	}

	internal void RunShortcut(int slot)
	{
		Shortcut shortcut = Settings.Shortcuts[slot];
		if (shortcut.Row != null)
		{
			string row = shortcut.Row;
			string text = shortcut.Text;
			string type = shortcut.Type;
			Service.Enqueue(new PitCommand("Custom." + (slot + 1), delegate(PitMenu m)
			{
				PitCommands.SetExact(m, row, text, type);
			}));
		}
	}

	internal void Save()
	{
		this.SaveCommonSettings("Settings", Settings);
	}

	public Control GetWPFSettingsControl(PluginManager manager)
	{
		return view ?? (view = new CommandsControl(this));
	}

	public void End(PluginManager manager)
	{
		Combo?.Stop();
		if (guard != null)
		{
			guard.Dispose();
		}
		if (view != null)
		{
			view.Stop();
		}
		if (Mapper != null)
		{
			Mapper.Dispose();
		}
		if (Preparer != null)
		{
			Preparer.Dispose();
		}
		if (Service != null)
		{
			Service.Dispose();
		}
		Save();
	}
}
