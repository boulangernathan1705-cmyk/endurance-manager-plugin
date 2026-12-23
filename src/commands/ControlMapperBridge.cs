using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;
using SimHub.Plugins;
using SimHub.Plugins.OutputPlugins.ControlRemapper;
using SimHub.Plugins.OutputPlugins.ControlRemapper.Models;

namespace EnduranceManager.Commands;

internal sealed class ControlMapperBridge : IDisposable
{
	public static string Suspend => Identity.Suspend;

	public static string Resume => Identity.Resume;

	private readonly PluginManager manager;

	private readonly Settings settings;

	private readonly MapperOutput output;
	private readonly PitService service;
	private readonly Dictionary<string, Action> refuelHolds = new Dictionary<string, Action>(StringComparer.Ordinal);

	private readonly Func<CommandFunction, bool> combo;

	public Func<CommandFunction, bool> testCombo;
	public Func<CommandFunction, bool> actionCombo;

	public Action<string> comboReleased;

	private readonly HashSet<string> comboRoles = new HashSet<string>(StringComparer.Ordinal);

	private readonly Dictionary<string, Action> handlers = new Dictionary<string, Action>(StringComparer.Ordinal);

	private readonly Dictionary<string, string> labels = new Dictionary<string, string>(StringComparer.Ordinal);

	private readonly HashSet<string> owned = new HashSet<string>(StringComparer.Ordinal);

	private readonly DispatcherTimer timer;

	private bool disposed;

	private bool subscribed;

	public Action<string> Pressed;
	public Action<int> RegenStep;
	private readonly RegenInputEdges regenEdges = new RegenInputEdges();
	private readonly System.Diagnostics.Stopwatch regenClock = System.Diagnostics.Stopwatch.StartNew();
	private static int RegenDirection(string id) => id == "Key.Regen.Next" ? 1 : id == "Key.Regen.Previous" ? -1 : 0;

	private int RegenRoleDirection(string role)
	{
		foreach (string id in new[] { "Key.Regen.Next", "Key.Regen.Previous" })
		{
			var f = Catalog.Find(id);
			if (f == null) continue;
			if (f.Role == role && output.ButtonFor(role) > 0) return RegenDirection(id);
			if (output.ButtonFor(f.Role) == 0 && settings.Reused != null && settings.Reused.TryGetValue(f.Role, out var own) && own == role && output.ButtonFor(role) > 0) return RegenDirection(id);
		}
		return 0;
	}

	private void ObserveRegenInput(string role)
	{
		if (RegenStep == null || !output.Usable) return;
		int direction = RegenRoleDirection(role);
		if (direction != 0 && regenEdges.Press(role, regenClock.ElapsedMilliseconds)) RegenStep(direction);
	}

	private bool TriggerKey(CommandFunction f, string role, int milliseconds)
	{
		int direction = RegenDirection(f.Id);
		if (direction == 0) return output.Trigger(role, milliseconds);
		// Explicit sends and role notifications are two views of the same pulse.
		if (!regenEdges.BeginDirect(role, regenClock.ElapsedMilliseconds, milliseconds)) return false;
		bool sent = false;
		try
		{
			sent = output.Trigger(role, milliseconds);
			if (sent) RegenStep?.Invoke(direction);
			return sent;
		}
		finally { regenEdges.EndDirect(role, sent); }
	}

	public string Status { get; private set; }

	public bool Ready => subscribed;

	public int RoleCount => output.Settings?.OutputMapping.ControllerMapping.VirtualButtons.Count((VirtualButtonMap r) => owned.Contains(r.TargetRole)) ?? 0;

	public ControlMapperBridge(PluginManager manager, PitService service, Settings settings, MapperOutput output, Action<CommandFunction> api, Func<CommandFunction, bool> combo)
	{
		this.manager = manager;
		this.settings = settings;
		this.output = output;
		this.service = service;
		this.combo = combo;
		timer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher)
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		Dictionary<string, PitCommand> dictionary = PitCommands.Create().ToDictionary((PitCommand c) => c.Name);
		foreach (CommandFunction item in Catalog.All)
		{
			CommandFunction f = item;
			owned.Add(f.Role);
			labels[f.Role] = f.Family + " - " + f.Label;
			if (f.Kind == FunctionKind.Pit)
			{
				PitCommand c3 = dictionary[f.PitCommand];
				if (c3.Name == "Refuel.Next" || c3.Name == "Refuel.Previous")
				{
					int direction = c3.Name == "Refuel.Next" ? 1 : -1;
					PitCommand Fast(int steps) => new PitCommand(c3.Name + "." + steps, menu => {
						string row = menu.Rows.Any(r => (string)r["name"] == "VIRTUAL ENERGY:") ? "VIRTUAL ENERGY:" : "FUEL:";
						menu.Step(row, direction * steps);
					});
					var five = Fast(5);
					var ten = Fast(10);
					var twentyFive = Fast(25);
					refuelHolds[f.Role] = () => service.BeginRefuelHold(f.Role, c3, five, ten, twentyFive);
				}
				handlers[f.Role] = delegate
				{
					service.Enqueue(c3);
				};
			}
			else if (f.Kind == FunctionKind.Api)
			{
				handlers[f.Role] = delegate
				{
					api(f);
				};
			}
			else if (f.Kind == FunctionKind.Combo)
			{
				handlers[f.Role] = delegate
				{
					combo(f);
				};
				comboRoles.Add(f.Role);
			}
		}
		foreach (PitCommand item2 in dictionary.Values.Where((PitCommand c) => Catalog.LegacyCommands.Contains(c.Name)))
		{
			PitCommand c2 = item2;
			string text = Catalog.LegacyRole(c2.Name);
			owned.Add(text);
			labels[text] = Catalog.LegacyLabel(c2.Name);
			handlers[text] = delegate
			{
				service.Enqueue(c2);
			};
		}
		handlers[Suspend] = delegate
		{
			service.EnableWrites(value: false);
		};
		handlers[Resume] = delegate
		{
			service.EnableWrites(value: true);
		};
		owned.Add(Suspend);
		owned.Add(Resume);
		Status = "Préparation des rôles Control Mapper…";
		timer.Tick += Initialize;
		timer.Start();
	}

	internal static int EnsureRoles(ObservableCollection<VirtualButtonMap> roles, IEnumerable<string> names)
	{
		HashSet<string> hashSet = new HashSet<string>(roles.Select((VirtualButtonMap r) => r.TargetRole), StringComparer.Ordinal);
		int num = 0;
		foreach (string name in names)
		{
			if (hashSet.Add(name))
			{
				roles.Add(new VirtualButtonMap
				{
					TargetRole = name
				});
				num++;
			}
		}
		return num;
	}

	internal static int SynchronizeRoles(ObservableCollection<VirtualButtonMap> roles, IEnumerable<string> desired, IEnumerable<string> owned, IEnumerable<string> assigned)
	{
		HashSet<string> hashSet = new HashSet<string>(desired, StringComparer.Ordinal);
		HashSet<string> hashSet2 = new HashSet<string>(owned, StringComparer.Ordinal);
		HashSet<string> hashSet3 = new HashSet<string>(assigned, StringComparer.Ordinal);
		int num = EnsureRoles(roles, hashSet);
		VirtualButtonMap[] array = roles.ToArray();
		foreach (VirtualButtonMap virtualButtonMap in array)
		{
			if (hashSet2.Contains(virtualButtonMap.TargetRole) && !hashSet.Contains(virtualButtonMap.TargetRole) && !hashSet3.Contains(virtualButtonMap.TargetRole))
			{
				roles.Remove(virtualButtonMap);
				num++;
			}
		}
		return num;
	}

	private HashSet<string> AssignedRoles(ControlMapperPluginSettings mapperSettings)
	{
		JToken jToken = JToken.FromObject(mapperSettings.ControllerMappings);
		HashSet<string> hashSet = new HashSet<string>(from p in ((JContainer)jToken).Descendants().OfType<JProperty>()
			where p.Name == "TargetRole" && p.Value.Type == JTokenType.String
			select (string?)p.Value, StringComparer.Ordinal);
		hashSet.UnionWith(output.OutputRoles());
		return hashSet;
	}

	public void RefreshRoles()
	{
		try
		{
			ControlMapperPluginSettings controlMapperPluginSettings = output.Settings;
			if (controlMapperPluginSettings != null)
			{
				ObservableCollection<VirtualButtonMap> roles = controlMapperPluginSettings.OutputMapping.ControllerMapping.VirtualButtons;
				string[] desired = ComboRules.WithSeats(Catalog.All.Where(f=>settings.VisibleCommands.Contains(f.Id))).Select(f=>f.Role).Concat(new string[2] { Suspend, Resume }).ToArray();
				HashSet<string> assigned = AssignedRoles(controlMapperPluginSettings);
				if (desired.Any((string n) => !roles.Any((VirtualButtonMap r) => r.TargetRole == n)) || roles.Any((VirtualButtonMap r) => owned.Contains(r.TargetRole) && !desired.Contains(r.TargetRole) && !assigned.Contains(r.TargetRole)))
				{
					output.Backup();
					SynchronizeRoles(roles, desired, owned, assigned);
					output.Save();
				}
				Status = roles.Count((VirtualButtonMap r) => owned.Contains(r.TargetRole)) + " rôles EM dans Control Mapper.";
			}
		}
		catch (Exception ex)
		{
			Status = "Intégration Control Mapper : " + ex.Message;
		}
	}

	private void Initialize(object sender, EventArgs args)
	{
		if (disposed)
		{
			return;
		}
		try
		{
			if (output.Settings == null)
			{
				Status = "Active Control Mapper dans SimHub pour affecter tes touches.";
				return;
			}
			RefreshRoles();
			manager.InputPressed += OnPressed;
			manager.InputReleased += OnReleased;
			subscribed = true;
			timer.Stop();
		}
		catch (Exception ex)
		{
			Status = "Intégration Control Mapper : " + ex.Message;
			timer.Stop();
		}
	}

	private bool OnPressed(string input)
	{
		if (disposed || input == null || !input.StartsWith("ControlMapperPlugin.", StringComparison.Ordinal))
		{
			return false;
		}
		string key = input.Substring("ControlMapperPlugin.".Length);
		ObserveRegenInput(key);
		if (labels.TryGetValue(key, out var value) && Pressed != null)
		{
			Pressed(value);
		}
		if (refuelHolds.TryGetValue(key, out var hold))
		{
			hold();
			return false;
		}
		if (handlers.TryGetValue(key, out var value2))
		{
			value2();
		}
		return false;
	}

	private bool OnReleased(string input)
	{
		if (!disposed && input != null && input.StartsWith("ControlMapperPlugin.", StringComparison.Ordinal))
			regenEdges.Release(input.Substring("ControlMapperPlugin.".Length));
		if (!disposed && input != null && input.StartsWith("ControlMapperPlugin.", StringComparison.Ordinal))
			service.EndRefuelHold(input.Substring("ControlMapperPlugin.".Length));
		if (!disposed && input != null && input.StartsWith("ControlMapperPlugin.", StringComparison.Ordinal) && comboRoles.Contains(input.Substring("ControlMapperPlugin.".Length)) && comboReleased != null)
		{
			comboReleased(input.Substring("ControlMapperPlugin.".Length));
		}
		return false;
	}

	public bool Test(CommandFunction f) => TestCore(f, 200);

	// A SimHub action has no release event. Unlike the UI tester, never wait for the game to regain focus.
	public bool FireAction(CommandFunction f)
	{
		if(f.Kind!=FunctionKind.Combo)return Test(f);
		Pressed?.Invoke(f.Family + " - " + f.Label);
		return actionCombo?.Invoke(f)??false;
	}

	// The automatic profiles only issue LMU key commands and read back each change.
	public bool TestProfile(CommandFunction f) => f.Kind == FunctionKind.LmuKey && TestCore(f, 60);

	private bool TestCore(CommandFunction f, int milliseconds)
	{
		if (f.Kind == FunctionKind.LmuKey)
		{
			// No engine button but the pilot's own one already bound in LMU (Préparer LMU): press that.
			if (output.ButtonFor(f.Role) == 0 && settings.Reused != null && settings.Reused.TryGetValue(f.Role, out var own))
			{
				return TriggerKey(f, own, milliseconds);
			}
			return TriggerKey(f, f.Role, milliseconds);
		}
		if (!handlers.TryGetValue(f.Role, out var value))
		{
			return false;
		}
		if (Pressed != null)
		{
			Pressed(f.Family + " - " + f.Label);
		}
		if (f.Kind == FunctionKind.Combo)
		{
			return testCombo(f);
		}
		value();
		return true;
	}

	public void OpenMapper()
	{
		manager.ShowPluginUI<ControlMapperPlugin>();
	}

	public void Dispose()
	{
		disposed = true;
		foreach (var role in refuelHolds.Keys) service.EndRefuelHold(role);
		timer.Stop();
		if (subscribed)
		{
			manager.InputPressed -= OnPressed;
			manager.InputReleased -= OnReleased;
		}
	}
}
