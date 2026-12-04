using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimHub.Plugins;
using SimHub.Plugins.OutputPlugins.ControlRemapper;
using SimHub.Plugins.OutputPlugins.ControlRemapper.Models;

namespace FmtCompanion;

internal sealed class MapperOutput
{
	private readonly PluginManager manager;
    private volatile Dictionary<string,string> selected = new Dictionary<string,string>(StringComparer.Ordinal);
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

    // 0.4.10: migration is done by the offline ZIP installer, never while SimHub owns its files.
    // Keep internal catalogue identities. Refuse live renaming if someone installed the DLL alone.
    internal bool MigrateRoles(FmtCompanion.Settings settings,Action saveSettings)
    {
        var mapper=Settings;
        if(mapper?.OutputMapping?.ControllerMapping==null||mapper.ControllerMappings==null)return false;
        var roles=Entries(mapper).Select(x=>x.TargetRole).Where(x=>x!=null).ToArray();
        var previous=settings.ExternalRoles??new Dictionary<string,string>(StringComparer.Ordinal);
        selected=RoleNames.Fallback(roles,previous);
        if(roles.Any(x=>RoleNames.All.ContainsKey(x)))
        {
            MigrationStatus="Transition EM non effectuée : fermer SimHub et installer le ZIP 0.4.10 complet (pas la DLL seule).";
            return false;
        }
        var canonical=RoleNames.All.ToDictionary(x=>x.Key,x=>x.Value,StringComparer.Ordinal);
        selected=canonical;
        try
        {
            if(previous.Count!=canonical.Count||canonical.Any(x=>!previous.TryGetValue(x.Key,out var value)||value!=x.Value))
            {
                settings.ExternalRoles=canonical;
                saveSettings();
            }
            MigrationStatus="Noms EM actifs.";
            return true;
        }
        catch(Exception e)
        {
            settings.ExternalRoles=previous;
            MigrationStatus="Noms EM : sauvegarde des réglages impossible ("+e.Message+").";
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
