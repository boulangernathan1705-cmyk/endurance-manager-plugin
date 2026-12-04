using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SimHub.Plugins;
using SimHub.Plugins.OutputPlugins.ControlRemapper;
using SimHub.Plugins.OutputPlugins.ControlRemapper.Models;

namespace FmtCompanion;

internal sealed class MapperOutput
{
	private readonly PluginManager manager;
    private volatile Dictionary<string,string> selected = new Dictionary<string,string>(StringComparer.Ordinal);
    internal readonly HashSet<string> ProtectedRoles = new HashSet<string>(StringComparer.Ordinal);
    public string MigrationStatus {get;private set;} = "Noms Control Mapper : vérification en attente.";
    public string ExternalRole(string role)=>RoleNames.External(role,selected);
    public string InternalRole(string role)=>RoleNames.Internal(role,selected);
    public bool OwnsRole(string role)
    {
        string old=RoleNames.KnownInternal(role);
        return old!=null&&ExternalRole(old)==role;
    }

    static IEnumerable<InputMap> Entries(ControlMapperPluginSettings settings)
    {
        foreach(var source in settings.ControllerMappings)
        {
            var map=source.ControllerMapping;
            if(map==null)continue;
            foreach(var b in map.Buttons)yield return b;
            foreach(var b in map.POVDirections)yield return b;
            foreach(var b in map.AxisToButtons)yield return b;
        }
        var target=settings.OutputMapping.ControllerMapping;
        foreach(var b in target.Buttons)yield return b;
        foreach(var b in target.POVDirections)yield return b;
        foreach(var b in target.AxisToButtons)yield return b;
        foreach(var b in target.VirtualButtons)yield return b;
    }

    // Once at startup, bounded, read-only scan. Protect names used by existing Stream Deck profiles
    // and other SimHub settings instead of rewriting third-party files. On any incomplete scan keep FMT.
    bool ProtectExternal(string mapperPath,InputMap[] entries)
    {
        ProtectedRoles.Clear();
        int count=0;long total=0;
        JToken Read(string path)
        {
            var info=new FileInfo(path);
            if((info.Attributes&FileAttributes.ReparsePoint)!=0||++count>1500||(total+=info.Length)>64L*1024*1024||info.Length>16L*1024*1024)
                throw new IOException("Vérification des références incomplète.");
            return JToken.Parse(File.ReadAllText(path));
        }
        void Protect(string path){ProtectedRoles.UnionWith(RoleNames.References(Read(path)));}
        void ScanDeck(string root)
        {
            if(!Directory.Exists(root))return;
            var pending=new Stack<string>();pending.Push(root);
            int directories=0;
            while(pending.Count>0)
            {
                string dir=pending.Pop();
                if(++directories>3000||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Profil Stream Deck non vérifiable.");
                foreach(string file in Directory.GetFiles(dir,"manifest.json",SearchOption.TopDirectoryOnly))Protect(file);
                foreach(string child in Directory.GetDirectories(dir))pending.Push(child);
            }
        }
        try
        {
            if(File.Exists(mapperPath))
            {
                var live=entries.Select(x=>x.TargetRole).Where(x=>x!=null).GroupBy(x=>x,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
                foreach(var group in RoleNames.References(Read(mapperPath)).GroupBy(x=>x,StringComparer.Ordinal))
                    if(!live.TryGetValue(group.Key,out var n)||group.Count()>n)ProtectedRoles.Add(group.Key);
            }
            else if(entries.Any(x=>RoleNames.KnownInternal(x.TargetRole)!=null))return false;
            string storage=Path.GetDirectoryName(mapperPath);
            if(!Directory.Exists(storage))return false;
            foreach(string file in Directory.GetFiles(storage,"*.json",SearchOption.TopDirectoryOnly))
            {
                string name=Path.GetFileName(file);
                if(string.Equals(file,mapperPath,StringComparison.OrdinalIgnoreCase)||name.StartsWith("FMTCompanion",StringComparison.OrdinalIgnoreCase))continue;
                Protect(file);
            }
            string deck=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Elgato","StreamDeck");
            ScanDeck(Path.Combine(deck,"ProfilesV3"));ScanDeck(Path.Combine(deck,"ProfilesV2"));
            return true;
        }
        catch{return false;}
    }

    internal bool MigrateRoles(FmtCompanion.Settings settings,Action saveSettings)
    {
        var mapper=Settings;
        if(mapper?.OutputMapping?.ControllerMapping==null||mapper.ControllerMappings==null)return false;
        InputMap[] entries=Entries(mapper).ToArray();
        string[] old=entries.Select(x=>x.TargetRole).ToArray();
        var previous=settings.ExternalRoles??new Dictionary<string,string>(StringComparer.Ordinal);
        selected=RoleNames.Fallback(old,previous);
        string path=manager.GetCommonStoragePath("ControlMapperPlugin.GeneralSettingsV2.json");
        bool complete=ProtectExternal(path,entries);
        var plan=RoleNames.Plan(old,ProtectedRoles,previous,complete);
        string backupPath=null;
        try
        {
            // Save intent first: an interrupted startup can recognize already-migrated names next time.
            if(previous.Count!=plan.Count||plan.Any(p=>!previous.TryGetValue(p.Key,out var value)||value!=p.Value))
            {
                settings.ExternalRoles=plan;
                saveSettings();
            }
            var ids=entries.Select(x=>x is ButtonMap b?(int?)b.ButtonId:null).ToArray();
            var slots=entries.Select(x=>new RoleNames.Slot{Read=()=>x.TargetRole,Write=value=>x.TargetRole=value}).ToArray();
            bool Structure()=>entries.SequenceEqual(Entries(mapper))&&ids.SequenceEqual(entries.Select(x=>x is ButtonMap b?(int?)b.ButtonId:null));
            int renamed=RoleNames.Apply(slots,plan,()=>{
                if(!File.Exists(path))throw new IOException("Sauvegarde Control Mapper introuvable.");
                backupPath=path+".EM-roles-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+".bak";
                File.Copy(path,backupPath,false);
            },Save,Structure);
            selected=plan;
            int kept=old.Distinct().Count(x=>x!=null&&RoleNames.All.ContainsKey(x)&&ExternalRole(x)==x);
            MigrationStatus=!complete?"Noms FMT conservés : références externes non vérifiables.":renamed+" association(s) renommée(s) ; "+kept+" rôle(s) FMT conservé(s) pour compatibilité ou conflit.";
            return true;
        }
        catch(Exception e)
        {
            settings.ExternalRoles=previous;
            try{saveSettings();}catch{}
            selected=RoleNames.Fallback(Entries(mapper).Select(x=>x.TargetRole),previous);
            MigrationStatus="Renommage interrompu : "+e.Message+(backupPath==null?"":" · sauvegarde : "+backupPath);
            return false;
        }
    }

	public ControlMapperPlugin Plugin
	{
		get
		{
			if (manager != null)
			{
				return manager.GetPlugin<ControlMapperPlugin>();
			}
			return null;
		}
	}

	public ControlMapperPluginSettings Settings => Plugin?.controlMapperPluginSettings;

	public OutputMode Mode => Settings?.OutputMode ?? OutputMode.Disabled;

	public bool Usable
	{
		get
		{
			if (Mode != OutputMode.VJoy)
			{
				return Mode == OutputMode.Bridge;
			}
			return true;
		}
	}

	public bool Bridge => Mode == OutputMode.Bridge;

	public int ButtonLimit
	{
		get
		{
			ControlMapperPluginSettings settings = Settings;
			if (settings == null)
			{
				return 0;
			}
			if (settings.OutputMode == OutputMode.Bridge)
			{
				return 128;
			}
			if (settings.VJoyMapping.ConfiguredButtons <= 0)
			{
				return 128;
			}
			return settings.VJoyMapping.ConfiguredButtons;
		}
	}

	public MapperOutput(PluginManager manager)
	{
		this.manager = manager;
	}

	public string Describe()
	{
		ControlMapperPluginSettings settings = Settings;
		if (settings == null)
		{
			return "Control Mapper absent";
		}
		return settings.OutputMode switch
		{
			OutputMode.VJoy => "vJoy n°" + settings.VJoyMapping.TargetVJoyId, 
			OutputMode.Bridge => "Bridge SimHub", 
			_ => "aucune sortie manette", 
		};
	}

	public ButtonMap Output(int button)
	{
		return Settings?.OutputMapping.ControllerMapping.Buttons.FirstOrDefault((ButtonMap b) => b.ButtonId == button - 1);
	}

	public string OutputRole(int button)
	{
		return InternalRole(Output(button)?.TargetRole);
	}

	public int ButtonFor(string role)
	{
		role=ExternalRole(role);
		ControlMapperPluginSettings settings = Settings;
		if (settings == null)
		{
			return 0;
		}
		ButtonMap buttonMap = settings.OutputMapping.ControllerMapping.Buttons.FirstOrDefault((ButtonMap x) => x.TargetRole == role);
		if (buttonMap != null)
		{
			return buttonMap.ButtonId + 1;
		}
		return 0;
	}

	public HashSet<string> OutputRoles()
	{
		ControlMapperPluginSettings settings = Settings;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		if (settings == null)
		{
			return hashSet;
		}
		foreach (ButtonMap button in settings.OutputMapping.ControllerMapping.Buttons)
		{
			if (!string.IsNullOrEmpty(button.TargetRole))
			{
				hashSet.Add(button.TargetRole);
			}
		}
		return hashSet;
	}

	public string AssignedInputs(string role)
	{
		role=ExternalRole(role);
		ControlMapperPluginSettings settings = Settings;
		if (settings == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (ControllerSourceMapping controllerMapping2 in settings.ControllerMappings)
		{
			ControllerMapping controllerMapping = controllerMapping2.ControllerMapping;
			if (controllerMapping == null)
			{
				continue;
			}
			string text = ((controllerMapping2.ControllerDescription == null) ? "?" : controllerMapping2.ControllerDescription.DisplayName);
			foreach (ButtonMap button in controllerMapping.Buttons)
			{
				if (button.TargetRole == role)
				{
					list.Add(text + " bouton " + (button.ButtonId + 1));
				}
			}
			foreach (POVDirectionMap pOVDirection in controllerMapping.POVDirections)
			{
				if (pOVDirection.TargetRole == role)
				{
					list.Add(text + " croix");
				}
			}
			foreach (AxisToButtonInputMap axisToButton in controllerMapping.AxisToButtons)
			{
				if (axisToButton.TargetRole == role)
				{
					list.Add(text + " axe");
				}
			}
		}
		return string.Join(", ", list);
	}

	public List<KeyValuePair<string, int>> AssignedButtons(string role)
	{
		role=ExternalRole(role);
		List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>();
		ControlMapperPluginSettings settings = Settings;
		if (settings == null)
		{
			return list;
		}
		foreach (ControllerSourceMapping controllerMapping2 in settings.ControllerMappings)
		{
			ControllerMapping controllerMapping = controllerMapping2.ControllerMapping;
			if (controllerMapping == null)
			{
				continue;
			}
			string key = ((controllerMapping2.ControllerDescription == null) ? "?" : controllerMapping2.ControllerDescription.DisplayName);
			foreach (ButtonMap button in controllerMapping.Buttons)
			{
				if (button.TargetRole == role)
				{
					list.Add(new KeyValuePair<string, int>(key, button.ButtonId));
				}
			}
			foreach (POVDirectionMap pOVDirection in controllerMapping.POVDirections)
			{
				if (pOVDirection.TargetRole == role)
				{
					list.Add(new KeyValuePair<string, int>(key, -1));
				}
			}
			foreach (AxisToButtonInputMap axisToButton in controllerMapping.AxisToButtons)
			{
				if (axisToButton.TargetRole == role)
				{
					list.Add(new KeyValuePair<string, int>(key, -1));
				}
			}
		}
		return list;
	}

	public bool Trigger(string role, int milliseconds)
	{
		return Plugin?.TriggerRole(ExternalRole(role), milliseconds) ?? false;
	}

	public void Save()
	{
		Plugin?.SaveSettings();
	}

	public void Backup()
	{
		string commonStoragePath = manager.GetCommonStoragePath("ControlMapperPlugin.GeneralSettingsV2.json");
		if (File.Exists(commonStoragePath))
		{
			File.Copy(commonStoragePath, commonStoragePath + ".FMT-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".bak", overwrite: false);
		}
	}
}
