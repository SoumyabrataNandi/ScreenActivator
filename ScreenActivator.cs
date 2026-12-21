// Screen Activator - keeps the PC awake and Teams "Available".
// Build: run build.ps1 (uses the .NET Framework csc.exe that ships with Windows).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenActivator
{
    // ---------------------------------------------------------------- Native
    static class Native
    {
        public const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);

        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);

        public static uint IdleMilliseconds()
        {
            LASTINPUTINFO li = new LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref li)) return 0;
            return unchecked((uint)Environment.TickCount - li.dwTime);
        }

        public static bool AnimationsEnabled()
        {
            bool on = true;
            SystemParametersInfo(0x1042 /*SPI_GETCLIENTAREAANIMATION*/, 0, ref on, 0);
            return on;
        }

        // A 1px mouse wiggle (net zero) plus an F15 tap: resets the Windows idle timer
        // (screen saver / lock / Teams presence) without moving anything the user can notice.
        public static void Nudge()
        {
            INPUT[] inputs = new INPUT[4];
            inputs[0].type = 0; inputs[0].u.mi.dx = 1; inputs[0].u.mi.dwFlags = 0x0001; // MOUSEEVENTF_MOVE
            inputs[1].type = 0; inputs[1].u.mi.dx = -1; inputs[1].u.mi.dwFlags = 0x0001;
            inputs[2].type = 1; inputs[2].u.ki.wVk = 0x7E;                               // VK_F15 down
            inputs[3].type = 1; inputs[3].u.ki.wVk = 0x7E; inputs[3].u.ki.dwFlags = 0x0002; // up
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }
    }

    // ---------------------------------------------------------------- Theme
    static class Theme
    {
        public static readonly Color Bg = Hex("#0F172A");
        public static readonly Color Surface = Hex("#1E293B");
        public static readonly Color SurfaceHover = Hex("#273449");
        public static readonly Color Border = Hex("#334155");
        public static readonly Color Text = Hex("#F8FAFC");
        public static readonly Color Muted = Hex("#94A3B8");
        public static readonly Color Accent = Hex("#22C55E");
        public static readonly Color AccentSoft = Hex("#16A34A");
        public static readonly Color Focus = Hex("#60A5FA");

        public static float Scale = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }

        static string family;
        public static Font Font(float pt, FontStyle style, bool display)
        {
            if (family == null)
            {
                family = "Segoe UI";
                foreach (FontFamily f in FontFamily.Families)
                    if (f.Name == "Segoe UI Variable Display") { family = f.Name; break; }
            }
            return new Font(display ? family : "Segoe UI", pt, style);
        }

        public static Color Hex(string h)
        {
            return Color.FromArgb(Convert.ToInt32(h.Substring(1, 2), 16), Convert.ToInt32(h.Substring(3, 2), 16), Convert.ToInt32(h.Substring(5, 2), 16));
        }
        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void DrawPowerGlyph(Graphics g, PointF c, float radius, float stroke, Color color)
        {
            using (Pen pen = new Pen(color, stroke))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawArc(pen, c.X - radius, c.Y - radius, radius * 2, radius * 2, 310, 280);
                g.DrawLine(pen, c.X, c.Y - radius * 1.25f, c.X, c.Y - radius * 0.2f);
            }
        }
    }

    // ---------------------------------------------------------------- Controls
    class BaseControl : Control
    {
        protected bool hover;
        public BaseControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected bool ShowFocus { get { return Focused && ShowFocusCues; } }
    }

    // Big round on/off button with an animated pulse while active.
    class PowerButton : BaseControl
    {
        public float Blend;   // 0 = paused look, 1 = active look
        public float Pulse;   // 0..1 pulse phase
        public bool Pressed;

        public PowerButton() { AccessibleRole = AccessibleRole.PushButton; }

        protected override void OnMouseDown(MouseEventArgs e) { Pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); base.OnKeyDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            PointF c = new PointF(Width / 2f, Height / 2f);
            float r = Theme.S(70) * (Pressed ? 0.97f : 1f);

            // Pulse rings (only while active)
            if (Blend > 0.01f)
            {
                for (int i = 0; i < 2; i++)
                {
                    float p = (Pulse + i * 0.5f) % 1f;
                    float eased = 1 - (1 - p) * (1 - p);
                    float rr = r + Theme.S(4) + eased * Theme.S(26);
                    int a = (int)(90 * (1 - p) * Blend);
                    using (Pen pen = new Pen(Color.FromArgb(a, Theme.Accent), Theme.S(2)))
                        g.DrawEllipse(pen, c.X - rr, c.Y - rr, rr * 2, rr * 2);
                }
                // Soft glow
                using (GraphicsPath gp = new GraphicsPath())
                {
                    float gr = r + Theme.S(18);
                    gp.AddEllipse(c.X - gr, c.Y - gr, gr * 2, gr * 2);
                    using (PathGradientBrush pg = new PathGradientBrush(gp))
                    {
                        pg.CenterColor = Color.FromArgb((int)(70 * Blend), Theme.Accent);
                        pg.SurroundColors = new Color[] { Color.FromArgb(0, Theme.Accent) };
                        g.FillPath(pg, gp);
                    }
                }
            }

            // Disc
            Color top = Theme.Mix(hover ? Theme.SurfaceHover : Theme.Surface, Theme.Accent, Blend);
            Color bottom = Theme.Mix(Theme.Bg, Theme.AccentSoft, Blend);
            RectangleF disc = new RectangleF(c.X - r, c.Y - r, r * 2, r * 2);
            using (LinearGradientBrush lb = new LinearGradientBrush(disc, top, bottom, 90f))
                g.FillEllipse(lb, disc);
            using (Pen ring = new Pen(Theme.Mix(Theme.Border, Color.FromArgb(120, 255, 255, 255), Blend * 0.5f), Theme.S(1.5f)))
                g.DrawEllipse(ring, disc);

            Theme.DrawPowerGlyph(g, c, Theme.S(22), Theme.S(5), Theme.Mix(Theme.Muted, Color.White, Blend));

            if (ShowFocus)
                using (Pen f = new Pen(Theme.Focus, Theme.S(2)))
                {
                    float fr = r + Theme.S(6);
                    g.DrawEllipse(f, c.X - fr, c.Y - fr, fr * 2, fr * 2);
                }
        }
    }

    // Segmented picker for the nudge interval.
    class Segmented : BaseControl
    {
        public string[] Items = new string[0];
        int selected, hoverIndex = -1;
        public event EventHandler SelectedChanged;
        public int Selected
        {
            get { return selected; }
            set { if (value != selected) { selected = value; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); } }
        }
        int IndexAt(int x) { return Math.Max(0, Math.Min(Items.Length - 1, x * Items.Length / Math.Max(1, Width))); }
        protected override void OnMouseMove(MouseEventArgs e) { int i = IndexAt(e.X); if (i != hoverIndex) { hoverIndex = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); Selected = IndexAt(e.X); base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left && selected > 0) Selected = selected - 1;
            if (e.KeyCode == Keys.Right && selected < Items.Length - 1) Selected = selected + 1;
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            RectangleF outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.Round(outer, Theme.S(10)))
            using (SolidBrush b = new SolidBrush(Theme.Surface))
            using (Pen pen = new Pen(ShowFocus ? Theme.Focus : Theme.Border, ShowFocus ? Theme.S(2) : 1))
            { g.FillPath(b, p); g.DrawPath(pen, p); }

            float w = (Width - Theme.S(8)) / (float)Items.Length;
            using (Font f = Theme.Font(9.5f, FontStyle.Bold, false))
                for (int i = 0; i < Items.Length; i++)
                {
                    RectangleF cell = new RectangleF(Theme.S(4) + i * w, Theme.S(4), w, Height - Theme.S(8));
                    if (i == selected || i == hoverIndex)
                        using (GraphicsPath p = Theme.Round(cell, Theme.S(7)))
                        using (SolidBrush b = new SolidBrush(i == selected ? Theme.Accent : Theme.SurfaceHover))
                            g.FillPath(b, p);
                    Color tc = i == selected ? Theme.Bg : (i == hoverIndex ? Theme.Text : Theme.Muted);
                    TextRenderer.DrawText(g, Items[i], f, Rectangle.Round(cell), tc,
                        i == selected ? Theme.Accent : (i == hoverIndex ? Theme.SurfaceHover : Theme.Surface),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
        }
    }

    // On/off switch with label.
    class Toggle : BaseControl
    {
        bool on;
        public event EventHandler CheckedChanged;
        public Toggle() { AccessibleRole = AccessibleRole.CheckButton; }
        public bool Checked
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        }
        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = !Checked; base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            using (Font f = Theme.Font(10f, FontStyle.Regular, false))
                TextRenderer.DrawText(g, Text, f, new Rectangle(0, 0, Width - Theme.S(52), Height), hover ? Theme.Text : Theme.Muted, Theme.Bg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF track = new RectangleF(Width - Theme.S(44), (Height - Theme.S(24)) / 2f, Theme.S(42), Theme.S(24));
            using (GraphicsPath p = Theme.Round(track, track.Height / 2))
            using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Border))
                g.FillPath(b, p);
            float k = Theme.S(18);
            float x = on ? track.Right - k - Theme.S(3) : track.X + Theme.S(3);
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillEllipse(b, x, track.Y + Theme.S(3), k, k);
            if (ShowFocus)
                using (GraphicsPath p = Theme.Round(RectangleF.Inflate(track, Theme.S(3), Theme.S(3)), track.Height / 2 + Theme.S(3)))
                using (Pen pen = new Pen(Theme.Focus, Theme.S(2)))
                    g.DrawPath(pen, p);
        }
    }

    // ---------------------------------------------------------------- Main window
    class MainForm : Form
    {
        static readonly int[] Intervals = { 30, 60, 120, 240 };
        static readonly string[] IntervalNames = { "30 s", "1 min", "2 min", "4 min" };
        const string RegKey = @"Software\ScreenActivator";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        readonly PowerButton power = new PowerButton();
        readonly Segmented interval = new Segmented();
        readonly Toggle startup = new Toggle();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem trayToggle = new ToolStripMenuItem();
        readonly System.Windows.Forms.Timer engine = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        Icon iconOn, iconOff;

        bool active, exiting, balloonShown, startHidden;
        DateTime activeSince;
        int nudges;
        readonly bool animations = Native.AnimationsEnabled();

        public MainForm(bool startInTray)
        {
            startHidden = startInTray;
            Text = "Screen Activator";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            ClientSize = new Size(Theme.S(360), Theme.S(560));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            iconOn = MakeIcon(true);
            iconOff = MakeIcon(false);

            power.Bounds = new Rectangle(Theme.S(80), Theme.S(52), Theme.S(200), Theme.S(200));
            power.AccessibleName = "Toggle keep awake";
            power.Click += delegate { SetActive(!active); };

            interval.Items = IntervalNames;
            interval.Bounds = new Rectangle(Theme.S(24), Theme.S(440), Theme.S(312), Theme.S(42));
            interval.AccessibleName = "Nudge interval";

            startup.Text = "Start with Windows";
            startup.Bounds = new Rectangle(Theme.S(24), Theme.S(500), Theme.S(312), Theme.S(36));

            Controls.Add(power); Controls.Add(interval); Controls.Add(startup);

            // Load settings
            int savedIdx = 1;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey))
                if (k != null) savedIdx = Convert.ToInt32(k.GetValue("IntervalIndex", 1));
            interval.Selected = Math.Max(0, Math.Min(Intervals.Length - 1, savedIdx));
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                startup.Checked = k != null && k.GetValue("ScreenActivator") != null;

            interval.SelectedChanged += delegate { SaveSetting("IntervalIndex", interval.Selected); Invalidate(); };
            startup.CheckedChanged += delegate { SetStartup(startup.Checked); };

            // Tray
            trayToggle.Click += delegate { SetActive(!active); };
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(trayToggle);
            menu.Items.Add("Open", null, delegate { ShowFromTray(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { exiting = true; Close(); });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            tray.Visible = true;

            engine.Interval = 1000;
            engine.Tick += delegate { Tick(); };
            engine.Start();

            anim.Interval = 16;
            anim.Tick += delegate { Animate(); };

            SetActive(true);
        }

        // ---- Core behaviour
        void SetActive(bool on)
        {
            active = on;
            if (on)
            {
                activeSince = DateTime.Now;
                nudges = 0;
                Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_DISPLAY_REQUIRED | Native.ES_SYSTEM_REQUIRED);
            }
            else
            {
                Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
            }
            trayToggle.Text = on ? "Pause" : "Activate";
            tray.Icon = on ? iconOn : iconOff;
            Icon = tray.Icon;
            tray.Text = on ? "Screen Activator - Active" : "Screen Activator - Paused";
            power.AccessibleDescription = on ? "Active" : "Paused";
            if (!animations) power.Blend = on ? 1 : 0;
            anim.Enabled = Visible && animations;
            Invalidate();
            power.Invalidate();
        }

        void Tick()
        {
            if (active)
            {
                // Only nudge when the user has actually been idle for the chosen interval,
                // so we never interfere with real typing or mouse use.
                if (Native.IdleMilliseconds() >= Intervals[interval.Selected] * 1000u)
                {
                    Native.Nudge();
                    nudges++;
                }
                // Re-assert in case another app cleared it.
                Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_DISPLAY_REQUIRED | Native.ES_SYSTEM_REQUIRED);
            }
            if (Visible && WindowState != FormWindowState.Minimized)
                Invalidate(new Rectangle(0, Theme.S(330), ClientSize.Width, Theme.S(90)));
        }

        void Animate()
        {
            float target = active ? 1 : 0;
            if (animations)
            {
                power.Blend += (target - power.Blend) * 0.18f;
                if (Math.Abs(target - power.Blend) < 0.01f) power.Blend = target;
                if (active) power.Pulse = (power.Pulse + 0.016f / 2.2f) % 1f;
            }
            else power.Blend = target;
            power.Invalidate();
            if (!active && power.Blend == 0) anim.Enabled = false; // idle when paused
        }

        // ---- Painting of static text + stats
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int W = ClientSize.Width;

            using (Font cap = Theme.Font(8.5f, FontStyle.Bold, false))
                TextRenderer.DrawText(g, "SCREEN ACTIVATOR", cap, new Rectangle(0, Theme.S(18), W, Theme.S(20)), Theme.Muted, Theme.Bg, TextFormatFlags.HorizontalCenter);

            using (Font title = Theme.Font(18f, FontStyle.Bold, true))
                TextRenderer.DrawText(g, active ? "You're active" : "Paused", title,
                    new Rectangle(0, Theme.S(262), W, Theme.S(36)), Theme.Text, Theme.Bg, TextFormatFlags.HorizontalCenter);
            using (Font sub = Theme.Font(10f, FontStyle.Regular, false))
                TextRenderer.DrawText(g, active ? "Screen stays on  ·  Teams stays Available" : "Your PC will sleep and lock normally",
                    sub, new Rectangle(0, Theme.S(298), W, Theme.S(22)), Theme.Muted, Theme.Bg, TextFormatFlags.HorizontalCenter);

            // Stats card
            Rectangle card = new Rectangle(Theme.S(24), Theme.S(338), W - Theme.S(48), Theme.S(72));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(card, Theme.S(12)))
            using (SolidBrush b = new SolidBrush(Theme.Surface))
            using (Pen pen = new Pen(Theme.Border))
            { g.FillPath(b, p); g.DrawPath(pen, p); }

            TimeSpan up = active ? DateTime.Now - activeSince : TimeSpan.Zero;
            uint idle = Native.IdleMilliseconds() / 1000;
            string[] labels = { "ACTIVE FOR", "NUDGES", "IDLE" };
            string[] values = {
                active ? string.Format("{0:00}:{1:00}:{2:00}", (int)up.TotalHours, up.Minutes, up.Seconds) : "--:--:--",
                active ? nudges.ToString() : "-",
                idle < 60 ? idle + "s" : (idle / 60) + "m " + (idle % 60) + "s"
            };
            int colW = card.Width / 3;
            using (Font lf = Theme.Font(7.5f, FontStyle.Bold, false))
            using (Font vf = Theme.Font(13f, FontStyle.Bold, true))
                for (int i = 0; i < 3; i++)
                {
                    Rectangle col = new Rectangle(card.X + i * colW, card.Y, colW, card.Height);
                    TextRenderer.DrawText(g, labels[i], lf, new Rectangle(col.X, col.Y + Theme.S(14), col.Width, Theme.S(16)), Theme.Muted, Theme.Surface, TextFormatFlags.HorizontalCenter);
                    TextRenderer.DrawText(g, values[i], vf, new Rectangle(col.X, col.Y + Theme.S(32), col.Width, Theme.S(28)),
                        i == 0 && active ? Theme.Accent : Theme.Text, Theme.Surface, TextFormatFlags.HorizontalCenter);
                    if (i > 0)
                        using (Pen d = new Pen(Theme.Border))
                            g.DrawLine(d, col.X, col.Y + Theme.S(16), col.X, col.Bottom - Theme.S(16));
                }

            using (Font lf = Theme.Font(9.5f, FontStyle.Regular, false))
                TextRenderer.DrawText(g, "Nudge after being idle for", lf, new Rectangle(Theme.S(24), Theme.S(416), W, Theme.S(20)), Theme.Muted, Theme.Bg, TextFormatFlags.Left);
        }

        // ---- Window / tray behaviour
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark = 1;
            Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4); // dark title bar (Win10 20H1+/Win11)
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden) { startHidden = false; if (!IsHandleCreated) CreateHandle(); value = false; }
            base.SetVisibleCore(value);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            anim.Enabled = Visible && animations && (active || power.Blend > 0);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) HideToTray();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        void HideToTray()
        {
            Hide();
            if (!balloonShown)
            {
                balloonShown = true;
                tray.ShowBalloonTip(2500, "Still running", "Screen Activator keeps working from the tray. Right-click the icon to pause or exit.", ToolTipIcon.Info);
            }
        }

        void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        // ---- Settings
        static void SaveSetting(string name, int value)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKey)) k.SetValue(name, value);
        }

        static void SetStartup(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("ScreenActivator", "\"" + Application.ExecutablePath + "\" --tray");
                else if (k.GetValue("ScreenActivator") != null) k.DeleteValue("ScreenActivator");
            }
        }

        static Icon MakeIcon(bool on)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Hex("#64748B")))
                        g.FillEllipse(b, 1, 1, 30, 30);
                    Theme.DrawPowerGlyph(g, new PointF(16, 16.5f), 7.5f, 2.6f, on ? Theme.Bg : Color.White);
                }
                IntPtr h = bmp.GetHicon();
                Icon icon = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return icon;
            }
        }
    }

    // ---------------------------------------------------------------- Entry
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (Mutex m = new Mutex(true, "ScreenActivator.SingleInstance", out created))
            {
                if (!created) { MessageBox.Show("Screen Activator is already running - look for it in the system tray.", "Screen Activator"); return; }
                Native.SetProcessDPIAware();
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool tray = Array.IndexOf(args, "--tray") >= 0;
                Application.Run(new MainForm(tray));
            }
        }
    }
}
