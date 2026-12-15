using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using System.Windows.Forms;

namespace JohtoLauncher.Ui
{
    /// <summary>
    /// Dibujo compartido: el pergamino, las pinceladas (imágenes incrustadas, a 2x), texto por línea base e iconos de línea.
    /// </summary>
    internal static class Art
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();
        private static Bitmap _paper, _sheet;

        private static Bitmap Load(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Arte." + name + ".png"))
            using (var raw = new Bitmap(s))
                return raw.Clone(new Rectangle(Point.Empty, raw.Size), PixelFormat.Format32bppPArgb);
        }

        private static Bitmap Resample(Bitmap src, int w, int h)
        {
            var cur = src;
            // Reducción por mitades antes de la bicúbica, para que la tinta no salga con dientes.
            while (cur.Width / 2 >= w && cur.Height / 2 >= h && (cur.Width / 2 != w || cur.Height / 2 != h))
            {
                var half = Draw(cur, cur.Width / 2, cur.Height / 2);
                if (!ReferenceEquals(cur, src)) cur.Dispose();
                cur = half;
            }
            var outp = Draw(cur, w, h);
            if (!ReferenceEquals(cur, src)) cur.Dispose();
            return outp;
        }

        private static Bitmap Draw(Bitmap src, int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return b;
        }

        /// <summary>El pergamino entero, con sombra y logo, a la escala de la pantalla.</summary>
        public static Bitmap Sheet
        {
            get
            {
                if (_sheet == null)
                    using (var raw = Load("pergamino"))
                        _sheet = Resample(raw, (int)Math.Round(raw.Width / 2 * Theme.K), (int)Math.Round(raw.Height / 2 * Theme.K));
                return _sheet;
            }
        }

        /// <summary>Rectángulo de la ventana interior dentro de <see cref="Sheet"/>.</summary>
        public static Rectangle Inner => new Rectangle(
            (int)Math.Round((Theme.OX + Theme.MX) * Theme.K), (int)Math.Round((Theme.OY + Theme.MY) * Theme.K),
            (int)Math.Round(Theme.CW * Theme.K), (int)Math.Round(Theme.CH * Theme.K));

        /// <summary>El interior del pergamino, opaco: es el fondo de todos los controles.</summary>
        public static Bitmap Paper
        {
            get
            {
                if (_paper == null)
                {
                    var r = Inner;
                    _paper = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(_paper))
                    {
                        g.Clear(Theme.Papel);
                        g.DrawImage(Sheet, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
                    }
                }
                return _paper;
            }
        }

        /// <summary>
        /// Pinta el trozo de pergamino que queda detrás del control y deja el lienzo en coordenadas de diseño.
        /// </summary>
        public static void Begin(Control c, Graphics g)
        {
            int x = 0, y = 0;
            for (var p = c; p != null && !(p is Form); p = p.Parent) { x += p.Left; y += p.Top; }
            g.DrawImage(Paper, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(x, y, c.Width, c.Height), GraphicsUnit.Pixel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(-x - Theme.OX * Theme.K, -y - Theme.OY * Theme.K);
            g.ScaleTransform(Theme.K, Theme.K);
        }

        private static Bitmap Get(string name)
        {
            if (!Cache.TryGetValue(name, out var b))
            {
                using (var raw = Load(name)) b = Resample(raw, (int)Math.Round(raw.Width / 2 * Theme.K), (int)Math.Round(raw.Height / 2 * Theme.K));
                Cache[name] = b;
            }
            return b;
        }

        /// <summary>
        /// Una pincelada a medio dibujar, de izquierda a derecha (<paramref name="t"/> de 0 a 1). Va por franjas, cada una
        /// con su adelanto y la punta desvanecida, para que avance como las cerdas de un pincel.
        /// </summary>
        public static void Stroke(Graphics g, string name, float x, float y, float alpha, float t)
        {
            if (t >= 1f) { Image(g, name, x, y, alpha); return; }
            if (t <= 0f || alpha <= 0f) return;
            var b = Get(name);
            float k = Theme.K, feather = 26 * k, spread = 30 * k;
            const int bands = 11, steps = 6;
            var saved = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            for (int i = 0; i < bands; i++)
            {
                int y0 = b.Height * i / bands, y1 = b.Height * (i + 1) / bands;
                float middle = Math.Abs((i + .5f) / bands - .5f) * 2;
                float lag = spread * (.55f * middle + .45f * Noise.Hash(i, 0, 21));
                float lead = t * (b.Width + feather + spread) - lag;
                int solid = Math.Max(0, Math.Min(b.Width, (int)(lead - feather)));
                Slice(g, b, x, y, 0, solid, y0, y1, alpha);
                int from = solid;
                for (int s = 1; s <= steps; s++)
                {
                    int to = Math.Max(from, Math.Min(b.Width, (int)(lead - feather + feather * s / steps)));
                    Slice(g, b, x, y, from, to, y0, y1, alpha * (1 - (s - .5f) / steps));
                    from = to;
                }
            }
            g.Restore(saved);
        }

        private static void Slice(Graphics g, Bitmap b, float x, float y, int x0, int x1, int y0, int y1, float alpha)
        {
            if (x1 <= x0 || y1 <= y0) return;
            float k = Theme.K;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
                g.DrawImage(b, new[] { new PointF(x + x0 / k, y + y0 / k), new PointF(x + x1 / k, y + y0 / k), new PointF(x + x0 / k, y + y1 / k) },
                    new RectangleF(x0, y0, x1 - x0, y1 - y0), GraphicsUnit.Pixel, ia);
            }
        }

        public static void Image(Graphics g, string name, float x, float y, float alpha = 1f, float light = 0f, float until = 1f)
        {
            var b = Get(name);
            float w = b.Width / Theme.K, h = b.Height / Theme.K;
            int px = (int)Math.Round(b.Width * until);
            if (px <= 0 || alpha <= 0) return;
            using (var ia = new ImageAttributes())
            {
                if (alpha < 1f || light != 0f)
                    ia.SetColorMatrix(new ColorMatrix(new[]
                    {
                        new[] { 1f, 0, 0, 0, 0 }, new[] { 0, 1f, 0, 0, 0 }, new[] { 0, 0, 1f, 0, 0 },
                        new[] { 0, 0, 0, alpha, 0 }, new[] { light, light, light, 0, 1f }
                    }));
                var pw = w * px / b.Width;
                g.DrawImage(b, new[] { new PointF(x, y), new PointF(x + pw, y), new PointF(x, y + h) }, new RectangleF(0, 0, px, b.Height), GraphicsUnit.Pixel, ia);
            }
        }

        private static readonly StringFormat Typo = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap | StringFormatFlags.NoClip
        };

        public static float Ascent(Font f) => f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style);

        private static readonly Bitmap Probe = new Bitmap(1, 1);
        private static readonly Graphics Meter = Graphics.FromImage(Probe);

        public static float Width(string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            lock (Meter)
            {
                Meter.TextRenderingHint = TextRenderingHint.AntiAlias;
                return Meter.MeasureString(s, f, PointF.Empty, Typo).Width;
            }
        }

        /// <summary>Escribe con la línea base en <paramref name="baseline"/>. Devuelve el ancho.</summary>
        public static float Text(Graphics g, string s, Font f, Color c, float x, float baseline, bool heavy = false)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            var origin = new PointF(x, baseline - Ascent(f));
            using (var b = new SolidBrush(c))
                if (heavy) Heavier(g, s, f, b, origin);
                else g.DrawString(s, f, b, origin, Typo);
            return Width(s, f);
        }

        /// <summary>La letra de pincel es muy fina incluso en negrita: se rellena y se le repasa el contorno.</summary>
        private static void Heavier(Graphics g, string s, Font f, Brush b, PointF origin)
        {
            using (var path = new GraphicsPath(FillMode.Winding))
            using (var pen = new Pen(b, f.Size * .026f) { LineJoin = LineJoin.Round })
            {
                path.AddString(s, f.FontFamily, (int)f.Style, f.Size, origin, Typo);
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
        }

        public static void TextRight(Graphics g, string s, Font f, Color c, float right, float baseline) => Text(g, s, f, c, right - Width(s, f), baseline);

        public static void TextCenter(Graphics g, string s, Font f, Color c, float cx, float baseline) => Text(g, s, f, c, cx - Width(s, f) / 2, baseline);

        /// <summary>Recorta con puntos suspensivos para que quepa en <paramref name="max"/>.</summary>
        public static string Fit(string s, Font f, float max)
        {
            if (string.IsNullOrEmpty(s) || Width(s, f) <= max) return s;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Width(s.Substring(0, mid) + "…", f) <= max) lo = mid; else hi = mid - 1;
            }
            return s.Substring(0, lo).TrimEnd() + "…";
        }

        /// <summary>Parte en líneas que caben en <paramref name="max"/>; la última se recorta si sobra texto.</summary>
        public static List<string> Wrap(string s, Font f, float max, int maxLines)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(s)) return lines;
            foreach (var para in s.Replace("\r", "").Split('\n'))
            {
                var line = "";
                foreach (var word in para.Split(' '))
                {
                    var test = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && Width(test, f) > max) { lines.Add(line); line = word; }
                    else line = test;
                }
                if (line.Length > 0) lines.Add(line);
            }
            if (lines.Count > maxLines)
            {
                var rest = string.Join(" ", lines.GetRange(maxLines - 1, lines.Count - maxLines + 1));
                lines.RemoveRange(maxLines - 1, lines.Count - maxLines + 1);
                lines.Add(rest);
            }
            for (int i = 0; i < lines.Count; i++) lines[i] = Fit(lines[i], f, max);
            return lines;
        }

        public static void Dot(Graphics g, float x, float y, float d, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, d, d);
        }

        public static void Avatar(Graphics g, float x, float y, float side, string name, Color c)
        {
            Dot(g, x, y, side, c);
            using (var pen = new Pen(Theme.Tinta, 1.3f)) g.DrawEllipse(pen, x, y, side, side);
            var letter = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpper();
            TextCenter(g, letter, Theme.Semi((float)Math.Round(side * .46)), Theme.Crema, x + side / 2, y + side * .66f);
        }

        /// <summary>Raya fina de tinta seca para separar bloques.</summary>
        public static void Rule(Graphics g, float x, float y, float w)
        {
            using (var p = new GraphicsPath())
            using (var b = new SolidBrush(Color.FromArgb(95, Theme.Tinta)))
            {
                p.AddBezier(x, y - .2f, x + w * .3f, y - 1.3f, x + w * .7f, y - 1f, x + w, y);
                p.AddBezier(x + w, y, x + w * .7f, y + .1f, x + w * .3f, y + .7f, x + 1.5f, y + 1.3f);
                p.CloseFigure();
                g.FillPath(b, p);
            }
        }

        public static GraphicsPath Round(float x, float y, float w, float h, float d)
        {
            var p = new GraphicsPath();
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Iconos de línea dibujados en una rejilla de 20.</summary>
        public static void Icon(Graphics g, string kind, float x, float y, float side, Color c)
        {
            var saved = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(side / 20, side / 20);
            float stroke = kind == "min" || kind == "cerrar" ? 2.3f : 1.7f;
            using (var pen = new Pen(c, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var fill = new SolidBrush(c))
            {
                void Lines(params float[] v)
                {
                    var pts = new PointF[v.Length / 2];
                    for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(v[i * 2], v[i * 2 + 1]);
                    g.DrawLines(pen, pts);
                }
                switch (kind)
                {
                    case "inicio":
                        Lines(2.5f, 9.5f, 10, 3, 17.5f, 9.5f);
                        Lines(4.5f, 8.5f, 4.5f, 17, 15.5f, 17, 15.5f, 8.5f);
                        Lines(8.5f, 17, 8.5f, 12, 11.5f, 12, 11.5f, 17);
                        break;
                    case "mods":
                        g.DrawPolygon(pen, new[] { new PointF(10, 2.5f), new PointF(17.5f, 6.5f), new PointF(10, 10.5f), new PointF(2.5f, 6.5f) });
                        Lines(2.5f, 10.2f, 10, 14.2f, 17.5f, 10.2f);
                        Lines(2.5f, 13.8f, 10, 17.8f, 17.5f, 13.8f);
                        break;
                    case "ajustes":
                        for (int i = 0; i < 3; i++)
                        {
                            float yy = 4.5f + i * 5.5f, kx = i == 0 ? 7 : i == 1 ? 13.5f : 8.5f;
                            g.DrawLine(pen, 2.5f, yy, kx - 2.2f, yy);
                            g.DrawLine(pen, kx + 2.2f, yy, 17.5f, yy);
                            g.DrawEllipse(pen, kx - 2.1f, yy - 2.1f, 4.2f, 4.2f);
                        }
                        break;
                    case "carpeta":
                        g.DrawPolygon(pen, new[] { new PointF(2.5f, 16), new PointF(2.5f, 4.5f), new PointF(8, 4.5f), new PointF(10, 6.8f), new PointF(17.5f, 6.8f), new PointF(17.5f, 16) });
                        break;
                    case "copiar":
                        using (var p = Round(6.5f, 6.5f, 10.5f, 11, 3)) g.DrawPath(pen, p);
                        Lines(13.5f, 3.2f, 3.5f, 3.2f, 3.5f, 13.5f);
                        break;
                    case "recargar":
                        g.DrawArc(pen, 3.5f, 3.5f, 13, 13, -55, -290);
                        Lines(16.8f, 2.6f, 16.6f, 7.2f, 12, 6.8f);
                        break;
                    case "ok":
                        Lines(4, 10.5f, 8.3f, 14.8f, 16, 5.5f);
                        break;
                    case "jugar":
                        g.FillPolygon(fill, new[] { new PointF(6.5f, 3.5f), new PointF(16.5f, 10), new PointF(6.5f, 16.5f) });
                        break;
                    case "microsoft":
                        g.FillRectangle(fill, 2, 2, 7, 7); g.FillRectangle(fill, 11, 2, 7, 7);
                        g.FillRectangle(fill, 2, 11, 7, 7); g.FillRectangle(fill, 11, 11, 7, 7);
                        break;
                    case "min":
                        g.DrawBezier(pen, 4, 10.4f, 8, 9.4f, 12, 9.6f, 16.5f, 9.8f);
                        break;
                    case "cerrar":
                        g.DrawBezier(pen, 4.5f, 4.5f, 8.5f, 8, 12, 12, 15.8f, 16);
                        g.DrawBezier(pen, 15.8f, 4.2f, 12, 8.5f, 8.5f, 12, 4.2f, 15.8f);
                        break;
                }
            }
            g.Restore(saved);
        }
    }
}
