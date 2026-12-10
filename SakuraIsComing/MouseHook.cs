using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SakuraIsComing
{
    /// <summary>
    /// 全局低级鼠标钩子：只读取坐标和点击，不拦截、不吞事件。
    /// 窗口本身是鼠标穿透的，所以感知鼠标只能靠这一层。
    /// </summary>
    internal sealed class MouseHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;

        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;

        private const int DoubleClickTime = 480;
        private const int DoubleClickSlop = 10;

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public NativeMethods.POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);

        private IntPtr _hook = IntPtr.Zero;
        private LowLevelMouseProc? _proc;

        public volatile int X;
        public volatile int Y;
        public volatile bool LeftDown;
        public volatile int ClickX;
        public volatile int ClickY;
        public int PendingClicks;
        public int PendingDoubleClicks;

        private int _lastDownX;
        private int _lastDownY;
        private int _lastDownTime;

        public bool IsRunning => _hook != IntPtr.Zero;

        public void Start()
        {
            if (_hook != IntPtr.Zero) return;

            _proc = HookCallback;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero)
            {
                _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, IntPtr.Zero, 0);
            }
        }

        public void Stop()
        {
            if (_hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
            _proc = null;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                X = info.pt.X;
                Y = info.pt.Y;

                int msg = (int)wParam;
                if (msg == WM_LBUTTONDOWN)
                {
                    LeftDown = true;
                    ClickX = info.pt.X;
                    ClickY = info.pt.Y;
                    Interlocked.Increment(ref PendingClicks);
                    DetectDoubleClick(info.pt);
                }
                else if (msg == WM_LBUTTONUP)
                {
                    LeftDown = false;
                }
            }

            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        private void DetectDoubleClick(NativeMethods.POINT pt)
        {
            int now = Environment.TickCount;
            bool near = Math.Abs(pt.X - _lastDownX) <= DoubleClickSlop && Math.Abs(pt.Y - _lastDownY) <= DoubleClickSlop;
            bool quick = _lastDownTime != 0 && unchecked(now - _lastDownTime) <= DoubleClickTime && unchecked(now - _lastDownTime) >= 0;

            if (near && quick)
            {
                Interlocked.Increment(ref PendingDoubleClicks);
                _lastDownTime = 0;
                return;
            }

            _lastDownTime = now;
            _lastDownX = pt.X;
            _lastDownY = pt.Y;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}