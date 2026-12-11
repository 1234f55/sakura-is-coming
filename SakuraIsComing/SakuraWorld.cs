using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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
        public double Angle;
        public double Spin;
        public int Layer;
        public int ColorIdx;
        public bool FromTree;
        public TranslateTransform Transform = new TranslateTransform();
        public RotateTransform Rotate = new RotateTransform();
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

        private double _windTime;
        private int _windDir = 1;

        private static readonly bool Dbg = Environment.GetEnvironmentVariable("SAKURA_DEBUG") == "1";
        private readonly StringBuilder _dbgSb = new StringBuilder();
        private int _dbgFrame;

        public double Width { get; private set; } = 1920;
        public double Height { get; private set; } = 1080;
        public int TargetCount { get; set; } = 500;
        public bool ShowTree { get; set; } = true;
        public bool RealisticPetals { get; set; }
        public double GroundY { get; private set; } = 1080;

        private static readonly Color[] Palette =
        {
            Color.FromRgb(0xFF, 0xD3, 0xDE),
            Color.FromRgb(0xFF, 0xB8, 0xC6),
            Color.FromRgb(0xFA, 0xC6, 0xD6),
            Color.FromRgb(0xFF, 0xE8, 0xEF),
            Color.FromRgb(0xF5, 0xA5, 0xB9)
        };

        // 简约款：纯色矢量花瓣，按景深分四档大小
        private static readonly double[] VectorLayerSize = { 5.2, 7.6, 10.2, 13.4 };
        private readonly Drawing[][] _vectorArt;

        // 写实款：assets/petal.png，按层预缩放
        private static readonly double[] LayerSize = { 9, 13, 18, 24 };
        private static readonly double[] LayerAlpha = { 0.62, 0.78, 0.90, 1.0 };
        private static readonly double[] LayerWeight = { 0.34, 0.30, 0.22, 0.14 };

        private readonly Drawing[] _petalArt = Array.Empty<Drawing>();
        private readonly Drawing? _treeArt;
        private Size _treeArtSize = new Size(612, 720);
        private Rect _treeRect;
        private Rect _treeCrown;
        private readonly Brush[] _pileBrushes;

        private double _tremor;

        public SakuraWorld()
        {
            _petalArt = LoadPetalArt();
            _vectorArt = BuildVectorArt();
            _treeArt = LoadTreeArt();
            _pileBrushes = BuildPileBrushes();
        }

        private static Drawing[][] BuildVectorArt()
        {
            var result = new Drawing[VectorLayerSize.Length][];

            for (int l = 0; l < VectorLayerSize.Length; l++)
            {
                result[l] = new Drawing[Palette.Length];

                for (int c = 0; c < Palette.Length; c++)
                {
                    double w = VectorLayerSize[l];
                    double h = w * 1.35;

                    var geometry = BuildPetalGeometry(w, h);
                    var brush = new SolidColorBrush(Palette[c]);
                    brush.Freeze();

                    var group = new DrawingGroup();
                    group.Children.Add(new GeometryDrawing(brush, null, geometry));
                    group.Freeze();

                    result[l][c] = group;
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

            UpdatePetals(dt, wind, mouse);
            UpdateSparks(dt);
            UpdateFalling(dt);

            if (wind > 0.01) BlowPiles(dt, wind);
            else if (mouse.Speed > 35) GatherPile(dt, mouse);

            Avalanche();
        }

        private void UpdatePetals(double dt, double wind, MouseState mouse)
        {
            for (int i = 0; i < _petals.Count; i++)
            {
                var p = _petals[i];

                p.Phase += p.PhaseSpeed * dt;
                double swaySpeed = Math.Cos(p.Phase) * p.Sway;

                p.X += (p.VX + swaySpeed) * dt;
                p.Y += p.VY * dt;
                p.Angle += p.Spin * dt;
                p.VX *= 1 - Math.Min(0.9, 1.8 * dt);
                p.VY += (p.FromTree ? 34 : 0) * dt;

                // 鼠标靠近时花瓣被轻轻推开、慢慢打旋，像被手拨了一下，不会弹飞
                if (!mouse.Outside)
                {
                    double dx = p.X - mouse.X;
                    double dy = p.Y - mouse.Y;
                    double d2 = dx * dx + dy * dy;
                    const double radius = 64;

                    if (d2 < radius * radius)
                    {
                        double d = Math.Sqrt(d2) + 0.001;
                        double f = 1 - d / radius;

                        p.VX += dx / d * f * f * 460 * dt;
                        p.VY += dy / d * f * f * 120 * dt;
                        p.Spin += (dx >= 0 ? 1 : -1) * f * 90 * dt;

                        if (p.VX > 170) p.VX = 170;
                        if (p.VX < -170) p.VX = -170;
                        if (p.VY < -140) p.VY = -140;
                    }
                }

                if (wind > 0.01)
                {
                    p.X += _windDir * 1050 * wind * dt;
                    p.Y -= 70 * wind * dt;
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

                    // 堆得越高加得越慢：矮的时候一朵一朵攒，高了就慢慢往上顶
                    double current = surf.Heights[bin];
                    double room = Math.Max(0, 1 - current / Surface.MaxHeight);
                    double amount = 1.1 * (0.18 + 0.82 * Math.Pow(room, 1.4));

                    surf.Heights[bin] = Math.Min(Surface.MaxHeight, current + amount);
                    Spread(surf, bin, 0.35 * (0.4 + 0.6 * room));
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
                Layer = layer
            });
        }

        /// <summary>双击时从鼠标位置炸出一颗心形的花瓣。</summary>
        public void HeartBurst(double cx, double cy)
        {
            const int count = 30;

            for (int i = 0; i < count; i++)
            {
                if (_sparks.Count >= MaxSparks) break;

                double t = i / (double)count * Math.PI * 2;

                // 经典心形参数方程
                double hx = 16 * Math.Pow(Math.Sin(t), 3);
                double hy = -(13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t));

                _sparks.Add(new Spark
                {
                    X = cx,
                    Y = cy,
                    VX = hx * 11,
                    VY = hy * 11,
                    Angle = _rng.NextDouble() * 360,
                    Spin = (_rng.NextDouble() - 0.5) * 220,
                    Life = 1.5 + _rng.NextDouble() * 1.0,
                    Layer = _rng.Next(1, 3)
                });
            }
        }

        /// <summary>敲键盘时轻轻一下：附近的一小撮花瓣被震得一颤。</summary>
        public void KeyPulse()
        {
            if (_petals.Count == 0) return;

            for (int k = 0; k < 14; k++)
            {
                var p = _petals[_rng.Next(_petals.Count)];
                p.VY -= 10 + _rng.NextDouble() * 20;
                p.VX += (_rng.NextDouble() - 0.5) * 26;
                p.Spin += (_rng.NextDouble() - 0.5) * 40;
            }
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

        private Petal CreatePetal(bool scatter)
        {
            int layer = PickLayer();
            var p = new Petal
            {
                Layer = layer,
                ColorIdx = _rng.Next(Palette.Length),
                Phase = _rng.NextDouble() * Math.PI * 2,
                PhaseSpeed = 0.7 + _rng.NextDouble() * 1.1,
                Sway = 5 + layer * 5,
                VY = 48 + layer * 26 + _rng.NextDouble() * 32,
                VX = (_rng.NextDouble() - 0.5) * 6,
                Angle = (_rng.NextDouble() - 0.5) * 56,
                Spin = (_rng.NextDouble() - 0.5) * 52
            };

            SpawnPosition(p, scatter);
            return p;
        }

        private void Respawn(Petal p, bool scatter)
        {
            p.Phase = _rng.NextDouble() * Math.PI * 2;
            SpawnPosition(p, scatter);
        }

        /// <summary>花瓣从哪里出生：多半从樱花树上飘下来，其余从屏幕上方落下。</summary>
        private void SpawnPosition(Petal p, bool scatter)
        {
            p.FromTree = false;

            if (scatter)
            {
                p.X = _rng.NextDouble() * Width;
                p.Y = _rng.NextDouble() * Height;
                return;
            }

            if (ShowTree && !_treeCrown.IsEmpty && _rng.NextDouble() < 0.28)
            {
                p.FromTree = true;
                p.X = _treeCrown.Left + _rng.NextDouble() * _treeCrown.Width;
                p.Y = _treeCrown.Top + _rng.NextDouble() * _treeCrown.Height;

                // 从树冠飘出来时几乎垂直往下，只带一点点偏移
                p.VX += _rng.NextDouble() * 16;
                p.VY = 30 + _rng.NextDouble() * 30;
                return;
            }

            p.X = _rng.NextDouble() * Width;
            p.Y = -20 - _rng.NextDouble() * 200;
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
            // 遮挡用：所有看得见的窗口，包括全屏窗口——它虽然不接花瓣，但会挡住别人的花堆
            var blockers = new List<Bounds>();
            int z = 0;

            if (Dbg) _dbgSb.Clear();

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

                // 被 DWM 藏起来的窗口（UWP 退到后台、虚拟桌面切换）肉眼看不见，
                // 但它仍有坐标，花堆上去就成了半空中一条莫名其妙的花带
                int cloaked = 0;
                NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int));
                if (cloaked != 0) return true;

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

                blockers.Add(new Bounds
                {
                    Left = left,
                    Right = right,
                    Top = top,
                    Bottom = bottom,
                    Z = thisZ
                });

                // 铺满整块屏幕的窗口（最大化、全屏视频、游戏）不接花瓣：
                // 花瓣堆在屏幕最上沿会直接压住画面，很难看，让它们落到底部去
                bool fullscreen = right - left > Width * 0.92 && bottom - top > Height * 0.92;

                if (Dbg)
                {
                    _dbgSb.AppendLine($"{cls} [{hwnd}] {left:F0},{top:F0}-{right:F0},{bottom:F0} {(fullscreen ? "SKIP-FULL" : "KEEP")}");
                }

                if (fullscreen) return true;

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

            GroundY = groundY;
            UpdateTreeRect();
            ApplyOcclusion(blockers);

            if (Dbg && (++_dbgFrame % 3 == 0))
            {
                _dbgSb.AppendLine($"--- surfaces W={Width:F0} H={Height:F0} dpi={dpiScale:F2} ---");
                foreach (var s in _surfaces)
                {
                    _dbgSb.AppendLine($"  surf {s.Hwnd} L={s.Left:F0} R={s.Right:F0} Y={s.Y:F0} max={s.Max():F1} vis={s.Visible.Count(v => v)}/{s.Bins}");
                }
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "sakura_dbg.txt"), _dbgSb.ToString()); }
                catch { }
            }
        }

        /// <summary>按前后次序算一遍：谁被前面的大窗口压住了。</summary>
        private void ApplyOcclusion(List<Bounds> windows)
        {
            foreach (var surf in _surfaces)
            {
                if (surf.Bins == 0) continue;

                // 地面（任务栏顶那条线）永远画在最下面，不会被任何窗口挡住
                if (surf.Hwnd == IntPtr.Zero)
                {
                    for (int i = 0; i < surf.Bins; i++) surf.Visible[i] = true;
                    continue;
                }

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
                        if (surf.Y < win.Top || surf.Y >= win.Bottom) continue;

                        covered = true;
                        break;
                    }

                    surf.Visible[i] = !covered;

                    // 被挡住的地方，花堆就地抹掉，免得露出来时凭空出现
                    if (covered && surf.Heights[i] > 0) surf.Heights[i] *= 0.82;
                }
            }
        }

        /// <summary>把樱花树摆在左下角，树冠就是花瓣的出生地。</summary>
        private void UpdateTreeRect()
        {
            if (_treeArt == null || !ShowTree)
            {
                _treeRect = Rect.Empty;
                _treeCrown = Rect.Empty;
                return;
            }

            double h = Height * 0.40;
            double w = h * _treeArtSize.Width / _treeArtSize.Height;
            double bottom = Math.Min(GroundY + 8, Height + 40);

            _treeRect = new Rect(-w * 0.10, bottom - h, w, h);
            _treeCrown = new Rect(
                _treeRect.Left + w * 0.16,
                _treeRect.Top + h * 0.04,
                w * 0.72,
                h * 0.48);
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
            // 樱花树在最底下，花瓣和花堆都盖在它上面
            if (ShowTree && _treeArt != null && _treeRect.Width > 1)
            {
                dc.PushTransform(new TranslateTransform(_treeRect.X, _treeRect.Y));
                dc.PushTransform(new ScaleTransform(_treeRect.Width / _treeArtSize.Width, _treeRect.Height / _treeArtSize.Height));
                dc.DrawDrawing(_treeArt);
                dc.Pop();
                dc.Pop();
            }

            // 后面的窗口先画，前面的盖上去
            var ordered = _surfaces.OrderByDescending(x => x.Z).ToList();
            for (int s = 0; s < ordered.Count; s++) RenderPile(dc, ordered[s]);

            for (int i = 0; i < _falling.Count; i++) RenderFalling(dc, _falling[i]);

            // 按景深分层画，每层只用设一次透明度
            for (int layer = 0; layer < _petalArt.Length; layer++)
            {
                dc.PushOpacity(LayerAlpha[layer]);

                for (int i = 0; i < _petals.Count; i++)
                {
                    var p = _petals[i];
                    if (p.Layer != layer) continue;

                    Drawing art = RealisticPetals ? _petalArt[layer] : _vectorArt[layer][p.ColorIdx];

                    p.Rotate.Angle = p.Angle;

                    TranslateTransform transform = p.Transform;
                    transform.X = p.X;
                    transform.Y = p.Y;

                    dc.PushTransform(p.Rotate);
                    dc.PushTransform(transform);
                    dc.DrawDrawing(art);
                    dc.Pop();
                    dc.Pop();
                }

                dc.Pop();
            }

            for (int i = 0; i < _sparks.Count; i++) RenderSpark(dc, _sparks[i]);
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
            Drawing sprite = RealisticPetals
                ? _petalArt[Math.Min(s.Layer, _petalArt.Length - 1)]
                : _vectorArt[Math.Min(s.Layer, _vectorArt.Length - 1)][_rng.Next(Palette.Length)];

            dc.PushTransform(new TranslateTransform(s.X, s.Y));
            dc.PushTransform(new RotateTransform(s.Angle));
            dc.DrawDrawing(sprite);
            dc.Pop();
            dc.Pop();
        }

        private static Drawing[] LoadPetalArt()
        {
            var result = new Drawing[LayerSize.Length];
            var source = LoadImage("pack://application:,,,/assets/petal.png");

            for (int l = 0; l < LayerSize.Length; l++)
            {
                double w = LayerSize[l];
                double h = w * source.PixelHeight / source.PixelWidth;

                var group = new DrawingGroup();
                group.Children.Add(new ImageDrawing(source, new Rect(-w / 2, -h / 2, w, h)));
                group.Freeze();

                result[l] = group;
            }

            return result;
        }

        private Drawing? LoadTreeArt()
        {
            var source = LoadImage("pack://application:,,,/assets/sakura_tree.png");
            _treeArtSize = new Size(source.PixelWidth, source.PixelHeight);

            var group = new DrawingGroup();
            group.Children.Add(new ImageDrawing(source, new Rect(0, 0, source.PixelWidth, source.PixelHeight)));
            group.Freeze();

            return group;
        }

        private static BitmapSource LoadImage(string uri)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(uri, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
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