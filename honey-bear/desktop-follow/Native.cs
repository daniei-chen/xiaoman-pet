using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace HoneyBearFollower
{
    internal sealed class Geometry
    {
        internal readonly PetState State;
        internal readonly IntPtr Window;
        internal readonly Native.Rect WindowBounds;
        internal readonly Native.Rect Cell;
        internal double CenterX { get { return Cell.Left + Cell.Width * 0.50; } }
        internal double EyeY { get { return Cell.Top + Cell.Height * 0.45; } }
        internal double Reach { get { return Math.Max(320, Cell.Width * 3.2); } }

        private Geometry(PetState state, IntPtr window, Native.Rect bounds, Native.Rect cell)
        {
            State = state;
            Window = window;
            WindowBounds = bounds;
            Cell = cell;
        }

        internal bool IsStillOnScreen()
        {
            Native.Rect bounds;
            return Native.IsWindowVisible(Window) && Native.GetWindowRect(Window, out bounds) &&
                bounds.Left == WindowBounds.Left && bounds.Top == WindowBounds.Top &&
                bounds.Right == WindowBounds.Right && bounds.Bottom == WindowBounds.Bottom;
        }

        internal static Geometry Find(PetState state)
        {
            var processes = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName("ChatGPT"))
            {
                using (process) processes.Add(process.Id);
            }
            if (processes.Count == 0) return null;
            var matches = new List<Geometry>();
            Native.EnumWindows(delegate(IntPtr handle, IntPtr parameter)
            {
                if (!Native.IsWindowVisible(handle) ||
                    (Native.GetWindowLong(handle, Native.ExtendedStyle) & Native.PetWindowFlags) != Native.PetWindowFlags ||
                    !processes.Contains(Native.ProcessId(handle)))
                {
                    return true;
                }
                var title = new StringBuilder(32);
                var kind = new StringBuilder(50);
                Native.GetWindowText(handle, title, title.Capacity);
                Native.GetClassName(handle, kind, kind.Capacity);
                if (title.ToString() != "ChatGPT" || !kind.ToString().StartsWith("Chrome_WidgetWin", StringComparison.Ordinal))
                {
                    return true;
                }
                Native.Rect outer;
                var monitor = new Native.MonitorInfo { Size = Marshal.SizeOf(typeof(Native.MonitorInfo)) };
                if (!Native.GetWindowRect(handle, out outer) ||
                    !Native.GetMonitorInfo(Native.MonitorFromWindow(handle, 2), ref monitor))
                {
                    return true;
                }
                double scale = Native.GetDpiForWindow(handle) / 96.0;
                if (scale <= 0) return true;
                int left = monitor.Bounds.Left + (int)Math.Round((state.X - state.DisplayX) * scale);
                int top = monitor.Bounds.Top + (int)Math.Round((state.Y - state.DisplayY) * scale);
                int width = (int)Math.Round(state.Width * scale);
                int height = (int)Math.Round(state.Width * 208.0 / 192 * scale);
                var cell = new Native.Rect(left, top, left + width, top + height);
                if (outer.Contains(cell.Left, cell.Top) && outer.Contains(cell.Right - 1, cell.Bottom - 1))
                {
                    matches.Add(new Geometry(state, handle, outer, cell));
                }
                return true;
            }, IntPtr.Zero);
            return matches.Count == 1 ? matches[0] : null;
        }
    }

    internal sealed class WindowMask
    {
        private const string OwnerProperty = "HoneyBearFollower.MaskOwner";
        private static readonly int owner = CurrentProcessId();
        private IntPtr watchedWindow;
        private IntPtr clippedWindow;
        internal bool Active { get { return clippedWindow != IntPtr.Zero; } }

        private static int CurrentProcessId()
        {
            using (var process = Process.GetCurrentProcess()) return process.Id;
        }

        internal bool Apply(Geometry geometry, IList<Native.Rect> patches)
        {
            IntPtr target = geometry.Window;
            IntPtr existing = Native.CreateRectRgn(0, 0, 1, 1);
            if (existing == IntPtr.Zero) return false;
            int previousType = Native.GetWindowRgn(target, existing);
            Native.DeleteObject(existing);
            if (previousType != 0 || Native.GetProp(target, OwnerProperty) != IntPtr.Zero) return false;

            if (watchedWindow != target)
            {
                using (Process guard = Process.Start(new ProcessStartInfo
                {
                    FileName = System.Reflection.Assembly.GetExecutingAssembly().Location,
                    Arguments = string.Format(CultureInfo.InvariantCulture, "--restore-after {0} {1} {2}",
                        owner, target.ToInt64(), Native.ProcessId(target)),
                    UseShellExecute = false,
                    CreateNoWindow = true
                }))
                {
                    if (guard == null) return false;
                }
                watchedWindow = target;
            }

            int left = geometry.Cell.Left - geometry.WindowBounds.Left;
            int top = geometry.Cell.Top - geometry.WindowBounds.Top;
            IntPtr outside = Native.CreateRectRgn(0, 0, geometry.WindowBounds.Width, geometry.WindowBounds.Height);
            IntPtr hole = Native.CreateRectRgn(left, top, left + geometry.Cell.Width, top + geometry.Cell.Height);
            if (outside == IntPtr.Zero || hole == IntPtr.Zero)
            {
                if (outside != IntPtr.Zero) Native.DeleteObject(outside);
                if (hole != IntPtr.Zero) Native.DeleteObject(hole);
                return false;
            }

            bool installed = false;
            try
            {
                if (Native.CombineRgn(outside, outside, hole, 4) == 0) return false;
                foreach (Native.Rect patch in patches)
                {
                    Native.SetRectRgn(hole, left + patch.Left, top + patch.Top, left + patch.Right, top + patch.Bottom);
                    if (Native.CombineRgn(outside, outside, hole, 2) == 0) return false;
                }
                if (!Native.SetProp(target, OwnerProperty, new IntPtr(owner))) return false;
                installed = Native.SetWindowRgn(target, outside, true) != 0;
                if (!installed)
                {
                    Native.RemoveProp(target, OwnerProperty);
                    return false;
                }
                clippedWindow = target;
                return true;
            }
            finally
            {
                Native.DeleteObject(hole);
                if (!installed) Native.DeleteObject(outside);
            }
        }

        internal void Restore()
        {
            if (clippedWindow == IntPtr.Zero) return;
            Clear(clippedWindow, owner);
            clippedWindow = IntPtr.Zero;
        }

        internal static void RestoreAfterExit(int follower, IntPtr target, int nativeProcess)
        {
            try
            {
                using (var process = Process.GetProcessById(follower)) process.WaitForExit();
            }
            catch (ArgumentException) { }
            if (Native.ProcessId(target) == nativeProcess) Clear(target, follower);
        }

        private static void Clear(IntPtr window, int follower)
        {
            if (Native.GetProp(window, OwnerProperty) != new IntPtr(follower)) return;
            if (Native.SetWindowRgn(window, IntPtr.Zero, true) != 0) Native.RemoveProp(window, OwnerProperty);
        }
    }

    internal sealed class WindowCapture : IDisposable
    {
        private int width, height;
        private IntPtr dc, bitmap, original, pixels;

        internal bool IsIdle(Geometry geometry, PetArt art, out double idleDifference, out double actionDifference)
        {
            idleDifference = actionDifference = double.PositiveInfinity;
            if (!EnsureSurface(geometry.WindowBounds.Width, geometry.WindowBounds.Height)) return false;
            if (!Native.PrintWindow(geometry.Window, dc, 2)) return false;
            int left = geometry.Cell.Left - geometry.WindowBounds.Left;
            int top = geometry.Cell.Top - geometry.WindowBounds.Top;
            int[] measurements = new int[art.Probes.Count];
            for (int index = 0; index < measurements.Length; index++)
            {
                PetArt.Probe probe = art.Probes[index];
                measurements[index] = Marshal.ReadInt32(pixels, 4 * ((top + probe.Y) * width + left + probe.X));
            }

            for (int phase = 0; phase < art.Probes[0].Colors.Length; phase++)
            {
                int error = 0;
                for (int index = 0; index < measurements.Length; index++)
                {
                    int actual = measurements[index];
                    int expected = art.Probes[index].Colors[phase];
                    error += Math.Abs((actual & 255) - (expected & 255));
                    error += Math.Abs(((actual >> 8) & 255) - ((expected >> 8) & 255));
                    error += Math.Abs(((actual >> 16) & 255) - ((expected >> 16) & 255));
                }
                double distance = error / (3.0 * measurements.Length);
                if (phase < 7) idleDifference = Math.Min(idleDifference, distance);
                else actionDifference = Math.Min(actionDifference, distance);
            }
            return idleDifference < 18 && idleDifference < actionDifference + 2.5;
        }

        private bool EnsureSurface(int newWidth, int newHeight)
        {
            if (bitmap != IntPtr.Zero && width == newWidth && height == newHeight) return true;
            Dispose();
            var info = new Native.BitmapInfo
            {
                Size = 40,
                Width = newWidth,
                Height = -newHeight,
                Planes = 1,
                BitsPerPixel = 32
            };
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (dc == IntPtr.Zero || bitmap == IntPtr.Zero)
            {
                Dispose();
                return false;
            }
            original = Native.SelectObject(dc, bitmap);
            width = newWidth;
            height = newHeight;
            return true;
        }

        public void Dispose()
        {
            if (original != IntPtr.Zero) Native.SelectObject(dc, original);
            if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
            if (dc != IntPtr.Zero) Native.DeleteDC(dc);
            original = bitmap = dc = pixels = IntPtr.Zero;
        }
    }

    internal static class Native
    {
        internal const int ExtendedStyle = -20;
        internal const int ExTransparent = 0x20, ExToolWindow = 0x80, ExNoActivate = 0x08000000;
        internal const int PetWindowFlags = 0x80000 | 0x8 | ExToolWindow;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Point { internal int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left, Top, Right, Bottom;
            internal int Width { get { return Right - Left; } }
            internal int Height { get { return Bottom - Top; } }
            internal Rect(int left, int top, int right, int bottom)
            {
                Left = left; Top = top; Right = right; Bottom = bottom;
            }
            internal bool Contains(int x, int y) { return x >= Left && x < Right && y >= Top && y < Bottom; }
            internal Rect Inflate(int size) { return new Rect(Left - size, Top - size, Right + size, Bottom + size); }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MonitorInfo { internal int Size; internal Rect Bounds, Work; internal uint Flags; }

        [StructLayout(LayoutKind.Sequential)]
        internal struct BitmapInfo
        {
            internal uint Size;
            internal int Width, Height;
            internal ushort Planes, BitsPerPixel;
            internal uint Compression, ImageSize;
            internal int XDensity, YDensity;
            internal uint ColorsUsed, ImportantColors;
        }

        internal static int ProcessId(IntPtr window)
        {
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            return (int)pid;
        }
        internal static bool ButtonDown()
        {
            return (GetAsyncKeyState(1) & 0x8000) != 0 || (GetAsyncKeyState(2) & 0x8000) != 0 ||
                (GetAsyncKeyState(4) & 0x8000) != 0;
        }

        internal delegate bool WindowCallback(IntPtr handle, IntPtr parameter);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr window, out Rect bounds);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] internal static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] internal static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point position);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr window, int id, uint flags, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] internal static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
        [DllImport("user32.dll")] internal static extern int GetWindowRgn(IntPtr window, IntPtr region);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool SetProp(IntPtr window, string name, IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetProp(IntPtr window, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr RemoveProp(IntPtr window, string name);
        [DllImport("user32.dll")] internal static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] internal static extern bool SetRectRgn(IntPtr region, int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] internal static extern int CombineRgn(IntPtr destination, IntPtr a, IntPtr b, int mode);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    }
}
