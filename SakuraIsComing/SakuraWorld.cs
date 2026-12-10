using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace SakuraIsComing
{
    internal sealed class Petal
    {
        public double X;
        public double Y;
        public double VX;
        public double VY;
        public double Phase;
        public double PhaseSpeed;
        public double Sway;
        public int Layer;
        public int AngleIdx;
        public int ColorIdx;
        public TranslateTransform Transform = new TranslateTransform();
    }

    /// <summary>
    /// 一条可以接住花瓣的“边缘”：某个窗口的顶边，或者屏幕底部（任务栏上沿）。
    /// 高度按 x 方向切成小格子，各自记高度，画出来就是起伏的花瓣堆。
    /// Visible 记录每一格有没有被更靠前的窗口挡住。
    /// </summary>
    internal sealed class Surface
    {
        public IntPtr Hwnd;
        public double Left;
        public double Right;
        public double Y;
        public int Z = int.MaxValue;
        public double[] Heights = Array.Empty<double>();
        public bool[] Visible = Array.Empty<bool>();

        public const double BinWidth = 7.0;
        public const double MaxHeight = 90.0;

        public int Bins => Heights.Length;

        public void Resize()
        {
            int needed = Math.Max(1, (int)Math.Ceiling((Right - Left) / BinWidth));
            if (needed == Heights.Length) return;

            var old = Heights;
            Heights = new double[needed];
            Visible = new bool[needed];
            int copy = Math.Min(needed, old.Length);
            Array.Copy(old, Heights, copy);

            for (int i = 0; i < needed; i++) Visible[i] = true;
        }

        public double Max()
        {
            double max = 0;
            for (int i = 0; i < Heights.Length; i++) if (Heights[i] > max) max = Heights[i];
            return max;
        }

        public bool IsVisibleAt(int bin)
        {
            return bin >= 0 && bin < Visible.Length && Visible[bin];
        }
    }

    /// <summary>
    /// 一截整条掉下来的花瓣堆。窗口最小化或者被拖走时，上面托着的那一条会变成它，
    /// 往下坠，砸到下面的窗沿或者地面再摊开。
    /// </summary>
    internal sealed class FallingPile
    {
        public double Left;
        public double Y;
        public double VY;
        public double[] Heights = Array.Empty<double>();
    }

    /// <summary>点击或小猫踩踏时炸开来的单枚花瓣。</summary>
    internal sealed class Spark
    {
        public double X;
        public double Y;
        public double VX;
        public double VY;
        public double Angle;
        public double Spin;
        public double Life;
        public int Layer;
        public int ColorIdx;
    }

    internal sealed class Cat
    {
        public bool Alive;
        public double X;
        public double Y;
        public double Dir = 1;
        public double Speed = 85;
        public double Bob;
        public double TargetX;
        public double SitTimer;
        public bool Sitting;
        public bool HasSat;
        public double Life;
    }

    internal struct MouseState
    {
        public double X;
        public double Y;
        public double Speed;
        public bool LeftDown;
        public bool Outside;
    }

    internal sealed class SakuraWorld
    {
        private const double WindDuration = 2.4;
        private const double GatherRadius = 46;
        private const int MaxSparks = 220;

        private readonly List<Petal> _petals = new List<Petal>(1024);
        private readonly List<Surface> _surfaces = new List<Surface>();
        private readonly List<FallingPile> _falling = new List<FallingPile>();
        private readonly List<Spark> _sparks = new List<Spark>();
        private readonly Random _rng = new Random();
        private readonly Drawing[][][] _sprites;
        private readonly Brush[] _pileBrushes;

        private readonly Brush _catBody;
        private readonly Brush _catEarInner;
        private readonly Brush _catEye;
        private readonly Brush _catNose;
        private readonly Pen _catOutline;
        private readonly Pen _catTailPen;
        private readonly Pen _catLinePen;
        private readonly Brush _catBlush;
        private readonly Brush _catShadow;

        private double _windTime;
        private int _windDir = 1;
        private double _catTimer = 18;
        private Cat _cat = new Cat();

        public double Width { get; private set; } = 1920;
        public double Height { get; private set; } = 1080;
        public int TargetCount { get; set; } = 500;
        public bool CatEnabled { get; set; } = true;

        private static readonly Color[] Palette =
        {
            Color.FromRgb(0xFF, 0xD3, 0xDE),
            Color.FromRgb(0xFF, 0xB8, 0xC6),
            Color.FromRgb(0xFA, 0xC6, 0xD6),
            Color.FromRgb(0xFF, 0xE8, 0xEF),
            Color.FromRgb(0xF5, 0xA5, 0xB9)
        };

        private static readonly double[] LayerSize = { 4.2, 6.4, 8.8, 11.5 };
        private static readonly double[] LayerAlpha = { 0.55, 0.72, 0.88, 0.97 };
        private static readonly double[] LayerWeight = { 0.34, 0.30, 0.22, 0.14 };
        private static readonly double[] Angles = { 0, 40, 80, 130, 170 };

        public SakuraWorld()
        {
            _sprites = BuildSprites();
            _pileBrushes = BuildPileBrushes();

            _catBody = Frozen(Color.FromRgb(0xFF, 0xF7, 0xF2));
            _catEarInner = Frozen(Color.FromRgb(0xFF, 0xC9, 0xD8));
            _catEye = Frozen(Color.FromRgb(0x5B, 0x4B, 0x4F));
            _catNose = Frozen(Color.FromRgb(0xFF, 0x9F, 0xB5));
            _catOutline = FrozenPen(Color.FromRgb(0xB2, 0x8C, 0x7C), 1.8);
            _catTailPen = FrozenPen(Color.FromRgb(0xE9, 0xCF, 0xC2), 4.2);
            _catLinePen = FrozenPen(Color.FromRgb(0x5B, 0x4B, 0x4F), 1.2);
            _catBlush = Frozen(Color.FromArgb(0x66, 0xFF, 0x9F, 0xB5));
            _catShadow = Frozen(Color.FromArgb(0x22, 0x7A, 0x5A, 0x5A));

            // 调试用：设置环境变量 SAKURA_CAT_NOW=1 可以让小猫马上出来
            if (Environment.GetEnvironmentVariable("SAKURA_CAT_NOW") == "1") _catTimer = 0.5;
        }

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen FrozenPen(Color color, double thickness)
        {
            var pen = new Pen(Frozen(color), thickness);
            pen.Freeze();
            return pen;
        }

        public void SetBounds(double width, double height)
        {
            Width = Math.Max(320, width);
            Height = Math.Max(240, height);
            EnsureCount(TargetCount);
        }

        public void EnsureCount(int count)
        {
            while (_petals.Count > count) _petals.RemoveAt(_petals.Count - 1);
            while (_petals.Count < count) _petals.Add(CreatePetal(true));
        }

        public void ClearAll()
        {
            foreach (var s in _surfaces)
            {
                for (int i = 0; i < s.Bins; i++) s.Heights[i] = 0;
            }

            _falling.Clear();
            _sparks.Clear();

            foreach (var p in _petals) Respawn(p, true);
        }

        public void TriggerWind(int direction)
        {
            _windTime = WindDuration;
            _windDir = direction >= 0 ? 1 : -1;
        }

        public bool IsWinding => _windTime > 0;

        public void CallCat()
        {
            if (!CatEnabled) return;
            SpawnCat();
        }

        // ---------------------------------------------------------------- update

        public void Update(double dt, MouseState mouse)
        {
            if (dt <= 0) return;
            dt = Math.Min(dt, 0.05);

            double wind = 0;
            if (_windTime > 0)
            {
                _windTime -= dt;
                double progress = 1 - Math.Max(0, _windTime) / WindDuration;
                wind = Math.Sin(Math.PI * Math.Clamp(progress, 0, 1));
            }

            UpdatePetals(dt, wind);
            UpdateSparks(dt);
            UpdateFalling(dt);

            if (CatEnabled) UpdateCat(dt);

            if (wind > 0.01) BlowPiles(dt, wind);
            else if (mouse.Speed > 35) GatherPile(dt, mouse);

            Avalanche();
        }

        private void UpdatePetals(double dt, double wind)
        {
            for (int i = 0; i < _petals.Count; i++)
            {
                var p = _petals[i];

                p.Phase += p.PhaseSpeed * dt;
                double swaySpeed = Math.Cos(p.Phase) * p.Sway;

                p.X += (p.VX + swaySpeed) * dt;
                p.Y += p.VY * dt;

                if (wind > 0.01)
                {
                    p.X += _windDir * 1500 * wind * dt;
                    p.Y -= 90 * wind * dt;
                }

                if (TryDeposit(p))
                {
                    Respawn(p, false);
                    continue;
                }

                if (p.Y > Height + 60 || p.X < -160 || p.X > Width + 160)
                {
                    Respawn(p, false);
                }
            }
        }

        private bool TryDeposit(Petal p)
        {
            for (int s = 0; s < _surfaces.Count; s++)
            {
                var surf = _surfaces[s];
                if (p.X < surf.Left || p.X > surf.Right) continue;

                int bin = (int)((p.X - surf.Left) / Surface.BinWidth);
                if (bin < 0 || bin >= surf.Bins) continue;

                // 被前面的窗口挡住的地方不长花堆，不然花瓣会卡在不该出现的地方
                if (!surf.IsVisibleAt(bin)) continue;

                double top = surf.Y - surf.Heights[bin];
                if (p.Y >= top && p.Y <= top + 26)
                {
                    // 这一处已经堆满，就让花瓣继续往下落，最终落到地面
                    if (surf.Heights[bin] >= Surface.MaxHeight - 1) return false;

                    surf.Heights[bin] = Math.Min(Surface.MaxHeight, surf.Heights[bin] + 1.1);
                    Spread(surf, bin, 0.35);
                    return true;
                }
            }

            return false;
        }

        private static void Spread(Surface surf, int bin, double amount)
        {
            if (bin > 0) surf.Heights[bin - 1] = Math.Min(Surface.MaxHeight, surf.Heights[bin - 1] + amount);
            if (bin < surf.Bins - 1) surf.Heights[bin + 1] = Math.Min(Surface.MaxHeight, surf.Heights[bin + 1] + amount);
        }

        /// <summary>坡度限制：堆得太尖就往两边塌，看起来才像花瓣而不是针。</summary>
        private void Avalanche()
        {
            for (int s = 0; s < _surfaces.Count; s++)
            {
                var surf = _surfaces[s];
                for (int i = 0; i < surf.Bins - 1; i++)
                {
                    double diff = surf.Heights[i] - surf.Heights[i + 1];
                    if (diff > 5)
                    {
                        double move = (diff - 5) * 0.3;
                        surf.Heights[i] -= move;
                        surf.Heights[i + 1] += move;
                    }
                }
            }
        }

        /// <summary>鼠标划过地面附近，把周围的花瓣拢到指针底下，慢慢堆成一座小丘。</summary>
        private void GatherPile(double dt, MouseState mouse)
        {
            for (int s = 0; s < _surfaces.Count; s++)
            {
                var surf = _surfaces[s];
                if (mouse.X < surf.Left - GatherRadius || mouse.X > surf.Right + GatherRadius) continue;
                if (mouse.Y < surf.Y - 160 || mouse.Y > surf.Y + 36) continue;

                int center = (int)((mouse.X - surf.Left) / Surface.BinWidth);
                if (center < 0 || center >= surf.Bins) continue;
                if (!surf.IsVisibleAt(center)) continue;

                int span = (int)Math.Ceiling(GatherRadius / Surface.BinWidth);
                double gathered = 0;

                for (int i = center - span; i <= center + span; i++)
                {
                    if (i < 0 || i >= surf.Bins) continue;
                    if (!surf.IsVisibleAt(i)) continue;

                    double distance = Math.Abs(i - center) * Surface.BinWidth;
                    double weight = 1 - distance / GatherRadius;
                    if (weight <= 0) continue;

                    double take = surf.Heights[i] * Math.Min(1, weight * 2.6 * dt);
                    surf.Heights[i] -= take;
                    gathered += take;
                }

                if (gathered > 0)
                {
                    surf.Heights[center] = Math.Min(Surface.MaxHeight, surf.Heights[center] + gathered * 0.82);
                }
            }
        }

        private void BlowPiles(double dt, double strength)
        {
            double factor = 1 - Math.Min(0.95, strength * 3.4 * dt);

            for (int s = 0; s < _surfaces.Count; s++)
            {
                var surf = _surfaces[s];
                for (int i = 0; i < surf.Bins; i++)
                {
                    double v = surf.Heights[i] * factor;
                    surf.Heights[i] = v < 0.15 ? 0 : v;
                }
            }
        }

        // ------------------------------------------------------------------ 点击

        /// <summary>点一下花堆：接触点的花瓣炸起来，堆上留个坑。</summary>
        public bool Splash(double x, double y)
        {
            for (int s = 0; s < _surfaces.Count; s++)
            {
                var surf = _surfaces[s];
                if (x < surf.Left || x > surf.Right) continue;

                int bin = (int)((x - surf.Left) / Surface.BinWidth);
                if (bin < 0 || bin >= surf.Bins) continue;
                if (!surf.IsVisibleAt(bin)) continue;

                double height = surf.Heights[bin];
                if (height < 1.6) continue;

                double top = surf.Y - height;
                if (y < top - 10 || y > surf.Y + 12) continue;

                int span = 4;
                double taken = 0;

                for (int i = bin - span; i <= bin + span; i++)
                {
                    if (i < 0 || i >= surf.Bins) continue;

                    double weight = 1 - Math.Abs(i - bin) / (span + 1.0);
                    double take = surf.Heights[i] * 0.5 * weight;
                    surf.Heights[i] -= take;
                    taken += take;
                }

                int count = Math.Min(16, 6 + (int)(taken * 1.4));

                for (int k = 0; k < count; k++)
                {
                    AddSpark(x + (_rng.NextDouble() - 0.5) * 26, top + (_rng.NextDouble() - 0.5) * 10, 1.0);
                }

                return true;
            }

            return false;
        }

        private void AddSpark(double x, double y, double power)
        {
            if (_sparks.Count >= MaxSparks) return;

            int layer = _rng.Next(1, 3);

            _sparks.Add(new Spark
            {
                X = x,
                Y = y,
                VX = (_rng.NextDouble() - 0.5) * 260 * power,
                VY = -(60 + _rng.NextDouble() * 210) * power,
                Angle = _rng.NextDouble() * 360,
                Spin = (_rng.NextDouble() - 0.5) * 520,
                Life = 1.4 + _rng.NextDouble() * 1.3,
                Layer = layer,
                ColorIdx = _rng.Next(Palette.Length)
            });
        }

        private void UpdateSparks(double dt)
        {
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                var s = _sparks[i];

                s.VY += 780 * dt;
                s.VX *= 1 - Math.Min(0.9, 1.1 * dt);
                s.X += s.VX * dt;
                s.Y += s.VY * dt;
                s.Angle += s.Spin * dt;
                s.Life -= dt;

                if (s.Life <= 0 || s.Y > Height + 40 || s.X < -80 || s.X > Width + 80)
                {
                    _sparks.RemoveAt(i);
                }
            }
        }

        // ------------------------------------------------------------------ 塌落

        private FallingPile? MakeFalling(Surface surf)
        {
            if (surf.Max() < 2.5) return null;

            var heights = new double[surf.Bins];
            Array.Copy(surf.Heights, heights, surf.Bins);

            return new FallingPile
            {
                Left = surf.Left,
                Y = surf.Y,
                VY = 40,
                Heights = heights
            };
        }

        private void UpdateFalling(double dt)
        {
            for (int i = _falling.Count - 1; i >= 0; i--)
            {
                var pile = _falling[i];

                pile.VY += 1500 * dt;
                pile.Y += pile.VY * dt;

                double pileRight = pile.Left + pile.Heights.Length * Surface.BinWidth;

                Surface? land = null;
                double landY = Height;

                for (int s = 0; s < _surfaces.Count; s++)
                {
                    var surf = _surfaces[s];
                    if (surf.Right <= pile.Left || surf.Left >= pileRight) continue;
                    if (surf.Y <= pile.Y + 8) continue;
                    if (surf.Y < landY)
                    {
                        landY = surf.Y;
                        land = surf;
                    }
                }

                if (land != null && pile.Y < landY) continue;
                if (land == null && pile.Y < Height) continue;

                if (land != null) MergeInto(pile, land);

                _falling.RemoveAt(i);
            }
        }

        private static void MergeInto(FallingPile pile, Surface surf)
        {
            for (int i = 0; i < pile.Heights.Length; i++)
            {
                double h = pile.Heights[i];
                if (h < 0.2) continue;

                double x = pile.Left + (i + 0.5) * Surface.BinWidth;
                int bin = (int)((x - surf.Left) / Surface.BinWidth);
                if (bin < 0 || bin >= surf.Bins) continue;

                surf.Heights[bin] = Math.Min(Surface.MaxHeight, surf.Heights[bin] + h * 0.85);
            }
        }

        // -------------------------------------------------------------------- 猫

        public void SpawnCat()
        {
            if (_cat.Alive) return;

            bool fromLeft = _rng.Next(2) == 0;
            var ground = _surfaces.FirstOrDefault(s => s.Hwnd == IntPtr.Zero);

            _cat = new Cat
            {
                Alive = true,
                X = fromLeft ? -70 : Width + 70,
                Dir = fromLeft ? 1 : -1,
                TargetX = Width * (0.28 + _rng.NextDouble() * 0.44),
                Speed = 78 + _rng.NextDouble() * 28,
                Life = 40,
                Y = Math.Min(ground?.Y ?? Height, Height - 26)
            };
        }

        private void UpdateCat(double dt)
        {
            if (!_cat.Alive)
            {
                _catTimer -= dt;
                if (_catTimer <= 0) SpawnCat();
                return;
            }

            var cat = _cat;
            var ground = _surfaces.FirstOrDefault(s => s.Hwnd == IntPtr.Zero);
            if (ground != null) cat.Y = Math.Min(ground.Y, Height - 26);

            if (cat.Sitting)
            {
                cat.SitTimer -= dt;
                cat.Bob += dt * 3;
                if (cat.SitTimer <= 0)
                {
                    cat.Sitting = false;
                    cat.TargetX = cat.Dir > 0 ? Width + 90 : -90;
                }
                return;
            }

            double dx = cat.TargetX - cat.X;

            if (Math.Abs(dx) < 5)
            {
                if (!cat.HasSat)
                {
                    cat.Sitting = true;
                    cat.HasSat = true;
                    cat.SitTimer = 2.0 + _rng.NextDouble() * 2.0;
                }
                else
                {
                    cat.Alive = false;
                    _catTimer = 26 + _rng.NextDouble() * 42;
                }
                return;
            }

            cat.Dir = Math.Sign(dx);
            cat.X += cat.Dir * cat.Speed * dt;
            cat.Bob += dt * 9;

            PressSnowUnderCat(cat, dt);

            if (cat.X < -120 || cat.X > Width + 120)
            {
                cat.Alive = false;
                _catTimer = 26 + _rng.NextDouble() * 42;
            }
        }

        private void PressSnowUnderCat(Cat cat, double dt)
        {
            var ground = _surfaces.FirstOrDefault(s => s.Hwnd == IntPtr.Zero);
            if (ground == null) return;

            int center = (int)((cat.X - ground.Left) / Surface.BinWidth);
            const int span = 3;

            for (int i = center - span; i <= center + span; i++)
            {
                if (i < 0 || i >= ground.Bins) continue;
                if (!ground.IsVisibleAt(i)) continue;

                double before = ground.Heights[i];
                if (before < 0.8) continue;

                double falloff = 1 - Math.Abs(i - center) / (span + 1.0);
                double take = before * Math.Min(1, falloff * 3.0 * dt);
                ground.Heights[i] = Math.Max(0, before - take);

                if (take > 0.5 && _rng.NextDouble() < 0.45)
                {
                    AddSpark(cat.X + (_rng.NextDouble() - 0.5) * 22, ground.Y - before + 2, 0.65);
                }
            }
        }

        private Petal CreatePetal(bool scatter)
        {
            int layer = PickLayer();
            var p = new Petal
            {
                Layer = layer,
                AngleIdx = _rng.Next(Angles.Length),
                ColorIdx = _rng.Next(Palette.Length),
                Phase = _rng.NextDouble() * Math.PI * 2,
                PhaseSpeed = 0.7 + _rng.NextDouble() * 1.1,
                Sway = 14 + layer * 16,
                VY = 48 + layer * 26 + _rng.NextDouble() * 32,
                VX = (_rng.NextDouble() - 0.5) * 18
            };

            p.X = _rng.NextDouble() * Width;
            p.Y = scatter ? _rng.NextDouble() * Height : -20 - _rng.NextDouble() * 160;
            return p;
        }

        private void Respawn(Petal p, bool scatter)
        {
            p.X = _rng.NextDouble() * Width;
            p.Y = scatter ? _rng.NextDouble() * Height : -20 - _rng.NextDouble() * 200;
            p.Phase = _rng.NextDouble() * Math.PI * 2;
        }

        private int PickLayer()
        {
            double r = _rng.NextDouble();
            double acc = 0;

            for (int i = 0; i < LayerWeight.Length; i++)
            {
                acc += LayerWeight[i];
                if (r <= acc) return i;
            }

            return LayerWeight.Length - 1;
        }

        // ------------------------------------------------------------- surfaces

        private struct Bounds
        {
            public double Left;
            public double Right;
            public double Top;
            public double Bottom;
            public int Z;
        }

        public void RefreshSurfaces(double dpiScale, int virtualLeftPx, int virtualTopPx, IntPtr selfHwnd,
            NativeMethods.RECT trayRect, bool trayAtBottom)
        {
            var windows = new List<(IntPtr Hwnd, Bounds B)>();
            int z = 0;

            NativeMethods.EnumWindows((hwnd, l) =>
            {
                // EnumWindows 的顺序就是前后次序，先出来的在最前面
                int thisZ = z++;

                if (!NativeMethods.IsWindowVisible(hwnd)) return true;
                if (NativeMethods.IsIconic(hwnd)) return true;
                if (hwnd == selfHwnd) return true;

                long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((ex & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;

                var sb = new StringBuilder(256);
                NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
                string cls = sb.ToString();

                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow")
                {
                    return true;
                }

                NativeMethods.RECT r;
                int hr = NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
                    out r, Marshal.SizeOf<NativeMethods.RECT>());

                if (hr != 0 && !NativeMethods.GetWindowRect(hwnd, out r)) return true;

                int width = r.Right - r.Left;
                int height = r.Bottom - r.Top;
                if (width < 160 || height < 90) return true;

                double left = Math.Max(0, (r.Left - virtualLeftPx) / dpiScale);
                double right = Math.Min(Width, (r.Right - virtualLeftPx) / dpiScale);
                double top = Math.Max(2, (r.Top - virtualTopPx) / dpiScale);
                double bottom = Math.Min(Height, (r.Bottom - virtualTopPx) / dpiScale);

                if (right - left < 140) return true;

                windows.Add((hwnd, new Bounds
                {
                    Left = left,
                    Right = right,
                    Top = top,
                    Bottom = bottom,
                    Z = thisZ
                }));

                return true;
            }, IntPtr.Zero);

            var alive = new HashSet<IntPtr>();

            foreach (var entry in windows)
            {
                IntPtr hwnd = entry.Hwnd;
                Bounds b = entry.B;

                alive.Add(hwnd);

                var existing = _surfaces.FirstOrDefault(x => x.Hwnd == hwnd);

                if (existing == null)
                {
                    var created = new Surface
                    {
                        Hwnd = hwnd,
                        Left = b.Left,
                        Right = b.Right,
                        Y = b.Top,
                        Z = b.Z
                    };
                    created.Resize();
                    _surfaces.Add(created);
                    continue;
                }

                bool moved = Math.Abs(existing.Left - b.Left) > 2
                             || Math.Abs(existing.Right - b.Right) > 2
                             || Math.Abs(existing.Y - b.Top) > 2;

                if (moved)
                {
                    // 窗口被挪走，上面托着的那条花瓣就整条塌下去
                    var falling = MakeFalling(existing);
                    if (falling != null) _falling.Add(falling);
                    ClearHeights(existing);
                }

                existing.Z = b.Z;
                existing.Left = b.Left;
                existing.Right = b.Right;
                existing.Y = b.Top;
                existing.Resize();
            }

            // 这一轮没再出现的窗口（最小化、关闭）：带着花堆一起塌下去
            for (int i = _surfaces.Count - 1; i >= 0; i--)
            {
                var s = _surfaces[i];
                if (s.Hwnd == IntPtr.Zero) continue;
                if (alive.Contains(s.Hwnd)) continue;

                var falling = MakeFalling(s);
                if (falling != null) _falling.Add(falling);
                _surfaces.RemoveAt(i);
            }

            // 地面
            double groundY = Height;
            if (trayAtBottom)
            {
                double trayTop = (trayRect.Top - virtualTopPx) / dpiScale;
                if (trayTop > Height * 0.5) groundY = Math.Min(Height, trayTop);
            }

            var ground = _surfaces.FirstOrDefault(x => x.Hwnd == IntPtr.Zero);
            if (ground == null)
            {
                ground = new Surface { Hwnd = IntPtr.Zero, Left = 0, Right = Width, Y = groundY };
                ground.Resize();
                _surfaces.Add(ground);
            }
            else
            {
                bool moved = Math.Abs(ground.Y - groundY) > 2 || Math.Abs(ground.Right - Width) > 2;
                ground.Left = 0;
                ground.Right = Width;
                ground.Y = groundY;
                ground.Resize();
                if (moved) Soften(ground, 0.4);
            }

            ApplyOcclusion(windows.Select(x => x.B).ToList());
        }

        /// <summary>按前后次序算一遍：谁被前面的大窗口压住了。</summary>
        private void ApplyOcclusion(List<Bounds> windows)
        {
            for (int s = 0; s < _surfaces.Count; s++)
            {
                var surf = _surfaces[s];
                if (surf.Bins == 0) continue;

                int selfZ = surf.Z;

                for (int i = 0; i < surf.Bins; i++)
                {
                    double cx = surf.Left + (i + 0.5) * Surface.BinWidth;
                    bool covered = false;

                    for (int w = 0; w < windows.Count; w++)
                    {
                        var win = windows[w];
                        if (win.Z >= selfZ) continue;
                        if (cx < win.Left || cx > win.Right) continue;
                        if (surf.Y < win.Top || surf.Y > win.Bottom) continue;

                        covered = true;
                        break;
                    }

                    surf.Visible[i] = !covered;

                    // 被挡住的地方，花堆就地抹掉，免得露出来时凭空出现
                    if (covered && surf.Heights[i] > 0) surf.Heights[i] *= 0.82;
                }
            }
        }

        private static void ClearHeights(Surface surf)
        {
            for (int i = 0; i < surf.Bins; i++) surf.Heights[i] = 0;
        }

        private static void Soften(Surface surf, double factor)
        {
            for (int i = 0; i < surf.Bins; i++)
            {
                surf.Heights[i] *= factor;
                if (surf.Heights[i] < 0.2) surf.Heights[i] = 0;
            }
        }

        // ----------------------------------------------------------------- draw

        public void Render(DrawingContext dc)
        {
            // 后面的窗口先画，前面的盖上去
            var ordered = _surfaces.OrderByDescending(x => x.Z).ToList();
            for (int s = 0; s < ordered.Count; s++) RenderPile(dc, ordered[s]);

            for (int i = 0; i < _falling.Count; i++) RenderFalling(dc, _falling[i]);

            for (int i = 0; i < _petals.Count; i++)
            {
                var p = _petals[i];
                Drawing sprite = _sprites[p.Layer][p.AngleIdx][p.ColorIdx];

                TranslateTransform transform = p.Transform;
                transform.X = p.X;
                transform.Y = p.Y;

                dc.PushTransform(transform);
                dc.DrawDrawing(sprite);
                dc.Pop();
            }

            for (int i = 0; i < _sparks.Count; i++) RenderSpark(dc, _sparks[i]);

            RenderCat(dc);
        }

        private void RenderPile(DrawingContext dc, Surface surf)
        {
            int bins = surf.Bins;
            if (bins == 0) return;

            double rx = Surface.BinWidth * 1.55;

            // 底层：连续轮廓，让花堆看起来是一整块而不是一串珠子
            for (int i = 0; i < bins; i++)
            {
                if (!surf.Visible[i]) continue;

                double prev = i > 0 ? surf.Heights[i - 1] : surf.Heights[i];
                double cur = surf.Heights[i];
                double next = i < bins - 1 ? surf.Heights[i + 1] : surf.Heights[i];
                double smooth = (prev + cur * 2 + next) * 0.25;

                if (smooth < 0.8) continue;

                double cx = surf.Left + (i + 0.5) * Surface.BinWidth;
                dc.DrawEllipse(_pileBrushes[0], null, new Point(cx, surf.Y - smooth * 0.5), rx, smooth * 0.5 + 1.4);
            }

            // 上层：大小不一的小花瓣团，做出松软碎花的质感
            for (int i = 0; i < bins; i++)
            {
                if (!surf.Visible[i]) continue;

                double h = surf.Heights[i];
                if (h < 2.5) continue;

                double cx = surf.Left + (i + 0.5) * Surface.BinWidth;
                double offset = ((i * 37) % 9 - 4) * 0.9;
                double radius = Surface.BinWidth * (0.55 + ((i * 17) % 5) * 0.11);

                dc.DrawEllipse(_pileBrushes[1 + (i * 3) % 4], null,
                    new Point(cx + offset, surf.Y - h + radius * 0.55), radius, radius * 0.55);
            }
        }

        private void RenderFalling(DrawingContext dc, FallingPile pile)
        {
            for (int i = 0; i < pile.Heights.Length; i++)
            {
                double h = pile.Heights[i];
                if (h < 0.8) continue;

                double cx = pile.Left + (i + 0.5) * Surface.BinWidth;
                dc.DrawEllipse(_pileBrushes[i % _pileBrushes.Length], null,
                    new Point(cx, pile.Y - h * 0.5), Surface.BinWidth * 1.1, h * 0.5 + 1.2);
            }
        }

        private void RenderSpark(DrawingContext dc, Spark s)
        {
            Drawing sprite = _sprites[s.Layer][0][s.ColorIdx];

            dc.PushTransform(new TranslateTransform(s.X, s.Y));
            dc.PushTransform(new RotateTransform(s.Angle));
            dc.DrawDrawing(sprite);
            dc.Pop();
            dc.Pop();
        }

        private void RenderCat(DrawingContext dc)
        {
            var cat = _cat;
            if (!cat.Alive) return;

            double dir = cat.Dir;
            double bob = cat.Sitting ? 0 : Math.Sin(cat.Bob) * 1.3;
            double x = cat.X;
            double y = cat.Y;

            double bodyY = y - 14 + bob;
            double headX = x + dir * 15;
            double headY = y - 24 + bob;

            // 地面上的影子，让小猫不至于和浅色背景糊在一起
            dc.DrawEllipse(_catShadow, null, new Point(x, y + 2), 21, 5);

            // 尾巴
            var tail = new StreamGeometry();
            using (var ctx = tail.Open())
            {
                ctx.BeginFigure(new Point(x - dir * 15, bodyY + 1), false, false);
                ctx.BezierTo(
                    new Point(x - dir * 33, bodyY - 4),
                    new Point(x - dir * 37, bodyY - 20),
                    new Point(x - dir * 27, bodyY - 27), true, false);
            }
            tail.Freeze();
            dc.DrawGeometry(null, _catTailPen, tail);

            // 腿
            double step = cat.Sitting ? 0 : Math.Sin(cat.Bob * 2) * 2.2;
            dc.DrawEllipse(_catBody, _catOutline, new Point(x - 10, y - 4 + step), 3.4, 4.6);
            dc.DrawEllipse(_catBody, _catOutline, new Point(x - 3, y - 4 - step), 3.4, 4.6);
            dc.DrawEllipse(_catBody, _catOutline, new Point(x + 6, y - 4 - step), 3.4, 4.6);
            dc.DrawEllipse(_catBody, _catOutline, new Point(x + 13, y - 4 + step), 3.4, 4.6);

            // 身体
            dc.DrawEllipse(_catBody, _catOutline, new Point(x, bodyY), 19, 12.5);

            // 耳朵
            var ears = new StreamGeometry();
            using (var ctx = ears.Open())
            {
                ctx.BeginFigure(new Point(headX - 9, headY - 6), true, true);
                ctx.LineTo(new Point(headX - 6, headY - 16), true, false);
                ctx.LineTo(new Point(headX - 1, headY - 8), true, false);

                ctx.BeginFigure(new Point(headX + 2, headY - 8), true, true);
                ctx.LineTo(new Point(headX + 7, headY - 16), true, false);
                ctx.LineTo(new Point(headX + 10, headY - 5), true, false);
            }
            ears.Freeze();
            dc.DrawGeometry(_catBody, _catOutline, ears);

            // 耳朵内衬
            var inner = new StreamGeometry();
            using (var ctx = inner.Open())
            {
                ctx.BeginFigure(new Point(headX - 7, headY - 8), true, true);
                ctx.LineTo(new Point(headX - 6, headY - 13.5), true, false);
                ctx.LineTo(new Point(headX - 3, headY - 9), true, false);
            }
            inner.Freeze();
            dc.DrawGeometry(_catEarInner, null, inner);

            // 头
            dc.DrawEllipse(_catBody, _catOutline, new Point(headX, headY), 10.5, 9.8);

            // 脸
            bool blink = Math.Sin(cat.Bob * 0.7) > 0.97;
            if (blink)
            {
                dc.DrawLine(_catLinePen, new Point(headX + dir * 2.5, headY - 1), new Point(headX + dir * 6, headY - 1));
                dc.DrawLine(_catLinePen, new Point(headX - dir * 3, headY - 1.4), new Point(headX + dir * 0.5, headY - 1.4));
            }
            else
            {
                dc.DrawEllipse(_catEye, null, new Point(headX + dir * 4.2, headY - 1), 1.6, 1.9);
                dc.DrawEllipse(_catEye, null, new Point(headX - dir * 1.2, headY - 1.4), 1.5, 1.8);
            }

            dc.DrawEllipse(_catNose, null, new Point(headX + dir * 8.5, headY + 2.6), 1.5, 1.2);

            // 腮红
            dc.DrawEllipse(_catBlush, null, new Point(headX + dir * 6.4, headY + 3.4), 3.4, 2.3);
            dc.DrawEllipse(_catBlush, null, new Point(headX - dir * 3.7, headY + 3.4), 3.0, 2.1);
        }

        private static Drawing[][][] BuildSprites()
        {
            var result = new Drawing[LayerSize.Length][][];

            for (int l = 0; l < LayerSize.Length; l++)
            {
                result[l] = new Drawing[Angles.Length][];

                for (int a = 0; a < Angles.Length; a++)
                {
                    result[l][a] = new Drawing[Palette.Length];

                    for (int c = 0; c < Palette.Length; c++)
                    {
                        double w = LayerSize[l];
                        double h = w * 1.35;

                        var geometry = BuildPetalGeometry(w, h);
                        var brush = new SolidColorBrush(Palette[c]) { Opacity = LayerAlpha[l] };
                        brush.Freeze();

                        var group = new DrawingGroup();
                        group.Children.Add(new GeometryDrawing(brush, null, geometry));
                        group.Transform = new RotateTransform(Angles[a]);
                        group.Freeze();

                        result[l][a][c] = group;
                    }
                }
            }

            return result;
        }

        private static Geometry BuildPetalGeometry(double w, double h)
        {
            var geometry = new StreamGeometry();

            using (var ctx = geometry.Open())
            {
                var top = new Point(0, -h / 2);
                var bottom = new Point(0, h / 2);

                ctx.BeginFigure(top, true, true);
                ctx.BezierTo(new Point(w / 2, -h / 5), new Point(w / 2, h / 4), bottom, true, false);
                ctx.BezierTo(new Point(-w / 2, h / 4), new Point(-w / 2, -h / 5), top, true, false);
            }

            geometry.Freeze();
            return geometry;
        }

        private static Brush[] BuildPileBrushes()
        {
            var colors = new[]
            {
                Color.FromRgb(0xFF, 0xF0, 0xF4),
                Color.FromRgb(0xFF, 0xE2, 0xEA),
                Color.FromRgb(0xFF, 0xD3, 0xDF),
                Color.FromRgb(0xFF, 0xC2, 0xD3),
                Color.FromRgb(0xF9, 0xB2, 0xC7)
            };

            var brushes = new Brush[colors.Length];

            for (int i = 0; i < colors.Length; i++)
            {
                var brush = new SolidColorBrush(colors[i]) { Opacity = 0.96 };
                brush.Freeze();
                brushes[i] = brush;
            }

            return brushes;
        }
    }
}