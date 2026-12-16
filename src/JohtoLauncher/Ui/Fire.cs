using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace JohtoLauncher.Ui
{
    /// <summary>Ruido de valor, barato y repetible: bordes de quemado, brasas y ceniza.</summary>
    internal static class Noise
    {
        public static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        public static float At(float x, float y, int seed)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            float a = Hash(ix, iy, seed), b = Hash(ix + 1, iy, seed), c = Hash(ix, iy + 1, seed), d = Hash(ix + 1, iy + 1, seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        /// <summary>El mismo ruido con la rejilla girada: al sumar octavas, no se ven los cuadros.</summary>
        public static float Turned(float x, float y, int seed, float angle)
        {
            float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
            return At(x * c - y * s + 517.3f, x * s + y * c + 311.7f, seed);
        }

        public static float Smooth(float lo, float hi, float v)
        {
            float t = Math.Max(0, Math.Min(1, (v - lo) / (hi - lo)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>Textura de ruido de 256 x 256 que encaja consigo misma, para animar desplazándola.</summary>
        public static float[] Tile(int seed)
        {
            var t = new float[256 * 256];
            float amp = .5f, total = 0;
            for (int period = 8; period <= 64; period *= 2, amp *= .55f)
            {
                total += amp;
                float step = period / 256f;
                for (int y = 0; y < 256; y++)
                    for (int x = 0; x < 256; x++)
                    {
                        float u = x * step, v = y * step;
                        int ix = (int)u, iy = (int)v, jx = (ix + 1) % period, jy = (iy + 1) % period;
                        float fx = u - ix, fy = v - iy;
                        fx = fx * fx * (3 - 2 * fx);
                        fy = fy * fy * (3 - 2 * fy);
                        float a = Hash(ix, iy, seed + period), b = Hash(jx, iy, seed + period), c = Hash(ix, jy, seed + period), d = Hash(jx, jy, seed + period);
                        t[y * 256 + x] += amp * (a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy);
                    }
            }
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float v in t) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            for (int i = 0; i < t.Length; i++) t[i] = (t[i] - lo) / (hi - lo);
            return t;
        }

        public static float Sample(float[] tile, float x, float y)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            int x0 = ix & 255, x1 = (ix + 1) & 255, y0 = (iy & 255) << 8, y1 = ((iy + 1) & 255) << 8;
            float a = tile[y0 | x0], b = tile[y0 | x1], c = tile[y1 | x0], d = tile[y1 | x1];
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }
    }

    /// <summary>
    /// El fuego que queda vivo en la esquina de abajo a la derecha: carbón agrietado que late y chispas
    /// que se van apagando hasta quedarse en ceniza volando.
    /// Todo en píxeles de la imagen del pergamino (<see cref="Art.Sheet"/>). Se pinta en <see cref="FireLayer"/>,
    /// desde el hilo de animación de <see cref="EdgeWindow"/>.
    /// </summary>
    internal sealed class Fire
    {
        public static Fire Current { get; set; }

        /// <summary>Si vuelan chispas y ceniza (el check «Partículas»). Las brasas se quedan igual.</summary>
        public static volatile bool Particles = true;
        /// <summary>Lo que se ven las partículas, de 0 a 1: al quitarlas o ponerlas, se funden.</summary>
        private float _air = Particles ? 1 : 0;

        /// <summary>Una chispa. Arde durante Hot segundos y después sigue Ash segundos más, ya hecha ceniza.</summary>
        private sealed class Spark
        {
            public float X, Y, Vx, Vy, Age, Hot, Ash, Size, Flake, Phase, Drag, Angle, Spin;
            /// <summary>Lo que la desvía el ratón. Va aparte de su vuelo y se le pasa solo.</summary>
            public float Px, Py;
            public PointF[] Shape;
        }

        private readonly List<Spark> _sparks = new List<Spark>();
        private readonly Random _rng = new Random();
        private readonly List<PointF> _sources = new List<PointF>();
        private readonly float[] _slow = Noise.Tile(3), _quick = Noise.Tile(40);
        private readonly int[] _coalRamp;
        private float _time, _spawn, _nextCrackle = .6f, _lit = 1;
        private float _mouseX = -10000, _mouseY = -10000, _mouseVx, _mouseVy;

        // Brasas: sólo se recalculan los píxeles de carbón cercanos a la esquina.
        private Rectangle _emberRect, _coalBox;
        private int[] _emberOut, _coalAt, _coalCell;
        private float[] _coalFuel, _coalCrack, _coalAsh;
        private float[] _cellRate, _cellPhase, _cellNow;

        // La luz cálida que las brasas echan sobre el papel. Se compone a mano junto con el carbón: es mucho más
        // rápido que pedírselo a GDI+ en cada fotograma.
        private Rectangle _lightRect;
        private int[] _glow;
        private byte[] _light;
        private readonly int[] _lightRamp = new int[256];

        private bool _burning = true;
        /// <summary>Con false no hay brasas ni nacen chispas. Al volver a true, el fuego prende poco a poco.</summary>
        public bool Burning
        {
            get => _burning;
            set { if (value && !_burning) _lit = 0; _burning = value; }
        }

        private static float K => Theme.K;
        private readonly int _sheetW, _sheetH;

        /// <summary>Lo sólido que es el pergamino en un píxel: 0 en la sombra y fuera de él, 1 en el papel.</summary>
        private static float Solid(float alpha) => Noise.Smooth(.55f, .97f, alpha);

        /// <summary>Las chispas se desvanecen antes de llegar al límite de la ventana, para que no se corten en seco.</summary>
        private float Inside(Spark s)
            => Noise.Smooth(6, 56 * K, Math.Min(Math.Min(s.X, s.Y), Math.Min(_sheetW - s.X, _sheetH - s.Y)));

        public Fire(Bitmap sheet)
        {
            _sheetW = sheet.Width; _sheetH = sheet.Height;
            // Color según temperatura: granate, rojo, naranja, amarillo y casi blanco.
            _coalRamp = Ramp(
                new[] { 0f, .10f, .28f, .50f, .72f, .90f, 1f },
                new[] { 0x00400a04, 0x50601008, unchecked((int)0xa89a1a08), unchecked((int)0xdcdc3c0a), unchecked((int)0xf0ff8414), unchecked((int)0xffffc44a), unchecked((int)0xfffff0b8) });
            BuildEmbers(sheet);
            BuildLight(sheet);
        }

        /// <summary>256 colores premultiplicados interpolados entre los puntos dados (ARGB sin premultiplicar).</summary>
        private static int[] Ramp(float[] at, int[] argb)
        {
            var r = new int[256];
            for (int i = 0; i < 256; i++)
            {
                float v = i / 255f;
                int k = 0;
                while (k < at.Length - 2 && v > at[k + 1]) k++;
                float t = Math.Max(0, Math.Min(1, (v - at[k]) / (at[k + 1] - at[k])));
                float Mix(int shift) => ((argb[k] >> shift) & 255) * (1 - t) + ((argb[k + 1] >> shift) & 255) * t;
                float a = Mix(24) / 255f;
                r[i] = (int)(a * 255) << 24 | (int)(Mix(16) * a) << 16 | (int)(Mix(8) * a) << 8 | (int)(Mix(0) * a);
            }
            return r;
        }

        private static float Near(int x, int y, int W, int H)
        {
            float dx = (x - W * .875f) / (235 * K), dy = (y - H * .825f) / (175 * K);
            return 1 - Noise.Smooth(.25f, 1.05f, (float)Math.Sqrt(dx * dx + dy * dy));
        }

        private static float Charred(int v, out float alpha)
        {
            int a = (int)((uint)v >> 24);
            alpha = a / 255f;
            if (a < 40) return 0;
            float lum = (((v >> 16) & 255) * .3f + ((v >> 8) & 255) * .59f + (v & 255) * .11f) / a;
            return 1 - Noise.Smooth(.34f, .66f, lum);
        }

        private static int[] Read(Bitmap sheet, Rectangle r)
        {
            var px = new int[r.Width * r.Height];
            var d = sheet.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < r.Height; y++) Marshal.Copy(IntPtr.Add(d.Scan0, y * d.Stride), px, y * r.Width, r.Width);
            sheet.UnlockBits(d);
            return px;
        }

        private void BuildEmbers(Bitmap sheet)
        {
            int W = sheet.Width, H = sheet.Height;
            _emberRect = Rectangle.FromLTRB((int)(W * .66), (int)(H * .50), W, H);
            int w = _emberRect.Width, h = _emberRect.Height;
            var src = Read(sheet, _emberRect);

            // Grietas: fronteras de un mosaico de celdas irregulares (Voronoi). Cada celda late a su ritmo.
            float cell = 9f * K;
            int cols = (int)(w / cell) + 3, rows = (int)(h / cell) + 3;
            var sx = new float[cols * rows]; var sy = new float[cols * rows];
            _cellRate = new float[cols * rows]; _cellPhase = new float[cols * rows]; _cellNow = new float[cols * rows];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int c = j * cols + i;
                    sx[c] = (i - 1 + Noise.Hash(i, j, 71)) * cell;
                    sy[c] = (j - 1 + Noise.Hash(i, j, 72)) * cell;
                    _cellRate[c] = .6f + 2.6f * Noise.Hash(i, j, 73);
                    _cellPhase[c] = 6.28f * Noise.Hash(i, j, 74);
                }

            var at = new List<int>(); var owner = new List<int>();
            var fuel = new List<float>(); var crack = new List<float>(); var ash = new List<float>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float charred = Charred(src[y * w + x], out float alpha);
                    if (charred <= 0) continue;
                    float f = charred * Solid(alpha) * Near(x + _emberRect.X, y + _emberRect.Y, W, H);
                    if (f < .02f) continue;
                    // Se tuerce el punto antes de buscar su celda, para que las grietas no salgan rectas.
                    float px = x + 17 * K * (Noise.Turned(x / (15 * K), y / (15 * K), 61, .7f) - .5f) + 5 * K * (Noise.Turned(x / (4 * K), y / (4 * K), 65, 2f) - .5f);
                    float py = y + 17 * K * (Noise.Turned(x / (15 * K), y / (15 * K), 62, 1.4f) - .5f) + 5 * K * (Noise.Turned(x / (4 * K), y / (4 * K), 66, .3f) - .5f);
                    int ci = (int)(px / cell) + 1, cj = (int)(py / cell) + 1;
                    float d1 = float.MaxValue, d2 = float.MaxValue; int best = 0;
                    for (int j = Math.Max(0, cj - 2); j <= Math.Min(rows - 1, cj + 2); j++)
                        for (int i = Math.Max(0, ci - 2); i <= Math.Min(cols - 1, ci + 2); i++)
                        {
                            int c = j * cols + i;
                            float dd = (px - sx[c]) * (px - sx[c]) + (py - sy[c]) * (py - sy[c]);
                            if (dd < d1) { d2 = d1; d1 = dd; best = c; }
                            else if (dd < d2) d2 = dd;
                        }
                    float gap = (float)(Math.Sqrt(d2) - Math.Sqrt(d1));
                    var here = new Rectangle(x + _emberRect.X, y + _emberRect.Y, 1, 1);
                    _coalBox = at.Count == 0 ? here : Rectangle.Union(_coalBox, here);
                    at.Add(y * w + x); owner.Add(best); fuel.Add(f);
                    float vein = Noise.Smooth(.36f, .66f, Noise.Turned(x / (21 * K), y / (16 * K), 67, 1f));
                    crack.Add((1 - Noise.Smooth(.15f * K, 1.9f * K, gap)) * (.12f + .88f * vein));
                    // Motas de ceniza blanquecina posadas sobre el carbón.
                    float speck = Noise.Turned(x / (4 * K), y / (3 * K), 63, 1f) * .75f + Noise.Hash(x, y, 64) * .25f;
                    ash.Add(Noise.Smooth(.60f, .78f, speck) * f);
                    if (f > .5f && _rng.Next(14) == 0) _sources.Add(new PointF(x + _emberRect.X, y + _emberRect.Y));
                }
            _coalAt = at.ToArray(); _coalCell = owner.ToArray();
            _coalFuel = fuel.ToArray(); _coalCrack = crack.ToArray(); _coalAsh = ash.ToArray();
            _emberOut = new int[w * h];
            if (_sources.Count == 0) _sources.Add(new PointF(W * .875f, H * .825f));
        }

        private void BuildLight(Bitmap sheet)
        {
            int W = sheet.Width, H = sheet.Height;
            _lightRect = Rectangle.Union(Rectangle.FromLTRB((int)(W * .64), (int)(H * .42), W, H), _coalBox);
            int w = _lightRect.Width, h = _lightRect.Height;
            _glow = new int[w * h];
            _light = new byte[w * h];
            var halo = Halo(w, h);
            // La luz sólo cae sobre el pergamino: por fuera se vería como una mancha sobre lo que haya detrás.
            var paper = Read(sheet, _lightRect);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (_lightRect.X + x - W * .885f) / (260 * K), dy = (_lightRect.Y + y - H * .84f) / (210 * K);
                    float near = 1 - Noise.Smooth(0, 1, (float)Math.Sqrt(dx * dx + dy * dy));
                    float edge = Noise.Smooth(0, 28, Math.Min(x, y));
                    float solid = Solid(((uint)paper[y * w + x] >> 24) / 255f);
                    // Por fuera, sólo un halo corto alrededor del carbón, que se acaba antes del límite de la ventana.
                    float room = Math.Min(W - 1 - (_lightRect.X + x), H - 1 - (_lightRect.Y + y));
                    float outside = .95f * Math.Min(1, 2.5f * halo[y * w + x]) * Noise.Smooth(2, 34 * K, room) * edge;
                    float lit = near * near * edge * solid + outside * (1 - solid);
                    _light[y * w + x] = (byte)(255 * Math.Min(1, lit) + .5f);
                }
        }

        /// <summary>El carbón encendido, desenfocado.</summary>
        private float[] Halo(int w, int h)
        {
            var m = new float[w * h];
            var t = new float[w * h];
            int ew = _emberRect.Width;
            for (int n = 0; n < _coalAt.Length; n++)
            {
                int x = _coalAt[n] % ew + _emberRect.X - _lightRect.X, y = _coalAt[n] / ew + _emberRect.Y - _lightRect.Y;
                m[y * w + x] = Math.Min(1, _coalFuel[n] * 1.6f);
            }
            int r = Math.Max(1, (int)(11 * K));
            void Blur(float[] src, float[] dst, int lines, int length, int lineStep, int step)
            {
                for (int l = 0; l < lines; l++)
                {
                    int start = l * lineStep;
                    float sum = 0;
                    for (int i = 0; i < Math.Min(r, length); i++) sum += src[start + i * step];
                    for (int i = 0; i < length; i++)
                    {
                        if (i + r < length) sum += src[start + (i + r) * step];
                        if (i - r - 1 >= 0) sum -= src[start + (i - r - 1) * step];
                        dst[start + i * step] = Math.Max(0, sum) / (2 * r + 1);
                    }
                }
            }
            for (int pass = 0; pass < 3; pass++)
            {
                Blur(m, t, h, w, w, 1);
                Blur(t, m, w, h, 1, w);
            }
            for (int i = 0; i < m.Length; i++) m[i] = Math.Min(1, m[i] * 1.7f);
            return m;
        }

        private float Rand(float lo, float hi) => lo + (float)_rng.NextDouble() * (hi - lo);

        /// <summary>Dónde está el ratón, en píxeles del pergamino. Se llama antes de cada <see cref="Step"/>.</summary>
        public void Pointer(float x, float y, float dt)
        {
            float vx = 0, vy = 0;
            // Un salto grande no es un gesto: el ratón venía de lejos o la ventana se ha movido.
            if (dt > 0 && Math.Abs(x - _mouseX) + Math.Abs(y - _mouseY) < 400 * K)
            {
                vx = Math.Max(-900 * K, Math.Min(900 * K, (x - _mouseX) / dt));
                vy = Math.Max(-900 * K, Math.Min(900 * K, (y - _mouseY) / dt));
            }
            float ease = 1 - (float)Math.Exp(-14 * dt);
            _mouseVx += (vx - _mouseVx) * ease;
            _mouseVy += (vy - _mouseVy) * ease;
            _mouseX = x; _mouseY = y;
        }

        private void Deflect(Spark s, float dt)
        {
            float calm = (float)Math.Exp(-3.2f * dt);
            s.Px *= calm; s.Py *= calm;
            float reach = 95 * K, dx = s.X - _mouseX, dy = s.Y - _mouseY, d2 = dx * dx + dy * dy;
            if (d2 >= reach * reach) return;
            float d = (float)Math.Sqrt(d2), near = 1 - d / reach;
            near *= near;
            // La ceniza pesa menos que una chispa encendida, así que se aparta más.
            float light = s.Age < s.Hot ? 1 : 1.35f;
            if (d > .5f)
            {
                float push = 820 * K * near * light * dt / d;
                s.Px += dx * push; s.Py += dy * push;
            }
            // Y el aire que levanta el ratón al pasar se la lleva un poco.
            float wake = 2.1f * near * light * dt;
            s.Px += _mouseVx * wake; s.Py += _mouseVy * wake;
            float speed = (float)Math.Sqrt(s.Px * s.Px + s.Py * s.Py), top = 260 * K;
            if (speed > top) { s.Px *= top / speed; s.Py *= top / speed; }
        }

        private Spark Make(float x, float y, float hot, float ash, float size)
        {
            var s = new Spark
            {
                X = x, Y = y, Hot = hot, Ash = ash, Size = size * K, Phase = Rand(0, 6.28f),
                Flake = Rand(3.8f, 7.6f) * K, Angle = Rand(0, 6.28f), Spin = Rand(-4.5f, 4.5f), Shape = new PointF[5]
            };
            for (int i = 0; i < 5; i++)
            {
                double a = i * 1.2566 + Rand(-.45f, .45f);
                float r = Rand(.28f, .62f);
                s.Shape[i] = new PointF((float)Math.Cos(a) * r, (float)Math.Sin(a) * r);
            }
            return s;
        }

        private void FromEmber(bool crackle, PointF at)
        {
            Spark s;
            if (crackle)
            {
                s = Make(at.X, at.Y, Rand(.45f, 1.1f), Rand(1.4f, 2.8f), Rand(1.3f, 2.4f));
                s.Vx = Rand(-190, 70) * K; s.Vy = Rand(-270, -90) * K; s.Drag = 1.6f;
                s.Flake *= .75f;
            }
            else
            {
                s = Make(at.X, at.Y, Rand(.9f, 2.7f), Rand(1.8f, 3.8f), Rand(1.6f, 3.2f));
                s.Vx = Rand(-150, 15) * K; s.Vy = Rand(-135, -45) * K; s.Drag = .2f;
            }
            _sparks.Add(s);
        }

        /// <summary>Chispa o pavesa que salta del frente de la animación de apertura.</summary>
        public void FromFront(float x, float y)
        {
            if (!Particles) return;
            var s = Make(x, y, _rng.Next(3) == 0 ? .05f : Rand(.35f, 1f), Rand(.8f, 1.8f), Rand(1.4f, 2.8f));
            s.Vx = Rand(-30, 130) * K; s.Vy = Rand(-190, -35) * K; s.Drag = 1.1f;
            _sparks.Add(s);
        }

        public void Step(float dt)
        {
            _time += dt;
            bool particles = Particles;
            _air = particles ? Math.Min(1, _air + dt / .4f) : Math.Max(0, _air - dt / .4f);
            if (_air <= 0) _sparks.Clear();
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                var s = _sparks[i];
                s.Age += dt;
                if (s.Age >= s.Hot + s.Ash) { _sparks.RemoveAt(i); continue; }
                float wind = (float)Math.Sin(_time * 2.3f + s.Phase + s.Y * .012f);
                if (s.Age < s.Hot)
                {
                    // Encendida: la sube el aire caliente.
                    float keep = (float)Math.Exp(-s.Drag * dt);
                    s.Vx = s.Vx * keep + wind * 70 * K * dt;
                    s.Vy = s.Vy * keep - 34 * K * dt;
                }
                else
                {
                    // Ceniza: ya no pesa ni empuja, se frena y se deja llevar, subiendo y cayendo a ratos.
                    float ease = 1 - (float)Math.Exp(-1.7f * dt);
                    float tx = (-26 + 62 * wind) * K, ty = (-9 + 34 * (float)Math.Sin(_time * 1.6f + s.Phase * 1.7f)) * K;
                    s.Vx += (tx - s.Vx) * ease;
                    s.Vy += (ty - s.Vy) * ease;
                    s.Angle += s.Spin * (1 + (Math.Abs(s.Px) + Math.Abs(s.Py)) / (70 * K)) * dt;
                }
                Deflect(s, dt);
                s.X += (s.Vx + s.Px) * dt; s.Y += (s.Vy + s.Py) * dt;
            }
            if (!_burning) return;
            _lit = Math.Min(1, _lit + dt / 1.1f);
            DrawEmbers();
            ComposeGlow();
            if (!particles) return;
            _spawn += dt * 26 * _lit;
            while (_spawn >= 1)
            {
                _spawn -= 1;
                if (_sparks.Count < 210) FromEmber(false, _sources[_rng.Next(_sources.Count)]);
            }
            _nextCrackle -= dt;
            if (_nextCrackle <= 0)
            {
                _nextCrackle = Rand(.55f, 2.1f);
                var at = _sources[_rng.Next(_sources.Count)];
                for (int n = _rng.Next(7, 16); n > 0 && _sparks.Count < 240; n--) FromEmber(true, at);
            }
        }

        private void DrawEmbers()
        {
            for (int c = 0; c < _cellNow.Length; c++)
            {
                float s = .5f + .5f * (float)Math.Sin(_time * _cellRate[c] + _cellPhase[c]);
                _cellNow[c] = s * s;
            }
            int w = _emberRect.Width;
            float t = _time, inv = 1 / K;
            for (int n = 0; n < _coalAt.Length; n++)
            {
                int i = _coalAt[n], x = i % w, y = i / w;
                float u = x * inv, v = y * inv;
                // Dos corrientes de calor que se cruzan: donde coinciden, el carbón se aviva.
                float a = Noise.Sample(_slow, u * .9f + t * 5.5f, v * .9f + t * 9f);
                float b = Noise.Sample(_quick, u * 1.7f - t * 8f, v * 1.7f + t * 15f);
                float draught = Noise.Smooth(.30f, .74f, a * .62f + b * .38f);
                float heat = _coalFuel[n] * (.18f + .82f * draught);
                float cell = _cellNow[_coalCell[n]];
                float crack = _coalCrack[n];
                float glow = heat * ((.05f + .62f * cell * draught) * (1 - crack) + 1.38f * crack) * _lit;
                int col = _coalRamp[Math.Min(255, (int)(glow * 255))];
                float ash = _coalAsh[n] * (1 - Math.Min(1, glow * 2.4f)) * .55f * _lit;
                if (ash > .02f)
                {
                    int ia = (int)(ash * 255), keep = 255 - ia;
                    int ca = (int)((uint)col >> 24), cr = (col >> 16) & 255, cg = (col >> 8) & 255, cb = col & 255;
                    col = (ia + ca * keep / 255) << 24 | ((int)(176 * ash) + cr * keep / 255) << 16 | ((int)(166 * ash) + cg * keep / 255) << 8 | ((int)(158 * ash) + cb * keep / 255);
                }
                _emberOut[i] = col;
            }
        }

        /// <summary>La luz sobre el papel con el carbón debajo, listos para copiarse a la capa.</summary>
        private void ComposeGlow()
        {
            float level = .10f * (.55f + .75f * Noise.Sample(_quick, 7, _time * 24)) * _lit;
            for (int i = 0; i < 256; i++)
            {
                float a = i / 255f * level;
                _lightRamp[i] = (int)(a * 255 + .5f) << 24 | (int)(255 * a + .5f) << 16 | (int)(122 * a + .5f) << 8 | (int)(28 * a + .5f);
            }
            var glow = _glow; var light = _light; var ramp = _lightRamp;
            for (int i = 0; i < glow.Length; i++) glow[i] = ramp[light[i]];
            int ew = _emberRect.Width, gw = _lightRect.Width, ox = _emberRect.X - _lightRect.X, oy = _emberRect.Y - _lightRect.Y;
            for (int n = 0; n < _coalAt.Length; n++)
            {
                int e = _coalAt[n], col = _emberOut[e];
                if (col == 0) continue;
                int i = (e / ew + oy) * gw + e % ew + ox;
                int over = glow[i], keep = 255 - (int)((uint)over >> 24);
                glow[i] = ((int)((uint)over >> 24) + (int)((uint)col >> 24) * keep / 255) << 24
                    | (((over >> 16) & 255) + ((col >> 16) & 255) * keep / 255) << 16
                    | (((over >> 8) & 255) + ((col >> 8) & 255) * keep / 255) << 8
                    | ((over & 255) + (col & 255) * keep / 255);
            }
        }

        private static RectangleF Bounds(Spark s)
        {
            float tx = s.X - (s.Vx + s.Px) * .028f, ty = s.Y - (s.Vy + s.Py) * .028f, m = Math.Max(s.Size * 2.6f, s.Flake * .7f) + 2;
            return RectangleF.FromLTRB(Math.Min(s.X, tx) - m, Math.Min(s.Y, ty) - m, Math.Max(s.X, tx) + m, Math.Max(s.Y, ty) + m);
        }

        /// <summary>El rectángulo que ocupa ahora mismo todo lo que hay que pintar.</summary>
        public Rectangle PaintedBounds()
        {
            var box = _burning ? _lightRect : Rectangle.Empty;
            float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
            foreach (var s in _sparks)
            {
                var q = Bounds(s);
                l = Math.Min(l, q.Left); t = Math.Min(t, q.Top); r = Math.Max(r, q.Right); b = Math.Max(b, q.Bottom);
            }
            if (_sparks.Count == 0) return box;
            var flying = Rectangle.FromLTRB((int)Math.Floor(l), (int)Math.Floor(t), (int)Math.Ceiling(r), (int)Math.Ceiling(b));
            return box.IsEmpty ? flying : Rectangle.Union(box, flying);
        }

        /// <summary>Pinta un fotograma en una imagen de 32 bits premultiplicada y ya limpia.</summary>
        public void Paint(IntPtr bits, Bitmap canvas)
        {
            if (_burning)
            {
                int w = _lightRect.Width;
                for (int y = 0; y < _lightRect.Height; y++)
                    Marshal.Copy(_glow, y * w, IntPtr.Add(bits, ((_lightRect.Y + y) * canvas.Width + _lightRect.X) * 4), w);
            }
            if (_sparks.Count == 0) return;
            using (var g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                foreach (var s in _sparks)
                {
                    float inside = Inside(s) * _air;
                    if (inside <= .01f) continue;
                    if (s.Age < s.Hot) PaintSpark(g, s, inside);
                    else PaintAsh(g, s, inside);
                }
            }
        }

        private static void PaintSpark(Graphics g, Spark s, float inside)
        {
            float t = s.Age / s.Hot;
            // Parpadeo irregular, que se hace más fuerte cuando se está muriendo.
            float depth = .38f + .42f * Noise.Smooth(.6f, 1f, t);
            float flick = 1 - depth * Noise.At(s.Age * 13, s.Phase, 9);
            float r, gr, b;
            if (t < .35f) { float k = t / .35f; r = 255; gr = 238 - 90 * k; b = 170 - 130 * k; }
            else if (t < .72f) { float k = (t - .35f) / .37f; r = 255 - 35 * k; gr = 148 - 90 * k; b = 40 - 26 * k; }
            else { float k = (t - .72f) / .28f; r = 220 - 125 * k; gr = 58 - 30 * k; b = 14 + 8 * k; }
            float alpha = Noise.Smooth(0, .08f, t) * (1 - .25f * Noise.Smooth(.75f, 1f, t)) * flick * inside;
            float size = s.Size * (1 - .4f * t);
            float halo = 1 - Noise.Smooth(.4f, .8f, t);
            if (halo > .02f)
                using (var brush = new SolidBrush(Color.FromArgb((int)(48 * alpha * halo), 255, 110, 20)))
                    g.FillEllipse(brush, s.X - size * 2.3f, s.Y - size * 2.3f, size * 4.6f, size * 4.6f);
            using (var pen = new Pen(Color.FromArgb((int)(255 * alpha), (int)r, (int)gr, (int)b), size) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, s.X, s.Y, s.X - (s.Vx + s.Px) * .028f - .1f, s.Y - (s.Vy + s.Py) * .028f);
        }

        private static readonly PointF[] Corners = new PointF[5];

        private static void PaintAsh(Graphics g, Spark s, float inside)
        {
            float age = s.Age - s.Hot, t = age / s.Ash;
            float grow = Noise.Smooth(0, .45f, age);
            float size = s.Size * .65f + (s.Flake - s.Size * .65f) * grow;
            // Da vueltas en el aire: a ratos se ve de plano y a ratos de canto.
            float flat = .22f + .78f * Math.Abs((float)Math.Cos(s.Angle * .8f + s.Phase));
            double cos = Math.Cos(s.Angle), sin = Math.Sin(s.Angle);
            for (int i = 0; i < 5; i++)
            {
                float x = s.Shape[i].X * size, y = s.Shape[i].Y * size * flat;
                Corners[i] = new PointF(s.X + (float)(x * cos - y * sin), s.Y + (float)(x * sin + y * cos));
            }
            float cool = Noise.Smooth(0, .55f, age), pale = Noise.Smooth(.3f, 1.6f, age);
            float r = 95 + (66 - 95) * cool, gr = 28 + (58 - 28) * cool, b = 22 + (55 - 22) * cool;
            float lift = pale * (.35f + .65f * flat);
            r += (148 - r) * lift; gr += (139 - gr) * lift; b += (133 - b) * lift;
            float alpha = .85f * (1 - Noise.Smooth(.55f, 1f, t)) * inside;
            using (var brush = new SolidBrush(Color.FromArgb((int)(255 * alpha), (int)r, (int)gr, (int)b)))
                g.FillPolygon(brush, Corners);
            // Recién apagada conserva un canto al rojo que se consume.
            float rim = 1 - Noise.Smooth(.05f, .85f, age);
            if (rim > .03f)
                using (var pen = new Pen(Color.FromArgb((int)(210 * inside * rim * (.6f + .4f * Noise.At(age * 9, s.Phase, 4))), 255, 96, 20), Math.Max(.8f, size * .2f)))
                    g.DrawLine(pen, Corners[0], Corners[1]);
        }
    }
}
