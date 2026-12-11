using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SakuraIsComing
{
    public partial class MainWindow : Window
    {
        private readonly SakuraWorld _world = new SakuraWorld();
        private readonly MouseHook _mouse = new MouseHook();
        private readonly KeyboardHook _keys = new KeyboardHook();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Random _rng = new Random();

        private DispatcherTimer? _timer;
        private IntPtr _handle;
        private IntPtr _trayHwnd;
        private double _dpi = 1.0;
        private int _vLeftPx;
        private int _vTopPx;
        private double _lastTime;
        private double _lastMouseX;
        private double _lastMouseY;
        private bool _mouseReady;
        private double _lastEnum;
        private double _lastWind = -10;
        private double _lastKey = -10;

        public AppSettings Settings { get; set; } = new AppSettings();

        public MainWindow()
        {
            InitializeComponent();
            View.World = _world;
            Loaded += OnLoaded;
            Closing += OnClosing;
        }

        public static int DensityToCount(int density)
        {
            return density switch
            {
                1 => 280,
                3 => 900,
                _ => 520
            };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var source = PresentationSource.FromVisual(this);
            _dpi = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            if (_dpi <= 0.1) _dpi = 1.0;

            _vLeftPx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            _vTopPx = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);

            double virtualWidth = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN) / _dpi;
            double virtualHeight = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN) / _dpi;

            WindowState = WindowState.Normal;
            Left = _vLeftPx / _dpi;
            Top = _vTopPx / _dpi;
            Width = virtualWidth;
            Height = virtualHeight;

            _world.TargetCount = DensityToCount(Settings.Density);
            _world.SetBounds(virtualWidth, virtualHeight);
            _world.ShowTree = Settings.ShowTree;
            _world.RealisticPetals = Settings.RealisticPetals;

            _handle = new WindowInteropHelper(this).Handle;
            NativeMethods.MakeClickThrough(_handle);

            _trayHwnd = NativeMethods.FindWindow("Shell_TrayWnd", null);
            _mouse.Start();
            _keys.Start();
            RefreshSurfaces();

            _lastTime = _clock.Elapsed.TotalSeconds;
            _timer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(33)
            };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastTime;
            _lastTime = now;
            if (dt <= 0) return;

            if (now - _lastEnum > 0.45)
            {
                RefreshSurfaces();
                _lastEnum = now;
            }

            int clicks = Interlocked.Exchange(ref _mouse.PendingClicks, 0);
            if (clicks > 0)
            {
                double clickX = (_mouse.ClickX - _vLeftPx) / _dpi;
                double clickY = (_mouse.ClickY - _vTopPx) / _dpi;
                _world.Splash(clickX, clickY);
            }

            int doubleClicks = Interlocked.Exchange(ref _mouse.PendingDoubleClicks, 0);
            if (doubleClicks > 0 && now - _lastWind > 1.0)
            {
                double burstX = (_mouse.ClickX - _vLeftPx) / _dpi;
                double burstY = (_mouse.ClickY - _vTopPx) / _dpi;

                _world.TriggerWind(_rng.Next(2) == 0 ? -1 : 1);
                _world.HeartBurst(burstX, burstY);
                _lastWind = now;
            }

            // 打字：敲键时花瓣一颤；回车刮一阵小风
            int presses = Interlocked.Exchange(ref _keys.PendingPresses, 0);
            if (presses > 0 && now - _lastKey > 0.08)
            {
                _world.KeyPulse();
                _lastKey = now;
            }

            int enters = Interlocked.Exchange(ref _keys.PendingEnters, 0);
            if (enters > 0 && now - _lastWind > 1.5)
            {
                _world.TriggerWind(_rng.Next(2) == 0 ? -1 : 1);
                _lastWind = now;
            }

            MouseState state = BuildMouseState(dt);

            if (!Settings.Paused)
            {
                _world.Update(dt, state);
                View.InvalidateVisual();
            }
        }

        private MouseState BuildMouseState(double dt)
        {
            double mx = (_mouse.X - _vLeftPx) / _dpi;
            double my = (_mouse.Y - _vTopPx) / _dpi;

            if (!_mouseReady)
            {
                _lastMouseX = mx;
                _lastMouseY = my;
                _mouseReady = true;
            }

            double vx = (mx - _lastMouseX) / Math.Max(dt, 0.001);
            _lastMouseX = mx;
            _lastMouseY = my;

            return new MouseState
            {
                X = mx,
                Y = my,
                Speed = Math.Abs(vx),
                LeftDown = _mouse.LeftDown,
                Outside = mx < -80 || mx > Width + 80 || my < -80 || my > Height + 80
            };
        }

        private void RefreshSurfaces()
        {
            NativeMethods.RECT tray = default;
            bool trayAtBottom = false;

            if (_trayHwnd != IntPtr.Zero && NativeMethods.GetWindowRect(_trayHwnd, out tray))
            {
                double trayTop = (tray.Top - _vTopPx) / _dpi;
                trayAtBottom = trayTop > Height * 0.5;
            }

            _world.RefreshSurfaces(_dpi, _vLeftPx, _vTopPx, _handle, tray, trayAtBottom);
        }

        public void ApplySettings()
        {
            _world.TargetCount = DensityToCount(Settings.Density);
            _world.ShowTree = Settings.ShowTree;
            _world.RealisticPetals = Settings.RealisticPetals;
            _world.EnsureCount(_world.TargetCount);
            Settings.Save();
        }

        public void ClearAll()
        {
            _world.ClearAll();
            View.InvalidateVisual();
        }

        private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            _timer?.Stop();
            _timer = null;
            _mouse.Stop();
            _keys.Stop();
        }
    }
}