using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JohtoLauncher.Ui
{
    /// <summary>
    /// Capa transparente por encima de la ventana donde se pintan las brasas y las chispas. Los clics la atraviesan.
    /// Al ir aparte, cada fotograma no obliga a repintar ningún control: lo pinta el hilo de EdgeWindow a ritmo de pantalla.
    /// </summary>
    internal sealed class FireLayer : Form
    {
        [StructLayout(LayoutKind.Sequential)] private struct P { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Z { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] private struct R { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Blend { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Info
        {
            public int Size;
            public IntPtr DstDc, DstPos, DstSize, SrcDc, SrcPos;
            public int Key;
            public IntPtr Blend;
            public int Flags;
            public IntPtr Dirty;
        }

        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindowIndirect(IntPtr hwnd, ref Info info);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, int usage, out IntPtr bits, IntPtr section, int offset);

        private readonly int _w, _h;
        private readonly int[] _zeros;
        private readonly IntPtr _hwnd;
        private IntPtr _dc, _dib, _old, _bits;
        private IntPtr _size, _origin, _blend, _dirty;
        private Bitmap _canvas;
        private Rectangle _last;
        private bool _whole = true;

        /// <summary>La imagen que se está enseñando (para las pruebas).</summary>
        internal Bitmap Canvas => _canvas;

        public FireLayer(Form owner, int width, int height)
        {
            _w = width; _h = height;
            _zeros = new int[width];
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(width, height);
            Owner = owner;

            var header = new Header { Size = 40, Width = _w, Height = -_h, Planes = 1, BitCount = 32 };
            _dc = CreateCompatibleDC(IntPtr.Zero);
            _dib = CreateDIBSection(_dc, ref header, 0, out _bits, IntPtr.Zero, 0);
            _old = SelectObject(_dc, _dib);
            _canvas = new Bitmap(_w, _h, _w * 4, PixelFormat.Format32bppPArgb, _bits);

            _size = Alloc(new Z { W = _w, H = _h });
            _origin = Alloc(new P());
            _blend = Alloc(new Blend { Alpha = 255, Format = 1 });
            _dirty = Alloc(new R());
            _hwnd = Handle;
            Upload(new Rectangle(0, 0, _w, _h));
        }

        private static IntPtr Alloc<T>(T value) where T : struct
        {
            var p = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(T)));
            Marshal.StructureToPtr(value, p, false);
            return p;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000; // LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE
                return cp;
            }
        }

        /// <summary>Pinta un fotograma. Se llama desde el hilo del fuego; sólo toca lo que ha cambiado.</summary>
        public void Present(Fire fire)
        {
            var all = new Rectangle(0, 0, _w, _h);
            var now = Rectangle.Intersect(fire.PaintedBounds(), all);
            var dirty = _last.IsEmpty ? now : now.IsEmpty ? _last : Rectangle.Union(_last, now);
            if (dirty.IsEmpty) return;
            for (int y = _last.Top; y < _last.Bottom; y++)
                Marshal.Copy(_zeros, 0, IntPtr.Add(_bits, (y * _w + _last.Left) * 4), _last.Width);
            if (!now.IsEmpty) fire.Paint(_bits, _canvas);
            _last = now;
            Upload(dirty);
        }

        /// <summary>Deja la capa vacía. Sólo con el hilo del fuego parado.</summary>
        public void Clear()
        {
            var dirty = _last;
            if (dirty.IsEmpty) return;
            for (int y = dirty.Top; y < dirty.Bottom; y++)
                Marshal.Copy(_zeros, 0, IntPtr.Add(_bits, (y * _w + dirty.Left) * 4), dirty.Width);
            _last = Rectangle.Empty;
            Upload(dirty);
        }

        private void Upload(Rectangle dirty)
        {
            Marshal.StructureToPtr(new R { Left = dirty.Left, Top = dirty.Top, Right = dirty.Right, Bottom = dirty.Bottom }, _dirty, false);
            // Sin posición de destino: de mover la ventana se encarga el hilo de la interfaz.
            var info = new Info { Size = Marshal.SizeOf(typeof(Info)), DstSize = _size, SrcDc = _dc, SrcPos = _origin, Blend = _blend, Flags = 2, Dirty = _whole ? IntPtr.Zero : _dirty };
            if (UpdateLayeredWindowIndirect(_hwnd, ref info)) _whole = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _canvas?.Dispose(); _canvas = null; }
            if (_dc != IntPtr.Zero)
            {
                SelectObject(_dc, _old);
                DeleteObject(_dib);
                DeleteDC(_dc);
                Marshal.FreeHGlobal(_size); Marshal.FreeHGlobal(_origin); Marshal.FreeHGlobal(_blend); Marshal.FreeHGlobal(_dirty);
                _dc = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }
    }
}
