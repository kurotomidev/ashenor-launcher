using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JohtoLauncher.Ui
{
    /// <summary>
    /// Colores, letras y escala del launcher de Ashenor (pergamino quemado y pincelada).
    /// Toda la interfaz se describe en «coordenadas de diseño»: el pergamino mide 1040 x 650 a escala 1.
    /// La ventana con los controles es el rectángulo interior (OX, OY, CW, CH); el borde quemado lo pinta EdgeWindow.
    /// </summary>
    internal static class Theme
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        public const int OX = 92, OY = 70, CW = 860, CH = 495;
        /// <summary>Margen alrededor del pergamino en la imagen (sitio para la sombra).</summary>
        public const int MX = 40, MY = 35;

        /// <summary>Píxeles por unidad de diseño: la escala de Windows, reducida si el pergamino no cabe en la pantalla.</summary>
        public static float K { get; private set; } = 1f;

        /// <summary>Activa la escala nítida de Windows. Debe llamarse antes de crear la primera ventana.</summary>
        public static void InitDpi()
        {
            try { SetProcessDPIAware(); } catch (Exception) { }
            float dpi = 1f;
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = Math.Max(1f, g.DpiX / 96f); } catch (Exception) { }
            var area = Screen.PrimaryScreen.WorkingArea;
            K = Math.Min(dpi, Math.Min(area.Width / 1050f, area.Height / 660f));
        }

        public static int X(float x) => (int)Math.Round((x - OX) * K);
        public static int Y(float y) => (int)Math.Round((y - OY) * K);
        public static Rectangle R(float x, float y, float w, float h) => Rectangle.FromLTRB(X(x), Y(y), X(x + w), Y(y + h));

        public static readonly Color Tinta = Color.FromArgb(0x23, 0x1C, 0x19);
        public static readonly Color Tinta2 = Color.FromArgb(0x5E, 0x4F, 0x47);
        public static readonly Color Tinta3 = Color.FromArgb(0x8C, 0x7A, 0x6F);
        public static readonly Color Crema = Color.FromArgb(0xF8, 0xEB, 0xDD);
        public static readonly Color Rojo = Color.FromArgb(0xA8, 0x26, 0x1A);
        public static readonly Color Sol = Color.FromArgb(0xC2, 0x3B, 0x22);
        public static readonly Color Naranja = Color.FromArgb(0xE2, 0x69, 0x1D);
        public static readonly Color Ocre = Color.FromArgb(0xB8, 0x74, 0x1F);
        public static readonly Color Verde = Color.FromArgb(0x4F, 0x7A, 0x36);
        public static readonly Color Papel = Color.FromArgb(0xF4, 0xD8, 0xC3);
        public static readonly Color Campo = Color.FromArgb(0xF8, 0xE6, 0xD7);

        public static readonly Color Ok = Verde;
        public static readonly Color Warn = Color.FromArgb(0x8E, 0x55, 0x0E);
        public static readonly Color Bad = Rojo;

        public static readonly Color[] Sellos = { Sol, Naranja, Ocre };

        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        private static Font Get(string family, float px, FontStyle style, string fallback)
        {
            var key = family + "|" + px + "|" + style;
            if (Fonts.TryGetValue(key, out var f)) return f;
            f = new Font(family, px, style, GraphicsUnit.Pixel);
            if (fallback != null && !string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase))
            {
                f.Dispose();
                f = new Font(fallback, px * 0.82f, style, GraphicsUnit.Pixel);
            }
            Fonts[key] = f;
            return f;
        }

        // Tamaños en unidades de diseño: se pintan con la transformación de Art.Begin.
        public static Font Pincel(float px) => Get("Ink Free", px, FontStyle.Bold, "Segoe Print");
        public static Font Cuerpo(float px) => Get("Yu Gothic UI", px, FontStyle.Regular, null);
        public static Font Semi(float px) => Get("Yu Gothic UI Semibold", px, FontStyle.Regular, null);
        public static Font Mono(float px) => Get("Consolas", px, FontStyle.Regular, null);
        // Las fuentes japonesas dibujan «\» como «¥»: los textos con rutas de Windows usan Segoe UI.
        public static Font Para(string text, float px) => text != null && text.IndexOf('\\') >= 0 ? Get("Segoe UI", px, FontStyle.Regular, null) : Cuerpo(px);
    }
}
