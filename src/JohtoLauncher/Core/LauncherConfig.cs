using System;
using System.IO;
using System.Text;

namespace JohtoLauncher.Core
{
    /// <summary>Preferencias del jugador. Se guardan en %APPDATA%\AshenorLauncher\config.json.</summary>
    public sealed class LauncherConfig
    {
        /// <summary>Última dirección del servidor recibida del pack (la decide el administrador).</summary>
        public string LastServer { get; set; }

        /// <summary>Ajustes del juego elegidos aquí que aún no se han escrito en options.txt.</summary>
        public System.Collections.Generic.Dictionary<string, string> GameOptions { get; set; }

        /// <summary>Al pulsar Jugar, entrar directamente al servidor.</summary>
        public bool JoinDirectly { get; set; } = true;

        /// <summary>Chispas y ceniza volando en la ventana del launcher.</summary>
        public bool Particles { get; set; } = true;

        /// <summary>Memoria para Minecraft en MB; 0 = automática.</summary>
        public int MemoryMb { get; set; }
    }

    public sealed class ConfigStore
    {
        private readonly string _file;

        public ConfigStore(string directory)
        {
            Directory = directory;
            _file = Path.Combine(directory, "config.json");
        }

        public string Directory { get; }
        public string FilePath => _file;

        public LauncherConfig Load()
        {
            try
            {
                if (!File.Exists(_file)) return new LauncherConfig();
                return Json.Serializer().Deserialize<LauncherConfig>(File.ReadAllText(_file, Encoding.UTF8)) ?? new LauncherConfig();
            }
            catch (Exception)
            {
                // Un archivo dañado no debe impedir abrir el launcher.
                return new LauncherConfig();
            }
        }

        public void Save(LauncherConfig config) => Json.WriteFileAtomic(_file, Json.Serialize(config));
    }
}
