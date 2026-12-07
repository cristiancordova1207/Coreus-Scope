// Coreus Crosshair - mira superpuesta (overlay) para juegos.
// Se compila junto a CoreusHWID.cs con /define:XHAIR (reutiliza estilo, animaciones, controles y licencias).
// Ventana de la mira: capa transparente, siempre encima y que ignora el ratón (click-through).
// Pulsar la rueda del ratón (botón central) muestra u oculta la ventana de Coreus.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

#if XHAIR
[assembly: System.Reflection.AssemblyTitle("Coreus Crosshair")]
[assembly: System.Reflection.AssemblyProduct("Coreus Crosshair")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
#endif

namespace Coreus
{
    // =====================================================================
    //  Modelo de mira
    // =====================================================================
    class Xh
    {
        public string Name = "Mira";
        public bool Lines = true, Top = true, Dot, Circle, Rot;
        public int Len = 7, Thick = 2, Gap = 4, DotSize = 2, Radius = 10, Outline = 1, Opacity = 100;
        public Color Col = Color.FromArgb(0, 255, 120);

        public Xh Clone() { return (Xh)MemberwiseClone(); }

        public override string ToString()
        {
            return string.Join("|", new[] { Name.Replace("|", " "), B(Lines), B(Top), B(Dot), B(Circle), B(Rot),
                Len.ToString(), Thick.ToString(), Gap.ToString(), DotSize.ToString(), Radius.ToString(), Outline.ToString(), Opacity.ToString(), Col.ToArgb().ToString() });
        }
        static string B(bool b) { return b ? "1" : "0"; }

        public static Xh Parse(string s)
        {
            try
            {
                var p = s.Split('|'); if (p.Length < 14) return null;
                Func<int, int> I = i => int.Parse(p[i]);
                return new Xh { Name = p[0], Lines = p[1] == "1", Top = p[2] == "1", Dot = p[3] == "1", Circle = p[4] == "1", Rot = p[5] == "1",
                    Len = I(6), Thick = I(7), Gap = I(8), DotSize = I(9), Radius = I(10), Outline = I(11), Opacity = I(12), Col = Color.FromArgb(I(13)) };
            }
            catch { return null; }
        }

        // Tamaño hasta el borde más lejano (para encajar las vistas previas)
        public float Extent { get { return Math.Max(Math.Max(Lines ? Gap + Len : 0, Circle ? Radius + Thick : 0), Dot ? DotSize : 0) + Outline + 2; } }

        static Xh P(string n, Color c, Action<Xh> f) { var x = new Xh { Name = n, Col = c }; f(x); return x; }
        public static readonly Color Green = Color.FromArgb(0, 255, 120), Cyan = Color.FromArgb(0, 230, 255), Red = Color.FromArgb(255, 50, 70),
            Yellow = Color.FromArgb(255, 230, 0), Magenta = Color.FromArgb(255, 60, 220), White = Color.White, Orange = Color.FromArgb(255, 150, 20);

        public static readonly Xh[] Presets =
        {
            P("Clásica", Green, x => { x.Len = 6; x.Gap = 3; }),
            P("Punto rojo", Red, x => { x.Lines = false; x.Dot = true; x.DotSize = 4; }),
            P("Cruz y punto", Cyan, x => { x.Len = 7; x.Gap = 5; x.Dot = true; }),
            P("Anillo", White, x => { x.Lines = false; x.Circle = true; x.Radius = 9; x.Dot = true; }),
            P("Táctica T", Yellow, x => { x.Top = false; x.Len = 8; x.Gap = 4; }),
            P("Equis", Magenta, x => { x.Rot = true; x.Len = 6; x.Gap = 4; }),
            P("Mini", White, x => { x.Len = 3; x.Gap = 2; x.Thick = 1; }),
            P("Francotirador", Red, x => { x.Len = 34; x.Gap = 8; x.Thick = 1; x.Dot = true; }),
            P("Retícula", Green, x => { x.Circle = true; x.Radius = 14; x.Thick = 1; x.Gap = 17; x.Len = 6; }),
            P("Coreus", C.Pink, x => { x.Circle = true; x.Radius = 12; x.Gap = 5; x.Len = 5; x.Dot = true; }),
            P("Neón", Cyan, x => { x.Len = 10; x.Gap = 5; x.Thick = 3; x.Outline = 0; }),
            P("Precisión", Orange, x => { x.Lines = false; x.Circle = true; x.Radius = 4; x.Thick = 1; x.Dot = true; }),
        };
    }

    static class XDraw
    {
        // crisp = píxeles nítidos (overlay a tamaño real); si no, suavizado (vistas previas ampliadas)
        public static void Draw(Graphics g, Xh x, float cx, float cy, float s, bool crisp)
        {
            int a = Math.Max(0, Math.Min(255, x.Opacity * 255 / 100));
            var st = g.Save();
            g.TranslateTransform(cx, cy); g.ScaleTransform(s, s); if (x.Rot) g.RotateTransform(45);
            g.SmoothingMode = crisp && !x.Rot ? SmoothingMode.None : SmoothingMode.AntiAlias;
            float t = x.Thick, h = t / 2f, o = x.Outline;
            var rects = new List<RectangleF>();
            if (x.Lines && x.Len > 0)
            {
                float b = x.Gap + x.Len;
                rects.Add(new RectangleF(x.Gap, -h, x.Len, t));
                rects.Add(new RectangleF(-b, -h, x.Len, t));
                rects.Add(new RectangleF(-h, x.Gap, t, x.Len));
                if (x.Top) rects.Add(new RectangleF(-h, -b, t, x.Len));
            }
            if (x.Dot) { float d = x.DotSize / 2f; rects.Add(new RectangleF(-d, -d, x.DotSize, x.DotSize)); }
            using (var ob = new SolidBrush(Color.FromArgb(a, 0, 0, 0)))
            using (var cb = new SolidBrush(Color.FromArgb(a, x.Col)))
            {
                if (o > 0) foreach (var r in rects) { var rr = r; rr.Inflate(o, o); g.FillRectangle(ob, rr); }
                if (x.Circle)
                {
                    var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
                    var cr = new RectangleF(-x.Radius, -x.Radius, x.Radius * 2, x.Radius * 2);
                    if (o > 0) using (var op = new Pen(ob.Color, t + 2 * o)) g.DrawEllipse(op, cr);
                    using (var cp = new Pen(cb.Color, t)) g.DrawEllipse(cp, cr);
                    g.SmoothingMode = sm;
                }
                foreach (var r in rects) g.FillRectangle(cb, r);
            }
            g.Restore(st);
        }
    }

    // =====================================================================
    //  Ventana de la mira (capa por píxel, siempre encima, ignora el ratón)
    // =====================================================================
    class XOverlay : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT spos, int key, ref BLEND b, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);

        const int S = 256;
        readonly Timer keepTop = new Timer { Interval = 1500 };

        public XOverlay()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Size = new Size(S, S); TopMost = true; Text = "Coreus Crosshair Overlay";
            // ponytail: solo monitor principal; añadir selector de monitor si hace falta
            keepTop.Tick += (s, e) => { if (Visible) SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); };
            keepTop.Start();
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8 | 0x8000000; return cp; } // layered, transparent, toolwindow, topmost, noactivate
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        public void Render(Xh x)
        {
            if (!IsHandleCreated) CreateHandle();
            var sc = Screen.PrimaryScreen.Bounds;
            var pos = new PT { X = sc.X + sc.Width / 2 - S / 2, Y = sc.Y + sc.Height / 2 - S / 2 };
            Location = new Point(pos.X, pos.Y);
            using (var bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    float c = S / 2 + (x.Thick % 2 == 1 ? 0.5f : 0);
                    XDraw.Draw(g, x, c, c, 1, true);
                }
                IntPtr sdc = GetDC(IntPtr.Zero), mdc = CreateCompatibleDC(sdc), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mdc, hb);
                var size = new SZ { W = S, H = S }; var src = new PT();
                var bl = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
                UpdateLayeredWindow(Handle, sdc, ref pos, ref size, mdc, ref src, 0, ref bl, 2);
                SelectObject(mdc, old); DeleteObject(hb); DeleteDC(mdc); ReleaseDC(IntPtr.Zero, sdc);
            }
        }
    }

    // Gancho global del ratón: avisa cuando se pulsa la rueda (botón central) en cualquier sitio
    static class MidHook
    {
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string n);
        static Proc proc; static IntPtr hook;
        public static event Action Pressed;

        public static void Start() { proc = Cb; hook = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0); }
        public static void Stop() { if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        static IntPtr Cb(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0 && (int)w == 0x207 && Pressed != null) Pressed(); // WM_MBUTTONDOWN
            return CallNextHookEx(hook, c, w, l);
        }
    }

    // =====================================================================
    //  Controles nuevos
    // =====================================================================
    // Tarjeta dentro de otra tarjeta (esquinas con el color de la de fuera)
    class InnerCard : Card
    {
        public InnerCard() : base(C.CardHi) { }
        protected override void OnPaintBackground(PaintEventArgs e) { var p = Parent as Card; e.Graphics.Clear(p != null ? p.Fill : C.Bg); }
    }

    class XPreview : Control
    {
        public Xh X; public float MaxScale = 3;
        public XPreview() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent is Card ? ((Card)Parent).Fill : C.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = C.Round(r, 10))
            {
                using (var lb = new LinearGradientBrush(r, Color.FromArgb(44, 52, 70), Color.FromArgb(22, 24, 36), 90f)) g.FillPath(lb, p);
                g.SetClip(p);
                using (var pen = new Pen(Color.FromArgb(14, 255, 255, 255))) // rejilla tenue tipo "escena"
                {
                    for (int x = (Width / 2) % 16; x < Width; x += 16) g.DrawLine(pen, x, 0, x, Height);
                    for (int y = (Height / 2) % 16; y < Height; y += 16) g.DrawLine(pen, 0, y, Width, y);
                }
                g.ResetClip();
            }
            if (X == null) return;
            float s = Math.Min(MaxScale, (Math.Min(Width, Height) / 2f - 8) / X.Extent);
            XDraw.Draw(g, X, Width / 2f, Height / 2f, s, false);
        }
    }

    class Slider : BgControl
    {
        public string Label = ""; public int Min, Max = 10, Value; public string Unit = " px"; public Func<int, string> Fmt;
        public event Action Changed;
        readonly Smooth hov = new Smooth(); bool drag;
        public Slider() { Size = new Size(186, 42); Cursor = Cursors.Hand; }
        float X0 { get { return 8; } } float X1 { get { return Width - 8; } }
        protected override void OnMouseEnter(EventArgs e) { hov.To(1, this); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (!drag) hov.To(0, this); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { drag = true; Set(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) Set(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; if (!ClientRectangle.Contains(e.Location)) hov.To(0, this); base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { SetValue(Value + Math.Sign(e.Delta)); base.OnMouseWheel(e); }
        void Set(int px) { SetValue(Min + (int)Math.Round((px - X0) / (X1 - X0) * (Max - Min))); }
        void SetValue(int v)
        {
            v = Math.Max(Min, Math.Min(Max, v)); if (v == Value) return;
            Value = v; Sfx.Hover(); Invalidate(); if (Changed != null) Changed();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            TextRenderer.DrawText(g, Label, C.F(8.5f), new Point(2, 0), C.Lerp(C.Dim, C.Text, hov.V));
            string v = Fmt != null ? Fmt(Value) : Value + Unit; var vs = TextRenderer.MeasureText(v, C.FS(8.5f));
            TextRenderer.DrawText(g, v, C.FS(8.5f), new Point(Width - vs.Width, 0), C.Text);
            float ty = 29, f = Max > Min ? (Value - Min) / (float)(Max - Min) : 0, kx = X0 + f * (X1 - X0);
            using (var b = new SolidBrush(C.Bg)) using (var p = C.Round(new RectangleF(X0, ty - 3, X1 - X0, 6), 3)) g.FillPath(b, p);
            if (kx > X0 + 1)
                using (var lb = new LinearGradientBrush(new RectangleF(X0, ty - 3, X1 - X0, 6), C.Accent, C.Pink, 0f))
                using (var p = C.Round(new RectangleF(X0, ty - 3, kx - X0, 6), 3)) g.FillPath(lb, p);
            float kr = 7 + hov.V * 1.5f;
            using (var sh = new SolidBrush(Color.FromArgb(80, 0, 0, 0))) g.FillEllipse(sh, kx - kr + 1, ty - kr + 2, kr * 2, kr * 2);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx - kr, ty - kr, kr * 2, kr * 2);
            using (var b = new SolidBrush(C.Lerp(C.Accent, C.Pink, f))) g.FillEllipse(b, kx - 3, ty - 3, 6, 6);
        }
    }

    // Fila de colores; el último botón abre el selector de color de Windows
    class Swatches : BgControl
    {
        public static readonly Color[] Cols = { Xh.Green, Xh.Cyan, Xh.Red, Xh.Yellow, Xh.Magenta, Xh.White, C.Pink, Xh.Orange };
        public Color Value = Xh.Green; public event Action Changed;
        int hover = -1; const int D = 26, G = 10;
        public Swatches() { Size = new Size((Cols.Length + 1) * (D + G), D + 6); Cursor = Cursors.Hand; }
        int At(int x) { int i = x / (D + G); return i >= 0 && i <= Cols.Length && x % (D + G) <= D ? i : -1; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hover) { hover = h; if (h >= 0) Sfx.Hover(); Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = At(e.X); if (i < 0) return;
            if (i < Cols.Length) Value = Cols[i];
            else using (var cd = new ColorDialog { Color = Value, FullOpen = true }) { if (cd.ShowDialog(FindForm()) != DialogResult.OK) return; Value = cd.Color; }
            Sfx.Play("pick", 0.5); Invalidate(); if (Changed != null) Changed();
            base.OnMouseClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            bool custom = !Cols.Any(c => c.ToArgb() == Value.ToArgb());
            for (int i = 0; i <= Cols.Length; i++)
            {
                float x = i * (D + G) + 3, y = 3, grow = i == hover ? 2 : 0;
                var r = new RectangleF(x - grow, y - grow, D - 6 + 2 * grow, D - 6 + 2 * grow);
                bool sel = i < Cols.Length ? Cols[i].ToArgb() == Value.ToArgb() : custom;
                if (i < Cols.Length) using (var b = new SolidBrush(Cols[i])) g.FillEllipse(b, r);
                else
                {
                    using (var b = new SolidBrush(custom ? Value : C.CardHi)) g.FillEllipse(b, r);
                    using (var pen = new Pen(custom ? Color.Black : C.Text, 1.8f)) { float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2; g.DrawLine(pen, cx - 5, cy, cx + 5, cy); g.DrawLine(pen, cx, cy - 5, cx, cy + 5); }
                }
                if (sel) using (var pen = new Pen(Color.White, 2)) g.DrawEllipse(pen, x - 3, y - 3, D, D);
            }
        }
    }

#if XHAIR
    // =====================================================================
    //  Ventana principal
    // =====================================================================
    class XForm : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        const int W = 860, H = 540, PH = 480;
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CoreusCrosshair");
        static readonly string KeyFile = Path.Combine(Dir, "key.txt"), CurFile = Path.Combine(Dir, "current.txt"),
            SavedFile = Path.Combine(Dir, "saved.txt"), SetFile = Path.Combine(Dir, "settings.txt");

        Page header, pLoading, pLogin, pLogging, pLib, pDesign, pSaved, pSettings, current;
        Page[] mainPages; NavBar nav; int navIdx;
        Card keyCard; int keyCardX; TextBox keyBox; CheckMark remember; bool fmt, shaking, busy, loggedIn, closing;
        Lbl loginErr, loggingStep, curName, savedEmpty; ToastCtl toast; Overlay trans; int transId, toastId, winId;
        Toggle hdrToggle, setToggle; Lbl hdrLbl;
        XOverlay xo = new XOverlay(); NotifyIcon tray; bool trayTipShown;

        Xh cur = Xh.Presets[0].Clone(); readonly List<Xh> saved = new List<Xh>();
        bool showXh = true, midOpen = true;
        readonly List<Card> libCards = new List<Card>(); readonly List<Control> savedCtl = new List<Control>();
        XPreview curPrev, dPrev; bool syncing;
        CheckMark dLines, dTop, dDot, dCircle, dRot; Slider sLen, sThick, sGap, sOut, sDot, sRad, sOpa; Swatches sw; TextBox nameBox;

        public XForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Coreus Crosshair"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            BackColor = C.Bg; ClientSize = new Size(W, H); DoubleBuffered = true; Opacity = 0;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            LoadData(); Sfx.On = Ids.Sound;
            header = NewPage(0, 0, W, 60); header.Visible = true; BuildHeader();
            pLoading = NewPage(0, 60, W, PH); BuildLoading();
            pLogin = NewPage(0, 60, W, PH); BuildLogin();
            pLogging = NewPage(0, 60, W, PH); BuildLogging();
            pLib = NewPage(0, 60, W, PH); BuildLibrary();
            pDesign = NewPage(0, 60, W, PH); BuildDesigner();
            pSaved = NewPage(0, 60, W, PH); BuildSaved();
            pSettings = NewPage(0, 60, W, PH); BuildSettings();
            mainPages = new[] { pLib, pDesign, pSaved, pSettings };

            trans = new Overlay { Bounds = new Rectangle(0, 60, W, PH), Visible = false }; Controls.Add(trans);
            toast = new ToastCtl { Location = new Point((W - 320) / 2, H + 10), Visible = false }; Controls.Add(toast);

            BuildTray();
            ShowPage(pLoading, false);
            ResumeLayout(false);

            MidHook.Pressed += () => { if (midOpen) BeginInvoke((Action)ToggleWindow); };
        }

        // ---------- datos ----------
        void LoadData()
        {
            try
            {
                if (File.Exists(CurFile)) { var x = Xh.Parse(File.ReadAllText(CurFile).Trim()); if (x != null) cur = x; }
                if (File.Exists(SavedFile)) foreach (var l in File.ReadAllLines(SavedFile)) { var x = Xh.Parse(l); if (x != null) saved.Add(x); }
                if (File.Exists(SetFile))
                    foreach (var line in File.ReadAllLines(SetFile))
                    {
                        int i = line.IndexOf('='); if (i <= 0) continue;
                        string k = line.Substring(0, i); bool v = line.Substring(i + 1) == "1";
                        if (k == "show") showXh = v; else if (k == "mid") midOpen = v; else if (k == "snow") Ids.Snow = v; else if (k == "sound") Ids.Sound = v;
                    }
            }
            catch { }
        }

        void SaveData()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(CurFile, cur.ToString());
                File.WriteAllLines(SavedFile, saved.Select(x => x.ToString()));
                File.WriteAllLines(SetFile, new[] { "show=" + B(showXh), "mid=" + B(midOpen), "snow=" + B(Ids.Snow), "sound=" + B(Ids.Sound) });
            }
            catch { }
        }
        static string B(bool b) { return b ? "1" : "0"; }

        // ---------- ventana ----------
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Region = new Region(C.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 16));
            Fx.Init(ClientSize);
            Anim.Start();
            Anim.Frame += () =>
            {
                if (!Visible || Opacity <= 0.01) return;
                Fx.Step(ClientSize);
                header.Invalidate(false);
                if (current != null && !trans.Visible) current.Invalidate(false);
                foreach (var c in Fx.Live.ToArray())
                {
                    var live = c as ILive;
                    if (live != null && live.OnBg && c.Visible && c.IsHandleCreated && !(trans.Visible && IsUnderPage(c))) c.Invalidate();
                }
            };
            MidHook.Start();
        }

        bool IsUnderPage(Control c) { for (var x = c; x != null; x = x.Parent) if (x is Page && x != header) return true; return false; }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Sfx.Play("winOpen", 0.45); FadeIn();
            Anim.After(2400, ShowLogin);
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { MidHook.Stop(); tray.Visible = false; base.OnFormClosed(e); }

        void FadeIn() { int id = ++winId; Anim.Tween(260, t => { if (id == winId) Opacity = Anim.OutCubic(t); }); }

        void ShowWindow()
        {
            Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate(); SetForegroundWindow(Handle); FadeIn(); Sfx.Play("open", 0.45);
        }

        void HideWindow()
        {
            int id = ++winId; Sfx.Play("close", 0.45);
            Anim.Tween(200, t => { if (id == winId) Opacity = 1 - t; }, () =>
            {
                if (id != winId) return; Hide();
                if (!trayTipShown && midOpen) { trayTipShown = true; tray.ShowBalloonTip(3000, "Coreus Crosshair sigue activo", "Pulsa la rueda del ratón para volver a abrirlo.", ToolTipIcon.None); }
            });
        }

        void ToggleWindow()
        {
            if (closing) return;
            if (Visible && WindowState != FormWindowState.Minimized && Opacity > 0.5 && ActiveForm == this) HideWindow(); else ShowWindow();
        }

        void Quit()
        {
            if (closing) return; closing = true; Sfx.Play("winClose", 0.5);
            int id = ++winId;
            if (Visible) Anim.Tween(300, t => { if (id == winId) Opacity = 1 - t; }, Close); else Close();
        }

        void BuildTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Abrir Coreus", null, (s, e) => ShowWindow());
            var mi = new ToolStripMenuItem("Mostrar mira") { CheckOnClick = true, Checked = showXh };
            mi.Click += (s, e) => SetShow(mi.Checked);
            menu.Opening += (s, e) => mi.Checked = showXh;
            menu.Items.Add(mi);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Salir", null, (s, e) => Quit());
            tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = "Coreus Crosshair", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
        }

        // ---------- helpers (mismos que Coreus HWID) ----------
        Page NewPage(int x, int y, int w, int h)
        {
            var p = new Page { Location = new Point(x, y), Size = new Size(w, h), Visible = false };
            p.MouseDown += Drag; Controls.Add(p); return p;
        }

        void Drag(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }

        static Color BgOf(Control parent)
        {
            var c = parent as Card; if (c != null) return c.Fill;
            return parent is Page || parent is Form ? C.Bg : parent.BackColor;
        }

        static Lbl L(Control parent, string text, int x, int y, Font font, Color col, int w = 0, int h = 0)
        {
            var l = new Lbl { Text = text, Location = new Point(x, y), Font = font, ForeColor = col, BackColor = BgOf(parent) };
            if (w > 0) { l.AutoSize = false; l.Size = new Size(w, h > 0 ? h : font.Height + 4); l.AutoEllipsis = h == 0; }
            else l.AutoSize = true;
            parent.Controls.Add(l); if (l.OnBg) Fx.Live.Add(l);
            return l;
        }

        static Lbl Center(Control parent, string text, int y, Font font, Color col)
        {
            var l = new Lbl { Text = text, Location = new Point(0, y), Size = new Size(parent.Width, font.Height + 6), Font = font,
                ForeColor = col, BackColor = BgOf(parent), TextAlign = ContentAlignment.MiddleCenter, AutoSize = false };
            parent.Controls.Add(l); if (l.OnBg) Fx.Live.Add(l);
            return l;
        }

        static Card NewCard(Control parent, int x, int y, int w, int h)
        {
            var c = new Card(C.Card) { Location = new Point(x, y), Size = new Size(w, h) };
            parent.Controls.Add(c); return c;
        }

        static RButton Btn(Control parent, string text, int x, int y, int w, int h, bool primary)
        {
            int pad = primary ? 6 : 0;
            var b = new RButton { Text = text, Primary = primary, Pad = pad, Bounds = new Rectangle(x - pad, y - pad, w + 2 * pad, h + 2 * pad), Under = BgOf(parent) };
            if (!primary) { b.Fill = parent is Card ? C.CardHi : C.Card; b.HoverFill = C.CardHi; }
            parent.Controls.Add(b); return b;
        }

        static T Add<T>(Control parent, T c, int x, int y) where T : BgControl
        {
            c.Location = new Point(x, y); c.Under = BgOf(parent); parent.Controls.Add(c); return c;
        }

        static void Clickable(Card c, Action a, Action right = null)
        {
            c.Cursor = Cursors.Hand;
            EventHandler enter = (s, e) => { if (c.Hov.Target < 0.5f) Sfx.Hover(); c.Hov.To(1, c); };
            EventHandler leave = (s, e) => { if (!c.ClientRectangle.Contains(c.PointToClient(Cursor.Position))) c.Hov.To(0, c); };
            MouseEventHandler click = (s, e) =>
            {
                if (e.Button == MouseButtons.Left) { Sfx.Play("click", 0.5); a(); }
                else if (e.Button == MouseButtons.Right && right != null) right();
            };
            c.MouseEnter += enter; c.MouseLeave += leave; c.MouseClick += click;
            foreach (Control ch in c.Controls) { ch.Cursor = Cursors.Hand; ch.MouseEnter += enter; ch.MouseLeave += leave; ch.MouseClick += click; }
        }

        static Bitmap Snap(Control c)
        {
            var b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height));
            try { c.DrawToBitmap(b, new Rectangle(0, 0, c.Width, c.Height)); } catch { }
            return b;
        }

        void ShowPage(Page p, bool animate = true)
        {
            if (p == current) return;
            Action swap = () =>
            {
                foreach (Control c in Controls) { var pg = c as Page; if (pg != null && pg != header) pg.Visible = pg == p; }
                current = p;
            };
            if (animate && current != null && IsHandleCreated && current.Visible && Opacity > 0) Crossfade(swap); else swap();
            toast.BringToFront();
        }

        void Crossfade(Action swap)
        {
            var oldBmp = Snap(current);
            if (trans.Old != null) trans.Old.Dispose();
            if (trans.New != null) trans.New.Dispose();
            trans.Old = oldBmp; trans.New = null; trans.P = 0; trans.Visible = true; trans.BringToFront(); trans.Refresh();
            swap();
            trans.New = Snap(current);
            int id = ++transId;
            Anim.Tween(280, t => { if (id == transId) { trans.P = t; trans.Invalidate(); } },
                () => { if (id == transId) trans.Visible = false; });
        }

        void ShowToast(string msg)
        {
            int id = ++toastId;
            toast.Text = msg; toast.Visible = true; toast.BringToFront(); Sfx.Play("toast", 0.4);
            int x = (ClientSize.Width - toast.Width) / 2, from = ClientSize.Height + 6, to = ClientSize.Height - toast.Height - 14;
            Anim.Tween(420, t => { if (id == toastId) toast.Location = new Point(x, (int)(from + (to - from) * Anim.OutBack(t))); });
            Anim.After(2400, () =>
            {
                if (id != toastId) return;
                Anim.Tween(260, t => { if (id == toastId) toast.Location = new Point(x, (int)(to + (from - to) * Anim.InOut(t))); },
                    () => { if (id == toastId) toast.Visible = false; });
            });
        }

        void Go(int i)
        {
            navIdx = i; nav.Select(i);
            ShowPage(mainPages[i]);
        }

        Toggle SettingRow(Card c, string title, string desc, int y, bool on)
        {
            L(c, title, 16, y, C.FS(9.5f), C.Text);
            L(c, desc, 16, y + 19, C.F(8), C.Dim, c.Width - 100);
            var t = Add(c, new Toggle(), c.Width - 70, y + 4); t.Checked = on; return t;
        }

        // ---------- mira ----------
        void ApplyXh(bool save = true)
        {
            if (loggedIn && showXh) { xo.Render(cur); if (!xo.Visible) xo.Show(); } else if (xo.Visible) xo.Hide();
            if (curPrev != null) { curPrev.X = cur; curPrev.Invalidate(); curName.Text = cur.Name; }
            if (dPrev != null) { dPrev.X = cur; dPrev.Invalidate(); }
            if (save) SaveData();
        }

        void SetShow(bool on)
        {
            showXh = on;
            if (hdrToggle.Checked != on) hdrToggle.Checked = on;
            if (setToggle.Checked != on) setToggle.Checked = on;
            hdrLbl.Text = on ? "Mira activa" : "Mira oculta"; hdrLbl.ForeColor = on ? C.Text : C.Dim;
            ApplyXh();
        }

        void UseXh(Xh x, string msg)
        {
            cur = x.Clone(); SyncDesigner(); ApplyXh(); MarkLib();
            ShowToast(msg);
        }

        void MarkLib()
        {
            string me = cur.ToString().Substring(cur.ToString().IndexOf('|'));
            for (int i = 0; i < libCards.Count; i++)
            {
                string p = Xh.Presets[i].ToString(); bool on = p.Substring(p.IndexOf('|')) == me && Xh.Presets[i].Name == cur.Name;
                libCards[i].FocusColor = C.Pink; libCards[i].Glow.To(on ? 1 : 0, libCards[i]);
            }
        }

        // ---------- Cabecera ----------
        void BuildHeader()
        {
            var logo = Add(header, new LogoBox { Size = new Size(38, 38) }, 16, 11); logo.MouseDown += Drag;
            var t1 = L(header, "Coreus", 58, 14, C.FS(15), C.Text); t1.MouseDown += Drag;
            var t2 = L(header, "Crosshair", 58 + TextRenderer.MeasureText("Coreus", C.FS(15)).Width - 6, 14, C.FS(15), C.Pink); t2.MouseDown += Drag;

            nav = new NavBar(new[] { "Biblioteca", "Diseñador", "Guardadas", "Ajustes" }) { Visible = false };
            Add(header, nav, 268, 12);
            nav.Changed += i => Go(i);

            hdrLbl = L(header, "Mira activa", 632, 20, C.FS(9), C.Text); hdrLbl.Visible = false;
            hdrToggle = Add(header, new Toggle(), 716, 16); hdrToggle.Checked = showXh; hdrToggle.Visible = false;
            hdrToggle.Changed += () => SetShow(hdrToggle.Checked);

            var min = Add(header, new WinBtn(false), W - 76, 15); min.Click += (s, e) => { Sfx.Play("winMin", 0.5); WindowState = FormWindowState.Minimized; };
            var close = Add(header, new WinBtn(true), W - 42, 15); close.Click += (s, e) => { if (loggedIn) HideWindow(); else Quit(); };
        }

        // ---------- Carga y login ----------
        void BuildLoading()
        {
            Add(pLoading, new LogoBox { Size = new Size(180, 180), Pulse = true }, (W - 180) / 2, 40);
            Add(pLoading, new WordLoader { Size = new Size(320, 40), Words = new[] { "miras", "perfiles", "overlay", "ajustes", "miras" } }, (W - 320) / 2, 236);
            Center(pLoading, "Coreus Crosshair", 292, C.FS(20), C.Text);
            Center(pLoading, "v1.0  ·  Test Lab", 332, C.F(9), C.Dim);
        }

        void BuildLogin()
        {
            Add(pLogin, new LogoBox { Size = new Size(110, 110), Pulse = true }, (W - 110) / 2, 14);
            Center(pLogin, "Bienvenido a Coreus Crosshair", 128, C.FS(18), C.Text);
            Center(pLogin, "Introduce tu clave de licencia para continuar", 164, C.F(9.5f), C.Dim);

            keyCardX = (W - 300) / 2; keyCard = NewCard(pLogin, keyCardX, 198, 300, 46);
            keyBox = new TextBox { Location = new Point(16, 13), Width = 270, BorderStyle = BorderStyle.None, BackColor = C.Card,
                ForeColor = C.Text, Font = C.Mono(11.5f), CharacterCasing = CharacterCasing.Upper, MaxLength = 23 };
            keyCard.Controls.Add(keyBox);
            keyBox.HandleCreated += (s, e) => SendMessage(keyBox.Handle, 0x1501, (IntPtr)1, "XXXXX-XXXXX-XXXXX-XXXXX");
            keyBox.Enter += (s, e) => { keyCard.FocusColor = C.Accent; keyCard.Glow.To(1, keyCard); };
            keyBox.Leave += (s, e) => keyCard.Glow.To(0, keyCard);
            keyBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoLogin(); } };
            keyBox.TextChanged += (s, e) =>
            {
                if (fmt) return; fmt = true;
                string raw = Lic.Norm(keyBox.Text); if (raw.Length > 20) raw = raw.Substring(0, 20);
                var parts = new List<string>(); for (int i = 0; i < raw.Length; i += 5) parts.Add(raw.Substring(i, Math.Min(5, raw.Length - i)));
                string f = string.Join("-", parts);
                if (f != keyBox.Text) { keyBox.Text = f; keyBox.SelectionStart = f.Length; }
                fmt = false;
                if (loginErr.Text != "") loginErr.Text = "";
            };

            remember = Add(pLogin, new CheckMark { Text = "Recordar clave", Size = new Size(160, 24) }, keyCardX + 2, 254);
            Btn(pLogin, "Iniciar sesión", keyCardX, 288, 300, 44, true).Click += (s, e) => DoLogin();
            loginErr = Center(pLogin, "", 344, C.FS(9), C.Red);
        }

        void ShowLogin()
        {
            try { if (File.Exists(KeyFile)) { keyBox.Text = File.ReadAllText(KeyFile).Trim(); remember.Checked = true; } } catch { }
            ShowPage(pLogin); keyBox.Focus(); keyBox.SelectionStart = keyBox.Text.Length;
            if (remember.Checked && Lic.Check(keyBox.Text)) Anim.After(350, DoLogin); // "Recordar clave": entra solo
        }

        void DoLogin()
        {
            if (busy) return;
            if (!Lic.Check(keyBox.Text))
            {
                Sfx.Play("error", 0.55); loginErr.Text = keyBox.Text.Trim() == "" ? "Introduce una clave de licencia." : "Clave no válida. Revisa que esté bien escrita.";
                keyCard.FocusColor = C.Red; keyCard.Glow.To(1, keyCard);
                if (!shaking)
                {
                    shaking = true;
                    Anim.Tween(460, t => keyCard.Left = keyCardX + (int)(Math.Sin(t * Math.PI * 6) * 10 * (1 - t)), () => { keyCard.Left = keyCardX; shaking = false; });
                }
                Anim.After(1200, () => { keyCard.FocusColor = C.Accent; if (!keyBox.Focused) keyCard.Glow.To(0, keyCard); });
                keyBox.Focus(); keyBox.SelectAll();
                return;
            }
            loginErr.Text = "";
            try
            {
                Directory.CreateDirectory(Dir);
                if (remember.Checked) File.WriteAllText(KeyFile, keyBox.Text.Trim());
                else if (File.Exists(KeyFile)) File.Delete(KeyFile);
            }
            catch { }
            busy = true;
            Sfx.Play("confirm", 0.6); ShowPage(pLogging);
            string[] steps = { "Verificando licencia…", "Cargando tus miras…", "Preparando overlay…" };
            for (int i = 0; i < steps.Length; i++) { int k = i; Anim.After(k * 550, () => loggingStep.Text = steps[k]); }
            Anim.After(steps.Length * 550, () =>
            {
                busy = false; loggedIn = true;
                foreach (Control c in new Control[] { nav, hdrToggle, hdrLbl }) c.Visible = true;
                nav.Alpha = 0; nav.Select(0, false);
                Anim.Tween(400, t => { nav.Alpha = Anim.OutCubic(t); nav.Invalidate(); });
                navIdx = 0; ShowPage(pLib); SetShow(showXh); MarkLib();
                ShowToast("Pulsa la rueda del ratón para abrir u ocultar");
            });
        }

        void BuildLogging()
        {
            Add(pLogging, new LogoBox { Size = new Size(130, 130), Pulse = true }, (W - 130) / 2, 30);
            Center(pLogging, "Coreus Crosshair", 166, C.FS(20), C.Text);
            Add(pLogging, new Spinner { Size = new Size(46, 46) }, (W - 46) / 2, 220);
            loggingStep = Center(pLogging, "Verificando licencia…", 282, C.F(10), C.Dim);
        }

        void Logout()
        {
            try { if (File.Exists(KeyFile)) File.Delete(KeyFile); } catch { }
            Sfx.Play("back", 0.5); keyBox.Text = ""; remember.Checked = false; loggedIn = false; ApplyXh(false);
            hdrToggle.Visible = false; hdrLbl.Visible = false;
            Anim.Tween(250, t => { nav.Alpha = 1 - t; nav.Invalidate(); }, () => nav.Visible = false);
            ShowPage(pLogin); keyBox.Focus();
        }

        // ---------- Biblioteca ----------
        Card XCard(Control parent, Xh x, int px, int py, int w, int h)
        {
            var c = NewCard(parent, px, py, w, h);
            c.Controls.Add(new XPreview { X = x, Bounds = new Rectangle(8, 8, w - 16, h - 44) });
            L(c, x.Name, 12, h - 31, C.FS(9.5f), C.Text, w - 24);
            return c;
        }

        void BuildLibrary()
        {
            L(pLib, "Biblioteca de miras", 22, 6, C.FS(15), C.Text);
            L(pLib, "Elige una mira y se aplicará al instante en el centro de tu pantalla.", 24, 38, C.F(9), C.Dim);
            const int cw = 140, ch = 120, gap = 12;
            for (int i = 0; i < Xh.Presets.Length; i++)
            {
                var x = Xh.Presets[i];
                var c = XCard(pLib, x, 24 + (i % 4) * (cw + gap), 70 + (i / 4) * (ch + gap), cw, ch);
                libCards.Add(c);
                Clickable(c, () => UseXh(x, "Mira «" + x.Name + "» aplicada"));
            }

            var r = NewCard(pLib, 640, 70, 196, 384);
            L(r, "MIRA ACTUAL", 16, 14, C.FS(8), C.Pink);
            curPrev = new XPreview { X = cur, Bounds = new Rectangle(14, 40, 168, 168), MaxScale = 5 }; r.Controls.Add(curPrev);
            curName = L(r, cur.Name, 14, 218, C.FS(12), C.Text, 168);
            L(r, "Se muestra encima de cualquier juego en ventana o pantalla completa sin bordes.", 16, 250, C.F(8), C.Dim, 166, 54);
            Btn(r, "Editar en el Diseñador", 14, 316, 168, 36, true).Click += (s, e) => Go(1);
        }

        // ---------- Diseñador ----------
        void BuildDesigner()
        {
            var lc = NewCard(pDesign, 24, 14, 380, 446);
            L(lc, "Vista previa", 16, 14, C.FS(11.5f), C.Text);
            Add(lc, new Pill { Text = "EN DIRECTO", Tint = C.Green }, 284, 12);
            dPrev = new XPreview { X = cur, Bounds = new Rectangle(16, 44, 348, 300), MaxScale = 6 }; lc.Controls.Add(dPrev);

            var nc = new InnerCard { Bounds = new Rectangle(16, 360, 220, 40) }; lc.Controls.Add(nc);
            nameBox = new TextBox { Location = new Point(12, 10), Width = 196, BorderStyle = BorderStyle.None, BackColor = C.CardHi, ForeColor = C.Text, Font = C.F(10), MaxLength = 24 };
            nc.Controls.Add(nameBox);
            nameBox.HandleCreated += (s, e) => SendMessage(nameBox.Handle, 0x1501, (IntPtr)1, "Nombre de la mira");
            nameBox.Enter += (s, e) => nc.Glow.To(1, nc); nameBox.Leave += (s, e) => nc.Glow.To(0, nc);
            Btn(lc, "Guardar", 250, 360, 114, 40, true).Click += (s, e) => SaveCurrent();
            L(lc, "Los cambios se aplican al instante.", 16, 414, C.F(8.5f), C.Dim);

            var rc = NewCard(pDesign, 418, 14, 418, 446);
            L(rc, "Forma", 16, 14, C.FS(11.5f), C.Text);
            dLines = Chk(rc, "Líneas", 16, 44); dTop = Chk(rc, "Línea superior", 112, 44); dDot = Chk(rc, "Punto", 258, 44);
            dCircle = Chk(rc, "Círculo", 16, 74); dRot = Chk(rc, "Girar 45°", 112, 74);

            L(rc, "Medidas", 16, 112, C.FS(11.5f), C.Text);
            sLen = Sld(rc, "Largo", 0, 40, 16, 142); sThick = Sld(rc, "Grosor", 1, 10, 216, 142);
            sGap = Sld(rc, "Hueco", 0, 30, 16, 190); sOut = Sld(rc, "Contorno", 0, 3, 216, 190);
            sDot = Sld(rc, "Tamaño del punto", 1, 10, 16, 238); sRad = Sld(rc, "Radio del círculo", 2, 40, 216, 238);
            sOpa = Sld(rc, "Opacidad", 10, 100, 16, 286); sOpa.Unit = " %";

            L(rc, "Color", 16, 342, C.FS(11.5f), C.Text);
            sw = Add(rc, new Swatches(), 16, 372);
            sw.Changed += () => { if (syncing) return; cur.Col = sw.Value; Edited(); };
            SyncDesigner();
        }

        CheckMark Chk(Card c, string text, int x, int y)
        {
            var k = Add(c, new CheckMark { Text = text, Size = new Size(TextRenderer.MeasureText(text, C.F(9.5f)).Width + 34, 24) }, x, y);
            k.Click += (s, e) => { if (!syncing) { ReadDesigner(); Edited(); } };
            return k;
        }

        Slider Sld(Card c, string label, int min, int max, int x, int y)
        {
            var s = Add(c, new Slider { Label = label, Min = min, Max = max }, x, y);
            s.Changed += () => { if (!syncing) { ReadDesigner(); Edited(); } };
            return s;
        }

        void ReadDesigner()
        {
            cur.Lines = dLines.Checked; cur.Top = dTop.Checked; cur.Dot = dDot.Checked; cur.Circle = dCircle.Checked; cur.Rot = dRot.Checked;
            cur.Len = sLen.Value; cur.Thick = sThick.Value; cur.Gap = sGap.Value; cur.Outline = sOut.Value;
            cur.DotSize = sDot.Value; cur.Radius = sRad.Value; cur.Opacity = sOpa.Value;
        }

        void SyncDesigner()
        {
            if (dLines == null) return; syncing = true;
            dLines.Checked = cur.Lines; dTop.Checked = cur.Top; dDot.Checked = cur.Dot; dCircle.Checked = cur.Circle; dRot.Checked = cur.Rot;
            foreach (var p in new[] { Tuple.Create(sLen, cur.Len), Tuple.Create(sThick, cur.Thick), Tuple.Create(sGap, cur.Gap), Tuple.Create(sOut, cur.Outline),
                Tuple.Create(sDot, cur.DotSize), Tuple.Create(sRad, cur.Radius), Tuple.Create(sOpa, cur.Opacity) })
            { p.Item1.Value = p.Item2; p.Item1.Invalidate(); }
            sw.Value = cur.Col; sw.Invalidate();
            nameBox.Text = cur.Name;
            syncing = false;
        }

        void Edited() { ApplyXh(); MarkLib(); }

        void SaveCurrent()
        {
            string n = nameBox.Text.Trim(); if (n == "") n = "Mi mira " + (saved.Count + 1);
            if (saved.Count >= 15) { Sfx.Play("error", 0.5); ShowToast("Máximo 15 miras: borra alguna en Guardadas"); return; }
            cur.Name = n; var x = cur.Clone();
            saved.Add(x); SaveData(); ApplyXh(); RebuildSaved();
            Sfx.Play("success", 0.55); ShowToast("Mira «" + n + "» guardada");
        }

        // ---------- Guardadas ----------
        void BuildSaved()
        {
            L(pSaved, "Mis miras", 22, 6, C.FS(15), C.Text);
            L(pSaved, "Clic para aplicar  ·  clic derecho para eliminar", 24, 38, C.F(9), C.Dim);
            savedEmpty = Center(pSaved, "Aún no has guardado ninguna mira.\nCrea una en el Diseñador y pulsa Guardar.", 200, C.F(10.5f), C.Dim);
            savedEmpty.Height = 60;
            RebuildSaved();
        }

        void RebuildSaved()
        {
            foreach (var c in savedCtl) { pSaved.Controls.Remove(c); c.Dispose(); }
            savedCtl.Clear();
            savedEmpty.Visible = saved.Count == 0;
            const int cw = 152, ch = 120, gap = 13;
            for (int i = 0; i < saved.Count; i++)
            {
                var x = saved[i];
                var c = XCard(pSaved, x, 24 + (i % 5) * (cw + gap), 70 + (i / 5) * (ch + gap), cw, ch);
                savedCtl.Add(c);
                Clickable(c, () => UseXh(x, "Mira «" + x.Name + "» aplicada"), () =>
                {
                    saved.Remove(x); SaveData(); Sfx.Play("back", 0.5);
                    BeginInvoke((Action)RebuildSaved); ShowToast("Mira «" + x.Name + "» eliminada");
                });
            }
        }

        // ---------- Ajustes ----------
        void BuildSettings()
        {
            L(pSettings, "Ajustes", 22, 6, C.FS(15), C.Text);
            var ui = NewCard(pSettings, 24, 46, 392, 246);
            L(ui, "General", 16, 14, C.FS(11.5f), C.Text);
            setToggle = SettingRow(ui, "Mostrar mira", "Dibuja la mira en el centro de la pantalla", 50, showXh);
            setToggle.Changed += () => SetShow(setToggle.Checked);
            var tMid = SettingRow(ui, "Abrir con la rueda del ratón", "Pulsa la rueda para mostrar u ocultar Coreus", 96, midOpen);
            tMid.Changed += () => { midOpen = tMid.Checked; SaveData(); };
            var tSnow = SettingRow(ui, "Efecto nieve", "Copos animados en el fondo", 142, Ids.Snow);
            tSnow.Changed += () => { Ids.Snow = tSnow.Checked; SaveData(); Invalidate(true); };
            var tSfx = SettingRow(ui, "Efectos de sonido", "Sonidos al pulsar botones y acciones", 188, Ids.Sound);
            tSfx.Changed += () => { Ids.Sound = tSfx.Checked; Sfx.On = Ids.Sound; SaveData(); if (Sfx.On) Sfx.Play("toggleOn", 0.55); };

            var acc = NewCard(pSettings, 24, 304, 392, 64);
            L(acc, "Cuenta", 16, 10, C.FS(11), C.Text);
            L(acc, "Licencia Lifetime  ·  activa", 16, 34, C.F(8.5f), C.Dim);
            Btn(acc, "Cerrar sesión", 256, 14, 120, 36, false).Click += (s, e) => Logout();

            var ex = NewCard(pSettings, 24, 380, 392, 64);
            L(ex, "Salir de Coreus", 16, 10, C.FS(11), C.Text);
            L(ex, "La X solo oculta la ventana; esto cierra todo.", 16, 34, C.F(8.5f), C.Dim, 230);
            Btn(ex, "Salir", 256, 14, 120, 36, false).Click += (s, e) => Quit();

            var ab = NewCard(pSettings, 432, 46, 404, 398);
            Add(ab, new LogoBox { Size = new Size(64, 64) }, 16, 16);
            L(ab, "Coreus Crosshair", 90, 22, C.FS(14), C.Text);
            L(ab, "Versión 1.0  ·  Test Lab", 92, 50, C.F(9), C.Pink);
            L(ab, "Mira superpuesta para juegos. Funciona en modo ventana y pantalla completa sin bordes (no en pantalla completa exclusiva).",
                18, 98, C.F(8.5f), C.Dim, 368, 52);
            L(ab, "Atajos", 18, 162, C.FS(10), C.Text);
            L(ab, "Rueda del ratón  —  abrir / ocultar Coreus\nIcono de la bandeja  —  abrir, mostrar mira o salir", 18, 186, C.F(8.5f), C.Dim, 368, 40);
            L(ab, "Componentes inspirados en Uiverse.io (MIT): interruptor de Yaya12085 y loader de kennyotsu.", 18, 344, C.F(8), C.Dim, 368, 40);
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool first;
            using (var m = new System.Threading.Mutex(true, "CoreusCrosshair_Single", out first))
            {
                if (!first) return; // ponytail: segunda instancia sale sin más; la primera se abre con la rueda
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Sfx.Init();
                Application.Run(new XForm());
            }
        }
    }
#endif
}
