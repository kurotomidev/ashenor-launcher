using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using JohtoLauncher.Core;

namespace JohtoLauncher.Ui
{
    /// <summary>
    /// Ventana del launcher: un pergamino quemado sin marco. La lógica está en LauncherService.
    /// Los Name de los controles son estables: los usan las pruebas de interfaz.
    /// Las páginas (Inicio, Mods, Ajustes) se apilan y se cambian de orden; nunca se ocultan con Visible=false,
    /// así las pruebas encuentran siempre los controles de «Ajustes».
    /// Las posiciones están en coordenadas de diseño (ver Theme).
    /// </summary>
    public sealed class MainForm : Form
    {
        static MainForm() { Theme.InitDpi(); }

        private readonly LauncherService _service;
        private EdgeWindow _edge;
        /// <summary>true hasta que el pergamino ha salido de sus cenizas.</summary>
        private bool _opening;

        // --- Páginas ---
        private readonly Sheet _home = new Sheet();
        private readonly Sheet _modsPage = new Sheet();
        private readonly Sheet _settingsPage = new Sheet();
        private readonly List<NavButton> _nav = new List<NavButton>();
        private readonly GlyphButton _minimize = new GlyphButton { Text = "Minimizar", Glyph = "min", X0 = 896, Y0 = 84, Side = 17, Ink = Theme.Tinta, TabStop = false };
        private readonly GlyphButton _close = new GlyphButton { Text = "Cerrar", Glyph = "cerrar", X0 = 925, Y0 = 84, Side = 17, Ink = Theme.Tinta, TabStop = false };
        private readonly InkCheck _particles = new InkCheck { Name = "particulas", Text = "Partículas", X1 = 880, Y0 = 85 };

        // --- Inicio (los que tienen Name los usan las pruebas) ---
        private readonly InkLabel _title = new InkLabel { Name = "estadoTitulo", Brush = true, Px = 33, X0 = 340, Baseline = 156, Span = 342, ForeColor = Theme.Tinta };
        private readonly InkLabel _detail = new InkLabel { Name = "estadoDetalle", X0 = 342, Baseline = 183, Span = 336, MaxLines = 3 };
        private readonly InkLabel _message = new InkLabel { Name = "mensaje", X0 = 342, Baseline = 183, Span = 336, MaxLines = 3, ForeColor = Theme.Ok };
        private readonly InkLabel _account = new InkLabel { Name = "cuenta", Px = 11.5f, LineStep = 16, X0 = 342, Span = 576, MaxLines = 2, ForeColor = Theme.Warn };
        private readonly StrokeButton _main = new StrokeButton { Name = "botonPrincipal", Text = "Jugar" };
        private readonly StrokeButton _login = new StrokeButton { Name = "iniciarSesion", Text = "Iniciar sesión con Microsoft", Stroke = "sesion", X0 = 328, Y0 = 232 };
        private readonly LinkButton _prepare = new LinkButton { Name = "preparar", Text = "Solo preparar", Glyph = "recargar" };
        private readonly LinkButton _openFolderHome = new LinkButton { Text = "Abrir carpeta", Glyph = "carpeta" };
        private readonly StrokeButton _cancel = new StrokeButton { Name = "cancelar", Text = "Cancelar", Stroke = "cancelar", X0 = 700, Y0 = 486, Enabled = false };
        private readonly InkProgressBar _progress = new InkProgressBar { Name = "progreso", Maximum = 1000, X0 = 334, Y0 = 244 };
        private readonly InkLabel _progressText = new InkLabel { Name = "progresoTexto", Px = 11.5f, X0 = 342, Baseline = 302, Span = 400 };
        private readonly TabButton _logAll = new TabButton { Text = "Todo", Active = true };
        private readonly TabButton _logErrors = new TabButton { Text = "Errores" };
        private readonly LinkButton _logOpen = new LinkButton { Text = "Abrir registro", Px = 11.5f, X0 = 918, RightAligned = true };
        private readonly LinkButton _logCopy = new LinkButton { Name = "copiarRegistro", Text = "Copiar", Glyph = "copiar", Px = 11.5f, RightAligned = true };
        private readonly System.Windows.Forms.Timer _copiedTimer = new System.Windows.Forms.Timer { Interval = 1600 };
        private readonly InkList _log = new InkList { EmptyText = "Aquí aparecerá lo que va haciendo el launcher." };
        private readonly InkList _playerList = new InkList { Row = 31 };
        private readonly GlyphButton _refresh = new GlyphButton { Text = "Volver a comprobar el servidor", Glyph = "recargar", Y0 = 140, Side = 15 };

        // --- Mods ---
        private readonly InkList _modList = new InkList { Row = 40, EmptyText = "Todavía no hay mods instalados. Pulsa «Jugar» o «Solo preparar» para descargar el pack de Ashenor." };
        private readonly LinkButton _modsFolder = new LinkButton { Text = "Abrir la carpeta", Glyph = "carpeta", X0 = 748, Baseline = 156 };

        // --- Ajustes ---
        private readonly TextBox _address = Field("direccion", 12.5f);
        private readonly InkLabel _addressKind = new InkLabel { Name = "tipoDireccion", Px = 11.5f, X0 = 402, Baseline = 246, Span = 210, RightAligned = true };
        private readonly GlyphButton _copy = new GlyphButton { Name = "copiarDireccion", Text = "Copiar", Glyph = "copiar", X0 = 586, Y0 = 263, Fill = Theme.Campo };
        private readonly StrokeButton _save = new StrokeButton { Name = "guardarDireccion", Text = "Guardar", Stroke = "guardar", X0 = 334, Y0 = 302 };
        private readonly LinkButton _reset = new LinkButton { Name = "usarEsteEquipo", Text = "Restablecer", X0 = 482, Baseline = 325 };
        private readonly InkLabel _serverStatus = new InkLabel { Name = "estadoServidor", Px = 12, X0 = 359, Baseline = 366, Span = 168 };
        private readonly LinkButton _checkServer = new LinkButton { Name = "comprobarServidor", Text = "Comprobar", Px = 12, X0 = 612, Baseline = 366, RightAligned = true };
        private readonly InkLabel _gameDir = new InkLabel { Mono = true, Px = 11.5f, X0 = 648, Baseline = 334, Span = 280, ForeColor = Theme.Tinta };
        private readonly LinkButton _openFolder = new LinkButton { Name = "abrirCarpeta", Text = "Abrir carpeta", Glyph = "carpeta", X0 = 648, Baseline = 366 };
        private readonly SunMoonCheck _join = new SunMoonCheck { Name = "entrarDirecto", Text = "Entrar directamente en Ashenor al pulsar Jugar", X0 = 340, Y0 = 410 };
        private readonly TextBox _manifestUrl = Field("urlManifiesto", 12);
        private readonly StrokeButton _saveUrl = new StrokeButton { Name = "guardarUrl", Text = "Guardar", Stroke = "guardar-corto", X0 = 640, Y0 = 479 };
        private readonly LinkButton _resetUrl = new LinkButton { Name = "restablecerUrl", Text = "Restablecer", X0 = 768, Baseline = 502 };
        private readonly InkLabel _urlStatus = new InkLabel { Name = "estadoUrl", Px = 11.5f, X0 = 342, Baseline = 527, Span = 576 };
        private readonly InkLabel _info = new InkLabel { Name = "info", Px = 11.5f, X0 = 342, Baseline = 546, Span = 576, ForeColor = Theme.Tinta3 };

        // --- Cuenta, en el lateral ---
        private readonly LinkButton _switchAccount = new LinkButton { Name = "cambiarCuenta", Text = "Cambiar", Px = 11.5f, X0 = 162, Baseline = 512 };
        private readonly LinkButton _logout = new LinkButton { Name = "cerrarSesion", Text = "Cerrar sesión", Px = 11.5f, Baseline = 512 };
        private StoredAccount _acc;

        private readonly System.Windows.Forms.Timer _logTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        private readonly System.Windows.Forms.Timer _serverTimer = new System.Windows.Forms.Timer { Interval = 60000 };
        private readonly ToolTip _tips = new ToolTip();
        private List<string[]> _logLines = new List<string[]>();
        private List<string[]> _logShown = new List<string[]>();
        private bool _logOnlyErrors;
        private long _logStamp = -1;
        private List<FileInfo> _mods = new List<FileInfo>();
        private string _modsSummary = "";
        private List<string> _playerRows = new List<string>();
        private int _playersExtra;
        private ServerStatus _status;
        private bool _checking;

        private CancellationTokenSource _work;
        private int _statusSeq;
        private bool _failed;
        private string _stage = "";
        private int _step;
        private string[] _steps = new string[0];
        private float _activityTop = 376;

        private static TextBox Field(string name, float px) => new TextBox
        {
            Name = name, BorderStyle = BorderStyle.None, BackColor = Theme.Campo, ForeColor = Theme.Tinta,
            Font = new Font("Consolas", px * Theme.K, GraphicsUnit.Pixel)
        };

        private bool Busy => _work != null;
        private bool SigningIn => !Busy && !_failed && _service.LoginConfigured && _acc == null;

        public MainForm(LauncherService service)
        {
            _service = service;
            Text = "Ashenor · Launcher";
            ForeColor = Theme.Tinta;
            BackColor = Theme.Papel;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            ResizeRedraw = true;
            MaximizeBox = false;
            ClientSize = Art.Inner.Size;
            Fire.Particles = service.Particles;
            if (Environment.GetEnvironmentVariable("JOHTO_LAUNCHER_MINIMIZED") == "1") WindowState = FormWindowState.Minimized;
            else { _opening = true; Opacity = 0; }
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            BuildLayout();
            Wire();
            ShowAddress();
            ShowManifestUrl();
            ShowAccount();
            ShowLocalState();
            ShowPage(0);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x00020000; // WS_MINIMIZEBOX: minimizar desde la barra de tareas
                return cp;
            }
        }

        // ---------------- Disposición ----------------

        private void BuildLayout()
        {
            foreach (var page in new[] { _settingsPage, _modsPage, _home })
            {
                page.Bounds = Theme.R(318, 112, 616, 451);
                Controls.Add(page);
            }

            string[,] items = { { "inicio", "Inicio" }, { "mods", "Mods" }, { "ajustes", "Ajustes" } };
            for (int i = 0; i < items.GetLength(0); i++)
            {
                var b = new NavButton { Name = "pagina" + items[i, 1], Glyph = items[i, 0], Text = items[i, 1], Y0 = 328 + i * 42, Bounds = Theme.R(104, 328 + i * 42, 210, 38) };
                int page = i;
                b.Click += (s, e) => ShowPage(page);
                _nav.Add(b);
                Controls.Add(b);
            }
            _minimize.Bounds = Theme.R(892, 80, 25, 25);
            _close.Bounds = Theme.R(921, 80, 25, 25);
            _particles.Checked = _service.Particles;
            _particles.Bounds = _particles.Place();
            _tips.SetToolTip(_particles, "Chispas y ceniza volando");
            Controls.AddRange(new Control[] { _minimize, _close, _particles, _switchAccount, _logout });

            BuildHome();
            BuildMods();
            BuildSettings();
        }

        private void BuildHome()
        {
            _home.Painter = PaintHome;
            _main.Label = (g, b, text) => (_failed
                ? StrokeButton.Centered(334, 72, Theme.Pincel(28), "recargar", 21, -10)
                : StrokeButton.Centered(336, 90, Theme.Pincel(41), null, 0, JugarDx, JugarDy, heavy: true))(g, b, text);
            _login.Label = (g, b, text) =>
            {
                var font = Theme.Semi(13);
                float tw = Art.Width(text, font), gx = 328 + 334 * .365f - (25 + tw) / 2;
                Art.Icon(g, "microsoft", gx, 258 - 7.5f, 15, Theme.Crema);
                Art.Text(g, text, font, Theme.Crema, gx + 25, 262.7f);
            };
            _cancel.Label = (g, b, text) =>
            {
                var c = b.Enabled ? Theme.Tinta : Theme.Tinta3;
                Art.Icon(g, "cerrar", 728, 499, 13, c);
                Art.Text(g, text, Theme.Semi(13), c, 750, 511);
            };
            _log.DrawRow = DrawLogRow;
            _log.RowText = i => LogTime(i) + Brand(_logShown[i][1]);
            _log.CharsShown = i => LogTime(i).Length + LogShownText(i).TrimEnd('…').Length;
            _log.CharX = LogCharX;
            _playerList.DrawRow = DrawPlayerRow;
            _home.Controls.AddRange(new Control[] {
                _title, _detail, _message, _account, _main, _login, _prepare, _openFolderHome, _cancel, _progress, _progressText,
                _logAll, _logErrors, _logCopy, _logOpen, _log, _playerList, _refresh });
            _title.Refit();
            _home.Place(_progress, 330, 238, 600, 50);
            _home.Place(_login, 328, 232, 334, 58);
            _home.Place(_cancel, 700, 486, 170, 40);
            _progressText.Refit();
        }

        private void BuildMods()
        {
            _modsPage.Painter = g =>
            {
                Art.Text(g, "Mods", Theme.Pincel(33), Theme.Tinta, 340, 156);
                Art.Text(g, Art.Fit(_modsSummary, Theme.Cuerpo(13), 576), Theme.Cuerpo(13), Theme.Tinta2, 342, 183);
                Art.Rule(g, 342, 203, 576);
            };
            _modList.DrawRow = DrawModRow;
            _modsPage.Controls.AddRange(new Control[] { _modsFolder, _modList });
            _modsFolder.PlaceIn(_modsPage);
            _modList.PlaceIn(_modsPage, 330, 216, 595, 280);
            _modsFolder.Click += (s, e) => Try(() =>
            {
                var dir = Path.Combine(_service.Paths.GameDir, "mods");
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            });
        }

        private void BuildSettings()
        {
            _settingsPage.Painter = PaintSettings;
            _save.Label = StrokeButton.At(57, 16.25f, Theme.Semi(12.5f));
            _saveUrl.Label = StrokeButton.At(50.75f, 16.25f, Theme.Semi(12.5f));
            _settingsPage.Controls.AddRange(new Control[] {
                _addressKind, _address, _copy, _save, _reset, _serverStatus, _checkServer, _gameDir, _openFolder,
                _join, _manifestUrl, _saveUrl, _resetUrl, _urlStatus, _info });
            foreach (var l in new[] { _addressKind, _serverStatus, _gameDir, _urlStatus, _info }) l.Refit();
            foreach (var b in new[] { _reset, _checkServer, _openFolder, _resetUrl }) b.PlaceIn(_settingsPage);
            _settingsPage.Place(_copy, 582, 259, 24, 24);
            _settingsPage.Place(_save, 334, 302, 136, 36);
            _settingsPage.Place(_saveUrl, 640, 479, 118, 36);
            _settingsPage.Place(_join, 336, 404, 79 + Art.Width(_join.Text, Theme.Cuerpo(13)), 41);
            PlaceField(_address, 342, 255, 270 - 30);
            PlaceField(_manifestUrl, 342, 481, 290);
            foreach (var t in new[] { _address, _manifestUrl })
            {
                t.GotFocus += (s, e) => _settingsPage.Invalidate();
                t.LostFocus += (s, e) => _settingsPage.Invalidate();
            }
        }

        private void PlaceField(TextBox t, float x, float y, float w)
        {
            _settingsPage.Place(t, x + 11, y + 8, w - 19, 16);
            t.Top = Theme.Y(y + 16) - _settingsPage.Top - t.Height / 2;
        }

        private void ShowPage(int index)
        {
            var pages = new Control[] { _home, _modsPage, _settingsPage };
            pages[index].BringToFront();
            for (int i = 0; i < _nav.Count; i++) _nav[i].Active = i == index;
            if (index == 1) LoadMods();
        }

        /// <summary>Coloca lo que hay en Inicio según el momento: listo, sin sesión, trabajando o con un fallo.</summary>
        private void LayoutHome()
        {
            bool busy = Busy, signIn = SigningIn, rest = !busy && !signIn;
            bool said = _message.Text.Length > 0;

            _title.Span = busy ? 580 : 342;
            _title.Refit();
            _detail.Span = busy ? 576 : 336;
            _detail.MaxLines = busy ? 1 : 3;
            if (signIn) _title.Shown = "Entra en Ashenor";
            _detail.Shown = signIn ? "Usa la cuenta de Microsoft con la que\ntienes Minecraft: Java Edition."
                          : said && !busy ? "" : null;
            _detail.Refit();
            _message.X0 = 342;
            _message.Baseline = signIn ? 480 : 183;
            _message.Span = signIn ? 576 : 336;
            _message.MaxLines = signIn ? 2 : 3;
            _message.LineStep = signIn ? 17 : 20;
            _message.Px = signIn ? 11.5f : 13;
            _message.Shown = busy ? "" : said ? Brand(_message.Text) : null;
            _message.Refit();

            _progress.Visible = busy;
            _progressText.Visible = busy;
            _cancel.Visible = busy;
            _login.Visible = signIn;
            _main.Visible = rest;
            _prepare.Visible = !busy && !_failed;
            _openFolderHome.Visible = rest;
            _logAll.Visible = _logErrors.Visible = _logCopy.Visible = _logOpen.Visible = rest;
            _account.Visible = !_service.LoginConfigured && !busy;

            float links = 513;
            if (rest)
            {
                var sub = said ? _message : _detail;
                float last = Math.Max(183, sub.LastBaseline);
                float h = _failed ? 72 : 90;
                float top = Math.Max(_failed ? 235 : 209, last + 24);
                _main.Stroke = _failed ? "reintentar" : "jugar";
                _main.X0 = _failed ? 328 : 326;
                _main.Y0 = top;
                _main.Shown = _failed ? "Reintentar" : null;
                _home.Place(_main, _main.X0, top, _failed ? 336 : 338, h + 2);
                _main.Invalidate();
                links = top + h + (_failed ? 33 : 35);
            }
            _prepare.Shown = signIn ? "Solo preparar mientras tanto" : null;
            _prepare.X0 = 344;
            _prepare.Baseline = links;
            _prepare.PlaceIn(_home);
            _openFolderHome.X0 = _failed ? 344 : 344 + _prepare.ContentWidth + 26;
            _openFolderHome.Baseline = links;
            _openFolderHome.PlaceIn(_home);

            _activityTop = Math.Max(376, links + 34);
            if (_account.Visible)
            {
                _account.Baseline = links + 30;
                _account.Refit();
                _activityTop = Math.Max(_activityTop, _account.LastBaseline + 14);
            }

            if (rest)
            {
                float t = Art.Width("Actividad", Theme.Pincel(22));
                _logAll.X0 = 342 + t + 18; _logAll.Y0 = _activityTop + 2;
                _home.Place(_logAll, _logAll.X0, _logAll.Y0, 66, 24);
                _logErrors.X0 = 342 + t + 84; _logErrors.Y0 = _activityTop + 2;
                _home.Place(_logErrors, _logErrors.X0, _logErrors.Y0, 66, 24);
                _logOpen.Baseline = _activityTop + 18.5f;
                _logOpen.PlaceIn(_home);
                PlaceLogCopy();
                float top = _activityTop + 43, height = (float)Math.Floor((530 - top) / _log.Row) * _log.Row;
                _log.Visible = height >= 21;
                _log.Bar = true;
                if (_log.Visible) _log.PlaceIn(_home, 342, top, 584, height);
            }
            else
            {
                _log.Visible = busy;
                _log.Bar = false;
                if (busy) _log.PlaceIn(_home, 612, 387, 312, 88);
            }
            if (_log.Visible) _log.ScrollToEnd();

            float refreshX = 696 + Art.Width("Servidor", Theme.Pincel(25)) + 12;
            _refresh.X0 = refreshX;
            _home.Place(_refresh, refreshX - 3, 137, 21, 21);
            _refresh.Visible = !busy;
            _playerList.Visible = !busy && _status?.Responded == true && _playerList.Count > 0;
            _playerList.PlaceIn(_home, 688, 255, 238, 93);

            _home.Invalidate(true);
        }

        // ---------------- Pintura ----------------

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.DrawImage(Art.Paper, new Rectangle(Point.Empty, ClientSize), new Rectangle(Point.Empty, ClientSize), GraphicsUnit.Pixel);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var saved = g.Save();
            Art.Begin(this, g);
            var name = _acc?.Name;
            Art.Avatar(g, 123, 484, 30, name ?? "?", name != null ? Theme.Sol : Theme.Tinta3);
            var bold = Theme.Semi(13);
            Art.Text(g, Art.Fit(name ?? "Sin sesión", bold, 150), bold, Theme.Tinta, 162, 497);
            if (name == null) Art.Text(g, "Cuenta de Microsoft", Theme.Cuerpo(11.5f), Theme.Tinta2, 162, 512);
            else if (_service.LoginConfigured) Art.Text(g, "·", Theme.Cuerpo(11.5f), Theme.Tinta2, 162 + _switchAccount.ContentWidth + 3.5f, 512);
            g.Restore(saved);
            base.OnPaint(e);
        }

        private void PaintHome(Graphics g)
        {
            if (Busy)
            {
                var bold = Theme.Semi(13);
                Art.Text(g, Art.Fit(_stage, bold, 576), bold, Theme.Tinta, 342, 231);
                for (int i = 0; i < _steps.Length; i++)
                {
                    float y = 342 + i * 31;
                    if (i < _step)
                    {
                        Art.Dot(g, 344, y, 21, Theme.Tinta);
                        Art.Icon(g, "ok", 348, y + 4, 13, Theme.Crema);
                    }
                    else if (i == _step)
                    {
                        Art.Image(g, "paso", 332, y - 6);
                        Art.Dot(g, 344, y, 21, Theme.Sol);
                    }
                    else
                        using (var pen = new Pen(Theme.Tinta3, 1.3f)) g.DrawEllipse(pen, 345, y + 1, 19, 19);
                    Art.Text(g, _steps[i], i == _step ? Theme.Semi(12.5f) : Theme.Cuerpo(12.5f), i > _step ? Theme.Tinta3 : Theme.Tinta, 377, y + 16);
                }
                Art.Text(g, "Actividad", Theme.Pincel(22), Theme.Tinta, 612, 362);
                Art.Rule(g, 612, 376, 306);
                return;
            }

            if (SigningIn)
            {
                string[] steps = { "Se abre tu navegador", "Entras con tu cuenta", "Vuelves aquí y pulsas Jugar" };
                for (int i = 0; i < 3; i++)
                {
                    float y = 318 + i * 34;
                    Art.Dot(g, 344, y, 24, i == 0 ? Theme.Sol : Theme.Naranja);
                    Art.TextCenter(g, (i + 1).ToString(), Theme.Pincel(16), Theme.Crema, 356, y + 18);
                    Art.Text(g, steps[i], Theme.Cuerpo(13), Theme.Tinta, 380, y + 17);
                }
                Art.Rule(g, 342, 450, 576);
                if (_message.Text.Length == 0)
                    Art.Text(g, "Tu contraseña no pasa por el launcher. La sesión se guarda cifrada en este equipo.", Theme.Cuerpo(11.5f), Theme.Tinta2, 342, 480);
            }
            else
            {
                Art.Text(g, "Actividad", Theme.Pincel(22), Theme.Tinta, 342, _activityTop + 20);
                Art.Rule(g, 342, _activityTop + 34, 576);
                Art.Text(g, $"v{LauncherService.Version} · Fabric 1.21.1", Theme.Cuerpo(11.5f), Theme.Tinta3, 342, 548);
            }
            PaintServer(g);
        }

        private void PaintServer(Graphics g)
        {
            const float x = 696, right = 912;
            Art.Text(g, "Servidor", Theme.Pincel(25), Theme.Tinta, x, 156);
            Art.Rule(g, x, 170, 172);
            bool ok = _status?.Responded == true;
            Art.Dot(g, x + 1, 187, 8, _status == null || _checking && !ok ? Theme.Tinta3 : ok ? Theme.Verde : Theme.Ocre);
            var head = ok ? "En línea" : _status == null || _checking ? "Consultando…" : "Sin respuesta";
            Art.Text(g, head, Theme.Semi(12.5f), Theme.Tinta, x + 17, 195);
            if (ok) Art.TextRight(g, _status.LatencyMs + " ms", Theme.Cuerpo(11.5f), Theme.Tinta2, right, 195);
            var small = Theme.Cuerpo(12);
            Art.Text(g, "Jugando ahora", small, Theme.Tinta2, x, 225);
            Art.Image(g, "aforo-fondo", x - 3, 232);
            if (ok)
            {
                var rest = " / " + _status.Max;
                Art.TextRight(g, rest, small, Theme.Tinta2, right, 225);
                Art.TextRight(g, _status.Online.ToString(), Theme.Semi(16), Theme.Rojo, right - Art.Width(rest, small), 225);
                if (_status.Max > 0 && _status.Online > 0)
                    Art.Image(g, "aforo", x - 3, 232, 1f, 0, Math.Max(.07f, Math.Min(1f, (float)_status.Online / _status.Max)));
                if (_playerList.Count == 0)
                {
                    var lines = Art.Wrap(_playerList.EmptyText, small, 216, 3);
                    for (int i = 0; i < lines.Count; i++) Art.Text(g, lines[i], small, Theme.Tinta2, x, 275 + i * 18);
                }
            }
            else
            {
                Art.TextRight(g, "–", Theme.Semi(14), Theme.Tinta3, right, 225);
                if (_status != null && !_checking)
                {
                    Art.Text(g, "Se volverá a comprobar", small, Theme.Tinta2, x, 275);
                    Art.Text(g, "dentro de un minuto.", small, Theme.Tinta2, x, 293);
                }
            }
        }

        private void PaintSettings(Graphics g)
        {
            const float x = 342, x2 = 648;
            var label = Theme.Cuerpo(11.5f);
            Art.Text(g, "Ajustes", Theme.Pincel(33), Theme.Tinta, 340, 156);
            Art.Text(g, "Servidor", Theme.Pincel(23), Theme.Tinta, x, 215);
            Art.Text(g, "Dirección", label, Theme.Tinta2, x, 246);
            PaintField(g, _address, x, 255, 270);
            Art.Dot(g, x + 1, 357, 8, _checking || _status == null ? Theme.Tinta3 : _status.Responded ? Theme.Verde : Theme.Ocre);

            Art.Text(g, "Juego", Theme.Pincel(23), Theme.Tinta, x2, 215);
            Art.Text(g, "Memoria para Minecraft", label, Theme.Tinta2, x2, 246);
            var big = Theme.Semi(15.5f);
            float t = Art.Text(g, (_service.MemoryMb / 1024.0).ToString("0.#"), big, Theme.Rojo, x2, 277) + 2.5f;
            t += Art.Text(g, "GB", big, Theme.Rojo, x2 + t, 277);
            Art.Text(g, "ajustada a tu PC", label, Theme.Tinta2, x2 + t + 5, 277);
            Art.Text(g, "Carpeta del juego", label, Theme.Tinta2, x2, 313);

            Art.Rule(g, x, 392, 576);
            Art.Text(g, "Origen del pack (lo indica el administrador)", label, Theme.Tinta2, x, 472);
            PaintField(g, _manifestUrl, x, 481, 290);
        }

        /// <summary>Lo que se corre «Jugar» para quedar en medio de la pincelada, que tiene la cola seca a la derecha.</summary>
        private const float JugarDx = -25, JugarDy = -5;

        private static void PaintField(Graphics g, TextBox t, float x, float y, float w)
        {
            using (var p = Art.Round(x, y, w, 32, 8))
            using (var fill = new SolidBrush(Theme.Campo))
            using (var pen = new Pen(Color.FromArgb(t.Focused ? 150 : 70, Theme.Tinta)))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
        }

        // ---------------- La ventana y su borde ----------------

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_opening) { SyncEdge(); return; }
            _opening = false;
            try
            {
                _edge = new EdgeWindow(this);
                using (var content = Snapshot()) _edge.BeginIntro(content, () => Opacity = 1);
                _edge.Run();
            }
            catch (Exception ex)
            {
                // Sin animación antes que sin ventana.
                _service.Log("No se ha podido animar la apertura: " + ex);
                Opacity = 1;
                SyncEdge();
            }
        }

        /// <summary>Foto de la ventana con la página que está delante.</summary>
        private Bitmap Snapshot()
        {
            var pages = new Control[] { _home, _modsPage, _settingsPage };
            var front = pages.OrderBy(p => Controls.GetChildIndex(p)).First();
            // DrawToBitmap pinta los hermanos en el orden contrario: se apartan las páginas de detrás.
            foreach (var p in pages) if (p != front) p.Visible = false;
            try
            {
                var b = new Bitmap(ClientSize.Width, ClientSize.Height);
                DrawToBitmap(b, new Rectangle(Point.Empty, ClientSize));
                return b;
            }
            finally
            {
                foreach (var p in pages) p.Visible = true;
                front.BringToFront();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncEdge();
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            if (_edge != null && _edge.Visible && WindowState == FormWindowState.Normal) _edge.Location = EdgeWindow.For(Location);
        }

        private void SyncEdge()
        {
            if (!IsHandleCreated) return;
            if (WindowState == FormWindowState.Minimized) { _edge?.Rest(); return; }
            if (!Visible || _opening || WindowState != FormWindowState.Normal) return;
            if (_edge == null || _edge.IsDisposed) _edge = new EdgeWindow(this);
            _edge.Run();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) WindowDrag.Start(this);
        }

        // ---------------- Eventos ----------------

        private void Wire()
        {
            Load += (s, e) => { ActiveControl = _main.Visible ? (Control)_main : _login; _ = CheckServerAsync(); ReadLog(); };
            FormClosing += (s, e) => _work?.Cancel();
            _minimize.Click += (s, e) => WindowState = FormWindowState.Minimized;
            _close.Click += (s, e) => Close();
            _main.Click += async (s, e) => await RunAsync(play: true);
            _prepare.Click += async (s, e) => await RunAsync(play: false);
            _cancel.Click += (s, e) => { _work?.Cancel(); _cancel.Enabled = false; _progressText.Text = "Cancelando…"; };
            _openFolder.Click += (s, e) => OpenGameFolder();
            _openFolderHome.Click += (s, e) => OpenGameFolder();
            _login.Click += async (s, e) => await LoginAsync();
            _switchAccount.Click += async (s, e) => await LoginAsync();
            _logout.Click += (s, e) => { _service.Logout(); ShowAccount(); ShowLocalState(); Info("Sesión cerrada en este equipo."); };
            _refresh.Click += async (s, e) => await CheckServerAsync();

            _copy.Click += (s, e) => Try(() =>
            {
                Clipboard.SetText(_service.ServerAddressText);
                _addressKind.ForeColor = Theme.Tinta;
                _addressKind.Text = $"({LauncherService.AddressLabel(_service.ServerAddressText)}) · copiada";
            });
            _save.Click += (s, e) => SaveAddress();
            _address.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAddress(); } };
            _address.TextChanged += (s, e) =>
            {
                if (ServerAddress.Normalize(_address.Text) != _service.ServerAddressText) { _addressKind.ForeColor = Theme.Tinta3; _addressKind.Text = "sin guardar"; }
                else ShowAddressKind();
            };
            _reset.Click += (s, e) => { _service.ResetServerAddress(); ShowAddress(); _ = CheckServerAsync(); };
            _join.CheckedChanged += (s, e) => { if (_join.Checked != _service.JoinDirectly) _service.JoinDirectly = _join.Checked; };
            _checkServer.Click += async (s, e) => await CheckServerAsync();

            _saveUrl.Click += (s, e) => SaveManifestUrl();
            _manifestUrl.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveManifestUrl(); } };
            _manifestUrl.TextChanged += (s, e) =>
            {
                if (_manifestUrl.Text.Trim() != _service.ManifestUrlText) { _urlStatus.ForeColor = Theme.Tinta3; _urlStatus.Text = "sin guardar"; }
            };
            _resetUrl.Click += (s, e) => { _service.ResetManifestUrl(); ShowManifestUrl(); };

            _particles.CheckedChanged += (s, e) =>
            {
                Fire.Particles = _particles.Checked;
                Try(() => _service.Particles = _particles.Checked);
            };
            _logCopy.Click += (s, e) => CopyLog();
            _copiedTimer.Tick += (s, e) => { _copiedTimer.Stop(); _logCopy.Shown = null; PlaceLogCopy(); };
            _logAll.Click += (s, e) => SetLogFilter(false);
            _logErrors.Click += (s, e) => SetLogFilter(true);
            _logOpen.Click += (s, e) => Try(() => { if (File.Exists(_service.LogFile)) Process.Start(new ProcessStartInfo(_service.LogFile) { UseShellExecute = true }); });
            _logTimer.Tick += (s, e) => ReadLog();
            _logTimer.Start();
            _serverTimer.Tick += (s, e) => { if (WindowState != FormWindowState.Minimized && _checkServer.Enabled) _ = CheckServerAsync(); };
            _serverTimer.Start();
        }

        private void OpenGameFolder() => Try(() =>
        {
            Directory.CreateDirectory(_service.Paths.GameDir);
            Process.Start(new ProcessStartInfo(_service.Paths.GameDir) { UseShellExecute = true });
        });

        // ---------------- Estado ----------------

        /// <summary>Text es el estado; <paramref name="shown"/>, el titular que se pinta.</summary>
        private void Title(string text, string shown = null, bool bad = false)
        {
            _title.ForeColor = bad ? Theme.Bad : Theme.Tinta;
            _title.Text = text;
            _title.Shown = shown;
        }

        /// <summary>Los textos que llegan de la lógica hablan de «Johto»; en pantalla, el servidor se llama Ashenor.</summary>
        private static string Brand(string s) => s?.Replace("de Johto", "de Ashenor").Replace("Johto está", "Ashenor está").Replace("«Johto»", "«Ashenor»");

        private void ShowLocalState()
        {
            _failed = false;
            var release = _service.InstalledRelease;
            var complete = _service.Sync.VerifyInstalled(out var problem);
            if (complete)
            {
                Title("Johto está instalado", _acc != null ? $"Bienvenido, {_acc.Name}" : "Bienvenido a Ashenor");
                _detail.Text = "Ashenor está listo para jugar.";
            }
            else if (release != null || _service.Sync.Interrupted)
            {
                Title("Falta completar la instalación", "Casi listo");
                _detail.Text = Brand(problem) + " Pulsa «Jugar» para terminarla.";
            }
            else
            {
                Title("Primera vez en este equipo", "Bienvenido a Ashenor");
                _detail.Text = "Pulsa «Jugar»: se descarga todo (alrededor de 1 GB la primera vez) y se abre el juego.";
            }
            var shortRelease = release == null ? "sin instalar" : release.Substring(0, Math.Min(8, release.Length));
            _info.Text = $"Versión {LauncherService.Version} · Pack instalado: {shortRelease}\nCarpeta del juego: {_service.Paths.GameDir}\nMinecraft y Java: {_service.Paths.MinecraftDir}";
            _info.Shown = $"v{LauncherService.Version} · pack {shortRelease}";
            _tips.SetToolTip(_info, _info.Text);
            var dir = _service.Paths.GameDir;
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _gameDir.Text = dir;
            _gameDir.Shown = dir.StartsWith(roaming + "\\", StringComparison.OrdinalIgnoreCase) ? "%APPDATA%" + dir.Substring(roaming.Length) : null;
            _tips.SetToolTip(_gameDir, dir);
            AccessibleDescription = complete ? "instalado" : release != null ? "incompleto" : "nuevo";
            LayoutHome();
            _settingsPage.Invalidate();
        }

        private void ShowAccount()
        {
            _acc = _service.Account;
            bool configured = _service.LoginConfigured;
            _account.Text = configured
                ? (_acc != null ? $"Jugador: {_acc.Name} (sesión guardada de forma protegida en este equipo)" : "Sin iniciar sesión.")
                : "Inicio de sesión bloqueado: falta el identificador de aplicación de Azure registrado para Ashenor "
                + "(MicrosoftClientId en «Johto Launcher.exe.config»). Pídeselo al administrador.";
            _switchAccount.Visible = configured && _acc != null;
            _switchAccount.PlaceIn(this);
            _logout.Visible = _acc != null;
            _logout.X0 = configured ? 162 + _switchAccount.ContentWidth + 11 : 162;
            _logout.PlaceIn(this);
            Invalidate();
            LayoutHome();
        }

        private void SetBusy(bool busy)
        {
            _main.Enabled = _prepare.Enabled = _login.Enabled = _switchAccount.Enabled = _logout.Enabled = _saveUrl.Enabled = _resetUrl.Enabled = !busy;
            _cancel.Enabled = busy;
            if (busy) { _progress.Reset(); _progressText.Text = ""; _stage = ""; _step = 0; }
            LayoutHome();
        }

        private void OnProgress(LauncherProgress p)
        {
            if (!Busy) return;
            var stage = Brand(p.Stage ?? "");
            int paren = stage.IndexOf(" (", StringComparison.Ordinal);
            if (paren > 0 && stage.Contains("archivos")) stage = stage.Substring(0, paren);
            stage = stage.TrimEnd('…', '.');
            bool another = stage != _stage;
            if (another)
            {
                _stage = stage;
                int step = stage.IndexOf("pack", StringComparison.OrdinalIgnoreCase) >= 0 ? 0
                         : stage.StartsWith("Ashenor está listo", StringComparison.Ordinal) ? 2
                         : stage.IndexOf("cuenta", StringComparison.OrdinalIgnoreCase) >= 0 ? 2
                         : stage.StartsWith("Abriendo", StringComparison.Ordinal) ? 3 : 1;
                _step = Math.Max(_step, step);
                _home.Invalidate();
            }
            if (p.Total > 0)
            {
                _progress.Measure((float)((double)p.Done / p.Total), another);
                _progressText.Text = p.Total >= 1048576 ? $"{Mb(p.Done)} de {Mb(p.Total)}" : "";
            }
            else
            {
                _progress.Wait();
                _progressText.Text = "";
            }
            _progress.Invalidate();
        }

        private static string Mb(long bytes) => (bytes / 1048576.0).ToString("0.0") + " MB";

        private async Task RunAsync(bool play)
        {
            if (_work != null) return;
            _work = new CancellationTokenSource();
            _failed = false;
            _message.Text = "";
            _steps = play
                ? new[] { "Pack de Ashenor", "Minecraft, Fabric y Java", "Tu cuenta", "Abrir el juego" }
                : new[] { "Pack de Ashenor", "Minecraft, Fabric y Java" };
            Title("Preparando Ashenor");
            _detail.Text = play ? "En cuanto termine, se abre el juego." : "Se descarga lo que falte. El juego no se abrirá.";
            SetBusy(true);
            var progress = new Progress<LauncherProgress>(OnProgress);
            Action after = null;
            try
            {
                if (!play)
                {
                    var prep = await Task.Run(() => _service.PrepareAsync(progress, _work.Token));
                    after = () =>
                    {
                        Title("Johto está preparado", "Todo preparado");
                        Info(Summary(prep) + (prep.OfflineWarning != null ? "\n" + prep.OfflineWarning : ""));
                    };
                    return;
                }
                var r = await Task.Run(() => _service.PlayAsync(progress, _work.Token));
                if (r.LoginBlocked != null)
                {
                    after = () =>
                    {
                        Title("Preparado, pero falta el inicio de sesión", "Falta iniciar sesión");
                        Warning($"Bloqueado en: {r.LoginBlocked.Stage}. {r.LoginBlocked.Message}");
                    };
                    return;
                }
                if (!r.Started) { after = () => Info(r.Message); return; }
                after = () =>
                {
                    Title("Minecraft en marcha");
                    Info(r.Message);
                    _ = WatchGameAsync(r.Process);
                };
            }
            catch (OperationCanceledException)
            {
                after = () => Warning("Cancelado. Lo ya instalado no se ha modificado; pulsa de nuevo para continuar.");
            }
            catch (Exception ex)
            {
                _service.Log("Error: " + ex);
                after = () =>
                {
                    _failed = true;
                    Error(ex.Message + "\nPulsa «Reintentar» para volver a intentarlo. Registro: " + _service.LogFile);
                    Title("No se ha podido completar", "Algo ha fallado", bad: true);
                };
            }
            finally
            {
                _work.Dispose();
                _work = null;
                SetBusy(false);
                ShowAccount();
                ShowLocalState();
                after?.Invoke();
                LayoutHome();
                ReadLog();
                LoadMods();
            }
        }

        private static string Summary(PrepareResult p)
        {
            var parts = new List<string>();
            if (p.Sync != null && p.Sync.Changed)
            {
                parts.Add($"Pack actualizado: {p.Sync.Downloaded} archivos descargados.");
                if (p.Sync.Removed.Count + p.Sync.Retired.Count > 0) parts.Add("Retirados: " + string.Join(", ", p.Sync.Removed.Concat(p.Sync.Retired)) + ".");
            }
            else parts.Add("El pack ya estaba al día.");
            parts.Add(p.Plan.DownloadedFiles > 0 ? $"Minecraft: {p.Plan.DownloadedFiles} archivos descargados." : "Minecraft, Fabric y Java ya estaban instalados.");
            return string.Join(" ", parts);
        }

        private async Task WatchGameAsync(Process p)
        {
            WindowState = FormWindowState.Minimized;
            var early = await LauncherService.WatchStartAsync(p, _service.Paths.GameDir, TimeSpan.FromSeconds(25));
            if (early != null)
            {
                WindowState = FormWindowState.Normal;
                _failed = true;
                Error(early);
                Title("Minecraft se ha cerrado", "Algo ha fallado", bad: true);
                LayoutHome();
                return;
            }
            await Task.Run(() => p.WaitForExit());
            ShowLocalState();
            Info("Minecraft se ha cerrado. Pulsa «Jugar» para volver a Ashenor.");
        }

        private async Task LoginAsync()
        {
            if (_work != null) return;
            _work = new CancellationTokenSource();
            _failed = false;
            _message.Text = "";
            _steps = new string[0];
            Title("Iniciando sesión");
            _detail.Text = "Inicia sesión en la ventana del navegador que se ha abierto.";
            SetBusy(true);
            _stage = "Esperando al navegador";
            Action after = null;
            try
            {
                var acc = await Task.Run(() => _service.LoginAsync(_work.Token));
                after = () => Info($"Sesión iniciada como {acc.Name}.");
            }
            catch (AuthException ex) { after = () => Warning($"Bloqueado en: {ex.Stage}. {ex.Message}"); }
            catch (Exception ex) { after = () => Error(ex.Message); }
            finally
            {
                _work.Dispose();
                _work = null;
                SetBusy(false);
                ShowAccount();
                ShowLocalState();
                after?.Invoke();
            }
        }

        // ---------------- Servidor y pack ----------------

        private void ShowAddress()
        {
            _address.Text = _service.ServerAddressText;
            _join.Checked = _service.JoinDirectly;
            ShowAddressKind();
        }

        private void ShowAddressKind()
        {
            _addressKind.ForeColor = Theme.Tinta2;
            _addressKind.Text = "(" + LauncherService.AddressLabel(_service.ServerAddressText) + ")";
        }

        private void SaveAddress()
        {
            if (!_service.TrySetServerAddress(_address.Text, out var error))
            {
                _addressKind.ForeColor = Theme.Bad;
                _addressKind.Text = error;
                return;
            }
            ShowAddress();
            Try(() => InstanceSettings.EnsureServerEntry(_service.Paths.GameDir, _service.ServerAddressText));
            _ = CheckServerAsync();
        }

        private void ShowManifestUrl()
        {
            _manifestUrl.Text = _service.ManifestUrlText;
            _urlStatus.ForeColor = Theme.Tinta2;
            _urlStatus.Text = _service.ManifestUrlText == _service.Defaults.ManifestUrl ? "URL indicada por el administrador." : "URL personalizada (guardada).";
        }

        private void SaveManifestUrl()
        {
            if (!_service.TrySetManifestUrl(_manifestUrl.Text, out var error))
            {
                _urlStatus.ForeColor = Theme.Bad;
                _urlStatus.Text = error;
                return;
            }
            ShowManifestUrl();
            _urlStatus.ForeColor = Theme.Ok;
            _urlStatus.Text = "Guardada. Se usará al pulsar Jugar.";
        }

        private async Task CheckServerAsync()
        {
            var seq = ++_statusSeq;
            var text = _service.ServerAddressText;
            if (!ServerAddress.TryParse(text, out var addr, out _)) return;
            _serverStatus.Text = "Consultando…";
            _tips.SetToolTip(_serverStatus, text);
            _checkServer.Enabled = _refresh.Enabled = false;
            _checking = true;
            _home.Invalidate();
            _settingsPage.Invalidate();
            var playersTask = ServerPlayers.QueryAsync(addr.Host, addr.Port);
            var status = await Task.Run(() => ServerStatusProbe.QueryAsync(addr, 3000));
            var players = status.Responded ? await playersTask : null;
            if (seq != _statusSeq) return;
            _checkServer.Enabled = _refresh.Enabled = true;
            _checking = false;
            _status = status;
            _serverStatus.Text = status.Responded ? $"En línea · {status.LatencyMs} ms" : "Sin respuesta";
            _tips.SetToolTip(_serverStatus, status.Message);
            _playerRows = players?.Names ?? new List<string>();
            _playersExtra = status.Responded ? Math.Max(0, status.Online - _playerRows.Count) : 0;
            _playerList.EmptyText = !status.Responded ? "Sin conexión con el servidor."
                : status.Online == 0 ? "No hay nadie conectado ahora mismo."
                : "El servidor no comparte los nombres de los jugadores.";
            _playerList.SetCount(_playerRows.Count + (_playersExtra > 0 && _playerRows.Count > 0 ? 1 : 0));
            LayoutHome();
            _settingsPage.Invalidate();
        }

        // ---------------- Listas pintadas ----------------

        private void DrawPlayerRow(Graphics g, int i, float x, float y, float w, bool hot)
        {
            if (i >= _playerRows.Count)
            {
                Art.Text(g, $"y {_playersExtra} más", Theme.Cuerpo(12), Theme.Tinta2, x + 39, y + 19);
                return;
            }
            var name = _playerRows[i];
            Art.Image(g, "jugador-" + i % 3, x, y);
            Art.Avatar(g, x + 8, y + 3, 22, name, Theme.Sellos[i % 3]);
            var f = Theme.Cuerpo(12.5f);
            Art.Text(g, Art.Fit(name, f, 184), f, Theme.Tinta, x + 39, y + 19);
        }

        private void LoadMods()
        {
            try
            {
                var dir = new DirectoryInfo(Path.Combine(_service.Paths.GameDir, "mods"));
                _mods = dir.Exists ? dir.GetFiles("*.jar").OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList() : new List<FileInfo>();
            }
            catch (Exception) { _mods = new List<FileInfo>(); }
            long total = _mods.Sum(f => f.Length);
            _modsSummary = _mods.Count == 0 ? "Los mods del pack de Ashenor, tal y como están en este equipo."
                : $"{(_mods.Count == 1 ? "1 mod" : _mods.Count + " mods")} · {total / 1048576.0:0} MB · los instala y actualiza el launcher";
            _modList.SetCount(_mods.Count);
            _modsPage.Invalidate();
        }

        private void DrawModRow(Graphics g, int i, float x, float y, float w, bool hot)
        {
            var f = _mods[i];
            var name = Path.GetFileNameWithoutExtension(f.Name);
            string version = "";
            int cut = name.IndexOfAny("0123456789".ToCharArray());
            while (cut > 0 && cut < name.Length && name[cut - 1] != '-' && name[cut - 1] != '_' && name[cut - 1] != '+') cut = name.IndexOfAny("0123456789".ToCharArray(), cut + 1);
            if (cut > 1) { version = name.Substring(cut); name = name.Substring(0, cut - 1); }
            name = name.Replace('-', ' ').Replace('_', ' ');
            if (name.Length > 0) name = char.ToUpper(name[0]) + name.Substring(1);
            Art.Image(g, "mod", x, y, .075f);
            Art.Avatar(g, x + 18, y + 5, 25, name, Theme.Sellos[i % 3]);
            var bold = Theme.Semi(13);
            var small = Theme.Cuerpo(11.5f);
            Art.Text(g, Art.Fit(name, bold, 160), bold, Theme.Tinta, x + 56, y + 23);
            Art.Text(g, Art.Fit(version, small, 250), small, Theme.Tinta2, x + 226, y + 23);
            Art.TextRight(g, $"{f.Length / 1048576.0:0.0} MB", small, Theme.Tinta2, x + 568, y + 23);
        }

        private void SetLogFilter(bool onlyErrors)
        {
            _logOnlyErrors = onlyErrors;
            _logAll.Active = !onlyErrors;
            _logErrors.Active = onlyErrors;
            _log.ClearSelection();
            ApplyLogFilter();
            _log.ScrollToEnd();
        }

        private static bool IsError(string text) =>
            text.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("fall", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("No se ", StringComparison.Ordinal) >= 0 || text.IndexOf("Bloqueado", StringComparison.Ordinal) >= 0;

        private void ApplyLogFilter()
        {
            _logShown = _logOnlyErrors ? _logLines.Where(l => IsError(l[1])).ToList() : _logLines;
            _log.EmptyText = _logOnlyErrors ? "Sin errores. ¡Todo en orden!" : "Aquí aparecerá lo que va haciendo el launcher.";
            _log.SetCount(_logShown.Count, scrollToEnd: true);
        }

        private void ReadLog()
        {
            try
            {
                var fi = new FileInfo(_service.LogFile);
                long stamp = fi.Exists ? fi.Length ^ fi.LastWriteTimeUtc.Ticks : 0;
                if (stamp == _logStamp) return;
                _logStamp = stamp;
                var lines = new List<string[]>();
                if (fi.Exists)
                    using (var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        const int tail = 96 * 1024;
                        if (fs.Length > tail) fs.Seek(-tail, SeekOrigin.End);
                        using (var reader = new StreamReader(fs, Encoding.UTF8))
                        {
                            if (fs.Position > 0) reader.ReadLine();
                            string line;
                            while ((line = reader.ReadLine()) != null)
                            {
                                if (line.Length == 0) continue;
                                bool stamped = line.Length > 21 && line[4] == '-' && line[13] == ':';
                                if (stamped) lines.Add(new[] { line.Substring(11, 8), line.Substring(21).Trim() });
                            }
                        }
                    }
                var before = _logLines;
                _logLines = lines.Count > 400 ? lines.GetRange(lines.Count - 400, 400) : lines;
                // Lo seleccionado sigue valiendo mientras sólo se añadan líneas al final.
                if (before.Count > _logLines.Count || before.Count > 0 && (before[0][0] != _logLines[0][0] || before[0][1] != _logLines[0][1])) _log.ClearSelection();
                bool first = _logShown.Count == 0;
                ApplyLogFilter();
                if (first || Busy) _log.ScrollToEnd();
            }
            catch (Exception) { }
        }

        private void DrawLogRow(Graphics g, int i, float x, float y, float w, bool hot)
        {
            var l = _logShown[i];
            var f = Theme.Mono(11.5f);
            Art.Text(g, l[0], f, Theme.Tinta3, x + 2, y + 15);
            Art.Text(g, LogShownText(i), f, IsError(l[1]) ? Theme.Rojo : Theme.Tinta2, x + 66, y + 15);
        }

        private string LogTime(int i) => _logShown[i][0] + "  ";

        private string LogShownText(int i) => Art.Fit(Brand(_logShown[i][1]), Theme.Mono(11.5f), _log.W0 - 76);

        private float LogCharX(int i, int n)
        {
            var f = Theme.Mono(11.5f);
            int time = LogTime(i).Length;
            if (n <= 0) return 2;
            if (n < time) return 2 + Art.Width(_logShown[i][0].Substring(0, Math.Min(n, _logShown[i][0].Length)), f);
            var text = LogShownText(i);
            return 66 + Art.Width(text.Substring(0, Math.Min(n - time, text.Length)), f);
        }

        /// <summary>Lo que se lleva «Copiar»: el registro entero, con el detalle de los errores; en «Errores», sólo ésos.</summary>
        private string LogToCopy()
        {
            if (_logOnlyErrors) return string.Join("\r\n", _logShown.Select(l => l[0] + "  " + Brand(l[1])));
            if (!File.Exists(_service.LogFile)) return "";
            using (var fs = new FileStream(_service.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                const int tail = 512 * 1024;
                bool cut = fs.Length > tail;
                if (cut) fs.Seek(-tail, SeekOrigin.End);
                using (var reader = new StreamReader(fs, Encoding.UTF8))
                {
                    if (cut) reader.ReadLine();
                    return reader.ReadToEnd();
                }
            }
        }

        private void CopyLog()
        {
            string said = "Copiado";
            try
            {
                var text = LogToCopy();
                if (string.IsNullOrWhiteSpace(text)) said = "No hay nada";
                else Clipboard.SetText(text);
            }
            catch (Exception) { said = "No se ha podido"; }
            _logCopy.Shown = said;
            PlaceLogCopy();
            _copiedTimer.Stop();
            _copiedTimer.Start();
        }

        private void PlaceLogCopy()
        {
            _logCopy.X0 = 918 - _logOpen.ContentWidth - 18;
            _logCopy.Baseline = _logOpen.Baseline;
            _logCopy.PlaceIn(_home);
            _logCopy.Invalidate();
        }

        // ---------------- Utilidades ----------------

        private void Say(Color color, string text)
        {
            _message.ForeColor = color;
            _message.Text = text;
            LayoutHome();
        }

        private void Info(string text) => Say(Theme.Ok, text);
        private void Warning(string text) => Say(Theme.Warn, text);
        private void Error(string text) => Say(Theme.Bad, text);

        private bool Try(Action action)
        {
            try { action(); return true; }
            catch (Exception ex) { Error(ex.Message); return false; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _logTimer.Dispose(); _serverTimer.Dispose(); _copiedTimer.Dispose(); _tips.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
