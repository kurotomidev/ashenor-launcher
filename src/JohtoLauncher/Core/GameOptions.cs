using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JohtoLauncher.Core
{
    /// <summary>Un ajuste de Minecraft que se puede elegir en el launcher antes de abrirlo.</summary>
    public sealed class GameOption
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Default { get; set; }
        /// <summary>Pares valor de options.txt, texto que se muestra.</summary>
        public string[][] Choices { get; set; }

        public string Describe(string value) => Choices.FirstOrDefault(c => c[0] == value)?[1] ?? value;

        /// <summary>El valor anterior o siguiente; uno que no está en la lista salta al más cercano.</summary>
        public string Step(string value, int direction)
        {
            var i = Array.FindIndex(Choices, c => c[0] == value);
            if (i >= 0) return Choices[Math.Max(0, Math.Min(Choices.Length - 1, i + direction))][0];
            if (int.TryParse(value, out var n))
            {
                var near = direction > 0
                    ? Choices.FirstOrDefault(c => int.TryParse(c[0], out var x) && x > n)
                    : Choices.LastOrDefault(c => int.TryParse(c[0], out var x) && x < n);
                if (near != null) return near[0];
                return Choices[direction > 0 ? Choices.Length - 1 : 0][0];
            }
            return Choices[0][0];
        }
    }

    /// <summary>
    /// Ajustes de options.txt. Lo elegido en el launcher queda pendiente y se escribe una sola vez al preparar el
    /// juego: lo que el jugador cambie después dentro de Minecraft no se pisa.
    /// </summary>
    public static class GameOptions
    {
        private static string[] C(string value, string text) => new[] { value, text };

        public static readonly GameOption GuiScale = new GameOption
        {
            Key = "guiScale", Label = "Tamaño de la interfaz", Default = "0",
            Choices = new[] { C("0", "Automático"), C("1", "Pequeño (1)"), C("2", "Normal (2)"), C("3", "Grande (3)"), C("4", "Muy grande (4)") },
        };

        public static readonly GameOption Language = new GameOption
        {
            Key = "lang", Label = "Idioma", Default = "es_es",
            Choices = new[] { C("es_es", "Español (España)"), C("es_mx", "Español (México)"), C("es_ar", "Español (Argentina)"), C("en_us", "English (US)") },
        };

        public static readonly GameOption Fullscreen = new GameOption
        {
            Key = "fullscreen", Label = "Pantalla", Default = "false",
            Choices = new[] { C("false", "En ventana"), C("true", "Completa") },
        };

        public static readonly GameOption RenderDistance = new GameOption
        {
            Key = "renderDistance", Label = "Distancia de visión", Default = "12",
            Choices = new[] { "6", "8", "10", "12", "16", "20", "24" }.Select(n => C(n, n + " chunks")).ToArray(),
        };

        public static readonly GameOption[] All = { GuiScale, Language, Fullscreen, RenderDistance };

        public static string File_(string gameDir) => Path.Combine(gameDir, "options.txt");

        public static string Read(string gameDir, string key)
        {
            try
            {
                var file = File_(gameDir);
                if (!File.Exists(file)) return null;
                var line = File.ReadAllLines(file, Encoding.UTF8).FirstOrDefault(l => l.StartsWith(key + ":", StringComparison.Ordinal));
                return line?.Substring(key.Length + 1).Trim('"');
            }
            catch (IOException) { return null; }
        }

        /// <summary>Cambia solo las claves indicadas y conserva el resto del archivo.</summary>
        public static void Apply(string gameDir, IDictionary<string, string> values)
        {
            if (values == null || values.Count == 0) return;
            var file = File_(gameDir);
            var lines = File.Exists(file) ? File.ReadAllLines(file, Encoding.UTF8).ToList() : new List<string>();
            foreach (var kv in values)
            {
                if (!All.Any(o => o.Key == kv.Key && o.Choices.Any(c => c[0] == kv.Value))) continue;
                var i = lines.FindIndex(l => l.StartsWith(kv.Key + ":", StringComparison.Ordinal));
                var line = kv.Key + ":" + kv.Value;
                if (i >= 0) lines[i] = line; else lines.Add(line);
            }
            Directory.CreateDirectory(gameDir);
            Json.WriteFileAtomic(file, string.Join("\n", lines) + "\n");
        }
    }
}
