using System;
using System.Linq;
using EnduranceManager.Commands;

namespace EnduranceManager.SimHub.Replay
{
    static class IdentityChecks
    {
        public static bool Run()
        {
            var names = Catalog.All.Select(f => f.Role).Concat(Catalog.LegacyCommands.Select(Catalog.LegacyRole))
                .Concat(new[] { Identity.Suspend, Identity.Resume }).ToArray();
            bool ok = names.All(n => n.StartsWith("EM - ", StringComparison.Ordinal) && RoleMap.IsEngineRole(n))
                && !RoleMap.IsEngineRole("EM - Profil 1") && !RoleMap.IsEngineRole("EM - Black box - Monter")
                && !RoleMap.IsEngineRole("EM - Mur pilote - Ouvrir/Fermer") && !RoleMap.IsEngineRole("EM - Mon rôle perso")
                && Identity.PropertyPrefix == "EnduranceManagerCommandsPlugin."
                && Identity.SettingsFile == "EnduranceManagerCommandsPlugin.Settings.json";
            Console.WriteLine("Identité EM : " + (ok ? "OK" : "ERREUR"));
            return ok;
        }
    }
}
