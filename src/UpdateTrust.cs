// Confiance des mises à jour (0.3.0, docs/securite-0.3.0.md) : d'où le plugin accepte une nouvelle DLL, et la preuve
// qu'elle vient bien de l'équipe.
// - Les sources sont fixées ici (jamais tirées du code de liaison) : le site public pour le canal stable, le site de
//   test pour le canal bêta. Aucune redirection n'est suivie.
// - Le site sert, à côté de la DLL, manifeste.json : { payload: base64(JSON), signature: base64, cle: id }. Le JSON dit
//   le produit, le canal, la version, la taille et l'empreinte SHA-256 de la DLL ; il est signé (ECDSA P-256, SHA-256)
//   par la CI avec une clé privée qui n'est que dans les secrets GitHub (UPDATE_SIGNING_KEY). Le plugin n'embarque que
//   la clé publique. Un site piraté peut changer la DLL et plugin.json, pas la signature.
// - Sans clé publique de production (choix de Nathan le 01/12/2026 : « faire confiance au site »), le plugin se fie à
//   plugin.json du site autorisé (https, sans redirection) : la DLL doit avoir la taille et l'empreinte annoncées.
//   Limite acceptée : un site piraté pourrait servir une DLL piégée avec son plugin.json.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace EnduranceManager.SimHub
{
    public static class UpdateTrust
    {
        public const string Product = "EnduranceManager.SimHub";
        public const string StableSite = "https://endurance-manager.app";
        public const string BetaSite = "https://dev.endurance-manager.app";
        public const string Folder = "/downloads/simhub/v0/";
        public const long MaxManifest = 64 * 1024, MaxDll = 20L * 1024 * 1024;

        // The team's public keys (id → P-256 point X, Y in base64), from tools/signature/Creer-cle.ps1. Empty until Nathan
        // creates a production key: until then plugin.json of the site is trusted (FromSite).
        public static readonly Dictionary<string, (string X, string Y)> Production = new Dictionary<string, (string, string)>
        {
        };

        // "stable" (default) or "beta". Beta only from a setting, or for a plugin linked to the test site itself.
        public static string Channel(string setting, LinkCode link)
        {
            if (setting == "beta" || setting == "stable") return setting;
            return link != null && string.Equals(link.Origin, BetaSite, StringComparison.OrdinalIgnoreCase) ? "beta" : "stable";
        }

        public static string Site(string channel) => channel == "beta" ? BetaSite : StableSite;

        // Only the two sites, in https, on their own name: anything else is not an update source.
        public static bool Allowed(Uri uri) =>
            uri != null && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo)
            && (uri.Host == "endurance-manager.app" || uri.Host == "dev.endurance-manager.app");

        public class Manifest
        {
            public string Channel, Key;
            public Version Version;
            public long Size;
            public string Sha256;
        }

        // The manifest, once its signature is checked with one of the trusted keys, and its content is coherent for this
        // channel; else an exception that says why (nothing is installed).
        public static Manifest Verify(string envelope, string channel, IDictionary<string, (string X, string Y)> keys)
        {
            if (keys == null || keys.Count == 0) throw new UpdateRefused("mise à jour automatique pas encore activée (clé de signature absente) : installe la nouvelle version à la main");
            if (string.IsNullOrEmpty(envelope) || envelope.Length > MaxManifest) throw new UpdateRefused("manifeste absent ou trop gros");
            JObject outer;
            try { outer = JObject.Parse(envelope); } catch { throw new UpdateRefused("manifeste illisible"); }
            string id = (string)outer["cle"];
            if (id == null || !keys.TryGetValue(id, out var key)) throw new UpdateRefused("manifeste signé par une clé inconnue");
            byte[] payload, signature;
            try { payload = Convert.FromBase64String((string)outer["payload"] ?? ""); signature = Convert.FromBase64String((string)outer["signature"] ?? ""); }
            catch { throw new UpdateRefused("manifeste illisible"); }
            if (!Check(payload, signature, key)) throw new UpdateRefused("signature du manifeste invalide");
            JObject data;
            try { data = JObject.Parse(Encoding.UTF8.GetString(payload)); } catch { throw new UpdateRefused("contenu du manifeste illisible"); }
            if ((string)data["product"] != Product) throw new UpdateRefused("manifeste d'un autre produit");
            string signedFor = (string)data["channel"];
            // The stable channel takes only stable builds; the beta channel takes both.
            if (!(signedFor == "stable" || (signedFor == "beta" && channel == "beta"))) throw new UpdateRefused("manifeste d'un autre canal");
            if (!Version.TryParse((string)data["version"], out var version)) throw new UpdateRefused("version illisible");
            long size = (long?)data["size"] ?? -1;
            string sha = ((string)data["sha256"] ?? "").ToUpperInvariant();
            if (size <= 0 || size > MaxDll || sha.Length != 64 || sha.Any(c => !Uri.IsHexDigit(c))) throw new UpdateRefused("taille ou empreinte illisible");
            return new Manifest { Channel = signedFor, Key = id, Version = version, Size = size, Sha256 = sha };
        }

        // Without a signing key: plugin.json as the site serves it (allowed https source, no redirect), checked for
        // coherence only. Trust rests on the site (Nathan's choice, 01/12/2026).
        public static Manifest FromSite(JObject info, string channel)
        {
            if (info == null) throw new UpdateRefused("plugin.json illisible");
            if (!Version.TryParse((string)info["version"], out var version)) throw new UpdateRefused("version illisible");
            long size = (long?)info["size"] ?? -1;
            string sha = ((string)info["sha256"] ?? "").ToUpperInvariant();
            if (size <= 0 || size > MaxDll || sha.Length != 64 || sha.Any(c => !Uri.IsHexDigit(c))) throw new UpdateRefused("taille ou empreinte illisible");
            return new Manifest { Channel = channel, Key = null, Version = version, Size = size, Sha256 = sha };
        }

        static bool Check(byte[] payload, byte[] signature, (string X, string Y) key)
        {
            try
            {
                var parameters = new ECParameters
                {
                    Curve = ECCurve.NamedCurves.nistP256,
                    Q = new ECPoint { X = Convert.FromBase64String(key.X), Y = Convert.FromBase64String(key.Y) },
                };
                using (var ecdsa = ECDsa.Create(parameters))
                    return signature.Length == 64 && ecdsa.VerifyData(payload, signature, HashAlgorithmName.SHA256);
            }
            catch (CryptographicException) { return false; }
            catch (FormatException) { return false; }
        }

        public static string Sha256(byte[] bytes)
        {
            using (var hash = SHA256.Create()) return string.Concat(hash.ComputeHash(bytes).Select(b => b.ToString("X2")));
        }

        public static string Sha256File(string path)
        {
            using (var hash = SHA256.Create())
            using (var file = System.IO.File.OpenRead(path))
                return string.Concat(hash.ComputeHash(file).Select(b => b.ToString("X2")));
        }

        // « 1.2.0 » on the site, 1.2.0.0 in the DLL.
        public static Version Full(Version version) => new Version(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));
    }

    // An update the plugin will not install, and why (said on the screen as is).
    public class UpdateRefused : Exception
    {
        public UpdateRefused(string message) : base(message) { }
    }
}
