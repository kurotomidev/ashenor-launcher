using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace JohtoLauncher.Core
{
    public sealed class LauncherRelease
    {
        public Version Version { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }
        public Uri Url { get; set; }
    }

    /// <summary>
    /// Actualización del propio launcher. Junto al manifiesto del pack se publica «launcher.json»
    /// (version, sha256, size, url, signature). Solo se instala un ejecutable firmado con la clave
    /// del administrador (la pública va dentro del launcher) y con una versión mayor que la actual.
    /// </summary>
    public sealed class SelfUpdate
    {
        private readonly Downloader _downloader;
        private readonly string _publicKey;

        public SelfUpdate(Downloader downloader, string publicKeyXml = null)
        {
            _downloader = downloader;
            _publicKey = publicKeyXml ?? EmbeddedKey();
        }

        public static Version CurrentVersion => Trim(Assembly.GetExecutingAssembly().GetName().Version);

        private static Version Trim(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));

        public bool Enabled => !string.IsNullOrWhiteSpace(_publicKey);

        private static string EmbeddedKey()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("clave-publica.xml"))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s)) return r.ReadToEnd().Trim();
            }
        }

        /// <summary>Lo que se firma.</summary>
        public static byte[] SignedText(string version, string sha256, long size) =>
            Encoding.UTF8.GetBytes(version + "\n" + sha256 + "\n" + size);

        /// <summary>La versión publicada si es más nueva que <paramref name="current"/> y la firma vale; si no, null.</summary>
        public async Task<LauncherRelease> CheckAsync(Uri manifestUrl, Version current, CancellationToken ct)
        {
            if (!Enabled) return null;
            var url = new Uri(manifestUrl, "launcher.json");
            if (!PackManifest.IsAllowedUrl(url, out _)) return null;
            var root = Json.Parse(await _downloader.GetStringAsync(url, ct).ConfigureAwait(false));
            var text = root.Str("version");
            var sha = root.Str("sha256");
            var size = root.Long("size") ?? 0;
            var signature = root.Str("signature");
            var target = root.Str("url");
            if (text == null || sha == null || signature == null || target == null || size <= 0) return null;
            if (!Version.TryParse(text, out var version) || Trim(version) <= Trim(current)) return null;
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(_publicKey);
                if (!rsa.VerifyData(SignedText(text, sha, size), "SHA256", Convert.FromBase64String(signature)))
                    throw new InvalidDataException("La actualización del launcher no está firmada correctamente: no se instala.");
            }
            var exe = new Uri(manifestUrl, target);
            if (!PackManifest.IsAllowedUrl(exe, out var error)) throw new InvalidDataException(error);
            return new LauncherRelease { Version = Trim(version), Sha256 = sha, Size = size, Url = exe };
        }

        /// <summary>
        /// Descarga y pone la versión nueva en el sitio de <paramref name="exePath"/>. Windows deja renombrar un
        /// ejecutable abierto: el actual queda como «.anterior» y se borra en el siguiente arranque.
        /// </summary>
        public async Task InstallAsync(LauncherRelease release, string exePath, CancellationToken ct)
        {
            var fresh = exePath + ".nuevo";
            var item = new DownloadItem { Url = release.Url, Target = fresh, Size = release.Size, HashKind = HashKind.Sha256, Hash = release.Sha256, Label = "launcher" };
            FileUtil.TryDelete(fresh);
            await _downloader.DownloadAllAsync(new[] { item }, 1, null, ct).ConfigureAwait(false);
            var old = exePath + ".anterior";
            FileUtil.TryDelete(old);
            File.Move(exePath, old);
            try { File.Move(fresh, exePath); }
            catch
            {
                File.Move(old, exePath);
                throw;
            }
        }

        public static void Cleanup(string exePath)
        {
            FileUtil.TryDelete(exePath + ".anterior");
            FileUtil.TryDelete(exePath + ".nuevo");
        }
    }
}
