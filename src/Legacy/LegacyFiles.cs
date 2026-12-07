// COMPATIBILITÉ TRANSITOIRE (docs/identite-em.md, « Références historiques »). Les fichiers laissés sur le PC par les
// versions 0.4.x : l'ancienne DLL du moteur, écrite par le plugin à côté de la nouvelle, et l'ancien plugin de commandes
// installé seul dans le dossier de SimHub (que SimHub chargerait en double). Retrait : quand plus aucune installation
// 0.4.x ne peut se mettre à jour directement (conditions dans docs/identite-em.md).
using System;
using System.IO;

namespace EnduranceManager.SimHub
{
    static class LegacyFiles
    {
        const string FormerEngine = "FMTCompanion.dll";

        static string[] Written => new[]
        {
            Path.Combine(CommandEngine.Folder, FormerEngine),
            Path.Combine(Path.GetDirectoryName(CommandEngine.Spare), FormerEngine),
        };

        // The former engine was written in our folder: its module was on (a pilot updating from 0.4.x keeps it on).
        public static bool Present
        {
            get { foreach (var path in Written) if (File.Exists(path)) return true; return false; }
        }

        // Never loaded any more: removed (never the standalone plugin, which is the pilot's to remove with the installer).
        public static void Retire()
        {
            foreach (var path in Written)
                try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        // The former standalone plugin in SimHub's own folder: SimHub loads it by itself, the commands would run twice.
        public static string Standalone
        {
            get
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FormerEngine);
                return File.Exists(path) ? path : null;
            }
        }
    }
}
