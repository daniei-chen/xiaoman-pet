using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace HoneyBearFollower
{
    internal static class Program
    {
        internal static readonly string Directory = AppDomain.CurrentDomain.BaseDirectory;
        internal const string ProgramName = "蜜糖小熊视线跟随";
        internal const string StopSignal = @"Local\HoneyBearFollower.Stop";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--stop")
            {
                EventWaitHandle signal;
                if (EventWaitHandle.TryOpenExisting(StopSignal, out signal))
                {
                    using (signal) signal.Set();
                }
                return;
            }

            if (args.Length == 4 && args[0] == "--restore-after")
            {
                WindowMask.RestoreAfterExit(int.Parse(args[1]), new IntPtr(long.Parse(args[2])), int.Parse(args[3]));
                return;
            }

            var log = Array.IndexOf(args, "--log") >= 0;
            using (var singleInstance = new Mutex(false, @"Local\HoneyBearFollower"))
            {
                try
                {
                    if (!singleInstance.WaitOne(0)) return;
                }
                catch (AbandonedMutexException) { }

                using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopSignal))
                {
                    FollowerWindow window = null;
                    try
                    {
                        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                        window = new FollowerWindow(stop, log);
                        app.Run(window);
                    }
                    catch (Exception error)
                    {
                        File.WriteAllText(Path.Combine(Directory, "startup-error.txt"), error.ToString());
                        MessageBox.Show("无法启动小熊的视线跟随。请查看同一文件夹中的 startup-error.txt。", ProgramName);
                    }
                    finally
                    {
                        if (window != null) window.ReleaseResources();
                        singleInstance.ReleaseMutex();
                    }
                }
            }
        }
    }

    internal sealed class FollowerWindow : Window
    {
        private const int ExitHotKey = 42;
        private readonly EventWaitHandle stop;
        private readonly bool log;
        private readonly PetProfile profile = new PetProfile();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        private readonly Image bear = new Image { Stretch = Stretch.Fill };
        private readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        private readonly WindowMask mask = new WindowMask();
        private readonly WindowCapture capture = new WindowCapture();
        private Geometry current;
        private PetArt art;
        private PetArt classic;
        private PetArt winter;
        private HwndSource source;
        private long nextProfile;
        private long nextCapture;
        private long pauseUntil;
        private int direction = -1;
        private bool paused;
        private bool released;

        internal FollowerWindow(EventWaitHandle stop, bool log)
        {
            this.stop = stop;
            this.log = log;
            Title = Program.ProgramName;
            Width = Height = 1;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            bear.SnapsToDevicePixels = true;
            RenderOptions.SetBitmapScalingMode(bear, BitmapScalingMode.HighQuality);
            Content = bear;

            tray.Icon = System.Drawing.SystemIcons.Application;
            tray.Text = Program.ProgramName;
            var menu = new Forms.ContextMenuStrip();
            var pause = menu.Items.Add("暂停视线跟随");
            pause.Click += delegate
            {
                paused = !paused;
                pause.Text = paused ? "继续视线跟随" : "暂停视线跟随";
                if (paused) YieldToPet();
            };
            menu.Items.Add("退出视线跟随").Click += delegate { Close(); };
            tray.ContextMenuStrip = menu;

            SourceInitialized += delegate
            {
                source = (HwndSource)PresentationSource.FromVisual(this);
                source.AddHook(HandleMessage);
                IntPtr handle = source.Handle;
                int style = Native.GetWindowLong(handle, Native.ExtendedStyle);
                Native.SetWindowLong(handle, Native.ExtendedStyle,
                    style | Native.ExTransparent | Native.ExToolWindow | Native.ExNoActivate);
                Native.RegisterHotKey(handle, ExitHotKey, 0x0007 | 0x4000, 0x42);
            };
            Loaded += delegate
            {
                tray.Visible = true;
                timer.Start();
            };
            Closed += delegate { ReleaseResources(); };
            timer.Tick += Follow;
        }

        private IntPtr HandleMessage(IntPtr window, int message, IntPtr parameter, IntPtr extra, ref bool handled)
        {
            if (message == 0x0312 && parameter.ToInt64() == ExitHotKey)
            {
                handled = true;
                Close();
            }
            if (message == 0x0084)
            {
                handled = true;
                return new IntPtr(-1);
            }
            if (message == 0x007e || message == 0x02e0) nextProfile = 0;
            return IntPtr.Zero;
        }

        private void Follow(object sender, EventArgs eventArgs)
        {
            if (stop.WaitOne(0))
            {
                Close();
                return;
            }
            if (paused) return;

            long now = clock.ElapsedMilliseconds;
            if (now >= nextProfile)
            {
                RefreshLayout();
                nextProfile = now + 850;
            }

            Native.Point mouse;
            if (current == null) return;
            if (!current.IsStillOnScreen())
            {
                YieldToPet();
                current = null;
                nextProfile = Math.Min(nextProfile, now + 200);
                return;
            }
            if (!Native.GetCursorPos(out mouse))
            {
                YieldToPet();
                return;
            }

            if (Native.ButtonDown())
            {
                pauseUntil = now + 550;
                YieldToPet();
                nextProfile = Math.Min(nextProfile, now + 250);
                return;
            }
            if (now < pauseUntil)
            {
                return;
            }

            double horizontal = mouse.X - current.CenterX;
            double vertical = mouse.Y - current.EyeY;
            if (current.Cell.Inflate(9).Contains(mouse.X, mouse.Y) ||
                horizontal * horizontal + vertical * vertical > current.Reach * current.Reach)
            {
                YieldToPet();
                return;
            }

            if (!mask.Active || now >= nextCapture)
            {
                if (now < nextCapture) return;
                nextCapture = now + 420;
                double idleDifference, actionDifference;
                bool idle = capture.IsIdle(current, art, out idleDifference, out actionDifference);
                if (log) WriteLog(string.Format(CultureInfo.InvariantCulture,
                    "pose differences idle {0:F2} action {1:F2}", idleDifference, actionDifference));
                if (!idle)
                {
                    YieldToPet();
                    nextCapture = now + 280;
                    return;
                }

                if (!mask.Active)
                {
                    if (!mask.Apply(current, art.SamplePatches))
                    {
                        WriteLog("mask unavailable");
                        return;
                    }
                    PlaceWindow();
                    WriteLog("attached " + current.State.Variant);
                }
            }

            int next = (int)Math.Floor(Math.Atan2(horizontal, -vertical) * (8 / Math.PI) + 0.5);
            next = (next + 16) % 16;
            if (direction != next)
            {
                bear.Source = art.Look[next];
                direction = next;
                WriteLog("direction " + direction);
            }
        }

        private void RefreshLayout()
        {
            PetState state = profile.Read();
            if (state != null && current != null && current.State.SameLocation(state) && current.IsStillOnScreen())
            {
                return;
            }

            YieldToPet();
            current = state == null ? null : Geometry.Find(state);
            if (current == null) return;
            if (state.Variant == "winter")
            {
                if (winter == null) winter = new PetArt(Path.Combine(Program.Directory, "winter-atlas.png"));
                art = winter;
            }
            else
            {
                if (classic == null) classic = new PetArt(Path.Combine(Program.Directory, "classic-atlas.png"));
                art = classic;
            }
            art.SetSize(current.Cell.Width, current.Cell.Height);
            nextCapture = 0;
        }

        private void PlaceWindow()
        {
            Native.Rect cell = current.Cell;
            Native.SetWindowPos(source.Handle, new IntPtr(-1), cell.Left, cell.Top,
                cell.Width, cell.Height, 0x0010 | 0x0200);
        }

        private void YieldToPet()
        {
            if (direction != -1)
            {
                bear.Source = null;
                direction = -1;
                WriteLog("restored native pose");
            }
            mask.Restore();
        }

        private void WriteLog(string message)
        {
            if (log)
            {
                File.AppendAllText(Path.Combine(Program.Directory, "follower-status.log"),
                    clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + " " + message + Environment.NewLine);
            }
        }

        internal void ReleaseResources()
        {
            if (released) return;
            released = true;
            timer.Stop();
            YieldToPet();
            capture.Dispose();
            if (source != null) Native.UnregisterHotKey(source.Handle, ExitHotKey);
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
        }
    }
}
