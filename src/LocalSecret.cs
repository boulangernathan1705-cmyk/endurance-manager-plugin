// Secrets gardés sur le PC du pilote (0.3.0) : le code de liaison est chiffré pour le compte Windows (DPAPI,
// CurrentUser) avant d'aller dans les réglages de SimHub. Un autre compte ou un autre PC ne peut pas le relire : le
// pilote recolle simplement son code. Sans DPAPI (hors Windows), rien n'est écrit plutôt qu'un secret en clair.
using System;
using System.Security.Cryptography;
using System.Text;

namespace EnduranceManager.SimHub
{
    public static class LocalSecret
    {
        const string Prefix = "dpapi1:";
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("EnduranceManager.SimHub/code-de-liaison");

        // null for an empty text (nothing to keep) or when it cannot be protected.
        public static string Protect(string clear)
        {
            if (string.IsNullOrEmpty(clear)) return null;
            try { return Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(clear), Entropy, DataProtectionScope.CurrentUser)); }
            catch { return null; }
        }

        // The clear text, or null when it is not ours or cannot be read here.
        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored.Substring(Prefix.Length)), Entropy, DataProtectionScope.CurrentUser)); }
            catch { return null; }
        }
    }
}
