using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MyLittleDesktopCat.Models;
using MyLittleDesktopCat.Services;
using MyLittleDesktopCat.UI;
using MyLittleDesktopCat.Windows;

namespace MyLittleDesktopCat
{
    public partial class App : Application
    {
        private Mutex? _singleInstanceMutex;
        private SettingsService? _settingsService;
        private CatSettings? _settings;
        private CatOverlayWindow? _overlay;
        private TrayService? _tray;
        private SettingsWindow? _settingsWindow;
        private List<(string Key, string DisplayName)> _availableCoats = new();

        protected override void OnStartup(StartupEventArgs e)
        {
            // CRITICAL for laptops: WPF transparent layered windows using DirectX hardware rendering
            // can throw UCEERR_RENDERTHREADFAILURE on lid-close / GPU power transitions and exit silently.
            // SoftwareOnly rendering prevents D3D device-lost crashes with negligible CPU for pixel art.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            HookGlobalExceptionHandlers();
            LifecycleLogger.Info($"Starting My Little Desktop Cat v5.2 (args='{string.Join(" ", e.Args)}', exe='{StartupService.GetCurrentExePath()}').");

            base.OnStartup(e);

            _singleInstanceMutex = new Mutex(true, "Global\\MyLittleDesktopCat_SingleInstance_v1", out bool isFirstInstance);
            if (!isFirstInstance)
            {
                LifecycleLogger.Info("Another instance is already running; exiting cleanly.");
                MessageBox.Show(
                    "My Little Desktop Cat is already running! Check your system tray near the clock.",
                    "My Little Desktop Cat",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }

            NativeMethods.TryRegisterApplicationRestart();

            // Auto-repair stale Windows Startup registry entries pointing to an older/moved folder.
            StartupService.EnsureCurrentPathIfEnabled();

            _settingsService = new SettingsService();
            _settings = _settingsService.Load();
            _settings.StartWithWindows = StartupService.IsEnabled();

            _availableCoats = SpritePack.DiscoverAvailablePacks();
            if (_availableCoats.Count == 0)
            {
                LifecycleLogger.Warn("No sprite packs discovered in Assets\\Sprites.");
                MessageBox.Show(
                    "Could not find cat spritesheet.png files in Assets\\Sprites.",
                    "My Little Desktop Cat",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown();
                return;
            }

            bool coatExists = _availableCoats.Exists(c => string.Equals(c.Key, _settings.CoatKey, StringComparison.OrdinalIgnoreCase));
            if (!coatExists) _settings.CoatKey = _availableCoats[0].Key;

            _overlay = new CatOverlayWindow(_settings);
            _tray = new TrayService(_availableCoats, _settings.CoatKey, _settings.Scale);

            _tray.CallCatRequested += () => _overlay.CallCatToCenter();
            _tray.SayHiRequested += () => _overlay.TriggerSayHi();
            _tray.LaserToyRequested += () => _overlay.TriggerLaserToy();
            _tray.BringGiftRequested += () => _overlay.TriggerBringGift();
            _tray.PetCatRequested += () => _overlay.Brain.TriggerPetted();
            _tray.FeedTreatRequested += () => _overlay.TriggerFeedTreat();
            _tray.DropParachuteRequested += () => _overlay.TriggerParachuteDrop();
            _tray.PlayWithIconRequested += () => _overlay.TriggerPlayWithIcon();
            _tray.ToggleSleepRequested += () => _overlay.ToggleSleep();
            _tray.TogglePauseRequested += () => _overlay.TogglePause();
            _tray.ToggleClickThroughRequested += () =>
            {
                _settings.ClickThrough = !_settings.ClickThrough;
                _overlay.ApplySettingsLive();
                SaveSettings();
            };
            _tray.ToggleStartupRequested += () =>
            {
                _settings.StartWithWindows = !_settings.StartWithWindows;
                StartupService.SetEnabled(_settings.StartWithWindows);
                SyncTray();
                SaveSettings();
            };
            _tray.CoatSelected += coatKey =>
            {
                _overlay.SwitchCoat(coatKey);
                SaveSettings();
            };
            _tray.SizeSelected += scale =>
            {
                _settings.Scale = scale;
                _overlay.ApplySettingsLive();
                SaveSettings();
            };
            _tray.OpenSettingsRequested += OpenSettingsWindow;
            _tray.ExitRequested += ExitApp;

            _overlay.StateChangedForTray += SyncTray;
            _overlay.ExplorerRestarted += () => _tray.ReassertTrayIcon();
            _overlay.SettingsRequested += OpenSettingsWindow;
            _overlay.ExitRequested += ExitApp;

            SyncTray();
            _overlay.Show();
            LifecycleLogger.Info($"Overlay shown (coat={_settings.CoatKey}, scale={_settings.Scale}, startup={_settings.StartWithWindows}).");
        }

        private void HookGlobalExceptionHandlers()
        {
            DispatcherUnhandledException += (_, args) =>
            {
                LifecycleLogger.Error("DispatcherUnhandledException (recovered)", args.Exception);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                    LifecycleLogger.Error($"AppDomain.UnhandledException (terminating={args.IsTerminating})", ex);
                else
                    LifecycleLogger.Warn($"AppDomain non-Exception object: {args.ExceptionObject}");
            };

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                LifecycleLogger.Error("TaskScheduler.UnobservedTaskException", args.Exception);
                args.SetObserved();
            };
        }

        private void SyncTray()
        {
            if (_tray == null || _overlay == null || _settings == null) return;
            bool sleeping = _overlay.Brain.State is PetState.Sleeping or PetState.SleepCurl;
            _tray.SyncState(_overlay.Brain.IsPaused, sleeping, _settings.ClickThrough, _settings.StartWithWindows, _settings.CoatKey, _settings.Scale);
        }

        private void OpenSettingsWindow()
        {
            if (_settings == null || _overlay == null) return;
            if (_settingsWindow != null && _settingsWindow.IsLoaded) { _settingsWindow.Activate(); return; }

            _settingsWindow = new SettingsWindow(_settings, _overlay, _availableCoats, SaveSettings);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        private void SaveSettings()
        {
            if (_settingsService == null || _settings == null || _overlay == null) return;
            _overlay.SaveSnapshotToSettings();
            _settingsService.Save(_settings);
        }

        private void ExitApp()
        {
            LifecycleLogger.Info("Exit requested by user.");
            SaveSettings();
            _settingsWindow?.Close();
            _overlay?.Close();
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            LifecycleLogger.Info($"Application exiting (code={e.ApplicationExitCode}).");
            SaveSettings();
            _tray?.Dispose();
            if (_singleInstanceMutex != null)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                _singleInstanceMutex.Dispose();
            }
            base.OnExit(e);
        }
    }
}
