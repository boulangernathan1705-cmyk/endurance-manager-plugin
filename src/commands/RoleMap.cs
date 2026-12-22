using System;
using System.Collections.Generic;
using System.Linq;

namespace EnduranceManager.Commands;

// Exact list of roles owned by the EM command engine. Never include a pilot's personal roles.
public static class RoleMap
{
    static readonly Lazy<HashSet<string>> names = new Lazy<HashSet<string>>(() =>
        new HashSet<string>(Catalog.All.Select(f => Identity.Role(f.RoleSuffix))
            .Concat(Catalog.LegacyCommands.Select(Catalog.LegacyRole))
            .Concat(new[] { Identity.Suspend, Identity.Resume }), StringComparer.Ordinal));

    public static bool IsEngineRole(string role) => role != null && names.Value.Contains(role);
}
