using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using JohtoLauncher.Core;

internal static partial class Program
{
    private static async Task UpdateTests()
    {
        var content = new byte[] { 1, 2, 3, 4, 5 };
        string sha;
        using (var h = SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(content)).Replace("-", "").ToLowerInvariant();
        using (var key = new RSACryptoServiceProvider(2048) { PersistKeyInCsp = false })
        using (var other = new RSACryptoServiceProvider(2048) { PersistKeyInCsp = false })
        using (var server = new TestServer())
        using (var dl = new Downloader())
        {
            string Release(RSACryptoServiceProvider signer, string version) =>
                "{\"version\":\"" + version + "\",\"sha256\":\"" + sha + "\",\"size\":5,\"url\":\"objects/" + sha + "\",\"signature\":\""
                + Convert.ToBase64String(signer.SignData(SelfUpdate.SignedText(version, sha, 5), "SHA256")) + "\"}";
            var release = Release(key, "9.0.0");
            server.Handler = r => r.Path.EndsWith("launcher.json") ? TestServer.Response.Json(200, release) : new TestServer.Response { Body = content };
            var update = new SelfUpdate(dl, key.ToXmlString(false));
            var manifest = new Uri(server.Base + "manifest.json");

            var found = await update.CheckAsync(manifest, new Version(0, 4, 0), CancellationToken.None);
            Check(found?.Version == new Version(9, 0, 0), "ve la versión nueva");
            Check(await update.CheckAsync(manifest, new Version(9, 0, 0, 0), CancellationToken.None) == null, "la misma versión no se instala");

            var exe = Path.Combine(Dir("actualizar"), "Ashenor Launcher.exe");
            File.WriteAllText(exe, "viejo");
            await update.InstallAsync(found, exe, CancellationToken.None);
            Check(Convert.ToBase64String(File.ReadAllBytes(exe)) == Convert.ToBase64String(content) && File.ReadAllText(exe + ".anterior") == "viejo", "sustituye el ejecutable y guarda el anterior");
            SelfUpdate.Cleanup(exe);
            Check(!File.Exists(exe + ".anterior"), "borra el anterior en el siguiente arranque");

            release = Release(other, "9.0.0");
            Check(await ThrowsAsync<InvalidDataException>(() => update.CheckAsync(manifest, new Version(0, 4, 0), CancellationToken.None)) != null, "rechaza una firma de otra clave");
        }
    }
}
