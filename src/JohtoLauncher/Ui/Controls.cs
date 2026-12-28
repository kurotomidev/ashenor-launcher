using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace JohtoLauncher.Ui
{
    /// <summary>Panel de pergamino: pinta el papel que le toca y, encima, lo que le digan en coordenadas de diseño.</summary>
    internal sealed class Sheet : Panel
    {
        public Action<Graphics> Painter { get; set; }

        public Sheet()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var saved = e.Graphics.Save();
            Art.Begin(this, e.Graphics);
            Painter?.Invoke(e.Graphics);
            e.Graphics.Restore(saved);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) WindowDrag.Start(FindForm());
        }

        /// <summary>Coloca un control dando su rectángulo en coordenadas de diseño.</summary>
        public void Place(Control c, float x, float y, float w, float h)
        {
            var r = Theme.R(x, y, w, h);
            r.Offset(-Left, -Top);
            c.Bounds = r;
        }
    }

    /// <summary>
    /// Texto sobre el pergamino. Sigue siendo Label (su Text se lee desde fuera); lo que se pinta es Shown si se ha puesto.
    /// </summary>
    internal sealed class InkLabel : Label
    {
        private static readonly ToolTip Tips = new ToolTip();
        private string _shown;
        private Font _font;

        public float Px { get; set; } = 13;
        public float LineStep { get; set; } = 20;
        public int MaxLines { get; set; } = 1;
        public bool RightAligned { get; set; }
        /// <summary>Letra de pincel; si no, gótica.</summary>
        public bool Brush { get; set; }
        public bool Mono { get; set; }
        public float X0 { get; set; }
        public float Baseline { get; set; }
        public float Span { get; set; }

        public string Shown { get => _shown; set { if (_shown == value) return; _shown = value; Refit(); } }
        private string Content => _shown ?? Text ?? "";

        public InkLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            UseMnemonic = false;
            ForeColor = Theme.Tinta2;
        }

        private Font Face(string s)
        {
            if (Mono) return Theme.Mono(Px);
            if (!Brush) return Theme.Para(s, Px);
            // Los títulos de pincel encogen lo justo para caber en su línea.
            float px = Px;
            while (px > 18 && Art.Width(s, Theme.Pincel(px)) > Span) px -= 1;
            return Theme.Pincel(px);
        }

        public System.Collections.Generic.List<string> Lines()
        {
            var s = Content;
            _font = Face(s);
            return Art.Wrap(s, _font, Span, MaxLines);
        }

        /// <summary>Línea base de la última línea escrita (o la de arriba menos un paso, si no hay texto).</summary>
        public float LastBaseline => Baseline + (Lines().Count - 1) * LineStep;

        public void Refit()
        {
            if (Parent is Sheet s && Span > 0)
            {
                var lines = Lines();
                // Sólo ocupa lo que escribe: una etiqueta vacía no debe tapar a la que comparte su sitio.
                float top = Baseline - Px * 1.15f;
                if (lines.Count == 0 || Content.Length == 0) s.Place(this, X0, top, 0, 0);
                else s.Place(this, X0 - 2, top, Span + 6, Px * 1.6f + (lines.Count - 1) * LineStep);
                var full = Text ?? "";
                bool cut = lines.Count > 0 && lines[lines.Count - 1].EndsWith("…") && !Content.EndsWith("…");
                Tips.SetToolTip(this, cut ? full : null);
            }
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Refit(); }
        protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); Invalidate(); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Art.Begin(this, g);
            var lines = Lines();
            for (int i = 0; i < lines.Count; i++)
                if (RightAligned) Art.TextRight(g, lines[i], _font, ForeColor, X0 + Span, Baseline + i * LineStep);
                else Art.Text(g, lines[i], _font, ForeColor, X0, Baseline + i * LineStep);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) WindowDrag.Start(FindForm());
        }
    }

    /// <summary>
    /// Base de los botones: siguen siendo Button (responden a BN_CLICKED y al teclado); se pintan sobre el pergamino.
    /// Ningún cambio de estado es brusco: se pinta con Lit (ratón encima o foco), Press (pulsado) y On (seleccionado),
    /// que van de 0 a 1 con un fundido.
    /// </summary>
    internal abstract class InkButton : Button
    {
        private const float HoverSeconds = .2f, PressSeconds = .1f, SelectSeconds = .24f;
        protected bool Hover, Pressed;
        private readonly Timer _fade = new Timer { Interval = 15 };
        private readonly Stopwatch _fadeClock = new Stopwatch();
        private float _lit, _press, _on;

        protected float Lit => Ease(_lit);
        protected float Press => Ease(_press);
        protected float On => Ease(_on);
        protected virtual bool Selected => false;

        protected InkButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            UseMnemonic = false;
            _fade.Tick += (s, e) =>
            {
                float dt = Math.Min(.05f, (float)_fadeClock.Elapsed.TotalSeconds);
                _fadeClock.Restart();
                float lit = (Hover || (Focused && ShowKeyboardCues)) && Enabled ? 1 : 0;
                float press = Pressed && Enabled ? 1 : 0, on = Selected ? 1 : 0;
                _lit = Toward(_lit, lit, dt / HoverSeconds);
                _press = Toward(_press, press, dt / PressSeconds);
                _on = Toward(_on, on, dt / SelectSeconds);
                if (_lit == lit && _press == press && _on == on) _fade.Stop();
                Invalidate();
            };
        }

        private static float Toward(float v, float goal, float step) => goal > v ? Math.Min(goal, v + step) : Math.Max(goal, v - step);
        private static float Ease(float t) => t * t * (3 - 2 * t);

        protected static Color Mix(Color a, Color b, float t) => Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

        protected void Animate()
        {
            if (IsHandleCreated && Visible)
            {
                if (!_fade.Enabled) { _fadeClock.Restart(); _fade.Start(); }
            }
            else _on = Selected ? 1 : 0;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Pressed = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Pressed = true; Animate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Animate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Animate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Animate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Animate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnVisibleChanged(EventArgs e)
        {
            Hover = Pressed = false;
            _fade.Stop();
            _lit = _press = 0;
            _on = Selected ? 1 : 0;
            base.OnVisibleChanged(e);
        }
        protected override bool ShowFocusCues => false;
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Art.Begin(this, g);
            Draw(g, Focused && ShowKeyboardCues);
        }

        protected abstract void Draw(Graphics g, bool focus);

        protected override void Dispose(bool disposing)
        {
            if (disposing) _fade.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Botón sobre una pincelada. X0, Y0: esquina de la pincelada en coordenadas de diseño.</summary>
    internal sealed class StrokeButton : InkButton
    {
        public string Stroke { get; set; }
        public float X0 { get; set; }
        public float Y0 { get; set; }
        /// <summary>Lo que se pinta, si no coincide con Text.</summary>
        public string Shown { get; set; }
        public Action<Graphics, StrokeButton, string> Label { get; set; }

        protected override void Draw(Graphics g, bool focus)
        {
            g.TranslateTransform(Press * .6f, Press);
            Art.Image(g, Stroke, X0, Y0, Enabled ? 1f : .45f, .06f * Lit * (1 - Press));
            Label(g, this, Shown ?? Text);
        }

        /// <summary>Texto centrado en el cuerpo del trazo, con icono opcional junto a la punta redonda.</summary>
        public static Action<Graphics, StrokeButton, string> Centered(float w, float h, Font font, string icon = null, float side = 0, float dx = 0, float dy = 0, bool heavy = false) => (g, b, text) =>
        {
            float cx = b.X0 + w * .495f + dx, cy = b.Y0 + h * .465f + dy;
            float tw = Art.Width(text, font), asc = Art.Ascent(font);
            float cap = font.Size * .68f;
            Art.Text(g, text, font, Theme.Crema, cx - tw / 2, cy + cap / 2, heavy);
            if (icon != null) Art.Icon(g, icon, b.X0 + w * .135f, cy - side / 2, side, Theme.Crema);
        };

        /// <summary>Texto centrado en (cx, cy) relativos a la pincelada: la parte llena del trazo, sin la cola seca.</summary>
        public static Action<Graphics, StrokeButton, string> At(float cx, float cy, Font font) => (g, b, text) =>
            Art.TextCenter(g, text, font, Theme.Crema, b.X0 + cx, b.Y0 + cy + font.Size * .36f);
    }

    /// <summary>Enlace de texto, con icono opcional. X0 y Baseline en coordenadas de diseño.</summary>
    internal sealed class LinkButton : InkButton
    {
        public float X0 { get; set; }
        public float Baseline { get; set; }
        public float Px { get; set; } = 12.5f;
        public string Glyph { get; set; }
        public string Shown { get; set; }
        public bool RightAligned { get; set; }

        private string Content => Shown ?? Text;
        private float Lead => Glyph == null ? 0 : 21;
        public float ContentWidth => Lead + Art.Width(Content, Theme.Cuerpo(Px));
        private float Left0 => RightAligned ? X0 - ContentWidth : X0;

        public void PlaceIn(Sheet s) => s.Place(this, Left0 - 3, Baseline - Px * 1.25f, ContentWidth + 7, Px * 1.75f);
        public void PlaceIn(Form f) => Bounds = Theme.R(Left0 - 2, Baseline - Px * 1.25f, ContentWidth + 5, Px * 1.75f);

        protected override void Draw(Graphics g, bool focus)
        {
            var c = !Enabled ? Theme.Tinta3 : Mix(Theme.Tinta2, Theme.Rojo, Lit);
            if (Glyph != null) Art.Icon(g, Glyph, Left0, Baseline - 12, 14, c);
            float w = Art.Text(g, Content, Theme.Cuerpo(Px), c, Left0 + Lead, Baseline);
            if (focus) using (var pen = new Pen(c, .8f)) g.DrawLine(pen, Left0 + Lead, Baseline + 2.5f, Left0 + Lead + w, Baseline + 2.5f);
        }
    }

    /// <summary>Botón con un solo icono. El Text se conserva para la ayuda emergente.</summary>
    internal sealed class GlyphButton : InkButton
    {
        private static readonly ToolTip Tips = new ToolTip();
        public string Glyph { get; set; }
        public float X0 { get; set; }
        public float Y0 { get; set; }
        public float Side { get; set; } = 16;
        public Color Ink { get; set; } = Theme.Tinta2;
        public Color? Fill { get; set; }

        protected override void OnTextChanged(EventArgs e) { Tips.SetToolTip(this, Text); AccessibleName = Text; base.OnTextChanged(e); }

        protected override void Draw(Graphics g, bool focus)
        {
            if (Fill.HasValue) using (var b = new SolidBrush(Fill.Value)) g.FillRectangle(b, X0 - 2, Y0 - 2, Side + 4, Side + 4);
            var c = !Enabled ? Theme.Tinta3 : Mix(Ink, Theme.Rojo, Lit);
            Art.Icon(g, Glyph, X0, Y0 + .6f * Press, Side, c);
        }
    }

    /// <summary>Flecha para pasar de un valor a otro. X0, Y0: esquina en coordenadas de diseño.</summary>
    internal sealed class ArrowButton : InkButton
    {
        public float X0 { get; set; }
        public float Y0 { get; set; }
        public int Direction { get; set; }

        protected override void Draw(Graphics g, bool focus)
        {
            var c = !Enabled ? Color.FromArgb(70, Theme.Tinta3) : Mix(Theme.Tinta2, Theme.Rojo, Lit);
            float cx = X0 + 10, cy = Y0 + 10 + .6f * Press, d = 3.2f * Direction;
            using (var pen = new Pen(c, focus ? 2.6f : 1.8f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(cx - d, cy - 5), new PointF(cx + d, cy), new PointF(cx - d, cy + 5) });
        }
    }

    /// <summary>Entrada del menú: la activa va sobre una pincelada de tinta.</summary>
    internal sealed class NavButton : InkButton
    {
        private const float DrawSeconds = .34f, FadeSeconds = .22f;
        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly Stopwatch _clock = new Stopwatch();
        private float _drawn, _ink;

        public string Glyph { get; set; }
        public float Y0 { get; set; }
        private bool _active;
        public bool Active { get => _active; set { if (_active == value) return; _active = value; Animate(); } }
        protected override bool Selected => _active;

        public NavButton()
        {
            _timer.Tick += (s, e) =>
            {
                float dt = Math.Min(.05f, (float)_clock.Elapsed.TotalSeconds);
                _clock.Restart();
                if (Hover)
                {
                    _ink = Math.Min(1, _ink + dt / .12f);
                    _drawn = Math.Min(1, _drawn + dt / DrawSeconds);
                    if (_drawn >= 1 && _ink >= 1) _timer.Stop();
                }
                else
                {
                    _ink = Math.Max(0, _ink - dt / FadeSeconds);
                    if (_ink <= 0) { _drawn = 0; _timer.Stop(); }
                }
                Invalidate();
            };
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (_ink <= .02f) _drawn = 0;
            _clock.Restart();
            _timer.Start();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _clock.Restart();
            _timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void Draw(Graphics g, bool focus)
        {
            float on = On;
            if (focus && !Hover) Art.Image(g, "nav", 106, Y0, .15f * Lit * (1 - on));
            else if (_ink > 0 && on < 1) Art.Stroke(g, "nav", 106, Y0, .15f * _ink * (1 - on), 1 - (1 - _drawn) * (1 - _drawn));
            if (on > 0) Art.Image(g, "nav", 106, Y0, on);
            var c = Mix(Theme.Tinta, Theme.Crema, on);
            Art.Icon(g, Glyph, 130, Y0 + 10, 16, c);
            Art.Text(g, Text, on > .5f ? Theme.Semi(14) : Theme.Cuerpo(14), c, 156, Y0 + 23);
        }
    }

    /// <summary>Pestaña del registro («Todo», «Errores»).</summary>
    internal sealed class TabButton : InkButton
    {
        public float X0 { get; set; }
        public float Y0 { get; set; }
        private bool _active;
        public bool Active { get => _active; set { if (_active == value) return; _active = value; Animate(); } }
        protected override bool Selected => _active;

        protected override void Draw(Graphics g, bool focus)
        {
            float on = On, alpha = on + .09f * Lit * (1 - on);
            if (alpha > 0) Art.Image(g, "pestana", X0, Y0, alpha);
            Art.TextCenter(g, Text, on > .5f ? Theme.Semi(11.5f) : Theme.Cuerpo(11.5f), Mix(Theme.Tinta2, Theme.Crema, on), X0 + 30, Y0 + 16.5f);
        }
    }

    /// <summary>
    /// Interruptor de sol y luna. Encendido: el sol a la derecha de la pincelada. Al apagar, el sol se esconde del final a
    /// la mitad y, a la vez, la luna sale de la mitad al principio. Sigue siendo CheckBox (texto en Text).
    /// </summary>
    internal sealed class SunMoonCheck : CheckBox
    {
        private const float Seconds = .32f;
        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly Stopwatch _clock = new Stopwatch();
        private static Bitmap _sun, _moon;
        private float _t;

        public float X0 { get; set; }
        public float Y0 { get; set; }

        public SunMoonCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            _t = Checked ? 0 : 1;
            _timer.Tick += (s, e) =>
            {
                float dt = Math.Min(.05f, (float)_clock.Elapsed.TotalSeconds);
                _clock.Restart();
                float goal = Checked ? 0 : 1;
                _t = goal > _t ? Math.Min(goal, _t + dt / Seconds) : Math.Max(goal, _t - dt / Seconds);
                if (_t == goal) _timer.Stop();
                Invalidate();
            };
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            var form = FindForm();
            if (IsHandleCreated && form != null && form.Visible && form.WindowState != FormWindowState.Minimized) { _clock.Restart(); _timer.Start(); }
            else _t = Checked ? 0 : 1;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        private static Bitmap Sprite(string name)
        {
            int n = (int)Math.Round(37.8 * Theme.K);
            var b = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Arte." + name + ".png"))
            using (var raw = new Bitmap(s))
            using (var g = Graphics.FromImage(b))
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(raw, new Rectangle(0, 0, n, n), 0, 0, raw.Width, raw.Height, GraphicsUnit.Pixel, ia);
            }
            return b;
        }

        private static float Smooth(float v)
        {
            float x = Math.Max(0, Math.Min(1, v));
            return x * x * (3 - 2 * x);
        }

        private void Body(Graphics g, Bitmap sprite, float cx, float cy, float cloud, bool toTheRight, float opacity)
        {
            if (opacity <= .004f) return;
            int n = sprite.Width;
            using (var masked = (Bitmap)sprite.Clone())
            {
                var data = masked.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                var px = new int[n * n];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
                float left = cx - 18.9f;
                for (int ix = 0; ix < n; ix++)
                {
                    float m = Smooth((left + (ix + .5f) / Theme.K - (cloud - 3)) / 6);
                    if (!toTheRight) m = 1 - m;
                    m *= opacity;
                    for (int iy = 0; iy < n; iy++)
                    {
                        int v = px[iy * n + ix];
                        px[iy * n + ix] = (int)(((uint)v >> 24) * m) << 24 | (v & 0xffffff);
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
                masked.UnlockBits(data);
                g.DrawImage(masked, new RectangleF(X0 + left, Y0 + cy - 18.9f, 37.8f, 37.8f));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Art.Begin(this, g);
            if (_sun == null) { _sun = Sprite("sol"); _moon = Sprite("luna"); }
            float p = Smooth(_t);
            Art.Image(g, "nube-dia", X0, Y0);
            if (p > 0) Art.Image(g, "nube-noche", X0, Y0, p);
            Body(g, _sun, 42 - 13 * p, 13 + 2.5f * p, 29, true, 1 - p);
            Body(g, _moon, 33 - 13 * p, 13 + 2.5f * (1 - p), 32, false, p);
            Art.Text(g, Text, Theme.Cuerpo(13), Theme.Tinta, X0 + 69, Y0 + 16.5f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Casilla pequeña con su texto a la izquierda. X1: borde derecho de la casilla, en coordenadas de diseño.</summary>
    internal sealed class InkCheck : CheckBox
    {
        private const float Side = 15;
        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly Stopwatch _clock = new Stopwatch();
        private float _on, _lit;
        private bool _hover;

        public float X1 { get; set; }
        public float Y0 { get; set; }

        public InkCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            TabStop = false;
            _timer.Tick += (s, e) =>
            {
                float dt = Math.Min(.05f, (float)_clock.Elapsed.TotalSeconds);
                _clock.Restart();
                float on = Checked ? 1 : 0, lit = _hover ? 1 : 0;
                _on = on > _on ? Math.Min(on, _on + dt / .22f) : Math.Max(on, _on - dt / .22f);
                _lit = lit > _lit ? Math.Min(lit, _lit + dt / .2f) : Math.Max(lit, _lit - dt / .2f);
                if (_on == on && _lit == lit) _timer.Stop();
                Invalidate();
            };
        }

        public Rectangle Place() => Theme.R(X1 - Side - 7 - Art.Width(Text, Theme.Cuerpo(11.5f)) - 4, Y0 - 5, Side + 7 + Art.Width(Text, Theme.Cuerpo(11.5f)) + 7, Side + 10);

        private void Animate()
        {
            if (IsHandleCreated && Visible)
            {
                if (!_timer.Enabled) { _clock.Restart(); _timer.Start(); }
            }
            else _on = Checked ? 1 : 0;
            Invalidate();
        }

        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Animate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Animate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Animate(); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        private static float Ease(float t) => t * t * (3 - 2 * t);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Art.Begin(this, g);
            float on = Ease(_on), lit = Ease(_lit), x = X1 - Side;
            var ink = Theme.Tinta2;
            var strong = Theme.Tinta;
            var c = Color.FromArgb((int)(ink.R + (strong.R - ink.R) * lit), (int)(ink.G + (strong.G - ink.G) * lit), (int)(ink.B + (strong.B - ink.B) * lit));
            var font = Theme.Cuerpo(11.5f);
            Art.Text(g, Text, font, c, x - 7 - Art.Width(Text, font), Y0 + 11.5f);
            using (var p = Art.Round(x + .6f, Y0 + .6f, Side - 1.2f, Side - 1.2f, 4))
            using (var fill = new SolidBrush(Color.FromArgb((int)(255 * on + 16 * lit * (1 - on)), Theme.Tinta)))
            using (var pen = new Pen(Color.FromArgb((int)(150 + 80 * Math.Max(lit, on)), Theme.Tinta), 1.2f))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
            if (on > .02f) Art.Icon(g, "ok", x + 2.5f, Y0 + 2.5f, 10, Color.FromArgb((int)(255 * on), Theme.Crema));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Barra de descarga: la pincelada de fuego se va cargando, con el porcentaje dentro. Sigue siendo ProgressBar.
    /// Lo que se ve sigue con suavidad a lo que se le dice, y una descarga que acaba llega siempre al 100 % antes de
    /// dar paso a lo siguiente.
    /// </summary>
    internal sealed class InkProgressBar : ProgressBar
    {
        /// <summary>Parte del ancho de la imagen que tiene tinta; el resto, a la derecha, está vacío.</summary>
        private const float Inked = .867f;
        private const float HoldSeconds = .45f;

        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private float _phase, _shown, _target, _held;
        private bool _measured, _finishing;
        /// <summary>Lo que viene cuando la descarga anterior acabe de llenarse: otra descarga (0..1) o esperar (-1).</summary>
        private float _next;

        public float X0 { get; set; }
        public float Y0 { get; set; }

        public InkProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _timer.Tick += (s, e) =>
            {
                float dt = Math.Min(.05f, (float)_clock.Elapsed.TotalSeconds);
                _clock.Restart();
                if (Advance(dt)) Invalidate();
            };
        }

        /// <summary>Empieza de cero, sin total conocido.</summary>
        public void Reset()
        {
            _measured = _finishing = false;
            _shown = _target = _phase = 0;
            Style = ProgressBarStyle.Marquee;
            Invalidate();
        }

        /// <summary>Avance de una descarga, de 0 a 1. <paramref name="another"/>: es otra distinta de la anterior.</summary>
        public void Measure(float done, bool another)
        {
            done = Math.Max(0, Math.Min(1, done));
            if (_finishing) { _next = done; return; }
            if (!_measured) { _measured = true; _shown = _target = 0; Style = ProgressBarStyle.Continuous; }
            else if (another) { Finish(done); return; }
            // Los avances llegan de varios hilos y pueden venir desordenados: nunca se vuelve atrás.
            _target = Math.Max(_target, done);
            Value = Minimum + (int)(_target * (Maximum - Minimum));
        }

        /// <summary>Lo que se está haciendo ahora no tiene total.</summary>
        public void Wait()
        {
            if (!_measured) return;
            if (_finishing) { _next = -1; return; }
            Finish(-1);
        }

        private void Finish(float next)
        {
            _finishing = true;
            _next = next;
            _held = 0;
            _target = 1;
            Value = Maximum;
        }

        internal bool Advance(float dt)
        {
            if (!_measured)
            {
                _phase = (_phase + .36f * dt) % 2f;
                return true;
            }
            if (_shown < _target)
            {
                float step = Math.Max((_target - _shown) * (1 - (float)Math.Exp(-9 * dt)), .35f * dt);
                _shown = Math.Min(_target, _shown + step);
                return true;
            }
            if (!_finishing || (_held += dt) < HoldSeconds) return false;
            float next = _next;
            Reset();
            if (next >= 0) Measure(next, false);
            return true;
        }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateTimer(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UpdateTimer(); }
        private void UpdateTimer() { _timer.Enabled = Visible && IsHandleCreated; }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Art.Begin(this, g);
            Art.Image(g, "barra-fondo", X0, Y0);
            if (!_measured)
            {
                // Sin total conocido: la pincelada se pinta y se borra una y otra vez.
                float ph = _phase < 1 ? _phase : 2 - _phase;
                ph = ph * ph * (3 - 2 * ph);
                Art.Image(g, "barra", X0, Y0, .55f, 0, .12f + .88f * ph);
                return;
            }
            float reveal = _shown >= 1 ? 1 : _shown * Inked;
            Art.Image(g, "barra", X0, Y0, 1f, 0, reveal);
            var font = Theme.Semi(14);
            var label = Math.Floor(_shown * 100 + .001) + " %";
            float tx = X0 + 592 * .495f - Art.Width(label, font) / 2, ty = Y0 + 22;
            float edge = X0 + 592 * reveal - 3;
            var saved = g.Save();
            g.SetClip(new RectangleF(edge, Y0 - 10, 1000, 70), CombineMode.Intersect);
            Art.Text(g, label, font, Theme.Tinta, tx, ty);
            g.Restore(saved);
            saved = g.Save();
            g.SetClip(new RectangleF(X0 - 10, Y0 - 10, edge - X0 + 10, 70), CombineMode.Intersect);
            Art.Text(g, label, font, Theme.Crema, tx, ty);
            g.Restore(saved);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Lista pintada sobre el pergamino, con desplazamiento por rueda (registro, mods, jugadores).</summary>
    internal sealed class InkList : Control
    {
        /// <summary>Alto de fila en unidades de diseño.</summary>
        public float Row { get; set; } = 21;
        public int Count { get; private set; }
        public string EmptyText { get; set; } = "";
        /// <summary>(g, índice, x, y, ancho, bajo el ratón) en coordenadas de diseño.</summary>
        public Action<Graphics, int, float, float, float, bool> DrawRow { get; set; }
        public bool Bar { get; set; } = true;
        public float X0 { get; private set; }
        public float Y0 { get; private set; }
        public float W0 { get; private set; }
        public float H0 { get; private set; }
        private float _offset;
        private int _hot = -1;

        // Selección de texto. Sólo existe si se da RowText: el texto entero de cada fila.
        public Func<int, string> RowText { get; set; }
        /// <summary>Dónde cae, desde la izquierda de la lista, el borde izquierdo del carácter n de la fila.</summary>
        public Func<int, int, float> CharX { get; set; }
        /// <summary>Cuántos caracteres de la fila se ven (el resto va en «…»).</summary>
        public Func<int, int> CharsShown { get; set; }
        private int _aRow = -1, _aChar, _bRow, _bChar;
        private bool _selecting;
        private Timer _drag;
        private Point _mouse;

        public bool HasSelection => _aRow >= 0 && (_aRow != _bRow || _aChar != _bChar);

        public void ClearSelection()
        {
            if (_aRow < 0) return;
            _aRow = -1;
            Invalidate();
        }

        public void SelectAll()
        {
            if (RowText == null || Count == 0) return;
            _aRow = 0; _aChar = 0; _bRow = Count - 1; _bChar = RowText(_bRow).Length;
            Invalidate();
        }

        private void Ends(out int r0, out int c0, out int r1, out int c1)
        {
            bool forward = _aRow < _bRow || _aRow == _bRow && _aChar <= _bChar;
            r0 = forward ? _aRow : _bRow; c0 = forward ? _aChar : _bChar;
            r1 = forward ? _bRow : _aRow; c1 = forward ? _bChar : _aChar;
        }

        public string SelectedText
        {
            get
            {
                if (!HasSelection || RowText == null) return "";
                Ends(out int r0, out int c0, out int r1, out int c1);
                var sb = new System.Text.StringBuilder();
                for (int r = r0; r <= r1 && r < Count; r++)
                {
                    var t = RowText(r);
                    int from = r == r0 ? Math.Min(c0, t.Length) : 0, to = r == r1 ? Math.Min(c1, t.Length) : t.Length;
                    if (r > r0) sb.Append("\r\n");
                    sb.Append(t, from, Math.Max(0, to - from));
                }
                return sb.ToString();
            }
        }

        private void At(Point p, out int row, out int ch)
        {
            float x = p.X / Theme.K, y = p.Y / Theme.K + _offset;
            row = (int)Math.Floor(y / Row);
            if (row < 0) { row = 0; ch = 0; return; }
            if (row >= Count) { row = Count - 1; ch = RowText(row).Length; return; }
            int shown = CharsShown(row);
            ch = 0;
            while (ch < shown && (CharX(row, ch) + CharX(row, ch + 1)) / 2 < x) ch++;
            // Llegar al final de una fila recortada es llevársela entera.
            if (ch >= shown) ch = RowText(row).Length;
        }

        private void DragTo(Point p)
        {
            At(p, out _bRow, out _bChar);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (RowText == null || e.Button != MouseButtons.Left) return;
            Focus();
            if (Count == 0 || Bar && MaxOffset > 0 && e.X / Theme.K > W0 - 8) { ClearSelection(); return; }
            _selecting = true;
            _mouse = e.Location;
            At(e.Location, out _aRow, out _aChar);
            _bRow = _aRow; _bChar = _aChar;
            if (_drag == null)
            {
                // Arrastrando por encima o por debajo de la lista, la lista se desplaza sola.
                _drag = new Timer { Interval = 40 };
                _drag.Tick += (s, a) =>
                {
                    float over = _mouse.Y < 0 ? _mouse.Y : Math.Max(0, _mouse.Y - Height);
                    if (over == 0 || !_selecting) return;
                    _offset = Math.Max(0, Math.Min(MaxOffset, _offset + Math.Max(-Row * 2, Math.Min(Row * 2, over * .4f))));
                    DragTo(_mouse);
                };
            }
            _drag.Start();
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _selecting = false;
            _drag?.Stop();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (RowText == null || Count == 0 || e.Button != MouseButtons.Left) return;
            At(e.Location, out int row, out _);
            _aRow = _bRow = row; _aChar = 0; _bChar = RowText(row).Length;
            _selecting = false;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (RowText == null || !e.Control) return;
            if (e.KeyCode == Keys.A) { SelectAll(); e.Handled = e.SuppressKeyPress = true; }
            else if ((e.KeyCode == Keys.C || e.KeyCode == Keys.Insert) && HasSelection)
            {
                try { Clipboard.SetText(SelectedText); } catch (System.Runtime.InteropServices.ExternalException) { }
                e.Handled = e.SuppressKeyPress = true;
            }
        }

        private void PaintSelection(Graphics g)
        {
            if (!HasSelection || RowText == null) return;
            Ends(out int r0, out int c0, out int r1, out int c1);
            using (var b = new SolidBrush(Color.FromArgb(48, Theme.Naranja)))
                for (int r = r0; r <= r1 && r < Count; r++)
                {
                    float y = r * Row - _offset;
                    if (y + Row < 0 || y > H0) continue;
                    int shown = CharsShown(r);
                    float from = CharX(r, r == r0 ? Math.Min(c0, shown) : 0);
                    float to = CharX(r, r == r1 ? Math.Min(c1, shown) : shown);
                    if (r != r1) to += 5;
                    if (to > from) g.FillRectangle(b, X0 + from, Y0 + y + 1.5f, to - from, Row - 3);
                }
        }

        public InkList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void PlaceIn(Sheet s, float x, float y, float w, float h)
        {
            X0 = x; Y0 = y; W0 = w; H0 = h;
            s.Place(this, x, y, w, h);
            _offset = Math.Min(_offset, MaxOffset);
            Invalidate();
        }

        private float MaxOffset => Math.Max(0, Count * Row - H0);

        public void SetCount(int count, bool scrollToEnd = false)
        {
            bool atEnd = _offset >= MaxOffset - 2;
            Count = count;
            if (scrollToEnd && atEnd) _offset = MaxOffset;
            _offset = Math.Max(0, Math.Min(_offset, MaxOffset));
            Invalidate();
        }

        public void ScrollToEnd() { _offset = MaxOffset; Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _offset = Math.Max(0, Math.Min(MaxOffset, _offset - Math.Sign(e.Delta) * Row * 2));
            Hot(e.Y);
            Invalidate();
            base.OnMouseWheel(e);
        }

        private void Hot(int py)
        {
            int i = (int)Math.Floor((py / Theme.K + _offset) / Row);
            if (i < 0 || i >= Count) i = -1;
            if (i == _hot) return;
            _hot = i;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Hot(e.Y);
            if (RowText != null)
            {
                Cursor = Count > 0 && !(Bar && MaxOffset > 0 && e.X / Theme.K > W0 - 8) || _selecting ? Cursors.IBeam : Cursors.Default;
                if (_selecting) { _mouse = e.Location; DragTo(e.Location); }
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseEnter(EventArgs e)
        {
            // La rueda llega al control enfocado: lo enfocamos sólo si no se está escribiendo en otro sitio.
            var form = FindForm();
            if (form != null && !(form.ActiveControl is TextBox)) Focus();
            base.OnMouseEnter(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _drag?.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Art.Begin(this, g);
            if (Count == 0)
            {
                var f = Theme.Cuerpo(12);
                var lines = Art.Wrap(EmptyText, f, W0 - 8, 3);
                for (int i = 0; i < lines.Count; i++) Art.Text(g, lines[i], f, Theme.Tinta2, X0 + 2, Y0 + 17 + i * 18);
                return;
            }
            PaintSelection(g);
            int first = (int)(_offset / Row);
            for (int i = first; i < Count; i++)
            {
                float y = i * Row - _offset;
                if (y > H0) break;
                DrawRow?.Invoke(g, i, X0, Y0 + y, W0, i == _hot);
            }
            if (Bar && MaxOffset > 0)
            {
                float thumb = Math.Max(24, H0 * H0 / (Count * Row));
                float y = Y0 + (H0 - thumb) * _offset / MaxOffset;
                using (var p = Art.Round(X0 + W0 - 4.5f, Y0, 4, H0, 4))
                using (var b = new SolidBrush(Color.FromArgb(22, Theme.Tinta))) g.FillPath(b, p);
                using (var p = Art.Round(X0 + W0 - 4.5f, y, 4, thumb, 4))
                using (var b = new SolidBrush(Color.FromArgb(120, Theme.Tinta))) g.FillPath(b, p);
            }
        }
    }
}
