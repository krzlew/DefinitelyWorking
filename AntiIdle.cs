// AntiIdle - keeps Windows (and chat apps) from thinking you are idle.
//
// Two independent mechanisms:
//   1. A synthetic F15 keystroke resets the OS idle timer that Slack/Teams poll.
//   2. SetThreadExecutionState tells Windows not to blank the display or sleep.
//
// Build: see build.sh (WSL) or build.cmd (Windows).

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AntiIdle
{
    internal static class Native
    {
        // --- idle detection ---

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        /// <summary>Milliseconds since the last real (or synthetic) user input.</summary>
        public static uint IdleMilliseconds()
        {
            LASTINPUTINFO lii = new LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref lii))
                return 0;

            // Unsigned subtraction, so the 49-day TickCount wrap stays correct.
            return unchecked((uint)Environment.TickCount - lii.dwTime);
        }

        // --- synthetic input ---

        private const int INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_F15 = 0x7E;

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        // The three input flavours overlap in memory. MOUSEINPUT is the largest,
        // so it dictates the union size; getting this wrong makes SendInput
        // silently return 0 without raising an error.
        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public int type;
            public INPUTUNION u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        /// <summary>
        /// Sends F15 down + up. F15 is addressable by the keyboard API but present on
        /// no physical keyboard, so effectively nothing is bound to it.
        /// </summary>
        public static bool Nudge()
        {
            INPUT[] inputs = new INPUT[2];

            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = VK_F15;

            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].u.ki.wVk = VK_F15;
            inputs[1].u.ki.dwFlags = KEYEVENTF_KEYUP;

            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT))) == inputs.Length;
        }

        // --- power management ---

        [Flags]
        public enum ExecutionState : uint
        {
            SystemRequired = 0x00000001,
            DisplayRequired = 0x00000002,
            Continuous = 0x80000000
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

        // --- icon cleanup ---

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);
    }

    internal sealed class AntiIdleContext : ApplicationContext
    {
        // Slack goes away after ~10 min, Teams after ~5 min, screensavers typically
        // after 10-15. Nudging every ~55 s sits comfortably under all of them.
        private const int IdleThresholdSeconds = 55;
        private const int TickIntervalSeconds = 10;

        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _activeItem;
        private readonly System.Windows.Forms.Timer _timer; // not System.Threading.Timer
        private readonly Icon _iconActive;
        private readonly Icon _iconPaused;

        private bool _active = true;

        public AntiIdleContext()
        {
            _iconActive = MakeDotIcon(Color.FromArgb(0x3F, 0xB9, 0x50));
            _iconPaused = MakeDotIcon(Color.FromArgb(0x88, 0x8C, 0x90));

            _activeItem = new ToolStripMenuItem("Active", null, OnToggle);
            _activeItem.CheckOnClick = true;
            _activeItem.Checked = true;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(_activeItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Exit", null, OnExit));

            _tray = new NotifyIcon();
            _tray.Icon = _iconActive;
            _tray.ContextMenuStrip = menu;
            _tray.Text = "AntiIdle";
            _tray.DoubleClick += OnToggle;
            _tray.Visible = true;

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = TickIntervalSeconds * 1000;
            _timer.Tick += OnTick;
            _timer.Start();

            ApplyState();
        }

        private void OnToggle(object sender, EventArgs e)
        {
            // The menu item is CheckOnClick, so it has already flipped by the time
            // we get here; a double-click on the icon has to flip it explicitly.
            if (!ReferenceEquals(sender, _activeItem))
                _activeItem.Checked = !_activeItem.Checked;

            _active = _activeItem.Checked;
            ApplyState();
        }

        private void ApplyState()
        {
            _tray.Icon = _active ? _iconActive : _iconPaused;

            if (_active)
                HoldPower();
            else
                ReleasePower();

            UpdateTooltip();
        }

        private static void HoldPower()
        {
            Native.SetThreadExecutionState(
                Native.ExecutionState.Continuous |
                Native.ExecutionState.DisplayRequired |
                Native.ExecutionState.SystemRequired);
        }

        private static void ReleasePower()
        {
            Native.SetThreadExecutionState(Native.ExecutionState.Continuous);
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_active)
                return;

            // Cheap, and re-asserting survives anything that clears the flags.
            HoldPower();

            if (Native.IdleMilliseconds() >= IdleThresholdSeconds * 1000u)
            {
                // SendInput resets the OS idle counter, so this can't fire again
                // for another IdleThresholdSeconds - which is exactly why it never
                // interferes while you are actually using the machine.
                Native.Nudge();
            }

            UpdateTooltip();
        }

        private void UpdateTooltip()
        {
            // NotifyIcon.Text is capped at 63 chars; this stays well under.
            _tray.Text = _active
                ? string.Format("AntiIdle - active (idle {0}s)", Native.IdleMilliseconds() / 1000)
                : "AntiIdle - paused";
        }

        private void OnExit(object sender, EventArgs e)
        {
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();

                ReleasePower();

                // Hide before disposing, or a ghost icon lingers in the tray until
                // the user happens to hover over it.
                _tray.Visible = false;
                _tray.Dispose();

                DisposeIcon(_iconActive);
                DisposeIcon(_iconPaused);
            }

            base.Dispose(disposing);
        }

        /// <summary>Builds a 16x16 filled-circle tray icon at runtime, so there is no .ico to ship.</summary>
        private static Icon MakeDotIcon(Color color)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (SolidBrush brush = new SolidBrush(color))
                        g.FillEllipse(brush, 2, 2, 12, 12);
                }

                IntPtr handle = bmp.GetHicon();
                try
                {
                    // Clone so the icon owns managed data and we can free the handle now.
                    using (Icon tmp = Icon.FromHandle(handle))
                        return (Icon)tmp.Clone();
                }
                finally
                {
                    Native.DestroyIcon(handle);
                }
            }
        }

        private static void DisposeIcon(Icon icon)
        {
            if (icon != null)
                icon.Dispose();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (new Mutex(true, @"Local\AntiIdle", out createdNew))
            {
                if (!createdNew)
                    return; // Already running - exit silently.

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AntiIdleContext());
            }
        }
    }
}
