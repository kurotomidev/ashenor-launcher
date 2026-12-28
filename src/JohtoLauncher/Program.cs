using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using JohtoLauncher.Core;
using JohtoLauncher.Ui;

namespace JohtoLauncher
{
    internal static class Program
    {
        private const string UpdatedFlag = "JOHTO_LAUNCHER_ACTUALIZADO";

        /// <summary>Lo primero al abrir: si hay un launcher nuevo publicado, se instala y se vuelve a abrir.</summary>
        private static bool Updated(Mutex mutex, bool owned)
        {
            var exe = Application.ExecutablePath;
            SelfUpdate.Cleanup(exe);
            // La copia recién instalada no vuelve a mirar: así una publicación equivocada no entra en bucle.
            if (Environment.GetEnvironmentVariable(UpdatedFlag) != null) return false;
            using (var service = new LauncherService(AppPaths.FromEnvironment(), AppDefaults.FromAppConfig()))
            {
                try
                {
                    var update = new SelfUpdate(service.Downloader);
                    var url = new Uri(service.ManifestUrlText);
                    LauncherRelease release;
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
                        release = Task.Run(() => update.CheckAsync(url, SelfUpdate.CurrentVersion, cts.Token)).GetAwaiter().GetResult();
                    if (release == null) return false;
                    service.Log($"Actualizando el launcher a la versión {release.Version}");
                    Exception failure = null;
                    using (var window = new UpdateWindow(release.Version))
                    {
                        window.Shown += async (s, e) =>
                        {
                            try { await Task.Run(() => update.InstallAsync(release, exe, CancellationToken.None)); }
                            catch (Exception ex) { failure = ex; }
                            window.Close();
                        };
                        Application.Run(window);
                    }
                    if (failure != null) throw failure;
                }
                catch (Exception ex)
                {
                    // Sin actualizar antes que sin launcher.
                    service.Log("No se ha podido actualizar el launcher: " + ex.Message);
                    return false;
                }
            }
            if (owned) mutex.ReleaseMutex();
            Environment.SetEnvironmentVariable(UpdatedFlag, "1");
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
            return true;
        }

        [STAThread]
        private static void Main()
        {
            // Una sola ventana por usuario: reabrir el launcher no duplica descargas.
            using (var mutex = new Mutex(true, @"Local\AshenorLauncher-" + Environment.UserName.GetHashCode().ToString("x"), out var first))
            {
                if (!first && Environment.GetEnvironmentVariable("JOHTO_LAUNCHER_DATA") == null)
                {
                    MessageBox.Show("El launcher de Ashenor ya está abierto.", "Ashenor", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (Updated(mutex, first)) return;
                using (var service = new LauncherService(AppPaths.FromEnvironment(), AppDefaults.FromAppConfig()))
                    Application.Run(new MainForm(service));
            }
        }
    }
}
