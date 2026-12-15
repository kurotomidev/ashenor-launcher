using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace JohtoLauncher.Ui
{
    /// <summary>
    /// El borde quemado del pergamino y su sombra, con transparencia por píxel. Lleva encima la capa del fuego
    /// (<see cref="FireLayer"/>) y el hilo que anima las dos.
    /// Es una ventana en capas que acompaña a la principal; el interior (donde están los controles) lo pinta la
    /// principal, así que aquí va vacío. La excepción es la apertura: mientras el pergamino sale de sus cenizas
    /// se pinta entero aquí y la principal espera invisible.
    /// </summary>
    internal sealed class EdgeWindow : Form
    {
        [StructLayout(LayoutKind.Sequential)] private struct P { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Z { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Blend { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        }

        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref P pos, ref Z size, IntPtr src, ref P srcPos, int key, ref Blend blend, int flags);
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")] private static extern bool UpdateInPlace(IntPtr hwnd, IntPtr dst, IntPtr pos, ref Z size, IntPtr src, ref P srcPos, int key, ref Blend blend, int flags);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(P point);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out P point);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Box box);
        [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }
        /// <summary>Un ratón de mentira, en píxeles del pergamino (para las pruebas).</summary>
        internal Point? FakePointer;
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, int usage, out IntPtr bits, IntPtr section, int offset);

        /// <summary>Segundos que tarda el pergamino en dibujarse.</summary>
        private const float SweepFrom = .22f, SweepTo = 1.85f;

        private readonly Form _main;
        private readonly Fire _fire;
        private readonly object _sync = new object();
        private readonly int _pid = Process.GetCurrentProcess().Id;
        private FireLayer _layer;
        private Thread _thread;
        private volatile bool _running, _revealed;
        private IntPtr _hwnd;
        private float _sinceReveal, _front;
        /// <summary>Fotogramas pintados (para medir la fluidez).</summary>
        internal int Frames;
        private readonly int _w, _h;
        private readonly int[] _base, _work;
        private IntPtr _dc, _dib, _old, _bits;
        private Bitmap _canvas;

        // Apertura
        private int[] _full;
        private float[] _order;
        private byte[] _speck;
        private float _introTime;
        private Action _reveal;
        private readonly Random _rng = new Random();

        public bool InIntro => _full != null;
        /// <summary>Borde y fuego juntos, como se ven en pantalla (para las pruebas).</summary>
        internal Bitmap Canvas
        {
            get
            {
                var b = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                {
                    g.DrawImageUnscaled(_canvas, 0, 0);
                    if (_layer != null) g.DrawImageUnscaled(_layer.Canvas, 0, 0);
                }
                return b;
            }
        }

        public EdgeWindow(Form main)
        {
            _main = main;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Owner = main;

            var sheet = Art.Sheet;
            _w = sheet.Width; _h = sheet.Height;
            _base = Pixels(sheet);
            var inner = Art.Inner;
            for (int y = inner.Top; y < inner.Bottom; y++) Array.Clear(_base, y * _w + inner.Left, inner.Width);
            _work = new int[_w * _h];
            _fire = new Fire(sheet);
            Fire.Current = _fire;

            var info = new Header { Size = 40, Width = _w, Height = -_h, Planes = 1, BitCount = 32 };
            _dc = CreateCompatibleDC(IntPtr.Zero);
            _dib = CreateDIBSection(_dc, ref info, 0, out _bits, IntPtr.Zero, 0);
            _old = SelectObject(_dc, _dib);
            _canvas = new Bitmap(_w, _h, _w * 4, PixelFormat.Format32bppPArgb, _bits);
        }

        private static int[] Pixels(Bitmap b)
        {
            var px = new int[b.Width * b.Height];
            var d = b.LockBits(new Rectangle(Point.Empty, b.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            b.UnlockBits(d);
            return px;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00080000 | 0x00000080 | 0x08000000; // LAYERED | TOOLWINDOW | NOACTIVATE
                return cp;
            }
        }

        /// <summary>Posición que le corresponde para una ventana principal colocada en <paramref name="main"/>.</summary>
        public static Point For(Point main) => new Point(main.X - Art.Inner.X, main.Y - Art.Inner.Y);

        /// <summary>Enseña el borde y deja el fuego en marcha.</summary>
        public void Run()
        {
            if (!IsHandleCreated) CreateHandle();
            _hwnd = Handle;
            lock (_sync)
            {
                DrawEdge();
                Place();
            }
            if (!Visible) Show();
            if (_layer == null) _layer = new FireLayer(this, _w, _h);
            _layer.Location = Location;
            if (!_layer.Visible) _layer.Show();
            if (_thread != null) return;
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "Brasas" };
            _thread.Start();
        }

        /// <summary>Para el fuego (ventana minimizada).</summary>
        public void Rest()
        {
            StopThread();
            // Al minimizar, Windows esconde el borde por ser de la ventana, pero no esta capa, que es del borde: se vacía.
            lock (_sync) { if (_layer != null && !_layer.IsDisposed) _layer.Clear(); }
            if (InIntro) EndIntro();
        }

        internal void StopThread()
        {
            var t = _thread;
            _running = false;
            _thread = null;
            t?.Join(500);
        }

        /// <summary>¿Se ve algún trozo de la ventana, o la tapa entera otro programa?</summary>
        private bool InSight()
        {
            var at = _main.Bounds;
            foreach (var (fx, fy) in new[] { (.5f, .5f), (.93f, .9f), (.07f, .1f), (.93f, .1f), (.07f, .9f) })
            {
                var w = WindowFromPoint(new P { X = at.X + (int)(at.Width * fx), Y = at.Y + (int)(at.Height * fy) });
                GetWindowThreadProcessId(w, out int pid);
                if (pid == _pid) return true;
            }
            return false;
        }

        private void Loop()
        {
            var clock = Stopwatch.StartNew();
            double last = 0, look = 0;
            bool seen = true;
            int failures = 0;
            while (_running)
            {
                // Un fotograma por refresco de pantalla. Tapada del todo por otro programa (el juego), casi nada.
                if (clock.Elapsed.TotalSeconds > look) { seen = InSight(); look = clock.Elapsed.TotalSeconds + .5; }
                if (!seen && !InIntro) Thread.Sleep(200);
                else if (DwmFlush() != 0 || clock.Elapsed.TotalSeconds - last < .006) Thread.Sleep(12);
                double now = clock.Elapsed.TotalSeconds;
                float dt = (float)Math.Min(.05, now - last);
                last = now;
                try
                {
                    lock (_sync)
                    {
                        if (!_running) return;
                        Advance(dt);
                    }
                    failures = 0;
                }
                catch (Exception)
                {
                    // Un fotograma perdido no importa; si no sale ninguno, se deja la ventana quieta antes que romperla.
                    if (++failures > 20)
                    {
                        try { BeginInvoke(new Action(() => { if (InIntro) EndIntro(); })); } catch (Exception) { }
                        return;
                    }
                    Thread.Sleep(100);
                }
            }
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (_layer != null && !_layer.IsDisposed) _layer.Location = Location;
        }

        /// <summary>
        /// Prepara la apertura. <paramref name="content"/> es la foto de la ventana principal;
        /// <paramref name="reveal"/> la hace visible cuando el pergamino ya está entero.
        /// </summary>
        public void BeginIntro(Bitmap content, Action reveal)
        {
            using (var full = Art.Sheet.Clone(new Rectangle(0, 0, _w, _h), PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(full))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(content, Art.Inner, new Rectangle(Point.Empty, content.Size), GraphicsUnit.Pixel);
                }
                _full = Pixels(full);
            }
            _order = new float[_w * _h];
            _speck = new byte[_w * _h];
            float k = Theme.K;
            for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    int i = y * _w + x;
                    if ((uint)_full[i] >> 24 == 0) continue;
                    float n = .62f * Noise.Turned(x / (95 * k), y / (70 * k), 3, .4f) + .25f * Noise.Turned(x / (33 * k), y / (27 * k), 4, 1.1f) + .10f * Noise.Turned(x / (13 * k), y / (13 * k), 6, 1.9f) + .03f * Noise.Turned(x / (4 * k), y / (4 * k), 7, .8f);
                    _order[i] = .76f * x / _w + .05f * y / _h + .30f * n;
                    _speck[i] = (byte)(255 * (.55f * Noise.Turned(x / (13 * k), y / (9 * k), 8, .9f) + .45f * Noise.Hash(x, y, 2)));
                }
            _introTime = 0;
            _sinceReveal = 0;
            _front = 0;
            _revealed = false;
            _reveal = reveal;
            _fire.Burning = false;
        }

        /// <summary>Acaba la apertura desde el hilo de la interfaz (ventana minimizada a media animación).</summary>
        private void EndIntro()
        {
            Action reveal;
            lock (_sync)
            {
                reveal = _reveal;
                _reveal = null;
                _full = null; _order = null; _speck = null;
                _fire.Burning = true;
            }
            _revealed = true;
            reveal?.Invoke();
            _main.Opacity = 1;
        }

        /// <summary>Un fotograma: la apertura si la hay, y el fuego.</summary>
        internal void Advance(float dt)
        {
            if (InIntro)
            {
                _introTime += dt;
                float front = Front;
                if (_introTime > SweepFrom && _introTime < SweepTo)
                {
                    _front += dt * 230;
                    for (int n = 0; n < 700 && _front >= 1; n++)
                    {
                        int i = _rng.Next(_full.Length);
                        if ((uint)_full[i] >> 24 > 100 && Math.Abs(front - _order[i]) < .02f) { _fire.FromFront(i % _w, i / _w); _front -= 1; }
                    }
                    _front = Math.Min(_front, 1);
                }
                if (_introTime >= SweepTo)
                {
                    // La ventana de verdad aparece debajo de ésta y se le da un momento antes de abrir el hueco.
                    if (_reveal != null)
                    {
                        var r = _reveal;
                        _reveal = null;
                        _main.BeginInvoke(new Action(() => { r(); _revealed = true; }));
                    }
                    if (_revealed && (_sinceReveal += dt) > .15f)
                    {
                        _full = null; _order = null; _speck = null;
                        _fire.Burning = true;
                    }
                }
                DrawEdge();
                Upload();
            }
            if (FakePointer is Point fake) _fire.Pointer(fake.X, fake.Y, dt);
            else if (GetCursorPos(out var mouse) && GetWindowRect(_hwnd, out var box)) _fire.Pointer(mouse.X - box.Left, mouse.Y - box.Top, dt);
            _fire.Step(dt);
            _layer?.Present(_fire);
            Frames++;
        }

        private float Front
        {
            get
            {
                float t = Math.Max(0, Math.Min(1, (_introTime - SweepFrom) / (SweepTo - SweepFrom)));
                t = t < .5f ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t);
                return -.03f + t * 1.25f;
            }
        }

        private void ComposeIntro()
        {
            float front = Front, ashIn = Noise.Smooth(0, SweepFrom + .1f, _introTime);
            var full = _full; var order = _order; var speck = _speck; var outp = _work;
            for (int i = 0; i < full.Length; i++)
            {
                int c = full[i];
                int a = (int)((uint)c >> 24);
                if (a == 0) { outp[i] = 0; continue; }
                float d = front - order[i];
                if (d >= .11f) { outp[i] = c; continue; }
                float r, g, b, al;
                if (d < 0)
                {
                    // Todavía ceniza: la silueta del pergamino en motas grises.
                    float s = speck[i] / 255f;
                    float warm = Noise.Smooth(-.045f, 0, d);
                    al = a / 255f * ashIn * (.10f + .50f * s * s) + warm * .35f * a / 255f;
                    r = 62 + 40 * s + 190 * warm; g = 52 + 34 * s + 45 * warm; b = 48 + 30 * s - 25 * warm;
                    outp[i] = (int)(al * 255) << 24 | (int)(Math.Min(255, r) * al) << 16 | (int)(Math.Min(255, g) * al) << 8 | (int)(Math.Max(0, b) * al);
                    continue;
                }
                al = a / 255f;
                float cr = ((c >> 16) & 255) / al, cg = ((c >> 8) & 255) / al, cb = (c & 255) / al;
                if (d < .013f) { float t = d / .013f; r = 255; g = 226 - 100 * t; b = 140 - 115 * t; }
                else if (d < .038f) { float t = (d - .013f) / .025f; r = 255 - 130 * t; g = 126 - 96 * t; b = 25 - 8 * t; }
                else
                {
                    float t = Noise.Smooth(.038f, .11f, d);
                    r = 125 - 90 * Math.Min(1, t * 2.5f); g = 30 - 6 * t; b = 17;
                    r += (cr - r) * t; g += (cg - g) * t; b += (cb - b) * t;
                }
                outp[i] = a << 24 | (int)(r * al) << 16 | (int)(g * al) << 8 | (int)(b * al);
            }
            Marshal.Copy(outp, 0, _bits, outp.Length);
        }

        private void DrawEdge()
        {
            if (InIntro) ComposeIntro();
            else Marshal.Copy(_base, 0, _bits, _base.Length);
        }

        /// <summary>Enseña lo pintado, en su sitio. Sólo desde el hilo de la interfaz.</summary>
        private void Place()
        {
            var screen = GetDC(IntPtr.Zero);
            try
            {
                var where = For(_main.Location);
                var pos = new P { X = where.X, Y = where.Y };
                var size = new Z { W = _w, H = _h };
                var src = new P();
                var blend = new Blend { Alpha = 255, Format = 1 };
                UpdateLayeredWindow(_hwnd, screen, ref pos, ref size, _dc, ref src, 0, ref blend, 2);
            }
            finally { ReleaseDC(IntPtr.Zero, screen); }
        }

        /// <summary>Enseña lo pintado sin mover la ventana. Vale desde el hilo del fuego.</summary>
        private void Upload()
        {
            var size = new Z { W = _w, H = _h };
            var src = new P();
            var blend = new Blend { Alpha = 255, Format = 1 };
            UpdateInPlace(_hwnd, IntPtr.Zero, IntPtr.Zero, ref size, _dc, ref src, 0, ref blend, 2);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEACTIVATE = 0x21, WM_LBUTTONDOWN = 0x201;
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
            if (m.Msg == WM_LBUTTONDOWN)
            {
                _main.Activate();
                if (InIntro) _introTime = Math.Max(_introTime, SweepTo); // un clic se salta la apertura
                else WindowDrag.Start(_main);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopThread();
                _layer?.Dispose();
                _layer = null;
                if (ReferenceEquals(Fire.Current, _fire)) Fire.Current = null;
                _canvas?.Dispose();
                _canvas = null;
            }
            if (_dc != IntPtr.Zero)
            {
                SelectObject(_dc, _old);
                DeleteObject(_dib);
                DeleteDC(_dc);
                _dc = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Arrastre de la ventana sin marco desde cualquier zona de pergamino.</summary>
    internal static class WindowDrag
    {
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        public static void Start(Form f)
        {
            ReleaseCapture();
            SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
        }
    }
}
