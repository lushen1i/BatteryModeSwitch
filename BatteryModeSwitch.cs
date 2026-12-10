using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace BatteryModeSwitch
{
    internal enum ChargeMode
    {
        Unknown = -1,
        Conservation = 0,
        Normal = 1,
        Rapid = 2
    }

    // 通过联想的 EnergyDrv 驱动直接读写信电池充电模式（无需管理员权限）
    internal static class Energy
    {
        private const uint IOCTL_BATTERY_CHARGE_MODE = 0x831020F8;
        private static SafeFileHandle _handle;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
            IntPtr sa, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref uint inBuf, uint inSize,
            out uint outBuf, uint outSize, out uint returned, IntPtr overlapped);

        private static void Open()
        {
            if (_handle != null && !_handle.IsInvalid) return;
            SafeFileHandle h = CreateFile(@"\\.\EnergyDrv", 0x80000000u | 0x40000000u, 3,
                IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (h.IsInvalid)
                throw new Exception("无法打开联想电源驱动 EnergyDrv（错误码 " + Marshal.GetLastWin32Error() +
                                    "），请确认联想电脑管家/驱动仍在运行。");
            _handle = h;
        }

        private static uint Send(uint code)
        {
            Open();
            uint outVal, ret;
            if (!DeviceIoControl(_handle, IOCTL_BATTERY_CHARGE_MODE, ref code, 4, out outVal, 4, out ret, IntPtr.Zero))
                throw new Exception("驱动调用失败（错误码 " + Marshal.GetLastWin32Error() + "）");
            return outVal;
        }

        private static uint Rev(uint v)
        {
            return (v >> 24) | ((v >> 8) & 0xFF00) | ((v << 8) & 0xFF0000) | (v << 24);
        }

        private static bool Bit(uint v, int index)
        {
            return (v & (1u << index)) != 0;
        }

        public static ChargeMode GetMode()
        {
            uint s = Rev(Send(0xFF));
            if (Bit(s, 17)) return Bit(s, 26) ? ChargeMode.Rapid : ChargeMode.Normal;
            if (Bit(s, 29)) return ChargeMode.Conservation;
            return ChargeMode.Unknown;
        }

        public static void SetMode(ChargeMode target, ChargeMode current)
        {
            if (target == ChargeMode.Conservation)
            {
                if (current == ChargeMode.Rapid) { Send(0x8); Send(0x3); }
                else { Send(0x3); }
            }
            else if (target == ChargeMode.Normal)
            {
                if (current == ChargeMode.Conservation) { Send(0x5); }
                else { Send(0x8); }
            }
            else if (target == ChargeMode.Rapid)
            {
                if (current == ChargeMode.Conservation) { Send(0x5); Send(0x7); }
                else { Send(0x7); }
            }
        }

        public static bool WaitFor(ChargeMode target, int timeoutMs)
        {
            int waited = 0;
            while (waited < timeoutMs)
            {
                try { if (GetMode() == target) return true; }
                catch { }
                Thread.Sleep(50);
                waited += 50;
            }
            return false;
        }
    }

    internal static class Power
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte Reserved1;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        public static bool OnAc;
        public static int Percent;

        public static void Refresh()
        {
            SYSTEM_POWER_STATUS s;
            if (GetSystemPowerStatus(out s))
            {
                OnAc = s.ACLineStatus == 1;
                Percent = s.BatteryLifePercent > 100 ? -1 : s.BatteryLifePercent;
            }
        }
    }

    internal static class Store
    {
        private static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BatteryModeSwitch");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "lastmode.txt");
            }
        }

        public static void Save(ChargeMode mode)
        {
            try { File.WriteAllText(FilePath, ((int)mode).ToString()); } catch { }
        }

        public static ChargeMode Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return ChargeMode.Unknown;
                int v;
                if (int.TryParse(File.ReadAllText(FilePath).Trim(), out v) && v >= 0 && v <= 2)
                    return (ChargeMode)v;
            }
            catch { }
            return ChargeMode.Unknown;
        }
    }

    internal static class Texts
    {
        public static string Name(ChargeMode m)
        {
            switch (m)
            {
                case ChargeMode.Conservation: return "养护模式";
                case ChargeMode.Normal: return "常规模式";
                case ChargeMode.Rapid: return "智能快充";
                default: return "未知";
            }
        }

        public static string Desc(ChargeMode m)
        {
            switch (m)
            {
                case ChargeMode.Conservation: return "电量维持 75%–80%，最长电池寿命";
                case ChargeMode.Normal: return "充满到 100%，日常均衡使用";
                case ChargeMode.Rapid: return "大功率快速回血，建议临时使用";
                default: return "";
            }
        }
    }

    internal sealed class ModeRow : Control
    {
        private bool _hover;
        private bool _active;
        private readonly Color _accent = Color.FromArgb(47, 111, 237);

        public ChargeMode Mode;

        public ModeRow(ChargeMode mode)
        {
            Mode = mode;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 62;
            Cursor = Cursors.Hand;
        }

        public void SetActive(bool active)
        {
            if (_active == active) return;
            _active = active;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        private static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = _active ? Color.FromArgb(235, 242, 254)
                        : (_hover ? Color.FromArgb(242, 245, 250) : Color.FromArgb(250, 251, 252));
            Color border = _active ? _accent : Color.FromArgb(226, 230, 236);

            using (GraphicsPath path = Round(rect, 9))
            using (SolidBrush b = new SolidBrush(fill))
                g.FillPath(b, path);
            using (GraphicsPath path = Round(rect, 9))
            using (Pen pen = new Pen(border, _active ? 1.6f : 1f))
                g.DrawPath(pen, path);

            int left = 16;
            // 选中态圆点
            Rectangle dot = new Rectangle(left, Height / 2 - 8, 16, 16);
            if (_active)
            {
                using (SolidBrush b = new SolidBrush(_accent)) g.FillEllipse(b, dot);
                using (Pen p = new Pen(Color.White, 2f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawLines(p, new Point[] {
                        new Point(dot.X + 4, dot.Y + 8),
                        new Point(dot.X + 7, dot.Y + 11),
                        new Point(dot.X + 12, dot.Y + 5) });
                }
            }
            else
            {
                using (Pen p = new Pen(Color.FromArgb(196, 203, 213), 1.4f)) g.DrawEllipse(p, dot);
            }

            left = dot.Right + 12;
            using (Font f = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(_active ? Color.FromArgb(26, 66, 168) : Color.FromArgb(38, 44, 54)))
                g.DrawString(Texts.Name(Mode), f, b, left, 11);

            using (Font f = new Font("Microsoft YaHei UI", 8.5f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(128, 137, 150)))
                g.DrawString(Texts.Desc(Mode), f, b, left, 35);
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly ModeRow[] _rows;
        private ChargeMode _current = ChargeMode.Unknown;
        private bool _busy;
        private readonly Label _status = new Label();
        private readonly Label _hint = new Label();

        public MainForm()
        {
            Text = "电池模式切换";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(255, 255, 255);
            ClientSize = new Size(344, 356);
            Font = new Font("Microsoft YaHei UI", 9f);
            DoubleBuffered = true;
            Icon = BuildIcon();

            _status.AutoSize = false;
            _status.SetBounds(16, 14, 312, 46);
            _status.Font = new Font("Microsoft YaHei UI", 9.5f);

            _rows = new ModeRow[]
            {
                new ModeRow(ChargeMode.Conservation),
                new ModeRow(ChargeMode.Normal),
                new ModeRow(ChargeMode.Rapid)
            };

            int top = 68;
            foreach (ModeRow row in _rows)
            {
                row.SetBounds(16, top, 312, 62);
                row.Click += OnRowClick;
                Controls.Add(row);
                top += 72;
            }

            _hint.AutoSize = false;
            _hint.SetBounds(16, 292, 312, 34);
            _hint.ForeColor = Color.FromArgb(150, 158, 170);
            _hint.Font = new Font("Microsoft YaHei UI", 8.5f);
            _hint.Text = "点击即生效，无需重启";
            _hint.TextAlign = ContentAlignment.MiddleCenter;

            Controls.Add(_status);
            Controls.Add(_hint);

            Activated += delegate { RefreshStatus(); };
            Shown += delegate { RefreshStatus(); };
        }

        private static Icon BuildIcon()
        {
            try
            {
                using (Bitmap bmp = new Bitmap(32, 32))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(47, 111, 237)))
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddRectangle(new Rectangle(4, 10, 22, 13));
                        p.AddRectangle(new Rectangle(26, 14, 3, 5));
                        g.FillPath(b, p);
                    }
                    using (SolidBrush w = new SolidBrush(Color.White))
                        g.FillRectangle(w, new Rectangle(7, 13, 15, 7));
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(47, 111, 237)))
                        g.FillPolygon(b, new Point[] {
                            new Point(16, 12), new Point(12, 18), new Point(15, 18),
                            new Point(13, 24), new Point(19, 17), new Point(15, 17) });
                    IntPtr h = bmp.GetHicon();
                    return Icon.FromHandle(h);
                }
            }
            catch { return SystemIcons.Application; }
        }

        private void OnRowClick(object sender, EventArgs e)
        {
            ModeRow row = sender as ModeRow;
            if (row == null || _busy) return;
            if (row.Mode == _current)
            {
                Flash(_current, "已经是" + Texts.Name(_current) + "，无需切换");
                return;
            }
            Apply(row.Mode);
        }

        private void Apply(ChargeMode target)
        {
            _busy = true;
            foreach (ModeRow r in _rows) r.Enabled = false;
            ChargeMode from = _current;

            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                bool ok = false;
                try
                {
                    Energy.SetMode(target, from);
                    ok = Energy.WaitFor(target, 1000);
                }
                catch (Exception ex) { error = ex.Message; }

                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _busy = false;
                        foreach (ModeRow r in _rows) r.Enabled = true;
                        RefreshStatus();
                        if (error != null) ShowMessage("切换失败：" + error, true);
                        else if (!ok) ShowMessage("指令已发送，但未确认生效（插电后再试一次）。", true);
                    });
                }
                catch { }
            });
        }

        private void Flash(ChargeMode mode, string msg)
        {
            ShowMessage(msg, false);
        }

        private void ShowMessage(string msg, bool isError)
        {
            _hint.ForeColor = isError ? Color.FromArgb(200, 60, 60) : Color.FromArgb(120, 150, 120);
            _hint.Text = msg;
        }

        private void RefreshStatus()
        {
            Power.Refresh();

            ChargeMode read;
            try { read = Energy.GetMode(); }
            catch (Exception ex)
            {
                read = ChargeMode.Unknown;
                _hint.ForeColor = Color.FromArgb(200, 60, 60);
                _hint.Text = ex.Message;
            }

            if (read != ChargeMode.Unknown) { _current = read; Store.Save(read); }
            else if (_current == ChargeMode.Unknown) _current = Store.Load();

            foreach (ModeRow r in _rows) r.SetActive(r.Mode == _current);

            string power = Power.OnAc ? "已接通电源" : "电池供电";
            string percent = Power.Percent >= 0 ? Power.Percent + "%" : "--";
            _status.Text = "当前：" + Texts.Name(_current) + "\r\n电量 " + percent + " · " + power;
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex mutex = new Mutex(true, "BatteryModeSwitch_SingleInstance", out created))
            {
                if (!created) return;
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}