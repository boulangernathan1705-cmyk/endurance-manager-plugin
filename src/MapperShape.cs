// Garde du Control Mapper (audit du 23/12/2026, choix D5 de Nathan). « Repartir de zéro », « Restaurer » et
// « Nettoyer » écrivent dans les réglages internes du Control Mapper de SimHub par leurs noms (réflexion) : SimHub ne
// les publie pas et peut les renommer dans une mise à jour. Avant d'effacer quoi que ce soit dans LMU ou dans le Control
// Mapper, chaque nom lu ou écrit est vérifié ici. S'il en manque un, rien n'est fait et le pilote lit pourquoi ;
// au démarrage, le résultat est noté dans le journal local (ErrorJournal.cs).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace EnduranceManager.SimHub
{
    public static class MapperShape
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Null when this SimHub has every name the maintenance tools use, else a sentence for the pilot.
        public static string Check(object mapper)
        {
            if (mapper == null) return "Control Mapper absent : rien n'a été changé.";
            var missing = new List<string>();
            if (mapper.GetType().GetMethod("SaveSettings", Type.EmptyTypes) == null) missing.Add("SaveSettings");
            var settings = Member(mapper, "controlMapperPluginSettings");
            if (settings == null) missing.Add("controlMapperPluginSettings");
            else
            {
                if (!Readable(settings, "OutputMode")) missing.Add("OutputMode");
                if (!(Member(settings, "ControllerMappings") is IEnumerable sources)) missing.Add("ControllerMappings");
                else
                    foreach (var source in sources.Cast<object>())
                    {
                        var map = Member(source, "ControllerMapping");
                        if (map == null) { missing.Add("ControllerMapping"); continue; }
                        foreach (var list in new[] { "Buttons", "POVDirections", "AxisToButtons" }) Items(Member(map, list), missing, "TargetRole");
                    }
                var output = Member(Member(settings, "OutputMapping"), "ControllerMapping");
                if (output == null) missing.Add("OutputMapping.ControllerMapping");
                else if (!(Member(output, "Buttons") is IEnumerable)) missing.Add("OutputMapping.Buttons");
                else
                {
                    Items(Member(output, "Buttons"), missing, "TargetRole");
                    foreach (var item in ((IEnumerable)Member(output, "Buttons")).Cast<object>())
                        if (!Readable(item, "ButtonId")) { missing.Add("ButtonId"); break; }
                }
            }
            if (missing.Count == 0) return null;
            return "Cette version de SimHub a changé son Control Mapper (" + string.Join(", ", missing.Distinct()) + ") : rien n'a été changé. Mets à jour le plugin.";
        }

        // Each item of a list must have the member written (a list SimHub does not give is not checked: nothing to write).
        static void Items(object list, List<string> missing, string written)
        {
            if (!(list is IEnumerable items)) return;
            foreach (var item in items.Cast<object>())
                if (!Writable(item, written)) { missing.Add(written); return; }
        }

        internal static object Member(object target, string name)
        {
            if (target == null) return null;
            var type = target.GetType();
            var field = type.GetField(name, Flags);
            if (field != null) return field.GetValue(target);
            return type.GetProperties(Flags).Where(p => p.Name == name && p.GetIndexParameters().Length == 0)
                .OrderByDescending(p => Depth(p.DeclaringType)).FirstOrDefault()?.GetValue(target);
        }

        internal static void Set(object target, string name, object value)
        {
            var type = target.GetType();
            var field = type.GetField(name, Flags);
            if (field != null) { field.SetValue(target, value); return; }
            type.GetProperties(Flags).Where(p => p.Name == name && p.CanWrite).OrderByDescending(p => Depth(p.DeclaringType)).FirstOrDefault()?.SetValue(target, value);
        }

        static bool Readable(object target, string name)
        {
            if (target == null) return false;
            var type = target.GetType();
            return type.GetField(name, Flags) != null || type.GetProperties(Flags).Any(p => p.Name == name && p.CanRead && p.GetIndexParameters().Length == 0);
        }

        // A string can be written there (the role's name, or null to unlink).
        static bool Writable(object target, string name)
        {
            if (target == null) return false;
            var type = target.GetType();
            var field = type.GetField(name, Flags);
            if (field != null) return !field.IsInitOnly && field.FieldType.IsAssignableFrom(typeof(string));
            return type.GetProperties(Flags).Any(p => p.Name == name && p.CanWrite && p.PropertyType.IsAssignableFrom(typeof(string)));
        }

        static int Depth(Type type) { int depth = 0; for (; type != null; type = type.BaseType) depth++; return depth; }
    }
}
