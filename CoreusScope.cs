// Coreus Scope - lupa de zoom sobre el centro de la pantalla (para apuntar).
// Usa la API de Ampliación de Windows (Magnification.dll): una lente siempre encima, que ignora el ratón,
// muestra ampliado lo que hay en el centro de la pantalla. Teclas y botones del ratón globales y configurables.
// Se compila como programa propio (/define:SCOPE) y también va OCULTO dentro de Test Lab Coreus (Shift+T).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

#if SCOPE
[assembly: System.Reflection.AssemblyTitle("Coreus Scope")]
[assembly: System.Reflection.AssemblyProduct("Coreus Scope")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
#endif

namespace Coreus
{
    // =====================================================================
    //  Lente de zoom
    // =====================================================================
    class Lens : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MAGTRANSFORM { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 9)] public float[] v; }
        [StructLayout(LayoutKind.Sequential)] struct MAGCOLOREFFECT { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 25)] public float[] v; }
        [DllImport("Magnification.dll")] static extern bool MagInitialize();
        [DllImport("Magnification.dll")] static extern bool MagSetWindowSource(IntPtr h, RECT r);
        [DllImport("Magnification.dll")] static extern bool MagSetWindowTransform(IntPtr h, ref MAGTRANSFORM t);
        [DllImport("Magnification.dll")] static extern bool MagSetWindowFilterList(IntPtr h, int mode, int count, IntPtr[] list);
        [DllImport("Magnification.dll")] static extern bool MagSetColorEffect(IntPtr h, ref MAGCOLOREFFECT e);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr r, bool erase);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateEllipticRgn(int a, int b, int c, int d);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int a, int b, int c, int d);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string n);

        static bool magReady;
        IntPtr mag; bool active; float eff = 1;
        readonly Timer tick = new Timer { Interval = 15 };
        public float Zoom = 2; public int SizePx = 320, Border = 2, Shape, Filter; public bool Smooth = true, ShowCursor;
        public Color BorderCol = C.Accent;

        public Lens()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            TopMost = true; Text = "Coreus Scope Lens"; BackColor = BorderCol;
            tick.Tick += (s, e) => Frame();
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8 | 0x8000000; return cp; } // layered, transparent, toolwindow, topmost, noactivate
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle, 0, 255, 2);
            if (!magReady) magReady = MagInitialize();
            MakeMag();
        }

        void MakeMag()
        {
            if (mag != IntPtr.Zero) DestroyWindow(mag);
            mag = CreateWindowEx(0, "Magnifier", "CoreusMag", 0x40000000 | 0x10000000 | (ShowCursor ? 1 : 0), 0, 0, 10, 10, Handle, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
            if (mag == IntPtr.Zero) return;
            MagSetWindowFilterList(mag, 0, 1, new[] { Handle }); // la lente no se ve a sí misma
            Layout2(); ApplyFilter();
        }

        // Tamaño, forma y borde
        public void Layout2()
        {
            if (!IsHandleCreated) CreateHandle();
            var sc = Screen.PrimaryScreen.Bounds; int s = SizePx;
            Bounds = new Rectangle(sc.X + sc.Width / 2 - s / 2, sc.Y + sc.Height / 2 - s / 2, s, s);
            BackColor = BorderCol;
            using (var p = new GraphicsPath())
            {
                if (Shape == 0) p.AddEllipse(0, 0, s, s); else p.AddPath(C.Round(new RectangleF(0, 0, s, s), 14), false);
                Region = new Region(p);
            }
            if (mag == IntPtr.Zero) return;
            int b = Border, w = s - 2 * b;
            SetWindowPos(mag, IntPtr.Zero, b, b, w, w, 0x14);
            SetWindowRgn(mag, Shape == 0 ? CreateEllipticRgn(0, 0, w + 1, w + 1) : CreateRectRgn(0, 0, w, w), true);
        }

        public void SetCursor(bool on) { ShowCursor = on; if (IsHandleCreated) MakeMag(); }

        static readonly float[][] Filters =
        {
            null,
            Sat(1.8f),
            new float[] { 1.5f,0,0,0,0, 0,1.5f,0,0,0, 0,0,1.5f,0,0, 0,0,0,1,0, -0.25f,-0.25f,-0.25f,0,1 },
            new float[] { .3f,.3f,.3f,0,0, .59f,.59f,.59f,0,0, .11f,.11f,.11f,0,0, 0,0,0,1,0, 0,0,0,0,1 },
            new float[] { -1,0,0,0,0, 0,-1,0,0,0, 0,0,-1,0,0, 0,0,0,1,0, 1,1,1,0,1 },
        };
        static float[] Sat(float s)
        {
            float r = (1 - s) * .3086f, g = (1 - s) * .6094f, b = (1 - s) * .082f;
            return new[] { r + s, r, r, 0, 0, g, g + s, g, 0, 0, b, b, b + s, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1 };
        }

        public void ApplyFilter()
        {
            if (mag == IntPtr.Zero) return;
            var m = Filters[Math.Max(0, Math.Min(Filters.Length - 1, Filter))];
            if (m == null) { m = new float[25]; for (int i = 0; i < 5; i++) m[i * 6] = 1; }
            var ce = new MAGCOLOREFFECT { v = m }; MagSetColorEffect(mag, ref ce);
        }

        public bool Active { get { return active; } }

        public void SetActive(bool on)
        {
            if (on == active) return; active = on;
            if (on)
            {
                eff = Smooth ? 1 : Zoom; Layout2(); Frame();
                if (!Visible) Show();
                SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
                tick.Start();
            }
            else { tick.Stop(); Hide(); }
        }

        void Frame()
        {
            if (mag == IntPtr.Zero) return;
            eff = Smooth ? eff + (Zoom - eff) * 0.3f : Zoom; if (Math.Abs(Zoom - eff) < 0.005f) eff = Zoom;
            var sc = Screen.PrimaryScreen.Bounds;
            int w = SizePx - 2 * Border; float src = w / Math.Max(1, eff);
            float cx = sc.X + sc.Width / 2f, cy = sc.Y + sc.Height / 2f;
            var t = new MAGTRANSFORM { v = new float[] { eff, 0, 0, 0, eff, 0, 0, 0, 1 } };
            MagSetWindowTransform(mag, ref t);
            MagSetWindowSource(mag, new RECT { L = (int)(cx - src / 2), T = (int)(cy - src / 2), R = (int)(cx + src / 2), B = (int)(cy + src / 2) });
            InvalidateRect(mag, IntPtr.Zero, true);
        }
    }

    // =====================================================================
    //  Entrada global (teclado + ratón) y combinaciones
    // =====================================================================
    static class InputHook
    {
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string n);
        static Proc kp, mp; static IntPtr kh, mh;
        static readonly HashSet<string> down = new HashSet<string>();
        public static event Action<string, bool> Input; // código, pulsado

        public static void Start()
        {
            if (kh != IntPtr.Zero) return;
            kp = KCb; mp = MCb;
            kh = SetWindowsHookEx(13, kp, GetModuleHandle(null), 0);
            mh = SetWindowsHookEx(14, mp, GetModuleHandle(null), 0);
        }
        public static void Stop() { if (kh != IntPtr.Zero) UnhookWindowsHookEx(kh); if (mh != IntPtr.Zero) UnhookWindowsHookEx(mh); kh = mh = IntPtr.Zero; }

        public static int Mods()
        {
            return (GetAsyncKeyState(0x11) < 0 ? 1 : 0) | (GetAsyncKeyState(0x10) < 0 ? 2 : 0) | (GetAsyncKeyState(0x12) < 0 ? 4 : 0);
        }
        public static bool IsMod(int vk) { return vk == 0x10 || vk == 0x11 || vk == 0x12 || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C; }

        static void Fire(string code, bool isDown)
        {
            if (isDown) { if (!down.Add(code) && !code.StartsWith("W:")) return; } // ignora autorepetición
            else if (!down.Remove(code)) return;
            if (Input != null) try { Input(code, isDown); } catch { }
        }

        static IntPtr KCb(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0)
            {
                int vk = Marshal.ReadInt32(l), m = (int)w;
                if (m == 0x100 || m == 0x104) Fire("K:" + vk, true);
                else if (m == 0x101 || m == 0x105) Fire("K:" + vk, false);
            }
            return CallNextHookEx(kh, c, w, l);
        }

        static IntPtr MCb(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0)
            {
                int m = (int)w, data = Marshal.ReadInt32(l, 8) >> 16;
                switch (m)
                {
                    case 0x201: Fire("M:L", true); break; case 0x202: Fire("M:L", false); break;
                    case 0x204: Fire("M:R", true); break; case 0x205: Fire("M:R", false); break;
                    case 0x207: Fire("M:M", true); break; case 0x208: Fire("M:M", false); break;
                    case 0x20B: Fire("M:X" + data, true); break; case 0x20C: Fire("M:X" + data, false); break;
                    case 0x20A: Fire((short)data > 0 ? "W:U" : "W:D", true); break;
                }
            }
            return CallNextHookEx(mh, c, w, l);
        }
    }

    class Bind
    {
        public int Mods; public string Code = "";
        public bool Empty { get { return Code == ""; } }
        public Bind() { }
        public Bind(int mods, string code) { Mods = mods; Code = code; }
        public override string ToString() { return Mods + "|" + Code; }
        public static Bind Parse(string s)
        {
            var p = (s ?? "").Split('|'); int m;
            return p.Length == 2 && int.TryParse(p[0], out m) ? new Bind(m, p[1]) : new Bind();
        }

        public string[] Parts()
        {
            var l = new List<string>(); if (Empty) return l.ToArray();
            if ((Mods & 1) != 0) l.Add("Ctrl"); if ((Mods & 2) != 0) l.Add("Shift"); if ((Mods & 4) != 0) l.Add("Alt");
            l.Add(Name(Code)); return l.ToArray();
        }

        public static string Name(string code)
        {
            switch (code)
            {
                case "M:L": return "Clic izq."; case "M:R": return "Clic der."; case "M:M": return "Rueda (clic)";
                case "M:X1": return "Ratón 4"; case "M:X2": return "Ratón 5"; case "W:U": return "Rueda ↑"; case "W:D": return "Rueda ↓";
            }
            int vk; if (!code.StartsWith("K:") || !int.TryParse(code.Substring(2), out vk)) return code;
            var k = (Keys)vk;
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "Num " + (k - Keys.NumPad0);
            switch (k)
            {
                case Keys.Space: return "Espacio"; case Keys.Return: return "Intro"; case Keys.Capital: return "Bloq Mayús"; case Keys.Tab: return "Tab";
                case Keys.Up: return "↑"; case Keys.Down: return "↓"; case Keys.Left: return "←"; case Keys.Right: return "→";
                case Keys.Back: return "Retroceso"; case Keys.Delete: return "Supr"; case Keys.Insert: return "Insert";
            }
            return k.ToString().Replace("Oem", "");
        }
    }

    // Caja de asignación: muestra la combinación como teclas; al hacer clic escucha la siguiente pulsación
    class BindBox : BgControl
    {
        public Bind Value = new Bind(); public bool Listening;
        public event Action Changed, StartListen;
        readonly Smooth hov = new Smooth();
        public BindBox() { Size = new Size(320, 34); Cursor = Cursors.Hand; Font = C.FS(8.5f); }
        protected override void OnMouseEnter(EventArgs e) { hov.To(1, this); Sfx.Hover(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hov.To(0, this); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { if (!Listening) { Sfx.Play("open", 0.45); Listening = true; Invalidate(); if (StartListen != null) StartListen(); } base.OnClick(e); }

        public void Take(string code, int mods)
        {
            if (code == "K:27" || (code == "M:L" && mods == 0)) { Stop(); Sfx.Play("close", 0.45); return; } // Esc o clic: cancelar
            int vk; if (code.StartsWith("K:") && int.TryParse(code.Substring(2), out vk) && InputHook.IsMod(vk)) return; // espera la tecla principal
            Value = new Bind(mods, code); Stop(); Sfx.Play("pick", 0.5);
            if (Changed != null) Changed();
        }
        public void Stop() { Listening = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float pulse = Listening ? 0.5f + 0.5f * (float)Math.Sin(Environment.TickCount / 150.0) : 0;
            using (var b = new SolidBrush(C.Lerp(C.Bg, C.CardHi, hov.V * 0.6f))) using (var p = C.Round(r, 8)) g.FillPath(b, p);
            using (var pen = new Pen(Listening ? C.Lerp(C.Accent, C.Pink, pulse) : C.Lerp(C.Line, C.Accent, hov.V), Listening ? 1.6f : 1.1f)) using (var p = C.Round(r, 8)) g.DrawPath(pen, p);
            if (Listening) { TextRenderer.DrawText(g, "Pulsa una tecla o botón…   (Esc cancela)", C.F(8.5f), new Rectangle(12, 0, Width, Height), C.Pink, TextFormatFlags.VerticalCenter); if (Visible) Invalidate(); return; }
            var parts = Value.Parts();
            if (parts.Length == 0) { TextRenderer.DrawText(g, "Clic para asignar", C.F(8.5f), new Rectangle(12, 0, Width, Height), C.Dim, TextFormatFlags.VerticalCenter); return; }
            int x = 8;
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) { TextRenderer.DrawText(g, "+", C.F(8.5f), new Point(x, (Height - 15) / 2), C.Dim); x += 14; }
                int w = TextRenderer.MeasureText(parts[i], Font).Width + 12;
                var cr = new RectangleF(x, 5, w, Height - 10);
                using (var b = new SolidBrush(C.CardHi)) using (var p = C.Round(cr, 5)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(90, C.Accent))) using (var p = C.Round(cr, 5)) g.DrawPath(pen, p);
                TextRenderer.DrawText(g, parts[i], Font, Rectangle.Round(cr), C.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += w + 4;
            }
        }
    }

    // =====================================================================
    //  Ventana de Coreus Scope (programa propio y oculto dentro de Test Lab)
    // =====================================================================
    class ScopeForm : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        const int W = 860, H = 540, PH = 480;
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CoreusScope");
        static readonly string KeyFile = Path.Combine(Dir, "key.txt"), SetFile = Path.Combine(Dir, "settings.txt");

        // acciones
        const int A_GLOBAL = 0, A_TOGGLE = 1, A_HOLD = 2, A_INC = 3, A_DEC = 4, A_SET = 5, A_RESET = 6;
        static readonly string[] ANames = { "Activar / desactivar Scope", "Zoom (pulsar)", "Zoom (mantener)", "Aumentar zoom", "Reducir zoom", "Fijar zoom", "Restablecer zoom" };
        static readonly string[] AIcons = { "⏻", "⟳", "↓", "+", "−", "⌕", "↺" };
        static readonly Color[] ACols = { C.Text, C.Pink, C.Pink, C.Green, C.Red, Color.FromArgb(0, 200, 255), Color.FromArgb(0, 200, 255) };
        readonly Bind[] binds = { new Bind(6, "K:90"), new Bind(4, "M:M"), new Bind(0, "M:R"), new Bind(2, "W:U"), new Bind(2, "W:D"), new Bind(), new Bind() };

        readonly bool embedded;
        Page header, pLoading, pLogin, pLogging, pCtl, pZoom, pAcc, pSettings, current;
        Page[] mainPages; NavBar nav;
        Card keyCard; int keyCardX; TextBox keyBox; CheckMark remember; bool fmt, shaking, busy, loggedIn, closing;
        Lbl loginErr, loggingStep, hdrLbl, zoomNow; ToastCtl toast; Overlay trans; int transId, toastId, winId;
        Toggle hdrToggle, setToggle; NotifyIcon tray; bool trayTipShown;
        readonly BindBox[] boxes = new BindBox[7]; readonly Pill[] paramPills = new Pill[7]; BindBox listening;

        readonly Lens lens = new Lens();
        bool enabled = true, zoomOn, holding, zoomSfx = true;
        int defZ = 20, step = 1, setZ = 40; float z = 2;

        public ScopeForm(bool embedded)
        {
            this.embedded = embedded;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Coreus Scope"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            BackColor = C.Bg; ClientSize = new Size(W, H); DoubleBuffered = true; Opacity = 0; ShowInTaskbar = !embedded;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            LoadData(); z = defZ / 10f;
            if (!embedded) Sfx.On = Ids.Sound;
            header = NewPage(0, 0, W, 60); header.Visible = true; BuildHeader();
            if (!embedded) { pLoading = NewPage(0, 60, W, PH); BuildLoading(); pLogin = NewPage(0, 60, W, PH); BuildLogin(); pLogging = NewPage(0, 60, W, PH); BuildLogging(); }
            pCtl = NewPage(0, 60, W, PH); BuildControls();
            pZoom = NewPage(0, 60, W, PH); BuildZoom();
            pAcc = NewPage(0, 60, W, PH); BuildAccess();
            pSettings = NewPage(0, 60, W, PH); BuildSettings();
            mainPages = new[] { pCtl, pZoom, pAcc, pSettings };

            trans = new Overlay { Bounds = new Rectangle(0, 60, W, PH), Visible = false }; Controls.Add(trans);
            toast = new ToastCtl { Location = new Point((W - 320) / 2, H + 10), Visible = false }; Controls.Add(toast);

            if (!embedded) BuildTray();
            if (embedded) Unlock(false); else ShowPage(pLoading, false);
            ResumeLayout(false);

            InputHook.Input += OnInput;
        }

        // ---------- datos ----------
        void LoadData()
        {
            try
            {
                if (!File.Exists(SetFile)) return;
                foreach (var line in File.ReadAllLines(SetFile))
                {
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    string k = line.Substring(0, i), v = line.Substring(i + 1); int n; int.TryParse(v, out n);
                    if (k.StartsWith("bind")) { int a; if (int.TryParse(k.Substring(4), out a) && a >= 0 && a < binds.Length) binds[a] = Bind.Parse(v); }
                    else if (k == "zoom") defZ = n; else if (k == "step") step = n; else if (k == "set") setZ = n;
                    else if (k == "size") lens.SizePx = n; else if (k == "border") lens.Border = n; else if (k == "shape") lens.Shape = n;
                    else if (k == "color") lens.BorderCol = Color.FromArgb(n); else if (k == "filter") lens.Filter = n;
                    else if (k == "smooth") lens.Smooth = v == "1"; else if (k == "cursor") lens.ShowCursor = v == "1";
                    else if (k == "zsfx") zoomSfx = v == "1"; else if (k == "enabled") enabled = v == "1";
                    else if (!embedded && k == "snow") Ids.Snow = v == "1"; else if (!embedded && k == "sound") Ids.Sound = v == "1";
                }
            }
            catch { }
        }

        void SaveData()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var l = new List<string>();
                for (int i = 0; i < binds.Length; i++) l.Add("bind" + i + "=" + binds[i]);
                l.Add("zoom=" + defZ); l.Add("step=" + step); l.Add("set=" + setZ);
                l.Add("size=" + lens.SizePx); l.Add("border=" + lens.Border); l.Add("shape=" + lens.Shape); l.Add("color=" + lens.BorderCol.ToArgb());
                l.Add("filter=" + lens.Filter); l.Add("smooth=" + B(lens.Smooth)); l.Add("cursor=" + B(lens.ShowCursor)); l.Add("zsfx=" + B(zoomSfx));
                l.Add("enabled=" + B(enabled));
                if (!embedded) { l.Add("snow=" + B(Ids.Snow)); l.Add("sound=" + B(Ids.Sound)); }
                File.WriteAllLines(SetFile, l);
            }
            catch { }
        }
        static string B(bool b) { return b ? "1" : "0"; }

        // ---------- lógica del zoom ----------
        void OnInput(string code, bool down)
        {
            if (IsDisposed) return;
            if (listening != null) { if (down) listening.Take(code, InputHook.Mods()); return; }
            if (!loggedIn) return;
            if (!down) { if (holding && binds[A_HOLD].Code == code) { holding = false; UpdateLens(); } return; }
            int m = InputHook.Mods();
            for (int a = 0; a < binds.Length; a++)
            {
                var b = binds[a]; if (b.Empty || b.Code != code) continue;
                bool ok = a == A_HOLD ? (b.Mods & m) == b.Mods : b.Mods == m;
                if (ok) Do(a);
            }
        }

        void Do(int a)
        {
            if (a == A_GLOBAL) { SetEnabled(!enabled); ShowToastIfVisible(enabled ? "Scope activado" : "Scope desactivado"); return; }
            if (!enabled) return;
            switch (a)
            {
                case A_TOGGLE: zoomOn = !zoomOn; break;
                case A_HOLD: holding = true; break;
                case A_INC: z = Math.Min(10, (float)Math.Round(z + step / 10f, 1)); break;
                case A_DEC: z = Math.Max(1.1f, (float)Math.Round(z - step / 10f, 1)); break;
                case A_SET: z = setZ / 10f; break;
                case A_RESET: z = defZ / 10f; break;
            }
            UpdateLens();
        }

        void UpdateLens()
        {
            lens.Zoom = z; if (zoomNow != null) zoomNow.Text = "Zoom actual:  " + z.ToString("0.0") + "x";
            bool show = loggedIn && enabled && (zoomOn || holding);
            if (show != lens.Active && zoomSfx) Sfx.Play(show ? "toggleOn" : "toggleOff", 0.4);
            lens.SetActive(show);
        }

        void SetEnabled(bool on)
        {
            enabled = on;
            if (hdrToggle.Checked != on) hdrToggle.Checked = on;
            if (setToggle.Checked != on) setToggle.Checked = on;
            hdrLbl.Text = on ? "Scope ON" : "Scope OFF"; hdrLbl.ForeColor = on ? C.Green : C.Dim;
            if (!on) { zoomOn = false; holding = false; }
            UpdateLens(); SaveData();
        }

        void ShowToastIfVisible(string msg) { if (Visible && Opacity > 0.5) ShowToast(msg); }

        void LensChanged() { lens.Layout2(); lens.ApplyFilter(); SaveData(); }

        // ---------- ventana ----------
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Region = new Region(C.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 16));
            Fx.Init(ClientSize);
            Anim.Start();
            Anim.Frame += () =>
            {
                if (IsDisposed || !Visible || Opacity <= 0.01) return;
                Fx.Step(ClientSize);
                header.Invalidate(false);
                if (current != null && !trans.Visible) current.Invalidate(false);
                foreach (var c in Fx.Live.ToArray())
                {
                    var live = c as ILive;
                    if (live != null && live.OnBg && c.Visible && c.IsHandleCreated && c.TopLevelControl == this && !(trans.Visible && IsUnderPage(c))) c.Invalidate();
                }
            };
            InputHook.Start();
        }

        bool IsUnderPage(Control c) { for (var x = c; x != null; x = x.Parent) if (x is Page && x != header) return true; return false; }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Sfx.Play("winOpen", 0.45); FadeIn();
            if (!embedded) Anim.After(2400, ShowLogin);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            InputHook.Input -= OnInput; lens.SetActive(false); lens.Close();
            if (tray != null) tray.Visible = false;
            if (!embedded) InputHook.Stop();
            base.OnFormClosed(e);
        }

        void FadeIn() { int id = ++winId; Anim.Tween(260, t => { if (id == winId) Opacity = Anim.OutCubic(t); }); }

        public void ShowWindow()
        {
            Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate(); SetForegroundWindow(Handle); FadeIn();
        }

        void HideWindow()
        {
            if (listening != null) { listening.Stop(); listening = null; }
            int id = ++winId; Sfx.Play("close", 0.45);
            Anim.Tween(200, t => { if (id == winId) Opacity = 1 - t; }, () =>
            {
                if (id != winId) return; Hide();
                if (tray != null && !trayTipShown) { trayTipShown = true; tray.ShowBalloonTip(3000, "Coreus Scope sigue activo", "Tus teclas de zoom siguen funcionando. Ábrelo desde la bandeja.", ToolTipIcon.None); }
            });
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
            menu.Items.Add("Abrir Coreus Scope", null, (s, e) => ShowWindow());
            var mi = new ToolStripMenuItem("Scope activado") { CheckOnClick = true };
            mi.Click += (s, e) => { if (loggedIn) SetEnabled(mi.Checked); };
            menu.Opening += (s, e) => mi.Checked = enabled;
            menu.Items.Add(mi); menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Salir", null, (s, e) => Quit());
            tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = "Coreus Scope", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
        }

        // ---------- helpers ----------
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

        void Go(int i) { nav.Select(i); ShowPage(mainPages[i]); }

        Toggle SettingRow(Card c, string title, string desc, int y, bool on)
        {
            L(c, title, 16, y, C.FS(9.5f), C.Text);
            L(c, desc, 16, y + 19, C.F(8), C.Dim, c.Width - 100);
            var t = Add(c, new Toggle(), c.Width - 70, y + 4); t.Checked = on; return t;
        }

        static string X(int tenths) { return (tenths / 10f).ToString("0.0") + "x"; }

        // ---------- Cabecera ----------
        void BuildHeader()
        {
            var logo = Add(header, new LogoBox { Size = new Size(38, 38) }, 16, 11); logo.MouseDown += Drag;
            var t1 = L(header, "Coreus", 58, 14, C.FS(15), C.Text); t1.MouseDown += Drag;
            var t2 = L(header, "Scope", 58 + TextRenderer.MeasureText("Coreus", C.FS(15)).Width - 6, 14, C.FS(15), C.Pink); t2.MouseDown += Drag;

            nav = new NavBar(new[] { "Controles", "Zoom", "Filtros", "Ajustes" }) { Visible = false };
            Add(header, nav, 268, 12);
            nav.Changed += i => Go(i);

            hdrLbl = L(header, "Scope ON", 640, 20, C.FS(9), C.Green); hdrLbl.Visible = false;
            hdrToggle = Add(header, new Toggle(), 716, 16); hdrToggle.Checked = enabled; hdrToggle.Visible = false;
            hdrToggle.Changed += () => SetEnabled(hdrToggle.Checked);

            var min = Add(header, new WinBtn(false), W - 76, 15); min.Click += (s, e) => { Sfx.Play("winMin", 0.5); WindowState = FormWindowState.Minimized; };
            var close = Add(header, new WinBtn(true), W - 42, 15); close.Click += (s, e) => { if (loggedIn) HideWindow(); else Quit(); };
        }

        // ---------- Carga y login (solo el programa propio) ----------
        void BuildLoading()
        {
            Add(pLoading, new LogoBox { Size = new Size(180, 180), Pulse = true }, (W - 180) / 2, 40);
            Add(pLoading, new WordLoader { Size = new Size(320, 40), Words = new[] { "lente", "perfiles", "atajos", "ajustes", "lente" } }, (W - 320) / 2, 236);
            Center(pLoading, "Coreus Scope", 292, C.FS(20), C.Text);
            Center(pLoading, "v1.0  ·  Test Lab", 332, C.F(9), C.Dim);
        }

        void BuildLogin()
        {
            Add(pLogin, new LogoBox { Size = new Size(110, 110), Pulse = true }, (W - 110) / 2, 14);
            Center(pLogin, "Bienvenido a Coreus Scope", 128, C.FS(18), C.Text);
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
            string[] steps = { "Verificando licencia…", "Cargando atajos…", "Preparando lente…" };
            for (int i = 0; i < steps.Length; i++) { int k = i; Anim.After(k * 550, () => loggingStep.Text = steps[k]); }
            Anim.After(steps.Length * 550, () => { busy = false; Unlock(true); });
        }

        // Muestra el menú principal (tras el login, o directamente si va dentro de Test Lab)
        void Unlock(bool animate)
        {
            loggedIn = true;
            foreach (Control c in new Control[] { nav, hdrToggle, hdrLbl }) c.Visible = true;
            nav.Select(0, false);
            if (animate) { nav.Alpha = 0; Anim.Tween(400, t => { nav.Alpha = Anim.OutCubic(t); nav.Invalidate(); }); }
            ShowPage(pCtl, animate); SetEnabled(enabled);
            if (animate) ShowToast("Mantén el clic derecho para hacer zoom");
        }

        void BuildLogging()
        {
            Add(pLogging, new LogoBox { Size = new Size(130, 130), Pulse = true }, (W - 130) / 2, 30);
            Center(pLogging, "Coreus Scope", 166, C.FS(20), C.Text);
            Add(pLogging, new Spinner { Size = new Size(46, 46) }, (W - 46) / 2, 220);
            loggingStep = Center(pLogging, "Verificando licencia…", 282, C.F(10), C.Dim);
        }

        void Logout()
        {
            try { if (File.Exists(KeyFile)) File.Delete(KeyFile); } catch { }
            Sfx.Play("back", 0.5); keyBox.Text = ""; remember.Checked = false; loggedIn = false; zoomOn = holding = false; UpdateLens();
            hdrToggle.Visible = false; hdrLbl.Visible = false;
            Anim.Tween(250, t => { nav.Alpha = 1 - t; nav.Invalidate(); }, () => nav.Visible = false);
            ShowPage(pLogin); keyBox.Focus();
        }

        // ---------- Controles ----------
        void BuildControls()
        {
            L(pCtl, "Controles", 22, 6, C.FS(15), C.Text);
            L(pCtl, "Asigna teclas o botones del ratón. Funcionan en cualquier juego, aunque esta ventana esté oculta.", 24, 38, C.F(9), C.Dim);
            var t = NewCard(pCtl, 24, 70, 812, 396);
            L(t, "ACCIÓN", 20, 16, C.FS(8), C.Dim);
            L(t, "TECLADO Y RATÓN", 404, 16, C.FS(8), C.Dim);
            for (int i = 0; i < binds.Length; i++)
            {
                int a = i, y = 44 + i * 48;
                t.Controls.Add(new Panel { Bounds = new Rectangle(16, y - 2, 780, 1), BackColor = C.Line });
                L(t, AIcons[i], 18, y + 9, C.FS(12), ACols[i], 26);
                var name = L(t, ANames[i], 48, y + 13, C.FS(9.5f), C.Text);
                paramPills[i] = Add(t, new Pill { Tint = C.Dim }, 48 + TextRenderer.MeasureText(ANames[i], C.FS(9.5f)).Width + 8, y + 12);
                var bb = boxes[i] = Add(t, new BindBox { Value = binds[i] }, 400, y + 7);
                bb.StartListen += () => { if (listening != null && listening != bb) listening.Stop(); listening = bb; };
                bb.Changed += () => { binds[a] = bb.Value; listening = null; SaveData(); ShowToast(ANames[a] + ":  " + string.Join(" + ", bb.Value.Parts())); };
                var del = Add(t, new WinBtn(true), 740, y + 9);
                del.Click += (s, e) => { Sfx.Play("back", 0.5); binds[a] = new Bind(); bb.Value = binds[a]; bb.Stop(); if (listening == bb) listening = null; SaveData(); };
            }
            RefreshParams();
        }

        void RefreshParams()
        {
            paramPills[A_INC].Text = "+" + X(step); paramPills[A_DEC].Text = "−" + X(step); paramPills[A_SET].Text = X(setZ); paramPills[A_RESET].Text = X(defZ);
            foreach (var i in new[] { A_GLOBAL, A_TOGGLE, A_HOLD }) paramPills[i].Visible = false;
        }

        // ---------- Zoom ----------
        void BuildZoom()
        {
            L(pZoom, "Zoom", 22, 6, C.FS(15), C.Text);
            L(pZoom, "La lente amplía el centro de la pantalla, justo donde apuntas.", 24, 38, C.F(9), C.Dim);

            var zc = NewCard(pZoom, 24, 70, 400, 396);
            L(zc, "Aumento", 16, 14, C.FS(11.5f), C.Text);
            var sLvl = Add(zc, new Slider { Label = "Zoom por defecto", Min = 11, Max = 100, Value = defZ, Fmt = X, Size = new Size(368, 42) }, 16, 50);
            sLvl.Changed += () => { defZ = sLvl.Value; z = defZ / 10f; UpdateLens(); RefreshParams(); SaveData(); };
            var sStep = Add(zc, new Slider { Label = "Paso de aumentar / reducir", Min = 1, Max = 10, Value = step, Fmt = X, Size = new Size(368, 42) }, 16, 104);
            sStep.Changed += () => { step = sStep.Value; RefreshParams(); SaveData(); };
            var sSet = Add(zc, new Slider { Label = "Valor de «Fijar zoom»", Min = 11, Max = 100, Value = setZ, Fmt = X, Size = new Size(368, 42) }, 16, 158);
            sSet.Changed += () => { setZ = sSet.Value; RefreshParams(); SaveData(); };
            var tSmooth = SettingRow(zc, "Entrada suave", "El zoom entra con una animación rápida", 222, lens.Smooth);
            tSmooth.Changed += () => { lens.Smooth = tSmooth.Checked; SaveData(); };
            zoomNow = L(zc, "", 16, 290, C.FS(10), C.Pink);
            Btn(zc, "Probar la lente 3 s", 16, 330, 368, 42, true).Click += (s, e) => TryLens();

            var lc = NewCard(pZoom, 436, 70, 400, 396);
            L(lc, "Lente", 16, 14, C.FS(11.5f), C.Text);
            var shape = Add(lc, new Segmented(new[] { "Círculo", "Cuadrado" }) { Size = new Size(368, 34) }, 16, 48);
            shape.Select(lens.Shape, false);
            shape.Changed += m => { shape.Select(m); lens.Shape = m; LensChanged(); };
            var sSize = Add(lc, new Slider { Label = "Tamaño", Min = 120, Max = 700, Value = lens.SizePx, Size = new Size(368, 42) }, 16, 100);
            sSize.Changed += () => { lens.SizePx = sSize.Value; LensChanged(); };
            var sBorder = Add(lc, new Slider { Label = "Borde", Min = 0, Max = 8, Value = lens.Border, Size = new Size(368, 42) }, 16, 154);
            sBorder.Changed += () => { lens.Border = sBorder.Value; LensChanged(); };
            L(lc, "Color del borde", 16, 214, C.FS(9.5f), C.Text);
            var sw = Add(lc, new Swatches { Value = lens.BorderCol }, 16, 240);
            sw.Changed += () => { lens.BorderCol = sw.Value; LensChanged(); };
            L(lc, "Funciona en juegos en modo ventana o pantalla completa sin bordes.", 16, 300, C.F(8.5f), C.Dim, 368, 40);
            UpdateLens();
        }

        void TryLens()
        {
            if (!enabled) { ShowToast("Activa Scope arriba a la derecha"); return; }
            zoomOn = true; UpdateLens();
            Anim.After(3000, () => { zoomOn = false; UpdateLens(); });
        }

        // ---------- Accesibilidad ----------
        void BuildAccess()
        {
            L(pAcc, "Accesibilidad", 22, 6, C.FS(15), C.Text);
            L(pAcc, "Filtros de color y opciones de la lente para ver mejor a los enemigos.", 24, 38, C.F(9), C.Dim);
            var fc = NewCard(pAcc, 24, 70, 812, 140);
            L(fc, "Filtro de color en la lente", 16, 14, C.FS(11.5f), C.Text);
            var seg = Add(fc, new Segmented(new[] { "Normal", "Vivo", "Contraste", "Grises", "Invertido" }) { Size = new Size(780, 36) }, 16, 50);
            seg.Select(lens.Filter, false);
            seg.Changed += m => { seg.Select(m); lens.Filter = m; LensChanged(); };
            L(fc, "«Vivo» satura los colores y «Contraste» resalta siluetas.", 16, 102, C.F(8.5f), C.Dim);

            var oc = NewCard(pAcc, 24, 222, 812, 150);
            L(oc, "Lente", 16, 14, C.FS(11.5f), C.Text);
            var tCur = SettingRow(oc, "Mostrar el cursor en la lente", "Útil fuera de los juegos; en juegos suele ir oculto", 48, lens.ShowCursor);
            tCur.Changed += () => { lens.SetCursor(tCur.Checked); SaveData(); };
            var tSnd = SettingRow(oc, "Sonido al hacer zoom", "Un tick suave al entrar y salir del zoom", 96, zoomSfx);
            tSnd.Changed += () => { zoomSfx = tSnd.Checked; SaveData(); };
        }

        // ---------- Ajustes ----------
        void BuildSettings()
        {
            L(pSettings, "Ajustes", 22, 6, C.FS(15), C.Text);
            var ui = NewCard(pSettings, 24, 46, 392, embedded ? 106 : 200);
            L(ui, "General", 16, 14, C.FS(11.5f), C.Text);
            setToggle = SettingRow(ui, "Scope activado", "Si está apagado, las teclas de zoom no hacen nada", 50, enabled);
            setToggle.Changed += () => SetEnabled(setToggle.Checked);
            if (!embedded)
            {
                var tSnow = SettingRow(ui, "Efecto nieve", "Copos animados en el fondo", 96, Ids.Snow);
                tSnow.Changed += () => { Ids.Snow = tSnow.Checked; SaveData(); Invalidate(true); };
                var tSfx = SettingRow(ui, "Efectos de sonido", "Sonidos al pulsar botones y acciones", 142, Ids.Sound);
                tSfx.Changed += () => { Ids.Sound = tSfx.Checked; Sfx.On = Ids.Sound; SaveData(); if (Sfx.On) Sfx.Play("toggleOn", 0.55); };

                var acc = NewCard(pSettings, 24, 258, 392, 64);
                L(acc, "Cuenta", 16, 10, C.FS(11), C.Text);
                L(acc, "Licencia Lifetime  ·  activa", 16, 34, C.F(8.5f), C.Dim);
                Btn(acc, "Cerrar sesión", 256, 14, 120, 36, false).Click += (s, e) => Logout();

                var ex = NewCard(pSettings, 24, 334, 392, 64);
                L(ex, "Salir de Coreus Scope", 16, 10, C.FS(11), C.Text);
                L(ex, "La X solo oculta la ventana; esto cierra todo.", 16, 34, C.F(8.5f), C.Dim, 230);
                Btn(ex, "Salir", 256, 14, 120, 36, false).Click += (s, e) => Quit();
            }

            var ab = NewCard(pSettings, 432, 46, 404, 398);
            Add(ab, new LogoBox { Size = new Size(64, 64) }, 16, 16);
            L(ab, "Coreus Scope", 90, 22, C.FS(14), C.Text);
            L(ab, "Versión 1.0  ·  Test Lab", 92, 50, C.F(9), C.Pink);
            L(ab, "Lupa para apuntar: amplía el centro de la pantalla mientras mantienes el botón que elijas. Usa la ampliación integrada de Windows.",
                18, 98, C.F(8.5f), C.Dim, 368, 52);
            L(ab, "Atajos por defecto", 18, 162, C.FS(10), C.Text);
            L(ab, "Clic derecho (mantener)  —  zoom\nAlt + rueda (clic)  —  zoom fijo\nShift + rueda  —  más / menos zoom\nShift + Alt + Z  —  activar / desactivar",
                18, 186, C.F(8.5f), C.Dim, 368, 76);
            L(ab, "Componentes inspirados en Uiverse.io (MIT): interruptor de Yaya12085 y loader de kennyotsu.", 18, 344, C.F(8), C.Dim, 368, 40);
        }
    }

#if SCOPE
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool first;
            using (var m = new System.Threading.Mutex(true, "CoreusScope_Single", out first))
            {
                if (!first) return;
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Sfx.Init();
                Application.Run(new ScopeForm(false));
            }
        }
    }
#endif
}
