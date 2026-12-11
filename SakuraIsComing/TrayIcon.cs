using System;
using System.Drawing;
using System.Windows.Forms;

namespace SakuraIsComing
{
    internal sealed class TrayIcon : IDisposable
    {
        private readonly NotifyIcon _notify;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _densityParent;
        private readonly ToolStripMenuItem[] _densityItems;
        private readonly ToolStripMenuItem _treeItem;
        private readonly ToolStripMenuItem _styleItem;

        private MainWindow? _window;

        public TrayIcon()
        {
            _pauseItem = new ToolStripMenuItem("暂停飘落");
            _pauseItem.Click += (s, e) =>
            {
                if (_window == null) return;
                _window.Settings.Paused = !_window.Settings.Paused;
                _window.Settings.Save();
                RefreshLabels();
            };

            _densityParent = new ToolStripMenuItem("花瓣密度");
            _densityItems = new ToolStripMenuItem[3];

            string[] labels = { "少", "中", "多" };

            for (int i = 0; i < labels.Length; i++)
            {
                int value = i + 1;
                var item = new ToolStripMenuItem(labels[i]) { Tag = value };
                item.Click += (s, e) =>
                {
                    if (_window == null) return;
                    _window.Settings.Density = value;
                    _window.ApplySettings();
                    RefreshLabels();
                };

                _densityItems[i] = item;
                _densityParent.DropDownItems.Add(item);
            }

            var clearItem = new ToolStripMenuItem("清空花瓣");
            clearItem.Click += (s, e) => _window?.ClearAll();

            _treeItem = new ToolStripMenuItem("显示樱花树");
            _treeItem.Click += (s, e) =>
            {
                if (_window == null) return;
                _window.Settings.ShowTree = !_window.Settings.ShowTree;
                _window.ApplySettings();
                RefreshLabels();
            };

            _styleItem = new ToolStripMenuItem("写实花瓣");
            _styleItem.Click += (s, e) =>
            {
                if (_window == null) return;
                _window.Settings.RealisticPetals = !_window.Settings.RealisticPetals;
                _window.ApplySettings();
                RefreshLabels();
            };

            var quitItem = new ToolStripMenuItem("退出");
            quitItem.Click += (s, e) =>
            {
                _window?.Settings.Save();
                System.Windows.Application.Current?.Shutdown();
            };

            var menu = new ContextMenuStrip();
            menu.Items.Add(_pauseItem);
            menu.Items.Add(_densityParent);
            menu.Items.Add(_treeItem);
            menu.Items.Add(_styleItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(clearItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(quitItem);

            _notify = new NotifyIcon
            {
                Icon = CreateIcon(),
                Visible = true,
                Text = "Sakura Is Coming",
                ContextMenuStrip = menu
            };
        }

        public void Attach(MainWindow window)
        {
            _window = window;
            RefreshLabels();
        }

        public void RefreshLabels()
        {
            if (_window == null) return;

            _pauseItem.Text = _window.Settings.Paused ? "继续飘落" : "暂停飘落";
            _treeItem.Checked = _window.Settings.ShowTree;
            _styleItem.Checked = _window.Settings.RealisticPetals;

            for (int i = 0; i < _densityItems.Length; i++)
            {
                _densityItems[i].Checked = _window.Settings.Density == i + 1;
            }
        }

        private static Icon CreateIcon()
        {
            using var bitmap = new Bitmap(32, 32);

            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                using var petal = new SolidBrush(System.Drawing.Color.FromArgb(255, 244, 143, 177));
                using var core = new SolidBrush(System.Drawing.Color.FromArgb(235, 255, 255, 255));

                g.FillEllipse(petal, 2, 3, 26, 22);
                g.FillEllipse(core, 10, 8, 12, 10);
            }

            return Icon.FromHandle(bitmap.GetHicon());
        }

        public void Dispose()
        {
            _notify.Visible = false;
            _notify.Dispose();
        }
    }
}