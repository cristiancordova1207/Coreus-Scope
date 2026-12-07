// Coreus HWID - TEST LAB. Interfaz 100% visual: las IDs que muestra son FALSAS (generadas al azar),
// "Iniciar spoof" solo cambia esos textos y el reinicio es una animación. No toca el sistema.
// Lo único real que lee (solo lectura) son los nombres del hardware en la pestaña Equipo.
//
// Elementos adaptados a WinForms (créditos):
//   Switch  - From Uiverse.io by Yaya12085 - https://uiverse.io/Yaya12085/bright-dolphin-91
//             MIT License, Copyright (c) Yaya12085 (Yaya Mohamed)
//   Loader  - From Uiverse.io by kennyotsu - https://uiverse.io/kennyotsu/fresh-lizard-20
//             MIT License, Copyright (c) kennyotsu (kotsu)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

#if !XHAIR && !SCOPE
[assembly: System.Reflection.AssemblyTitle("Coreus HWID")]
[assembly: System.Reflection.AssemblyProduct("Coreus HWID (Test Lab)")]
[assembly: System.Reflection.AssemblyVersion("2.1.0.0")]
#endif

namespace Coreus
{
    // =====================================================================
    //  Estilo
    // =====================================================================
    static class C
    {
        public static readonly Color Bg = Color.FromArgb(15, 11, 28);
        public static readonly Color Card = Color.FromArgb(26, 20, 45);
        public static readonly Color CardHi = Color.FromArgb(42, 33, 70);
        public static readonly Color Line = Color.FromArgb(46, 37, 76);
        public static readonly Color Accent = Color.FromArgb(150, 80, 255);
        public static readonly Color Pink = Color.FromArgb(214, 100, 255);
        public static readonly Color Text = Color.FromArgb(236, 232, 248);
        public static readonly Color Dim = Color.FromArgb(138, 128, 168);
        public static readonly Color Red = Color.FromArgb(244, 86, 112);
        public static readonly Color Green = Color.FromArgb(72, 216, 134);

        public static Font F(float s, FontStyle st = FontStyle.Regular) { return new Font("Segoe UI", s, st); }
        public static Font FS(float s) { return new Font("Segoe UI Semibold", s); }
        public static Font Mono(float s, FontStyle st = FontStyle.Regular) { return new Font("Consolas", s, st); }

        public static Color Lerp(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); rad = Math.Max(0.5f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2)); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        public static void DrawAlpha(Graphics g, Image img, float x, float y, float a)
        {
            if (img == null || a <= 0.01f) return;
            if (a >= 0.99f) { g.DrawImage(img, x, y, img.Width, img.Height); return; }
            var cm = new ColorMatrix { Matrix33 = a };
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(img, new Rectangle((int)x, (int)y, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
            }
        }

        // Dibuja una línea poligonal hasta la fracción p de su longitud (para la "palomita")
        public static void PartialLine(Graphics g, Pen pen, PointF[] pts, float p)
        {
            if (p <= 0) return;
            float total = 0; for (int i = 1; i < pts.Length; i++) total += Dist(pts[i - 1], pts[i]);
            float left = total * Math.Min(1, p);
            var outPts = new List<PointF> { pts[0] };
            for (int i = 1; i < pts.Length && left > 0; i++)
            {
                float d = Dist(pts[i - 1], pts[i]);
                if (left >= d) { outPts.Add(pts[i]); left -= d; }
                else { float t = left / d; outPts.Add(new PointF(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * t, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * t)); left = 0; }
            }
            if (outPts.Count > 1) g.DrawLines(pen, outPts.ToArray());
        }
        static float Dist(PointF a, PointF b) { return (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)); }

        static Image logo;
        public static Image Logo
        {
            get
            {
                if (logo == null)
                    using (var s = typeof(C).Assembly.GetManifestResourceStream("logo.png"))
                    {
                        if (s == null) logo = new Bitmap(1, 1);
                        else { var m = new MemoryStream(); s.CopyTo(m); logo = Image.FromStream(m); }
                    }
                return logo;
            }
        }
    }

    // =====================================================================
    //  Motor de animación (60 fps)
    // =====================================================================
    static class Anim
    {
        static readonly List<Func<bool>> list = new List<Func<bool>>();
        public static event Action Frame;
        static Timer t;

        public static void Start()
        {
            if (t != null) return;
            t = new Timer { Interval = 15 };
            t.Tick += (s, e) =>
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    bool keep;
                    try { keep = list[i](); } catch { keep = false; }
                    if (!keep && i < list.Count) list.RemoveAt(i);
                }
                if (Frame != null) Frame();
            };
            t.Start();
        }

        public static void Add(Func<bool> f) { list.Add(f); }

        public static void Tween(int ms, Action<float> step, Action done = null)
        {
            var sw = Stopwatch.StartNew();
            Add(() =>
            {
                float p = Math.Min(1f, sw.ElapsedMilliseconds / (float)ms);
                step(p);
                if (p < 1) return true;
                if (done != null) done();
                return false;
            });
        }

        public static void After(int ms, Action a)
        {
            var sw = Stopwatch.StartNew();
            Add(() => { if (sw.ElapsedMilliseconds < ms) return true; a(); return false; });
        }

        public static float OutCubic(float x) { return 1 - (float)Math.Pow(1 - x, 3); }
        public static float InOut(float x) { return x < 0.5f ? 4 * x * x * x : 1 - (float)Math.Pow(-2 * x + 2, 3) / 2; }
        public static float OutBack(float x) { const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * (float)Math.Pow(x - 1, 3) + c1 * (float)Math.Pow(x - 1, 2); }
    }

    // Valor que se acerca suavemente a su objetivo (hover, interruptores, píldora del menú...)
    class Smooth
    {
        public float V, Target, Speed = 0.2f; bool running;
        public Smooth(float v = 0) { V = Target = v; }
        public void Set(float v) { V = Target = v; }
        public void To(float target, Control c)
        {
            Target = target; if (running) return; running = true;
            Anim.Add(() =>
            {
                V += (Target - V) * Speed;
                bool done = Math.Abs(Target - V) < 0.004f * Math.Max(1, Math.Abs(Target));
                if (done) V = Target;
                if (c != null && !c.IsDisposed) c.Invalidate();
                if (done) running = false;
                return !done;
            });
        }
    }

    // =====================================================================
    //  Datos
    // =====================================================================
    static class Lic
    {
        static readonly string[] H = {
            "40211207815206d272b3a168ef4bc834cc5188d663d2d9914505ad4a23b977a9",
            "11966004cda0c0e6b2a0b25943339d2a911961e2516aa9a7ff03f0cf382708f5",
            "6f49656f319c0e8ef661bcfd9d54cb3dbb20ed8be63807cfa45358c04c47aff3",
            "05240c8818c2774977812eec0ac50ed2bb4086d271db12bbddc19302a200f1b5",
            "ef567207c161b04f7a8bb4f6ba3f7570a2a6c11ed7e7ba50523174367225aa6c",
            "af27bd3abf1861b002f126ae3ca323124f04739dd8d254d53c53efe85eda5a5c",
            "dbfb2cd08d530923363eb01419824dd30feb9c9434730ac3ec15b81326a772af",
            "f748190e32dde8aa8b009460172114279aa1a1c1c3487b9836251a81f5003f98",
            "4b48840b5542ebeaf4ef5a207d9adbdd63b39042f1b80123f42474a47c9b44fe",
            "dbdc7c1d89c7c2f41cc4caa4431e388bd9c01adbab5a69639397c042ee426b5e",
        };

        public static string Norm(string k) { return new string((k ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant(); }

        public static bool Check(string key)
        {
            string n = Norm(key);
            if (n.Length != 20) return false;
            using (var s = SHA256.Create())
            {
                string h = BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(n))).Replace("-", "").ToLowerInvariant();
                return Array.IndexOf(H, h) >= 0;
            }
        }
    }

    // IDs FALSAS (no son las de tu PC)
    static class Ids
    {
        public static readonly string[] Keys = { "cpu", "bios", "mb", "uuid", "disk", "mac", "vol" };
        public static readonly string[] Names = { "CPU ID", "BIOS", "Placa base", "SMBIOS UUID", "Disco", "Dirección MAC", "Volumen C:" };
        public static readonly Dictionary<string, string> V = new Dictionary<string, string>();
        public static bool Spoofed, Notices = true, Snow = true, Sound = true; public static string LastSpoof = "";
        static readonly Random R = new Random();
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CoreusHWID");
        static readonly string FileIds = Path.Combine(Dir, "ids.txt");
        public const string HEX = "0123456789ABCDEF";
        const string UP = "ABCDEFGHJKLMNPQRSTUVWXYZ", NUM = "0123456789";

        static string Pick(string cs, int n) { var sb = new StringBuilder(); for (int i = 0; i < n; i++) sb.Append(cs[R.Next(cs.Length)]); return sb.ToString(); }
        static string Groups(int groups, int size, string sep) { var g = new string[groups]; for (int i = 0; i < groups; i++) g[i] = Pick(HEX, size); return string.Join(sep, g); }

        public static string Gen(string k)
        {
            switch (k)
            {
                case "cpu": return "178BFBFF00" + Pick(HEX, 6);
                case "bios": return Pick(UP + NUM, 12);
                case "mb": return Pick(UP, 1) + Pick(NUM, 9);
                case "uuid": return Guid.NewGuid().ToString().ToUpperInvariant();
                case "disk": return Groups(4, 4, "_") + ".";
                case "mac": return Groups(6, 2, "-");
                default: return Groups(2, 4, "-");
            }
        }

        public static string Scramble(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s) sb.Append("-_.: ".IndexOf(ch) >= 0 ? ch : HEX[R.Next(16)]);
            return sb.ToString();
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FileIds))
                    foreach (var line in File.ReadAllLines(FileIds))
                    {
                        int i = line.IndexOf('='); if (i <= 0) continue;
                        string k = line.Substring(0, i), v = line.Substring(i + 1);
                        if (k == "spoofed") Spoofed = v == "1";
                        else if (k == "last") LastSpoof = v;
                        else if (k == "notices") Notices = v == "1";
                        else if (k == "snow") Snow = v == "1";
                        else if (k == "sound") Sound = v == "1";
                        else V[k] = v;
                    }
            }
            catch { }
            bool changed = false;
            foreach (var k in Keys) if (!V.ContainsKey(k)) { V[k] = Gen(k); changed = true; }
            if (changed) Save();
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var lines = Keys.Select(k => k + "=" + V[k]).ToList();
                lines.Add("spoofed=" + (Spoofed ? "1" : "0")); lines.Add("last=" + LastSpoof);
                lines.Add("notices=" + (Notices ? "1" : "0")); lines.Add("snow=" + (Snow ? "1" : "0")); lines.Add("sound=" + (Sound ? "1" : "0"));
                File.WriteAllLines(FileIds, lines);
            }
            catch { }
        }
    }

    // Nombres de hardware reales (solo lectura, sin seriales)
    static class Hw
    {
        static string Q(string query, string prop, bool all = false)
        {
            var vals = new List<string>();
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\cimv2", query))
                    foreach (ManagementObject o in s.Get())
                    {
                        object v = o[prop];
                        if (v != null && v.ToString().Trim() != "") { vals.Add(v.ToString().Trim()); if (!all) break; }
                    }
            }
            catch { }
            return vals.Count == 0 ? "No disponible" : string.Join(" + ", vals);
        }
        static string W(string cls, string prop) { return Q("SELECT " + prop + " FROM " + cls, prop); }

        public static Dictionary<string, string> Gather()
        {
            var d = new Dictionary<string, string>();
            d["mbMaker"] = W("Win32_BaseBoard", "Manufacturer");
            d["mbModel"] = W("Win32_BaseBoard", "Product");
            d["cpuName"] = W("Win32_Processor", "Name");
            d["gpu"] = Q("SELECT Name FROM Win32_VideoController", "Name", true);
            d["os"] = W("Win32_OperatingSystem", "Caption").Replace("Microsoft ", "");
            d["build"] = W("Win32_OperatingSystem", "BuildNumber");
            d["arch"] = W("Win32_OperatingSystem", "OSArchitecture");
            d["net"] = Q("SELECT Name FROM Win32_NetworkAdapter WHERE PhysicalAdapter=TRUE AND NetEnabled=TRUE", "Name");
            d["diskModel"] = W("Win32_DiskDrive", "Model");
            string ram = W("Win32_ComputerSystem", "TotalPhysicalMemory"); long bytes;
            d["ram"] = long.TryParse(ram, out bytes) ? Math.Round(bytes / 1073741824.0) + " GB" : "No disponible";
            return d;
        }
    }

    // =====================================================================
    //  Nieve
    // =====================================================================
    // =====================================================================
    //  Efectos de sonido: ticks y clics sintetizados (hover, clic, selección, error, éxito)
    // =====================================================================
    static class Sfx
    {
        // PlaySound (winmm) desde memoria: latencia mínima, ideal para ticks cortos
        [DllImport("winmm.dll")] static extern bool PlaySound(IntPtr data, IntPtr hmod, uint flags);
        const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4;

        public static bool On = true;
        static readonly Dictionary<string, byte[]> raw = new Dictionary<string, byte[]>();
        static readonly Dictionary<string, IntPtr> cache = new Dictionary<string, IntPtr>();
        static readonly List<GCHandle> pins = new List<GCHandle>();
        static readonly Stopwatch clock = Stopwatch.StartNew(); static long lastHover = -1000;

        public static void Init()
        {
            try
            {
                var asm = typeof(Sfx).Assembly;
                foreach (var res in asm.GetManifestResourceNames().Where(n => n.StartsWith("sfx_") && n.EndsWith(".wav")))
                    using (var s = asm.GetManifestResourceStream(res))
                    {
                        var m = new MemoryStream(); s.CopyTo(m);
                        raw[res.Substring(4, res.LastIndexOf('_') - 4)] = m.ToArray();
                    }
            }
            catch { }
        }

        // Copia del WAV con el volumen aplicado a las muestras (PlaySound no tiene volumen)
        static byte[] Scale(byte[] wav, double gain)
        {
            var b = (byte[])wav.Clone();
            for (int i = 12; i + 8 <= b.Length; )
            {
                string id = Encoding.ASCII.GetString(b, i, 4); int size = BitConverter.ToInt32(b, i + 4);
                if (id == "data")
                {
                    for (int k = i + 8; k + 1 < Math.Min(b.Length, i + 8 + size); k += 2)
                    {
                        int v = (int)(BitConverter.ToInt16(b, k) * gain);
                        v = Math.Max(short.MinValue, Math.Min(short.MaxValue, v));
                        b[k] = (byte)(v & 0xFF); b[k + 1] = (byte)((v >> 8) & 0xFF);
                    }
                    break;
                }
                i += 8 + size + (size & 1);
            }
            return b;
        }

        public static void Play(string g, double vol = 0.55)
        {
            byte[] w;
            if (!On || !raw.TryGetValue(g, out w)) return;
            try
            {
                string key = g + "|" + Math.Round(vol, 2);
                IntPtr p;
                if (!cache.TryGetValue(key, out p))
                {
                    var h = GCHandle.Alloc(Scale(w, Math.Min(1.4, vol * 1.6)), GCHandleType.Pinned);
                    pins.Add(h); p = h.AddrOfPinnedObject(); cache[key] = p;
                }
                PlaySound(p, IntPtr.Zero, SND_ASYNC | SND_MEMORY | SND_NODEFAULT);
            }
            catch { }
        }

        // Tick al pasar el ratón (limitado para que no sature)
        public static void Hover()
        {
            long t = clock.ElapsedMilliseconds; if (t - lastHover < 60) return;
            lastHover = t; Play("hover", 0.45);
        }
    }
    interface ILive { bool OnBg { get; } }

    static class Fx
    {
        static readonly List<float[]> P = new List<float[]>(); // x, y, vy, size, alpha, phase
        static readonly Random R = new Random();
        static float gx, gy, gvx = 0.16f, gvy = 0.11f;
        static readonly SolidBrush brush = new SolidBrush(Color.White);
        public static readonly List<Control> Live = new List<Control>();

        static float[] Flake(Size s, bool top)
        {
            float size = 1.4f + (float)R.NextDouble() * 3.2f;
            return new float[] { R.Next(s.Width), top ? -6 : R.Next(s.Height), 0.16f + size * 0.11f, size, 80 + R.Next(170), (float)(R.NextDouble() * 6.28) };
        }

        // Área común a todas las ventanas abiertas (Test Lab + Scope comparten la nieve)
        static Size area; static readonly Stopwatch stepClock = Stopwatch.StartNew(); static long lastStep = -100;
        public static void Init(Size s)
        {
            area = new Size(Math.Max(area.Width, s.Width), Math.Max(area.Height, s.Height));
            P.Clear(); int n = 75 * area.Width * area.Height / (700 * 460);
            for (int i = 0; i < n; i++) P.Add(Flake(area, false)); gx = area.Width * 0.62f; gy = area.Height * 0.32f;
        }

        public static void Step(Size s)
        {
            long now = stepClock.ElapsedMilliseconds; if (now - lastStep < 10) return; lastStep = now; // un paso por fotograma aunque haya 2 ventanas
            s = area;
            for (int i = 0; i < P.Count; i++)
            {
                var p = P[i];
                p[5] += 0.016f; p[1] += p[2]; p[0] += (float)Math.Sin(p[5]) * 0.2f;
                if (p[1] > s.Height + 6) P[i] = Flake(s, true);
            }
            gx += gvx; gy += gvy;
            if (gx < 90 || gx > s.Width - 90) gvx = -gvx;
            if (gy < 90 || gy > s.Height - 90) gvy = -gvy;
        }

        public static Point Off(Control c)
        {
            var p = Point.Empty;
            for (var x = c; x != null && !(x is Form); x = x.Parent) p.Offset(x.Left, x.Top);
            return p;
        }

        public static void Draw(Graphics g, Point off)
        {
            if (!Ids.Snow) return;
            var clip = g.VisibleClipBounds;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var gr = new RectangleF(gx - off.X - 100, gy - off.Y - 100, 200, 200);
            if (gr.IntersectsWith(clip))
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(gr);
                    using (var pb = new PathGradientBrush(path))
                    {
                        pb.CenterColor = Color.FromArgb(75, C.Accent);
                        pb.SurroundColors = new[] { Color.FromArgb(0, C.Accent) };
                        g.FillPath(pb, path);
                    }
                }
            foreach (var p in P)
            {
                float x = p[0] - off.X - p[3] / 2, y = p[1] - off.Y - p[3] / 2;
                if (x + p[3] < clip.Left || x > clip.Right || y + p[3] < clip.Top || y > clip.Bottom) continue;
                brush.Color = Color.FromArgb((int)p[4], 255, 255, 255);
                g.FillEllipse(brush, x, y, p[3], p[3]);
            }
        }
    }

    // =====================================================================
    //  Controles
    // =====================================================================
    class Page : Panel
    {
        public Page() { DoubleBuffered = true; BackColor = C.Bg; }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(C.Bg); Fx.Draw(e.Graphics, Fx.Off(this)); }
    }

    class Lbl : Label, ILive
    {
        public Lbl() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true); UseMnemonic = false; }
        public bool OnBg { get { return BackColor == C.Bg; } }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (OnBg) { e.Graphics.Clear(C.Bg); Fx.Draw(e.Graphics, Fx.Off(this)); } else base.OnPaintBackground(e);
        }
    }

    // Base para controles dibujados a mano: fondo sólido o nieve
    class BgControl : Control, ILive
    {
        public Color Under = C.Bg;
        public BgControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Fx.Live.Add(this);
        }
        public bool OnBg { get { return Under == C.Bg; } }
        protected void PaintUnder(Graphics g)
        {
            g.Clear(Under);
            if (OnBg) Fx.Draw(g, Fx.Off(this));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        }
        protected override void Dispose(bool d) { Fx.Live.Remove(this); base.Dispose(d); }
    }

    class Card : Panel
    {
        public Color Fill; public Smooth Hov = new Smooth(), Glow = new Smooth(); public Color FocusColor = C.Accent;
        public Card(Color fill) { Fill = fill; DoubleBuffered = true; BackColor = C.Bg; Hov.Speed = 0.16f; }
        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(C.Bg); Fx.Draw(e.Graphics, Fx.Off(this)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var b = new SolidBrush(Fill)) using (var p = C.Round(r, 12)) g.FillPath(b, p);
            Color border = C.Lerp(C.Line, C.Accent, Hov.V);
            border = C.Lerp(border, FocusColor, Glow.V);
            using (var pen = new Pen(border, 1.2f + Hov.V * 0.6f + Glow.V * 0.6f)) using (var p = C.Round(r, 12)) g.DrawPath(pen, p);
        }
    }

    class LogoBox : BgControl
    {
        public bool Pulse;
        public LogoBox() { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float t = Environment.TickCount / 1000f;
            float bob = Pulse ? (float)Math.Sin(t * 2.2) * 3 : 0;
            if (Pulse)
            {
                float gs = Width * (0.85f + 0.06f * (float)Math.Sin(t * 2.2));
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse((Width - gs) / 2, (Height - gs) / 2 + bob, gs, gs);
                    using (var pb = new PathGradientBrush(path))
                    {
                        pb.CenterColor = Color.FromArgb(90, C.Accent);
                        pb.SurroundColors = new[] { Color.FromArgb(0, C.Accent) };
                        g.FillPath(pb, path);
                    }
                }
            }
            float m = Pulse ? Width * 0.16f : 0;
            g.DrawImage(C.Logo, m, m + bob, Width - 2 * m, Height - 2 * m);
        }
    }

    class RButton : BgControl
    {
        public Color Fill = C.Accent, Fill2 = C.Pink, HoverFill = C.CardHi; public bool Primary; public int Pad;
        readonly Smooth hov = new Smooth(), press = new Smooth();
        public RButton() { Cursor = Cursors.Hand; Font = C.FS(10); ForeColor = Color.White; press.Speed = 0.35f; }
        protected override void OnMouseEnter(EventArgs e) { hov.To(1, this); Sfx.Hover(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hov.To(0, this); press.To(0, this); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { press.To(1, this); Sfx.Play(Primary ? "click" : "click", Primary ? 0.6 : 0.45); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { press.To(0, this); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(Pad, Pad, Width - 2 * Pad - 1, Height - 2 * Pad - 1);
            float s = press.V * 2.5f; r.Inflate(-s, -s);
            if (Primary)
            {
                for (int i = Pad; i >= 1; i--)
                {
                    int a = (int)((10 + 22 * hov.V) * (1 - i / (float)(Pad + 1)));
                    var rr = r; rr.Inflate(i, i);
                    using (var b = new SolidBrush(Color.FromArgb(a, C.Accent))) using (var p = C.Round(rr, 10 + i)) g.FillPath(b, p);
                }
                using (var lb = new LinearGradientBrush(r, C.Lerp(Fill, Color.White, hov.V * 0.14f), C.Lerp(Fill2, Color.White, hov.V * 0.14f), 0f))
                using (var p = C.Round(r, 10)) g.FillPath(lb, p);
                // brillo superior
                var top = new RectangleF(r.X, r.Y, r.Width, r.Height / 2);
                using (var lb = new LinearGradientBrush(new RectangleF(top.X, top.Y - 1, top.Width, top.Height + 2), Color.FromArgb(40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                using (var p = C.Round(r, 10)) { g.SetClip(top); g.FillPath(lb, p); g.ResetClip(); }
            }
            else
            {
                using (var b = new SolidBrush(C.Lerp(Fill, HoverFill, hov.V))) using (var p = C.Round(r, 10)) g.FillPath(b, p);
                using (var pen = new Pen(C.Lerp(C.Line, C.Accent, hov.V), 1.2f)) using (var p = C.Round(r, 10)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), C.Lerp(Primary ? Color.White : C.Text, Color.White, hov.V),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // Menú superior con píldora que se desliza
    class NavBar : BgControl
    {
        readonly string[] items; readonly Smooth[] hov; readonly Smooth pill = new Smooth(); public float Alpha = 1;
        public int Selected = -1; public event Action<int> Changed;
        const int IW = 78, GAP = 5;
        public NavBar(string[] items)
        {
            this.items = items; hov = items.Select(_ => new Smooth()).ToArray();
            Size = new Size(items.Length * IW + (items.Length - 1) * GAP, 36); Cursor = Cursors.Hand; Font = C.FS(9.5f); pill.Speed = 0.17f;
        }
        int At(int x) { int i = x / (IW + GAP); return i >= 0 && i < items.Length && x % (IW + GAP) < IW ? i : -1; }
        public void Select(int i, bool animate = true)
        {
            Selected = i;
            if (animate && pill.V > 0) pill.To(i * (IW + GAP), this); else { pill.Set(i * (IW + GAP)); Invalidate(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.X);
            if (h != lastHov) { lastHov = h; if (h >= 0 && h != Selected) Sfx.Hover(); }
            for (int i = 0; i < items.Length; i++) hov[i].To(i == h ? 1 : 0, this);
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { lastHov = -1; foreach (var h in hov) h.To(0, this); base.OnMouseLeave(e); }
        int lastHov = -1;
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = At(e.X);
            if (i >= 0 && i != Selected) { Sfx.Play("nav", 0.5); Select(i); if (Changed != null) Changed(i); }
            base.OnMouseClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            for (int i = 0; i < items.Length; i++)
            {
                var r = new RectangleF(i * (IW + GAP), 1, IW - 1, Height - 3);
                if (hov[i].V > 0.01f && i != Selected)
                    using (var b = new SolidBrush(Color.FromArgb((int)(150 * hov[i].V * Alpha), C.CardHi))) using (var p = C.Round(r, 10)) g.FillPath(b, p);
            }
            if (Selected >= 0)
            {
                var pr = new RectangleF(pill.V, 1, IW - 1, Height - 3);
                using (var lb = new LinearGradientBrush(pr, Color.FromArgb((int)(255 * Alpha), C.Accent), Color.FromArgb((int)(255 * Alpha), C.Pink), 0f))
                using (var p = C.Round(pr, 10)) g.FillPath(lb, p);
            }
            for (int i = 0; i < items.Length; i++)
            {
                var r = new Rectangle(i * (IW + GAP), 0, IW, Height);
                float near = Selected >= 0 ? Math.Max(0, 1 - Math.Abs(pill.V - i * (IW + GAP)) / (IW + GAP)) : 0;
                Color col = C.Lerp(C.Lerp(C.Dim, C.Text, hov[i].V), Color.White, near);
                TextRenderer.DrawText(g, items[i], Font, r, C.Lerp(C.Bg, col, Alpha), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    class WinBtn : BgControl
    {
        readonly bool close; readonly Smooth hov = new Smooth();
        public WinBtn(bool close) { this.close = close; Size = new Size(30, 30); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hov.To(1, this); Sfx.Hover(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hov.To(0, this); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            if (hov.V > 0.01f)
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * hov.V), close ? C.Red : C.CardHi))) g.FillEllipse(b, 1, 1, Width - 3, Height - 3);
            using (var pen = new Pen(C.Lerp(C.Dim, Color.White, hov.V), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                float c = Width / 2f - 0.5f, s = 5;
                if (close) { g.DrawLine(pen, c - s, c - s, c + s, c + s); g.DrawLine(pen, c - s, c + s, c + s, c - s); }
                else g.DrawLine(pen, c - s, c, c + s, c);
            }
        }
    }

    // Interruptor adaptado de Uiverse.io:
    // From Uiverse.io by Yaya12085 - https://uiverse.io/Yaya12085/bright-dolphin-91
    // MIT License, Copyright (c) Yaya12085 (Yaya Mohamed)
    // (perilla con degradado de 130°, sombras interiores, deslizamiento suave e inclinación al pasar el ratón;
    //  versión oscura/morada y con palomita dentro de la perilla al activarse)
    class Toggle : BgControl
    {
        readonly Smooth pos = new Smooth(), hov = new Smooth();
        public event Action Changed;
        public bool Checked { get { return pos.Target > 0.5f; } set { pos.Set(value ? 1 : 0); Invalidate(); } }
        public Toggle() { Size = new Size(52, 28); Cursor = Cursors.Hand; pos.Speed = 0.16f; }
        protected override void OnMouseEnter(EventArgs e) { hov.To(1, this); Sfx.Hover(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hov.To(0, this); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Sfx.Play(Checked ? "toggleOff" : "toggleOn", 0.55); pos.To(Checked ? 0 : 1, this); if (Changed != null) Changed(); base.OnClick(e); }

        static readonly Color[] OffKnob = { Color.FromArgb(0x75, 0x72, 0x72), Color.FromArgb(0x75, 0x72, 0x72), Color.White, Color.FromArgb(0x72, 0x6F, 0x6F), Color.FromArgb(0x5A, 0x58, 0x58) };
        static readonly Color[] OnKnob = { Color.FromArgb(0x41, 0x41, 0x41), Color.FromArgb(0x41, 0x41, 0x41), Color.FromArgb(0x55, 0x55, 0x55), Color.FromArgb(0x1A, 0x1A, 0x1A), Color.Black };

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            float v = pos.V, tilt = hov.V * (v > 0.5f ? -1 : 1);
            var track = new RectangleF(1, 1, Width - 3, Height - 3);
            // pista: oscura apagada -> degradado morado encendida
            using (var p = C.Round(track, track.Height / 2))
            {
                using (var lb = new LinearGradientBrush(track, C.Lerp(Color.FromArgb(34, 27, 56), C.Accent, v), C.Lerp(Color.FromArgb(46, 37, 74), C.Pink, v), 0f))
                    g.FillPath(lb, p);
                // sombras interiores (como el inset box-shadow del original)
                g.SetClip(p);
                using (var pen = new Pen(Color.FromArgb(110, 0, 0, 0), 4)) g.DrawPath(pen, p);
                using (var pen = new Pen(Color.FromArgb(30, 255, 255, 255), 1.5f))
                    g.DrawArc(pen, track.X + 2, track.Y + track.Height * 0.5f, track.Width - 4, track.Height * 0.5f - 1, 20, 140);
                g.ResetClip();
                using (var pen = new Pen(Color.FromArgb(90, 0, 0, 0), 1.2f)) g.DrawPath(pen, p);
            }
            // perilla
            float d = Height - 9, scale = 1 + hov.V * 0.06f, kd = d * scale;
            float kx = 4 + v * (Width - 8 - d) - (kd - d) / 2 + tilt * 0.6f, ky = (Height - kd) / 2 - 0.5f;
            using (var sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(sh, kx + 1.5f, ky + 2.5f, kd, kd);
            var kr = new RectangleF(kx, ky, kd, kd);
            using (var lb = new LinearGradientBrush(kr, Color.White, Color.Black, 130f))
            {
                var cols = new Color[5]; for (int i = 0; i < 5; i++) cols[i] = C.Lerp(OffKnob[i], OnKnob[i], v);
                lb.InterpolationColors = new ColorBlend { Colors = cols, Positions = new[] { 0f, 0.10f, 0.11f, 0.62f, 1f } };
                g.FillEllipse(lb, kr);
            }
            // palomita
            if (v > 0.45f)
            {
                float cp = (v - 0.45f) / 0.55f;
                var pts = new[] { new PointF(kx + kd * 0.28f, ky + kd * 0.52f), new PointF(kx + kd * 0.44f, ky + kd * 0.68f), new PointF(kx + kd * 0.74f, ky + kd * 0.36f) };
                using (var pen = new Pen(C.Pink, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    C.PartialLine(g, pen, pts, cp);
            }
        }
    }

    // Casilla con palomita animada
    class CheckMark : BgControl
    {
        readonly Smooth chk = new Smooth(), hov = new Smooth();
        public bool Checked { get { return chk.Target > 0.5f; } set { chk.Set(value ? 1 : 0); Invalidate(); } }
        public CheckMark() { Cursor = Cursors.Hand; Font = C.F(9.5f); ForeColor = C.Text; chk.Speed = 0.17f; }
        protected override void OnMouseEnter(EventArgs e) { hov.To(1, this); Sfx.Hover(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hov.To(0, this); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Sfx.Play(Checked ? "uncheck" : "check", 0.55); chk.To(Checked ? 0 : 1, this); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            float s = 18, y = (Height - s) / 2f, v = chk.V;
            var box = new RectangleF(1, y, s, s);
            using (var b = new SolidBrush(C.CardHi)) using (var p = C.Round(box, 5)) g.FillPath(b, p);
            if (v > 0.01f)
            {
                float k = s * Anim.OutBack(Math.Min(1, v)); var fr = new RectangleF(1 + (s - k) / 2, y + (s - k) / 2, k, k);
                using (var lb = new LinearGradientBrush(box, C.Accent, C.Pink, 45f)) using (var p = C.Round(fr, 5)) g.FillPath(lb, p);
            }
            using (var pen = new Pen(C.Lerp(C.Lerp(C.Line, C.Accent, hov.V), C.Pink, v), 1.4f)) using (var p = C.Round(box, 5)) g.DrawPath(pen, p);
            var pts = new[] { new PointF(1 + s * 0.24f, y + s * 0.52f), new PointF(1 + s * 0.42f, y + s * 0.70f), new PointF(1 + s * 0.78f, y + s * 0.32f) };
            using (var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                C.PartialLine(g, pen, pts, (v - 0.25f) / 0.75f);
            TextRenderer.DrawText(g, Text, Font, new Point((int)s + 10, (Height - Font.Height) / 2), C.Lerp(C.Dim, C.Text, Math.Max(hov.V, v)));
        }
    }

    class Spinner : BgControl
    {
        public Spinner() { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            float t = Environment.TickCount / 1000f;
            float rot = t * 300 % 360, sweep = 50 + 200 * (0.5f + 0.5f * (float)Math.Sin(t * 3));
            using (var track = new Pen(Color.FromArgb(50, C.Accent), 4)) g.DrawEllipse(track, 4, 4, Width - 9, Height - 9);
            using (var p = new Pen(C.Accent, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var lb = new LinearGradientBrush(ClientRectangle, C.Accent, C.Pink, 45f))
            { p.Brush = lb; g.DrawArc(p, 4, 4, Width - 9, Height - 9, rot, sweep); }
        }
    }

    // Loader adaptado de Uiverse.io:
    // From Uiverse.io by kennyotsu - https://uiverse.io/kennyotsu/fresh-lizard-20
    // MIT License, Copyright (c) kennyotsu (kotsu)
    // (texto fijo + palabras que suben con el mismo keyframe "spin" de 4 s y se desvanecen arriba y abajo)
    class WordLoader : BgControl
    {
        public string Prefix = "Cargando";
        public string[] Words = { "módulos", "drivers", "perfiles", "seguridad", "módulos" };
        readonly Stopwatch sw = Stopwatch.StartNew();
        static readonly float[] KT = { 0, 0.10f, 0.25f, 0.35f, 0.50f, 0.60f, 0.75f, 0.85f, 1f };
        static readonly float[] KV = { 0, 1.02f, 1.00f, 2.02f, 2.00f, 3.02f, 3.00f, 4.02f, 4.00f };
        public WordLoader() { Font = C.FS(15); }

        static float Offset(float t)
        {
            for (int i = 1; i < KT.Length; i++)
                if (t <= KT[i])
                {
                    float u = (t - KT[i - 1]) / (KT[i] - KT[i - 1]);
                    u = u * u * (3 - 2 * u); // "ease"
                    return KV[i - 1] + (KV[i] - KV[i - 1]) * u;
                }
            return KV[KV.Length - 1];
        }

        static float Fade(float y) // perfil del degradado: 10%..30% y 70%..90%
        {
            if (y < 0.1f || y > 0.9f) return 0;
            if (y < 0.3f) return (y - 0.1f) / 0.2f;
            if (y > 0.7f) return (0.9f - y) / 0.2f;
            return 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var pre = TextRenderer.MeasureText(Prefix, Font);
            int wordsW = Words.Max(w => TextRenderer.MeasureText(w, Font).Width);
            int x0 = (Width - pre.Width - wordsW) / 2, h = Height;
            TextRenderer.DrawText(g, Prefix, Font, new Point(x0, (h - pre.Height) / 2), Color.FromArgb(124, 124, 140));
            float off = Offset((sw.ElapsedMilliseconds % 4000) / 4000f);
            int wx = x0 + pre.Width - 4;
            g.SetClip(new Rectangle(wx, 0, wordsW + 10, h));
            for (int i = 0; i < Words.Length; i++)
            {
                float y = (i - off) * h;
                float a = Fade((y + h / 2f) / h * 0.5f + 0.25f); // centro de la caja = 0.5
                if (a <= 0.01f || y < -h || y > h) continue;
                var col = Color.FromArgb((int)(255 * a), 0x95, 0x6A, 0xFA);
                using (var b = new SolidBrush(col))
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
                    g.DrawString(Words[i], Font, b, new RectangleF(wx, y, wordsW + 10, h), sf);
            }
            g.ResetClip();
        }
    }

    class ProgressBarX : BgControl
    {
        public readonly Smooth Value = new Smooth();
        public ProgressBarX() { Value.Speed = 0.12f; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(C.CardHi)) using (var p = C.Round(r, r.Height / 2)) g.FillPath(b, p);
            float w = Math.Max(r.Height, r.Width * Value.V);
            if (Value.V <= 0.001f) return;
            var fr = new RectangleF(0, 0, w, r.Height);
            using (var p = C.Round(fr, r.Height / 2))
            {
                using (var lb = new LinearGradientBrush(r, C.Accent, C.Pink, 0f)) g.FillPath(lb, p);
                g.SetClip(p);
                float sx = (Environment.TickCount % 1400) / 1400f * (w + 120) - 80;
                using (var sb = new LinearGradientBrush(new RectangleF(sx, 0, 80, r.Height + 1), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                {
                    sb.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(90, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) }, Positions = new[] { 0f, 0.5f, 1f } };
                    g.FillRectangle(sb, sx, 0, 80, r.Height + 1);
                }
                g.ResetClip();
            }
        }
    }

    class Ring : BgControl
    {
        public float Frac = 1; public string Number = "3"; public float Done;
        public Ring() { Font = C.FS(30); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(6, 6, Width - 13, Height - 13);
            using (var t = new Pen(C.CardHi, 7)) g.DrawEllipse(t, r);
            using (var lb = new LinearGradientBrush(r, C.Accent, C.Pink, 45f))
            using (var p = new Pen(lb, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                if (Frac > 0.002f) g.DrawArc(p, r, -90, 360 * Frac);
            if (Done > 0)
            {
                float c = Width / 2f, s = Width * 0.2f;
                var pts = new[] { new PointF(c - s, c + 1), new PointF(c - s * 0.3f, c + s * 0.7f), new PointF(c + s, c - s * 0.6f) };
                using (var pen = new Pen(C.Green, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    C.PartialLine(g, pen, pts, Done);
            }
            else
                TextRenderer.DrawText(g, Number, Font, ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    class SuccessMark : BgControl
    {
        float p;
        public void Play() { p = 0; Anim.Tween(1000, t => { p = t; Invalidate(); }); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            float pop = Anim.OutBack(Math.Min(1, p / 0.45f));
            float size = (Width - 10) * pop, o = (Width - size) / 2;
            if (size <= 1) return;
            var r = new RectangleF(o, o, size, size);
            using (var path = new GraphicsPath())
            {
                var gr = r; gr.Inflate(6, 6); path.AddEllipse(gr);
                using (var pb = new PathGradientBrush(path)) { pb.CenterColor = Color.FromArgb((int)(70 * pop), C.Green); pb.SurroundColors = new[] { Color.FromArgb(0, C.Green) }; g.FillPath(pb, path); }
            }
            using (var b = new SolidBrush(Color.FromArgb((int)(Math.Min(1, p * 2) * 255), 34, 120, 78))) g.FillEllipse(b, r);
            using (var pen = new Pen(C.Green, 3)) g.DrawArc(pen, r, -90, 360 * Math.Min(1, p / 0.5f));
            float c = Width / 2f, s = size * 0.22f;
            var pts = new[] { new PointF(c - s, c + 1), new PointF(c - s * 0.3f, c + s * 0.7f), new PointF(c + s, c - s * 0.6f) };
            using (var pen = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                C.PartialLine(g, pen, pts, (p - 0.45f) / 0.45f);
        }
    }

    class Pill : BgControl
    {
        public Color Tint = C.Accent;
        public Pill() { Font = C.FS(8); Height = 22; }
        protected override void OnTextChanged(EventArgs e) { Width = TextRenderer.MeasureText(Text, Font).Width + 18; Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var b = new SolidBrush(Color.FromArgb(38, Tint))) using (var p = C.Round(r, r.Height / 2)) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(90, Tint), 1)) using (var p = C.Round(r, r.Height / 2)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Tint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    class ToastCtl : BgControl
    {
        public ToastCtl() { Under = C.Bg; Font = C.FS(9.5f); Size = new Size(320, 46); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var b = new SolidBrush(C.CardHi)) using (var p = C.Round(r, 12)) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(120, C.Green), 1.2f)) using (var p = C.Round(r, 12)) g.DrawPath(pen, p);
            float cy = Height / 2f;
            using (var b = new SolidBrush(C.Green)) g.FillEllipse(b, 14, cy - 10, 20, 20);
            using (var pen = new Pen(C.Bg, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(19, cy), new PointF(23, cy + 4), new PointF(29.5f, cy - 3.5f) });
            TextRenderer.DrawText(g, Text, Font, new Rectangle(44, 0, Width - 52, Height), C.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // Selector segmentado (HWID / Traces) con píldora blanca que se desliza
    class Segmented : BgControl
    {
        readonly string[] items; readonly Smooth pill = new Smooth(); readonly Smooth[] hov; public int Selected; public event Action<int> Changed;
        public Segmented(string[] items) { this.items = items; hov = items.Select(_ => new Smooth()).ToArray(); Cursor = Cursors.Hand; Font = C.FS(9.5f); pill.Speed = 0.2f; }
        float W { get { return (Width - 8) / (float)items.Length; } }
        int At(int x) { int i = (int)((x - 4) / W); return i >= 0 && i < items.Length ? i : -1; }
        public void Select(int i, bool animate = true) { Selected = i; if (animate) pill.To(i, this); else { pill.Set(i); Invalidate(); } }
        
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != lastHov) { lastHov = h; if (h >= 0 && h != Selected) Sfx.Hover(); } for (int i = 0; i < items.Length; i++) hov[i].To(i == h ? 1 : 0, this); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { lastHov = -1; foreach (var h in hov) h.To(0, this); base.OnMouseLeave(e); }
        int lastHov = -1;
        protected override void OnMouseClick(MouseEventArgs e) { int i = At(e.X); if (i >= 0 && i != Selected) { Sfx.Play("segment", 0.5); if (Changed != null) Changed(i); } base.OnMouseClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var b = new SolidBrush(C.Bg)) using (var p = C.Round(r, r.Height / 2)) g.FillPath(b, p);
            using (var pen = new Pen(C.Line, 1.2f)) using (var p = C.Round(r, r.Height / 2)) g.DrawPath(pen, p);
            var pr = new RectangleF(4 + pill.V * W, 4, W, Height - 8);
            using (var b = new SolidBrush(Color.FromArgb(242, 238, 252))) using (var p = C.Round(pr, pr.Height / 2)) g.FillPath(b, p);
            for (int i = 0; i < items.Length; i++)
            {
                var tr = new Rectangle((int)(4 + i * W), 0, (int)W, Height);
                float near = Math.Max(0, 1 - Math.Abs(pill.V - i));
                Color col = C.Lerp(C.Lerp(C.Dim, C.Text, hov[i].V), C.Bg, near);
                TextRenderer.DrawText(g, items[i], Font, tr, col, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    // Lista desplegable propia: caja con flecha que gira + menú que se despliega animado
    class Dropdown : BgControl
    {
        public string[] Items = new string[0]; public int Selected;
        public event Action<int> Changed;
        readonly Smooth hov = new Smooth(); internal readonly Smooth Open = new Smooth();
        DropList list;
        public Dropdown() { Cursor = Cursors.Hand; Font = C.F(9.5f); Size = new Size(200, 38); Open.Speed = 0.22f; }
        protected override void OnMouseEnter(EventArgs e) { hov.To(1, this); Sfx.Hover(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hov.To(0, this); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { if (Open.Target > 0.5f) { Sfx.Play("close", 0.45); Close(); } else { Sfx.Play("open", 0.45); OpenList(); } base.OnClick(e); }

        void OpenList()
        {
            var f = FindForm(); if (f == null) return;
            if (list == null) { list = new DropList(this); f.Controls.Add(list); }
            list.Location = f.PointToClient(PointToScreen(new Point(0, Height + 6)));
            list.Width = Width; list.Visible = true; list.BringToFront();
            Open.To(1, this); list.Animate();
            DropFilter.Active = this;
        }

        public void Close()
        {
            Open.To(0, this); if (list != null) list.Animate();
            if (DropFilter.Active == this) DropFilter.Active = null;
        }

        internal void Pick(int i) { Sfx.Play("pick", 0.5); Selected = i; Invalidate(); Close(); if (Changed != null) Changed(i); }
        internal bool Contains(Point screen) { return RectangleToScreen(ClientRectangle).Contains(screen) || (list != null && list.Visible && list.RectangleToScreen(list.ClientRectangle).Contains(screen)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; PaintUnder(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var b = new SolidBrush(C.CardHi)) using (var p = C.Round(r, 10)) g.FillPath(b, p);
            using (var pen = new Pen(C.Lerp(C.Lerp(C.Line, C.Accent, hov.V * 0.7f), C.Accent, Open.V), 1.3f)) using (var p = C.Round(r, 10)) g.DrawPath(pen, p);
            string txt = Items.Length > 0 ? Items[Selected] : "";
            TextRenderer.DrawText(g, txt, Font, new Rectangle(14, 0, Width - 40, Height), C.Text, TextFormatFlags.VerticalCenter);
            // flecha que gira al abrir
            float cx = Width - 20, cy = Height / 2f, s = 4.5f;
            var st = g.Save();
            g.TranslateTransform(cx, cy); g.RotateTransform(180 * Open.V);
            using (var pen = new Pen(C.Lerp(C.Dim, C.Pink, Math.Max(hov.V, Open.V)), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(-s, -s / 2), new PointF(0, s / 2), new PointF(s, -s / 2) });
            g.Restore(st);
        }
    }

    class DropList : Control
    {
        readonly Dropdown owner; readonly Smooth[] hov; int hover = -1; const int IH = 32;
        public DropList(Dropdown owner)
        {
            this.owner = owner; hov = owner.Items.Select(_ => new Smooth()).ToArray();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; Font = C.F(9.5f); Visible = false; Height = 1;
        }
        int Full { get { return owner.Items.Length * IH + 10; } }

        public void Animate()
        {
            Anim.Add(() =>
            {
                float v = owner.Open.V;
                Height = Math.Max(1, (int)(Full * Anim.OutCubic(v)));
                using (var p = C.Round(new RectangleF(0, 0, Width, Height), 10)) Region = new Region(p);
                Invalidate();
                bool done = Math.Abs(owner.Open.Target - v) < 0.01f;
                if (done && owner.Open.Target < 0.5f) Visible = false;
                return !done;
            });
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = (e.Y - 5) / IH; if (h < 0 || h >= owner.Items.Length) h = -1;
            if (h != hover) { if (h >= 0) Sfx.Hover(); hover = h; for (int i = 0; i < hov.Length; i++) hov[i].To(i == h ? 1 : 0, this); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; foreach (var h in hov) h.To(0, this); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (hover >= 0) owner.Pick(hover); base.OnMouseClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(C.CardHi); g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < owner.Items.Length; i++)
            {
                var r = new RectangleF(5, 5 + i * IH, Width - 10, IH - 2);
                if (hov[i].V > 0.01f)
                    using (var b = new SolidBrush(Color.FromArgb((int)(255 * hov[i].V), 58, 46, 96))) using (var p = C.Round(r, 7)) g.FillPath(b, p);
                bool sel = i == owner.Selected;
                TextRenderer.DrawText(g, owner.Items[i], sel ? C.FS(9.5f) : Font, new Rectangle(16, (int)r.Y, Width - 50, (int)r.Height),
                    sel ? Color.White : C.Lerp(C.Dim, C.Text, hov[i].V), TextFormatFlags.VerticalCenter);
                if (sel)
                    using (var pen = new Pen(C.Pink, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        float cx = Width - 26, cy = r.Y + r.Height / 2;
                        g.DrawLines(pen, new[] { new PointF(cx - 5, cy), new PointF(cx - 1.5f, cy + 3.5f), new PointF(cx + 5, cy - 3.5f) });
                    }
            }
            using (var pen = new Pen(C.Accent, 1.5f)) using (var p = C.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Full - 1.5f), 10)) g.DrawPath(pen, p);
        }
    }

    // Cierra la lista desplegable al hacer clic fuera de ella
    class DropFilter : IMessageFilter
    {
        public static Dropdown Active;
        public bool PreFilterMessage(ref Message m)
        {
            if (Active != null && (m.Msg == 0x201 || m.Msg == 0x204) && !Active.Contains(Cursor.Position)) Active.Close();
            return false;
        }
    }

    // Capa de transición entre pantallas (fundido + deslizamiento)
    class Overlay : Control
    {
        public Bitmap Old, New; public float P;
        public Overlay() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(C.Bg);
            float t = Anim.OutCubic(P);
            C.DrawAlpha(g, New, 0, (1 - t) * 18, t);
            C.DrawAlpha(g, Old, 0, -t * 10, 1 - t);
        }
    }

#if !XHAIR && !SCOPE
    // =====================================================================
    //  Ventana principal
    // =====================================================================
    class MainForm : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);

        static readonly string KeyFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CoreusHWID", "key.txt");

        Page header, pLoading, pLogin, pLogging, pHome, pSpoof, pDevice, pHwid, pRun, pRestart, pDone, pSettings, current;
        Page[] mainPages; NavBar nav; int navIdx, prevIdx;
        Card keyCard; int keyCardX; TextBox keyBox; CheckMark remember; bool fmt, shaking;
        Lbl loginErr, loggingStep, recentLbl, homeStatus, lastSpoofLbl, runStep, runPct, restartSub, doneSub;
        Pill hwidStatus, homePill; ProgressBarX runBar; Ring ring; SuccessMark success; ToastCtl toast; Overlay overlay;
        Toggle tRestart, tTraces, tMac, tDisk, tStealth, tcReg, tcTemp, tcCache, tcLogs, tcRestart;
        Segmented modeSel; Panel optHwid, optTraces; readonly List<Control> hwidGroup = new List<Control>(), tracesGroup = new List<Control>();
        Page pClean; SuccessMark cleanMark; Lbl cleanTitle, cleanStep, cleanPct; ProgressBarX cleanBar; RButton cleanBack;
        readonly Lbl[] cleanCount = new Lbl[6]; readonly Pill[] cleanState = new Pill[6];
        readonly Dictionary<string, Lbl> vals = new Dictionary<string, Lbl>(), idVal = new Dictionary<string, Lbl>(),
            runVal = new Dictionary<string, Lbl>(), doneOld = new Dictionary<string, Lbl>(), doneNew = new Dictionary<string, Lbl>();
        readonly Dictionary<string, Pill> idState = new Dictionary<string, Pill>();
        readonly Dictionary<string, string> hwVals = new Dictionary<string, string>();
        readonly List<string> recent = new List<string>();
        bool busy, deviceShown, closing, showToasts = true; int transId, toastId;

        public MainForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Coreus HWID"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            BackColor = C.Bg; ClientSize = new Size(700, 460); DoubleBuffered = true; Opacity = 0;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Ids.Load(); Sfx.On = Ids.Sound;
            header = NewPage(0, 0, 700, 60); header.Visible = true; BuildHeader();
            pLoading = NewPage(0, 60, 700, 400); BuildLoading();
            pLogin = NewPage(0, 60, 700, 400); BuildLogin();
            pLogging = NewPage(0, 60, 700, 400); BuildLogging();
            pHome = NewPage(0, 60, 700, 400); BuildHome();
            pSpoof = NewPage(0, 60, 700, 400); BuildSpoofer();
            pDevice = NewPage(0, 60, 700, 400); BuildDevice();
            pHwid = NewPage(0, 60, 700, 400); BuildHwid();
            pRun = NewPage(0, 60, 700, 400); BuildRun();
            pRestart = NewPage(0, 60, 700, 400); BuildRestart();
            pDone = NewPage(0, 60, 700, 400); BuildDone();
            pSettings = NewPage(0, 60, 700, 400); BuildSettings();
            pClean = NewPage(0, 60, 700, 400); BuildClean();
            mainPages = new[] { pHome, pSpoof, pDevice, pHwid, pSettings };

            overlay = new Overlay { Bounds = new Rectangle(0, 60, 700, 400), Visible = false }; Controls.Add(overlay);
            toast = new ToastCtl { Location = new Point(190, 470), Visible = false }; Controls.Add(toast);

            RefreshIds();
            ShowPage(pLoading, false);
            ResumeLayout(false);
        }

        // Programa oculto: Shift+T abre Coreus Scope dentro de este mismo proceso
        ScopeForm scope;
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Shift | Keys.T) && !(ActiveControl is TextBox))
            {
                if (scope == null || scope.IsDisposed) scope = new ScopeForm(true);
                scope.ShowWindow();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Region = new Region(C.Round(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 16));
            Fx.Init(ClientSize);
            Anim.Start();
            Anim.Frame += () =>
            {
                Fx.Step(ClientSize);
                header.Invalidate(false);
                if (current != null && !overlay.Visible) current.Invalidate(false);
                foreach (var c in Fx.Live.ToArray())
                {
                    var live = c as ILive;
                    if (live != null && live.OnBg && c.Visible && c.IsHandleCreated && !(overlay.Visible && c.TopLevelControl == this && IsUnderOverlay(c))) c.Invalidate();
                }
            };
        }

        bool IsUnderOverlay(Control c) { for (var x = c; x != null; x = x.Parent) if (x is Page && x != header) return true; return false; }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Sfx.Play("winOpen", 0.45); Anim.Tween(320, t => Opacity = Anim.OutCubic(t));
            var th = new System.Threading.Thread(() =>
            {
                var sw = Stopwatch.StartNew();
                var hw = Hw.Gather();
                int rest = 3000 - (int)sw.ElapsedMilliseconds;
                if (rest > 0) System.Threading.Thread.Sleep(rest);
                try { BeginInvoke((Action)(() => { FillValues(hw); ShowLogin(); })); } catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void FadeClose()
        {
            if (closing) return; closing = true; Sfx.Play("winClose", 0.5);
            Anim.Tween(380, t => Opacity = 1 - t, Close);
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

        // Avisos de "simulación": se pueden ocultar desde Ajustes
        readonly List<Control> notices = new List<Control>();
        Lbl Notice(Lbl l) { notices.Add(l); l.Visible = Ids.Notices; return l; }
        void ApplyNotices() { foreach (var n in notices) n.Visible = Ids.Notices; }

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

        static void Clickable(Card c, Action a)
        {
            c.Cursor = Cursors.Hand;
            EventHandler enter = (s, e) => { if (c.Hov.Target < 0.5f) Sfx.Hover(); c.Hov.To(1, c); };
            EventHandler leave = (s, e) => { if (!c.ClientRectangle.Contains(c.PointToClient(Cursor.Position))) c.Hov.To(0, c); };
            EventHandler click = (s, e) => { Sfx.Play("click", 0.5); a(); };
            c.MouseEnter += enter; c.MouseLeave += leave; c.Click += click;
            foreach (Control ch in c.Controls) { ch.Cursor = Cursors.Hand; ch.MouseEnter += enter; ch.MouseLeave += leave; ch.Click += click; }
        }

        // Texto que se "descifra" (o se escribe) hasta el valor final
        static void Decrypt(Label l, string final, int delay, bool scramble = true, int ms = 520)
        {
            var sw = Stopwatch.StartNew();
            Anim.Add(() =>
            {
                long t = sw.ElapsedMilliseconds - delay;
                if (t < 0) { if (scramble) l.Text = Ids.Scramble(final); else l.Text = ""; return true; }
                float p = Math.Min(1, t / (float)ms);
                int n = (int)(final.Length * Anim.OutCubic(p));
                l.Text = final.Substring(0, n) + (scramble ? Ids.Scramble(final.Substring(n)) : "");
                return p < 1;
            });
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

        // Fundido + deslizamiento de la pantalla actual a lo que deje "swap"
        void Crossfade(Action swap)
        {
            var oldBmp = Snap(current);
            if (overlay.Old != null) overlay.Old.Dispose();
            if (overlay.New != null) overlay.New.Dispose();
            overlay.Old = oldBmp; overlay.New = null; overlay.P = 0; overlay.Visible = true; overlay.BringToFront(); overlay.Refresh();
            swap();
            overlay.New = Snap(current);
            int id = ++transId;
            Anim.Tween(280, t => { if (id == transId) { overlay.P = t; overlay.Invalidate(); } },
                () => { if (id == transId) overlay.Visible = false; });
        }

        void ShowToast(string msg)
        {
            if (!showToasts) return;
            int id = ++toastId;
            toast.Text = msg; toast.Visible = true; toast.BringToFront(); Sfx.Play("toast", 0.4);
            int x = (ClientSize.Width - toast.Width) / 2, from = ClientSize.Height + 6, to = ClientSize.Height - toast.Height - 14;
            Anim.Tween(420, t => { if (id == toastId) toast.Location = new Point(x, (int)(from + (to - from) * Anim.OutBack(t))); });
            Anim.After(2700, () =>
            {
                if (id != toastId) return;
                Anim.Tween(260, t => { if (id == toastId) toast.Location = new Point(x, (int)(to + (from - to) * Anim.InOut(t))); },
                    () => { if (id == toastId) toast.Visible = false; });
            });
        }

        void Go(int i)
        {
            if (i != navIdx) prevIdx = navIdx;
            navIdx = i; nav.Select(i);
            ShowPage(mainPages[i]);
            if (i == 3) RevealIds();
            if (i == 2 && !deviceShown) { deviceShown = true; RevealDevice(); }
        }

        void AddRecent(string s)
        {
            recent.Insert(0, DateTime.Now.ToString("HH:mm") + "   " + s);
            if (recent.Count > 4) recent.RemoveAt(4);
            recentLbl.Text = string.Join("\n", recent);
            recentLbl.ForeColor = C.Text;
        }

        void FillValues(Dictionary<string, string> hw)
        {
            foreach (var kv in hw) hwVals[kv.Key] = kv.Value;
            foreach (var kv in vals) { string v; if (hw.TryGetValue(kv.Key, out v)) kv.Value.Text = v; }
        }

        void RevealDevice()
        {
            int i = 0;
            foreach (var kv in vals) { string v; if (hwVals.TryGetValue(kv.Key, out v)) Decrypt(kv.Value, v, 120 + i++ * 70, false, 420); }
        }

        void RevealIds() { for (int i = 0; i < Ids.Keys.Length; i++) Decrypt(idVal[Ids.Keys[i]], Ids.V[Ids.Keys[i]], 150 + i * 70); }

        void RefreshIds()
        {
            homeStatus.Text = Ids.Spoofed ? "Spoofeado" : "No spoofeado";
            homeStatus.ForeColor = Ids.Spoofed ? C.Green : C.Red;
            homePill.Text = Ids.Spoofed ? "● PROTEGIDO" : "● SIN PROTEGER"; homePill.Tint = Ids.Spoofed ? C.Green : C.Red;
            lastSpoofLbl.Text = Ids.LastSpoof == "" ? "Último spoof:  nunca" : "Último spoof:  " + Ids.LastSpoof;
            hwidStatus.Text = Ids.Spoofed ? "● Spoofeado" : "● No spoofeado"; hwidStatus.Tint = Ids.Spoofed ? C.Green : C.Red;
            foreach (var k in Ids.Keys)
            {
                idVal[k].Text = Ids.V[k];
                idState[k].Text = Ids.Spoofed ? "MODIFICADO" : "ORIGINAL";
                idState[k].Tint = Ids.Spoofed ? C.Green : C.Red;
            }
        }

        // ---------- Cabecera ----------
        void BuildHeader()
        {
            var logo = Add(header, new LogoBox { Size = new Size(38, 38) }, 16, 11); logo.MouseDown += Drag;
            var t1 = L(header, "Coreus", 58, 14, C.FS(15), C.Text); t1.MouseDown += Drag;
            var t2 = L(header, "HWID", 58 + TextRenderer.MeasureText("Coreus", C.FS(15)).Width - 6, 14, C.FS(15), C.Pink); t2.MouseDown += Drag;

            nav = new NavBar(new[] { "Inicio", "Spoofer", "Equipo", "HWID", "Ajustes" }) { Visible = false };
            Add(header, nav, 200, 12);
            nav.Changed += i => Go(i);

            var min = Add(header, new WinBtn(false), 624, 15); min.Click += (s, e) => { Sfx.Play("winMin", 0.5); WindowState = FormWindowState.Minimized; };
            var close = Add(header, new WinBtn(true), 658, 15); close.Click += (s, e) => FadeClose();
        }

        // ---------- Carga ----------
        void BuildLoading()
        {
            Add(pLoading, new LogoBox { Size = new Size(170, 170), Pulse = true }, 265, 22);
            Add(pLoading, new WordLoader { Size = new Size(320, 40) }, 190, 206);
            Center(pLoading, "Coreus HWID", 262, C.FS(20), C.Text);
            Center(pLoading, "v2.0  ·  Test Lab", 302, C.F(9), C.Dim);
        }

        // ---------- Login ----------
        void BuildLogin()
        {
            Add(pLogin, new LogoBox { Size = new Size(100, 100), Pulse = true }, 300, -6);
            Center(pLogin, "Bienvenido a Coreus HWID", 98, C.FS(18), C.Text);
            Center(pLogin, "Introduce tu clave de licencia para continuar", 134, C.F(9.5f), C.Dim);

            keyCard = NewCard(pLogin, 200, 166, 300, 46); keyCardX = 200;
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

            remember = Add(pLogin, new CheckMark { Text = "Recordar clave", Size = new Size(160, 24) }, 202, 222);
            var go = Btn(pLogin, "Iniciar sesión", 200, 256, 300, 44, true);
            go.Click += (s, e) => DoLogin();
            loginErr = Center(pLogin, "", 312, C.FS(9), C.Red);
            Notice(Center(pLogin, "Entorno de simulación  ·  Coreus no modifica tu equipo", 364, C.F(8.5f), C.Dim));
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
                if (remember.Checked) { Directory.CreateDirectory(Path.GetDirectoryName(KeyFile)); File.WriteAllText(KeyFile, keyBox.Text.Trim()); }
                else if (File.Exists(KeyFile)) File.Delete(KeyFile);
            }
            catch { }
            busy = true;
            Sfx.Play("confirm", 0.6); ShowPage(pLogging);
            string[] steps = { "Verificando licencia…", "Sincronizando perfil…", "Preparando módulos…" };
            for (int i = 0; i < steps.Length; i++) { int k = i; Anim.After(k * 650, () => { loggingStep.Text = steps[k]; if (k > 0) Sfx.Play("tick", 0.4); }); }
            Anim.After(steps.Length * 650, () =>
            {
                busy = false;
                nav.Alpha = 0; nav.Visible = true; nav.Select(0, false);
                Anim.Tween(400, t => { nav.Alpha = Anim.OutCubic(t); nav.Invalidate(); });
                navIdx = 0; prevIdx = 0; ShowPage(pHome);
                ShowToast("Sesión iniciada correctamente");
            });
        }

        void BuildLogging()
        {
            Add(pLogging, new LogoBox { Size = new Size(120, 120), Pulse = true }, 290, 6);
            Center(pLogging, "Coreus HWID", 128, C.FS(20), C.Text);
            Add(pLogging, new Spinner { Size = new Size(46, 46) }, 327, 182);
            loggingStep = Center(pLogging, "Verificando licencia…", 244, C.F(10), C.Dim);
        }

        // ---------- Inicio ----------
        void Crumb(Page p, string name)
        {
            var a = L(p, "Menú principal", 24, 6, C.F(9), C.Dim); a.Cursor = Cursors.Hand; a.Click += (s, e) => { Sfx.Play("back", 0.5); Go(0); };
            a.MouseEnter += (s, e) => a.ForeColor = C.Text; a.MouseLeave += (s, e) => a.ForeColor = C.Dim;
            L(p, "›   " + name, 24 + TextRenderer.MeasureText("Menú principal", C.F(9)).Width, 6, C.F(9), C.Pink);
        }

        void BuildHome()
        {
            Crumb(pHome, "Inicio");
            L(pHome, "Bienvenido de nuevo", 24, 30, C.F(10.5f), C.Dim);
            homeStatus = L(pHome, "", 22, 54, C.FS(20), C.Red);
            homePill = Add(pHome, new Pill(), 210, 66);
            L(pHome, "Licencia:  Lifetime  ·  Test Lab", 452, 38, C.F(9), C.Dim);
            lastSpoofLbl = L(pHome, "", 452, 58, C.F(9), C.Dim);

            var c1 = NewCard(pHome, 24, 100, 320, 110);
            L(c1, "SPOOF", 18, 14, C.FS(8), C.Pink);
            Add(c1, new Pill { Text = "RECOMENDADO", Tint = C.Accent }, 200, 12);
            L(c1, "Natural Spoof", 16, 34, C.FS(14), C.Text);
            L(c1, "Genera un nuevo conjunto de identificadores de hardware.", 18, 68, C.F(8.5f), C.Dim, 290, 34);
            Clickable(c1, () => { SetMode(0, false); Go(1); });

            var c2 = NewCard(pHome, 24, 220, 320, 110);
            L(c2, "TRACES", 18, 14, C.FS(8), C.Pink);
            L(c2, "Super Clean", 16, 34, C.FS(14), C.Text);
            L(c2, "Elimina trazas y registros asociados a tus identificadores.", 18, 68, C.F(8.5f), C.Dim, 290, 34);
            Clickable(c2, () => { SetMode(1, false); Go(1); });

            var r1 = NewCard(pHome, 364, 100, 312, 140);
            L(r1, "Actividad reciente", 16, 14, C.FS(11.5f), C.Text);
            recentLbl = L(r1, "Aún no hay actividad.", 18, 46, C.F(9), C.Dim, 280, 84);

            var r2 = NewCard(pHome, 364, 250, 312, 80);
            L(r2, "Novedades", 16, 12, C.FS(11.5f), C.Text);
            L(r2, "Interfaz animada, efecto nieve y motor de simulación 2.0", 18, 40, C.F(8.5f), C.Dim, 280, 34);

            Notice(L(pHome, "Test Lab  ·  Los identificadores son ficticios y nada modifica tu equipo.", 24, 346, C.F(8.5f), C.Dim));
        }

        // ---------- Spoofer ----------
        Toggle Opt(Control c, string title, string desc, int y, bool on)
        {
            L(c, title, 16, y, C.FS(9.5f), C.Text);
            L(c, desc, 16, y + 19, C.F(8), C.Dim, 200);
            var t = Add(c, new Toggle(), c.Width - 70, y + 4); t.Checked = on; return t;
        }

        void BuildSpoofer()
        {
            Crumb(pSpoof, "Spoofer");
            var o = NewCard(pSpoof, 24, 32, 300, 310);
            L(o, "Opciones de spoofing", 16, 14, C.FS(11.5f), C.Text);
            modeSel = Add(o, new Segmented(new[] { "HWID", "Traces" }) { Size = new Size(268, 34) }, 16, 46);
            modeSel.Changed += m => SetMode(m);

            // opciones de cada modo (paneles que se intercambian)
            optHwid = new Panel { Bounds = new Rectangle(0, 88, 300, 216), BackColor = C.Card }; o.Controls.Add(optHwid);
            tRestart = Opt(optHwid, "Reinicio rápido", "Reinicia el equipo al terminar", 4, true);
            tMac = Opt(optHwid, "Spoof de red", "Genera una nueva dirección MAC", 46, true);
            tDisk = Opt(optHwid, "Spoof de disco", "Cambia serial de disco y volumen", 88, true);
            tTraces = Opt(optHwid, "Limpiar trazas", "Limpieza rápida tras el spoof", 130, true);
            tStealth = Opt(optHwid, "Modo sigiloso", "Oculta el proceso durante el spoof", 172, false);

            optTraces = new Panel { Bounds = new Rectangle(0, 88, 300, 216), BackColor = C.Card, Visible = false }; o.Controls.Add(optTraces);
            tcReg = Opt(optTraces, "Registro de Windows", "Claves asociadas a identificadores", 4, true);
            tcTemp = Opt(optTraces, "Archivos temporales", "Temp, Prefetch y miniaturas", 46, true);
            tcCache = Opt(optTraces, "Caché de juegos", "Archivos de caché y crash dumps", 88, true);
            tcLogs = Opt(optTraces, "Logs de eventos", "Visor de eventos de Windows", 130, false);
            tcRestart = Opt(optTraces, "Reinicio rápido", "Reinicia el equipo al terminar", 172, false);

            // ---- modo HWID: tarjeta Natural Spoof ----
            var r = NewCard(pSpoof, 344, 32, 332, 310); hwidGroup.Add(r);
            L(r, "NATURAL SPOOF", 18, 14, C.FS(8), C.Pink);
            L(r, "Natural Spoof", 16, 32, C.FS(16), C.Text);
            L(r, "Genera nuevos identificadores para CPU, BIOS, placa base, disco y red.", 18, 70, C.F(8.5f), C.Dim, 296, 34);
            Add(r, new Pill { Text = "● Indetectable", Tint = C.Green }, 18, 110);
            Add(r, new Pill { Text = "Compatible", Tint = C.Accent }, 132, 110);
            L(r, "Perfil de placa base", 18, 146, C.FS(9), C.Text);
            Add(r, new Dropdown { Items = new[] { "ASUS", "MSI", "Gigabyte", "ASRock", "Otra" }, Size = new Size(296, 36) }, 18, 166);
            Btn(r, "Iniciar spoof", 18, 214, 296, 44, true).Click += (s, e) => StartSpoof();
            Notice(L(r, "Simulación: no se modifica ningún archivo ni la BIOS.", 18, 274, C.F(8), C.Dim, 296));

            // ---- modo Traces: Super Clean y Deep Clean ----
            var sc = NewCard(pSpoof, 344, 32, 332, 150); tracesGroup.Add(sc); sc.Visible = false;
            L(sc, "TRACES", 18, 14, C.FS(8), C.Pink);
            Add(sc, new Pill { Text = "RÁPIDO", Tint = C.Accent }, 262, 12);
            L(sc, "Super Clean", 16, 32, C.FS(15), C.Text);
            L(sc, "Elimina las trazas más comunes de registro, temporales y caché.", 18, 64, C.F(8.5f), C.Dim, 296, 32);
            Add(sc, new Pill { Text = "⏱ ≈ 30 s", Tint = C.Dim }, 18, 102);
            Btn(sc, "Limpiar", 204, 98, 110, 34, true).Click += (s, e) => StartClean(false);

            var dc = NewCard(pSpoof, 344, 192, 332, 150); tracesGroup.Add(dc); dc.Visible = false;
            L(dc, "TRACES", 18, 14, C.FS(8), C.Pink);
            Add(dc, new Pill { Text = "PROFUNDO", Tint = C.Pink }, 246, 12);
            L(dc, "Deep Clean", 16, 32, C.FS(15), C.Text);
            L(dc, "Análisis completo del disco: Prefetch, red y logs. Compatible con la mayoría de juegos.", 18, 64, C.F(8.5f), C.Dim, 296, 32);
            Add(dc, new Pill { Text = "⏱ ≈ 5 min", Tint = C.Dim }, 18, 102);

            Btn(dc, "Limpiar a fondo", 204, 98, 110, 34, true).Click += (s, e) => StartClean(true);
        }

        // Cambia entre HWID y Traces con fundido
        void SetMode(int m, bool animate = true)
        {
            modeSel.Select(m, false);
            Action swap = () =>
            {
                optHwid.Visible = m == 0; optTraces.Visible = m == 1;
                foreach (var c in hwidGroup) c.Visible = m == 0;
                foreach (var c in tracesGroup) c.Visible = m == 1;
            };
            if (animate && current == pSpoof && IsHandleCreated) Crossfade(swap); else swap();
        }

        // ---------- Limpieza de trazas (visual) ----------
        static readonly System.Globalization.CultureInfo Es = new System.Globalization.CultureInfo("es-ES");
        static readonly string[] CleanNames = { "Registro de Windows", "Archivos temporales", "Prefetch", "Caché de juegos", "Logs de eventos", "Caché DNS y red" };
        static readonly string[] CleanUnits = { "entradas", "MB", "archivos", "MB", "registros", "entradas" };

        void BuildClean()
        {
            cleanMark = Add(pClean, new SuccessMark { Size = new Size(56, 56), Visible = false }, 322, 0);
            cleanTitle = Center(pClean, "Limpiando trazas", 8, C.FS(18), C.Text);
            cleanStep = Center(pClean, "", 46, C.F(10), C.Pink);
            cleanBar = Add(pClean, new ProgressBarX { Size = new Size(470, 10) }, 100, 82);
            cleanPct = L(pClean, "0 %", 582, 76, C.FS(9), C.Dim);
            var c = NewCard(pClean, 24, 108, 652, 232);
            for (int i = 0; i < CleanNames.Length; i++)
            {
                int y = 12 + i * 36;
                L(c, CleanNames[i], 18, y + 6, C.FS(9.5f), C.Text, 200);
                cleanCount[i] = L(c, "", 250, y + 5, C.Mono(10.5f), C.Text, 260);
                cleanState[i] = Add(c, new Pill(), 540, y + 5);
                if (i > 0) c.Controls.Add(new Panel { Bounds = new Rectangle(16, y, 620, 1), BackColor = C.Line });
            }
            cleanBack = Btn(pClean, "Volver al Spoofer", 260, 350, 180, 38, true);
            cleanBack.Click += (s, e) => { nav.Visible = true; Go(1); };
        }

        void StartClean(bool deep)
        {
            if (busy) return; busy = true;
            var rnd = new Random();
            bool[] on = { tcReg.Checked, tcTemp.Checked, deep, tcCache.Checked, tcLogs.Checked, deep };
            int[] target = { rnd.Next(180, 1400), rnd.Next(300, 4200), rnd.Next(60, 420), rnd.Next(120, 2600), rnd.Next(500, 9000), rnd.Next(40, 380) };
            var active = Enumerable.Range(0, CleanNames.Length).Where(i => on[i]).ToList();
            if (active.Count == 0) { ShowToast("Activa al menos una opción de Traces"); busy = false; return; }

            for (int i = 0; i < CleanNames.Length; i++)
            {
                cleanCount[i].Text = on[i] ? "0 " + CleanUnits[i] : "—";
                cleanCount[i].ForeColor = on[i] ? C.Text : C.Dim;
                cleanState[i].Text = on[i] ? "PENDIENTE" : "OMITIDO"; cleanState[i].Tint = on[i] ? C.Dim : Color.FromArgb(90, 84, 116);
            }
            cleanTitle.Text = deep ? "Deep Clean en curso" : "Super Clean en curso";
            cleanMark.Visible = false; cleanBack.Visible = false; cleanTitle.Top = 8; cleanStep.Top = 46; cleanBar.Visible = true; cleanPct.Visible = true;
            cleanBar.Value.Set(0); cleanPct.Text = "0 %";
            Sfx.Play("cleanStart", 0.5); nav.Visible = false; ShowPage(pClean);

            int total = deep ? 9000 : 5000; var sw = Stopwatch.StartNew();
            Anim.Add(() =>
            {
                float p = Math.Min(1, sw.ElapsedMilliseconds / (float)total);
                cleanBar.Value.To(p, cleanBar); cleanPct.Text = (int)(p * 100) + " %";
                for (int a = 0; a < active.Count; a++)
                {
                    int i = active[a];
                    float s0 = a / (float)active.Count, s1 = (a + 1) / (float)active.Count;
                    float q = Math.Max(0, Math.Min(1, (p - s0) / (s1 - s0)));
                    if (q > 0 && q < 1) { cleanStep.Text = "Analizando " + CleanNames[i].ToLower() + "…"; cleanState[i].Text = "LIMPIANDO"; cleanState[i].Tint = C.Accent; }
                    cleanCount[i].Text = ((int)(target[i] * Anim.OutCubic(q))).ToString("N0", Es) + " " + CleanUnits[i];
                    if (q >= 1 && cleanState[i].Text != "LIMPIO") { cleanState[i].Text = "LIMPIO"; cleanState[i].Tint = C.Green; Sfx.Play("lock", 0.45); }
                }
                if (p < 1) return true;

                int items = active.Where(i => CleanUnits[i] != "MB").Sum(i => target[i]);
                int mb = active.Where(i => CleanUnits[i] == "MB").Sum(i => target[i]);
                AddRecent((deep ? "Deep Clean" : "Super Clean") + "  ·  " + items.ToString("N0", Es) + " elementos");
                Action finish = () =>
                {
                    busy = false; ShowPage(pClean);
                    cleanTitle.Text = "Limpieza completada"; cleanTitle.Top = 58;
                    cleanStep.Text = items.ToString("N0", Es) + " elementos y " + (mb / 1024.0).ToString("0.0") + " GB eliminados" + (Ids.Notices ? "  ·  simulación" : "");
                    cleanStep.Top = 92; cleanBar.Visible = false; cleanPct.Visible = false;
                    cleanMark.Visible = true; cleanMark.Play(); Sfx.Play("success", 0.6); cleanBack.Visible = true;
                    ShowToast("Limpieza completada");
                };
                if (tcRestart.Checked) Anim.After(400, () => FakeRestart(finish)); else Anim.After(400, finish);
                return false;
            });
        }

        // ---------- Equipo ----------
        void Rows(Card c, string[,] rows, int y0)
        {
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                int y = y0 + i * 42;
                L(c, rows[i, 0], 18, y, C.FS(7.5f), C.Dim);
                vals[rows[i, 1]] = L(c, "…", 16, y + 15, C.F(9.5f), C.Text, c.Width - 32);
            }
        }

        void BuildDevice()
        {
            Crumb(pDevice, "Equipo");
            var hw = NewCard(pDevice, 24, 32, 320, 310);
            L(hw, "Sistema", 16, 14, C.FS(11.5f), C.Text);
            Rows(hw, new string[,] { { "FABRICANTE", "mbMaker" }, { "PLACA BASE", "mbModel" }, { "PROCESADOR", "cpuName" }, { "GRÁFICA", "gpu" }, { "MEMORIA RAM", "ram" }, { "ALMACENAMIENTO", "diskModel" } }, 48);

            var win = NewCard(pDevice, 356, 32, 320, 216);
            L(win, "Windows", 16, 14, C.FS(11.5f), C.Text);
            Rows(win, new string[,] { { "SISTEMA", "os" }, { "COMPILACIÓN", "build" }, { "ARQUITECTURA", "arch" }, { "ADAPTADOR DE RED", "net" } }, 48);

            Btn(pDevice, "Ver identificadores de hardware   →", 356, 258, 320, 84, false).Click += (s, e) => Go(3);
        }

        // ---------- HWID ----------
        void BuildHwid()
        {
            Crumb(pHwid, "HWID");
            L(pHwid, "Identificadores de hardware", 22, 30, C.FS(15), C.Text);
            hwidStatus = Add(pHwid, new Pill(), 24, 64);
            Btn(pHwid, "←  Volver", 446, 34, 104, 36, false).Click += (s, e) => Go(prevIdx == 3 ? 0 : prevIdx);            Btn(pHwid, "Spoofear", 566, 34, 110, 36, true).Click += (s, e) => Go(1);

            var c = NewCard(pHwid, 24, 98, 652, 282);
            for (int i = 0; i < Ids.Keys.Length; i++)
            {
                int y = 10 + i * 38; string k = Ids.Keys[i];
                L(c, Ids.Names[i], 18, y + 9, C.FS(9), C.Text, 130);
                idVal[k] = L(c, "", 154, y + 8, C.Mono(10.5f), C.Text, 370);
                idState[k] = Add(c, new Pill(), 540, y + 8);
                if (i > 0) c.Controls.Add(new Panel { Bounds = new Rectangle(16, y, 620, 1), BackColor = C.Line });
            }
        }

        // ---------- Proceso de spoof ----------
        void BuildRun()
        {
            Center(pRun, "Aplicando spoof", 8, C.FS(18), C.Text);
            runStep = Center(pRun, "", 46, C.F(10), C.Pink);
            runBar = Add(pRun, new ProgressBarX { Size = new Size(470, 10) }, 100, 82);
            runPct = L(pRun, "0 %", 582, 76, C.FS(9), C.Dim);
            var c = NewCard(pRun, 24, 108, 652, 276);
            for (int i = 0; i < Ids.Keys.Length; i++)
            {
                int y = 14 + i * 37;
                L(c, Ids.Names[i], 18, y + 2, C.FS(9.5f), C.Dim, 150);
                runVal[Ids.Keys[i]] = L(c, "", 180, y, C.Mono(11), C.Text, 450);
            }
        }

        void BuildRestart()
        {
            Center(pRestart, "Reiniciando equipo", 30, C.FS(18), C.Text);
            ring = Add(pRestart, new Ring { Size = new Size(140, 140) }, 280, 90);
            restartSub = Center(pRestart, "Reinicio rápido  ·  simulado", 252, C.F(9.5f), C.Dim);
        }

        void BuildDone()
        {
            success = Add(pDone, new SuccessMark { Size = new Size(72, 72) }, 314, 0);
            Center(pDone, "Spoof completado", 74, C.FS(18), C.Text);
            doneSub = Center(pDone, "", 110, C.F(9), C.Dim);
            var c = NewCard(pDone, 24, 138, 652, 206);
            L(c, "IDENTIFICADOR", 18, 10, C.FS(7.5f), C.Dim); L(c, "ANTES", 140, 10, C.FS(7.5f), C.Dim); L(c, "AHORA", 396, 10, C.FS(7.5f), C.Dim);
            for (int i = 0; i < Ids.Keys.Length; i++)
            {
                int y = 32 + i * 24; string k = Ids.Keys[i];
                L(c, Ids.Names[i], 18, y, C.FS(9), C.Text, 118);
                doneOld[k] = L(c, "", 140, y, C.Mono(8.5f, FontStyle.Strikeout), C.Dim, 252);
                doneNew[k] = L(c, "", 396, y, C.Mono(8.5f, FontStyle.Bold), C.Pink, 250);
            }
            Btn(pDone, "Ver identificadores", 180, 354, 160, 38, false).Click += (s, e) => { nav.Visible = true; Go(3); };
            Btn(pDone, "Volver al inicio", 360, 354, 160, 38, true).Click += (s, e) => { nav.Visible = true; Go(0); };
        }

        // ---------- Ajustes ----------
        void BuildSettings()
        {
            Crumb(pSettings, "Ajustes");
            var ui = NewCard(pSettings, 24, 32, 320, 246);
            L(ui, "Interfaz", 16, 14, C.FS(11.5f), C.Text);
            var tNotices = SettingRow(ui, "Avisos de simulación", "Muestra las notas de que todo es simulado", 50, Ids.Notices);
            tNotices.Changed += () => { Ids.Notices = tNotices.Checked; ApplyNotices(); Ids.Save(); };
            var tSnow = SettingRow(ui, "Efecto nieve", "Copos animados en el fondo", 96, Ids.Snow);
            tSnow.Changed += () => { Ids.Snow = tSnow.Checked; Ids.Save(); Invalidate(true); };
            var tSounds = SettingRow(ui, "Notificaciones", "Mostrar avisos al completar acciones", 142, true);
            tSounds.Changed += () => showToasts = tSounds.Checked;
            var tSfx = SettingRow(ui, "Efectos de sonido", "Sonidos al pulsar botones y acciones", 188, Ids.Sound);
            tSfx.Changed += () => { Ids.Sound = tSfx.Checked; Sfx.On = Ids.Sound; Ids.Save(); if (Sfx.On) Sfx.Play("toggleOn", 0.55); };

            var acc = NewCard(pSettings, 24, 288, 320, 54);
            L(acc, "Cuenta", 16, 6, C.FS(11), C.Text);
            L(acc, "Licencia Lifetime  ·  activa", 16, 29, C.F(8.5f), C.Dim);
            Btn(acc, "Cerrar sesión", 186, 10, 120, 34, false).Click += (s, e) => Logout();

            var ab = NewCard(pSettings, 356, 32, 320, 310);
            Add(ab, new LogoBox { Size = new Size(64, 64) }, 16, 16);
            L(ab, "Coreus HWID", 90, 22, C.FS(14), C.Text);
            L(ab, "Versión 2.0  ·  Test Lab", 92, 50, C.F(9), C.Pink);
            L(ab, "Proyecto de práctica de interfaz y reversing (crackme). Los identificadores que muestra son generados y ninguna acción modifica el sistema.",
                18, 98, C.F(8.5f), C.Dim, 286, 70);
            L(ab, "Componentes inspirados en Uiverse.io (MIT): interruptor de Yaya12085 y loader de kennyotsu.", 18, 176, C.F(8), C.Dim, 286, 40);
            Btn(ab, "Restablecer identificadores", 18, 236, 286, 38, false).Click += (s, e) =>
            {
                foreach (var k in Ids.Keys) Ids.V[k] = Ids.Gen(k);
                Ids.Spoofed = false; Ids.LastSpoof = ""; Ids.Save(); RefreshIds(); Sfx.Play("reset", 0.55);
                AddRecent("Identificadores restablecidos");
                ShowToast("Identificadores restablecidos");
            };
        }

        Toggle SettingRow(Card c, string title, string desc, int y, bool on)
        {
            L(c, title, 16, y, C.FS(9.5f), C.Text);
            L(c, desc, 16, y + 19, C.F(8), C.Dim, 220);
            var t = Add(c, new Toggle(), c.Width - 70, y + 4); t.Checked = on; return t;
        }

        void Logout()
        {
            try { if (File.Exists(KeyFile)) File.Delete(KeyFile); } catch { }
            Sfx.Play("back", 0.5); keyBox.Text = ""; remember.Checked = false;
            Anim.Tween(250, t => { nav.Alpha = 1 - t; nav.Invalidate(); }, () => nav.Visible = false);
            ShowPage(pLogin); keyBox.Focus();
        }

        void StartSpoof()
        {
            if (busy) return; busy = true;
            var old = new Dictionary<string, string>(Ids.V);
            var change = new List<string> { "cpu", "bios", "mb", "uuid" };
            if (tDisk.Checked) { change.Add("disk"); change.Add("vol"); }
            if (tMac.Checked) change.Add("mac");

            var steps = new List<string> { "Leyendo tabla SMBIOS…", "Generando identificadores…", "Escribiendo perfil de placa base…" };
            if (tTraces.Checked) steps.Add("Limpiando trazas…");
            if (tMac.Checked) steps.Add("Aplicando nueva dirección MAC…");
            if (tDisk.Checked) steps.Add("Actualizando disco y volumen…");
            if (tStealth.Checked) steps.Add("Activando modo sigiloso…");
            steps.Add("Verificando cambios…");

            foreach (var k in Ids.Keys) { runVal[k].Text = old[k]; runVal[k].ForeColor = change.Contains(k) ? C.Text : C.Dim; }
            runBar.Value.Set(0); runPct.Text = "0 %"; runStep.Text = steps[0];
            Sfx.Play("spoofStart", 0.55); nav.Visible = false; ShowPage(pRun);

            int per = 700, total = steps.Count * per; var sw = Stopwatch.StartNew(); long lastScr = 0;
            Anim.Add(() =>
            {
                long ms = sw.ElapsedMilliseconds; float p = Math.Min(1, ms / (float)total);
                runBar.Value.To(p, runBar); runPct.Text = (int)(p * 100) + " %";
                string st = steps[Math.Min((int)(ms / per), steps.Count - 1)]; if (runStep.Text != st) { runStep.Text = st; Sfx.Play("tick", 0.4); }
                if (ms - lastScr > 55)
                {
                    lastScr = ms;
                    foreach (var k in change)
                    {
                        // cada ID se "fija" en orden a lo largo del proceso
                        float lockAt = 0.35f + 0.55f * change.IndexOf(k) / change.Count;
                        if (p < lockAt) runVal[k].Text = Ids.Gen(k);
                        else if (!Ids.V[k].Equals(runVal[k].Tag)) { Ids.V[k] = Ids.Gen(k); runVal[k].Tag = Ids.V[k]; Sfx.Play("lock", 0.45); runVal[k].Text = Ids.V[k]; runVal[k].ForeColor = C.Pink; }
                    }
                }
                if (p < 1) return true;

                foreach (var k in change) { runVal[k].Text = Ids.V[k]; runVal[k].ForeColor = C.Pink; runVal[k].Tag = null; }
                Ids.Spoofed = true; Ids.LastSpoof = DateTime.Now.ToString("dd/MM HH:mm"); Ids.Save(); RefreshIds();
                foreach (var k in Ids.Keys) { doneOld[k].Text = old[k]; doneNew[k].Text = ""; }
                doneSub.Text = change.Count + " identificadores nuevos generados" + (Ids.Notices ? "  ·  simulación" : "");
                AddRecent("Natural Spoof  ·  " + change.Count + " IDs");
                if (tTraces.Checked) AddRecent("Super Clean  ·  trazas limpiadas");
                Anim.After(450, () => { if (tRestart.Checked) FakeRestart(() => ShowDone(change)); else ShowDone(change); });
                return false;
            });
        }

        void FakeRestart(Action then)
        {
            ShowPage(pRestart);
            ring.Done = 0; ring.Frac = 1; ring.Number = "3"; Sfx.Play("count", 0.6); restartSub.Text = Ids.Notices ? "Reinicio rápido  ·  simulado" : "Reinicio rápido";
            var sw = Stopwatch.StartNew();
            Anim.Add(() =>
            {
                float t = sw.ElapsedMilliseconds / 1000f, left = Math.Max(0, 3 - t);
                string num = ((int)Math.Ceiling(left)).ToString(); if (left > 0 && num != ring.Number) Sfx.Play("count", 0.6);
                ring.Frac = left / 3; ring.Number = num; ring.Invalidate();
                if (left > 0) return true;
                restartSub.Text = Ids.Notices ? "Listo  ·  simulación, tu equipo no se reinició" : "Reinicio completado";
                Sfx.Play("restartDone", 0.6); Anim.Tween(500, p => { ring.Done = Anim.OutCubic(p); ring.Invalidate(); });
                Anim.After(1300, then);
                return false;
            });
        }

        void ShowDone(List<string> change)
        {
            busy = false; ShowPage(pDone); success.Play(); Sfx.Play("success", 0.6);
            for (int i = 0; i < Ids.Keys.Length; i++)
            {
                string k = Ids.Keys[i];
                if (change.Contains(k)) { doneNew[k].ForeColor = C.Pink; Decrypt(doneNew[k], Ids.V[k], 350 + i * 80); }
                else { doneNew[k].ForeColor = C.Dim; Decrypt(doneNew[k], "Sin cambios", 350 + i * 80, false, 300); }
            }
            ShowToast("Spoof completado correctamente");
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.AddMessageFilter(new DropFilter());
            Sfx.Init();
            Application.Run(new MainForm());
        }
    }
#endif
}
