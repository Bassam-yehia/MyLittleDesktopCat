using System;
using System.Collections.Generic;
using System.IO;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using WpfApp = System.Windows.Application;

namespace MyLittleDesktopCat.Windows
{
    public sealed class TrayService : IDisposable
    {
        private readonly WinForms.NotifyIcon _notifyIcon;
        private readonly WinForms.ToolStripMenuItem _pauseItem;
        private readonly WinForms.ToolStripMenuItem _sleepItem;
        private readonly WinForms.ToolStripMenuItem _clickThroughItem;
        private readonly WinForms.ToolStripMenuItem _startupItem;
        private readonly WinForms.ToolStripMenuItem _coatMenu;
        private readonly WinForms.ToolStripMenuItem _sizeMenu;
        private bool _disposed;

        public event Action? CallCatRequested;
        public event Action? SayHiRequested;
        public event Action? LaserToyRequested;
        public event Action? BringGiftRequested;
        public event Action? PetCatRequested;
        public event Action? FeedTreatRequested;
        public event Action? DropParachuteRequested;
        public event Action? PlayWithIconRequested;
        public event Action? ToggleSleepRequested;
        public event Action? TogglePauseRequested;
        public event Action? ToggleClickThroughRequested;
        public event Action? ToggleStartupRequested;
        public event Action<string>? CoatSelected;
        public event Action<int>? SizeSelected;
        public event Action? OpenSettingsRequested;
        public event Action? ExitRequested;

        public TrayService(List<(string Key, string DisplayName)> coats, string currentCoat, int currentScale)
        {
            _notifyIcon = new WinForms.NotifyIcon
            {
                Text = "My Little Desktop Cat",
                Visible = true
            };

            string icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "cat.ico");
            _notifyIcon.Icon = File.Exists(icoPath)
                ? new Drawing.Icon(icoPath)
                : Drawing.SystemIcons.Application;

            var menu = new WinForms.ContextMenuStrip();

            var callItem = new WinForms.ToolStripMenuItem("Call Cat to Center");
            callItem.Click += (_, _) => InvokeUi(() => CallCatRequested?.Invoke());
            menu.Items.Add(callItem);

            var sayHiItem = new WinForms.ToolStripMenuItem("Call Over / Say Hi");
            sayHiItem.Click += (_, _) => InvokeUi(() => SayHiRequested?.Invoke());
            menu.Items.Add(sayHiItem);

            var laserItem = new WinForms.ToolStripMenuItem("Play Laser Toy (18s)");
            laserItem.Click += (_, _) => InvokeUi(() => LaserToyRequested?.Invoke());
            menu.Items.Add(laserItem);

            var giftItem = new WinForms.ToolStripMenuItem("Bring Tiny Gift");
            giftItem.Click += (_, _) => InvokeUi(() => BringGiftRequested?.Invoke());
            menu.Items.Add(giftItem);

            var petItem = new WinForms.ToolStripMenuItem("Pet Cat");
            petItem.Click += (_, _) => InvokeUi(() => PetCatRequested?.Invoke());
            menu.Items.Add(petItem);

            var treatItem = new WinForms.ToolStripMenuItem("Give Fish Treat");
            treatItem.Click += (_, _) => InvokeUi(() => FeedTreatRequested?.Invoke());
            menu.Items.Add(treatItem);

            var parachuteItem = new WinForms.ToolStripMenuItem("Drop with Parachute");
            parachuteItem.Click += (_, _) => InvokeUi(() => DropParachuteRequested?.Invoke());
            menu.Items.Add(parachuteItem);

            var iconPlayItem = new WinForms.ToolStripMenuItem("Play with Desktop Icon");
            iconPlayItem.Click += (_, _) => InvokeUi(() => PlayWithIconRequested?.Invoke());
            menu.Items.Add(iconPlayItem);

            _sleepItem = new WinForms.ToolStripMenuItem("Put to Sleep");
            _sleepItem.Click += (_, _) => InvokeUi(() => ToggleSleepRequested?.Invoke());
            menu.Items.Add(_sleepItem);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            _coatMenu = new WinForms.ToolStripMenuItem("Switch Cat Coat");
            foreach (var (key, displayName) in coats)
            {
                string capturedKey = key;
                var item = new WinForms.ToolStripMenuItem(displayName)
                {
                    Tag = capturedKey,
                    Checked = string.Equals(capturedKey, currentCoat, StringComparison.OrdinalIgnoreCase)
                };
                item.Click += (_, _) => InvokeUi(() => CoatSelected?.Invoke(capturedKey));
                _coatMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(_coatMenu);

            _sizeMenu = new WinForms.ToolStripMenuItem("Cat Size");
            var sizePresets = new (int Scale, string Label)[]
            {
                (1, "Mini (48 px)"),
                (2, "Small (72 px)"),
                (3, "Cozy (96 px) - Default"),
                (4, "Medium (120 px)"),
                (5, "Big (144 px)")
            };
            foreach (var (sc, label) in sizePresets)
            {
                int capturedScale = sc;
                var item = new WinForms.ToolStripMenuItem(label)
                {
                    Tag = capturedScale,
                    Checked = capturedScale == currentScale
                };
                item.Click += (_, _) => InvokeUi(() => SizeSelected?.Invoke(capturedScale));
                _sizeMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(_sizeMenu);

            _pauseItem = new WinForms.ToolStripMenuItem("Pause Cat");
            _pauseItem.Click += (_, _) => InvokeUi(() => TogglePauseRequested?.Invoke());
            menu.Items.Add(_pauseItem);

            _clickThroughItem = new WinForms.ToolStripMenuItem("Click-Through Mode");
            _clickThroughItem.Click += (_, _) => InvokeUi(() => ToggleClickThroughRequested?.Invoke());
            menu.Items.Add(_clickThroughItem);

            _startupItem = new WinForms.ToolStripMenuItem("Start with Windows");
            _startupItem.Click += (_, _) => InvokeUi(() => ToggleStartupRequested?.Invoke());
            menu.Items.Add(_startupItem);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            var settingsItem = new WinForms.ToolStripMenuItem("Settings...");
            settingsItem.Click += (_, _) => InvokeUi(() => OpenSettingsRequested?.Invoke());
            menu.Items.Add(settingsItem);

            var exitItem = new WinForms.ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => InvokeUi(() => ExitRequested?.Invoke());
            menu.Items.Add(exitItem);

            _notifyIcon.ContextMenuStrip = menu;
            _notifyIcon.DoubleClick += (_, _) => InvokeUi(() => CallCatRequested?.Invoke());
        }

        public void ReassertTrayIcon()
        {
            if (_disposed) return;
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Visible = true;
            }
            catch { }
        }

        public void SyncState(bool isPaused, bool isSleeping, bool clickThrough, bool startWithWindows, string currentCoat, int currentScale)
        {
            _pauseItem.Text = isPaused ? "Resume Cat" : "Pause Cat";
            _sleepItem.Text = isSleeping ? "Wake Up (Stretch!)" : "Put to Sleep";
            _clickThroughItem.Checked = clickThrough;
            _startupItem.Checked = startWithWindows;

            foreach (WinForms.ToolStripItem item in _coatMenu.DropDownItems)
            {
                if (item is WinForms.ToolStripMenuItem mi && mi.Tag is string key)
                    mi.Checked = string.Equals(key, currentCoat, StringComparison.OrdinalIgnoreCase);
            }

            foreach (WinForms.ToolStripItem item in _sizeMenu.DropDownItems)
            {
                if (item is WinForms.ToolStripMenuItem mi && mi.Tag is int sc)
                    mi.Checked = sc == currentScale;
            }
        }

        private static void InvokeUi(Action action) => WpfApp.Current?.Dispatcher.BeginInvoke(action);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
    }
}
