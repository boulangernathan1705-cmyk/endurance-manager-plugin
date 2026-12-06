// Retrait des copies des fiches Lovely Sim Racing gardées par les versions 0.4.x (supprimées depuis : le plugin ne
// télécharge plus rien chez Lovely, voir docs/credits.md). Seul le dossier %LOCALAPPDATA%\EnduranceManager\Combos\lovely
// est regardé, seuls les fichiers que ces versions y écrivaient (« track-….json », « car-….json ») sont effacés, puis le
// dossier s'il est vide. Rien d'autre n'est touché ; un lien symbolique ou un sous-dossier fait tout laisser en place.
// Retrait de ce fichier : quand plus aucune installation 0.4.x ne peut se mettre à jour directement (docs/identite-em.md).
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace EnduranceManager.SimHub
{
    public static class LovelyCacheCleanup
    {
        static readonly Regex Written = new Regex(@"^(track|car)-[A-Za-z0-9._-]+\.json$", RegexOptions.CultureInvariant);

        // The number of files removed (0 when there was nothing to do or the folder is left in place).
        public static int Remove(string home)
        {
            int removed = 0;
            try
            {
                var folder = new DirectoryInfo(Path.Combine(home, "lovely"));
                if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0) return 0;
                if (folder.GetDirectories().Length > 0) return 0;
                foreach (var file in folder.GetFiles())
                {
                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || !Written.IsMatch(file.Name)) continue;
                    file.Delete();
                    removed++;
                }
                if (folder.GetFileSystemInfos().Length == 0) folder.Delete();
                if (removed > 0) Report.State("ancien cache Lovely", removed + " fichier(s) retiré(s)");
            }
            catch (Exception failure) { Report.Error("LovelyCacheCleanup", failure); }
            return removed;
        }
    }
}
