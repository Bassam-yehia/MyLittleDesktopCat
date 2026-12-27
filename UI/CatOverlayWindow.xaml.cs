using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MyLittleDesktopCat.Core;
using MyLittleDesktopCat.Models;
using MyLittleDesktopCat.Services;
using MyLittleDesktopCat.Windows;

namespace MyLittleDesktopCat.UI
{
    public partial class CatOverlayWindow : Window
    {
        private readonly CatSettings _settings;
        private readonly ScreenTopologyService _topology = new();
        private readonly DesktopIconService _desktopIcons = new();
        private readonly PowerLifecycleService _power = new();
        private SpritePack _currentPack;
        private readonly SpriteAnimator _animator;
        private readonly PetBrain _brain;
        private readonly DispatcherTimer _timer;
        private readonly DispatcherTimer _recoveryTimer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly WorldSnapshot _worldReusable = new();

        private IntPtr _hwnd = IntPtr.Zero;
        private double _dpiScale = 1.0;
        private double _catPhysSize = 96.0;
        private double _lastTickSec;
        private int _lastPhysX = int.MinValue;
        private int _lastPhysY = int.MinValue;
        private TickRateMode _currentTickMode = TickRateMode.Active60Fps;
        private bool _tempTaskbarPassThrough;
        private bool _effectiveClickThrough;
        private int _recoveryStage;
        private string _recoveryReason = string.Empty;

        private DateTime _lastWorldScanUtc = DateTime.MinValue;
        private DateTime _lastFullscreenCheckUtc = DateTime.MinValue;
        private DateTime _lastWatchdogUtc = DateTime.MinValue;
        private bool _hiddenForFullscreen;
        private List<Rect> _cachedWindowLedges = new();
        private List<Rect> _cachedCoveringWindows = new();
        private Rect? _cachedForegroundLedge;

        // Native physical pixel cursor tracking (immune to mixed-DPI monitor crossings)
        private Point _prevCursorPhys;
        private bool _hasPrevCursor;
        private double _petStrokeDistance;
        private DateTime _petStrokeWindowStart = DateTime.UtcNow;

        private bool _pointerPressed;
        private bool _isDragging;
        private Point _pressScreenPhys;
        private Point _lastDragPhys;
        private double _dragVelocityX;

        public PetBrain Brain => _brain;
        public SpritePack CurrentSpritePack => _currentPack;
        public event Action? StateChangedForTray;
        public event Action? ExplorerRestarted;
        public event Action? SettingsRequested;
        public event Action? ExitRequested;
        public event Action<SpritePack>? CoatChanged;

        public CatOverlayWindow(CatSettings settings)
        {
            InitializeComponent();
            _settings = settings;

            _currentPack = SpritePack.Load(_settings.CoatKey);
            _settings.CoatKey = _currentPack.Key;
            _animator = new SpriteAnimator(_currentPack);
            _brain = new PetBrain(_animator, _settings);

            ApplyScale();
            CatImage.Source = _animator.GetFrame(_brain.FacingRight);

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closed += OnClosed;
            DpiChanged += OnWindowDpiChanged;

            _timer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            _timer.Tick += OnTick;

            _recoveryTimer = new DispatcherTimer(DispatcherPriority.Normal);
            _recoveryTimer.Tick += OnRecoveryTimerTick;
        }

        private void OnWindowDpiChanged(object sender, DpiChangedEventArgs e)
        {
            double oldPhysSize = _catPhysSize;
            _dpiScale = e.NewDpi.DpiScaleX > 0 ? e.NewDpi.DpiScaleX : 1.0;
            _catPhysSize = Math.Round(_settings.GetDisplaySizeDips() * _dpiScale);

            if (_brain.State is not (PetState.PickedUp or PetState.Jump or PetState.Falling
                or PetState.ParachuteOpen or PetState.ParachuteGlide or PetState.StartleHop))
            {
                _brain.Y += (oldPhysSize - _catPhysSize);
            }

            _lastPhysX = int.MinValue;
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () => MoveWindowNative(_brain.X, _brain.Y));
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyExtendedWindowStyles(force: true);

            var dpi = VisualTreeHelper.GetDpi(this);
            _dpiScale = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            _catPhysSize = Math.Round(_settings.GetDisplaySizeDips() * _dpiScale);

            _power.SystemSleeping += () =>
            {
                _brain.TriggerSystemSleep();
                UpdateTimerCadence();
                StateChangedForTray?.Invoke();
            };
            _power.SystemWokeUp += () =>
            {
                _brain.TriggerSystemWake();
                ScheduleWakeRecovery("SystemWokeUp");
                UpdateTimerCadence();
                StateChangedForTray?.Invoke();
            };
            _power.DisplayOrDwmChanged += () =>
            {
                ScheduleWakeRecovery("DisplayOrDwmChanged");
            };
            _power.ExplorerRestarted += () =>
            {
                ExplorerRestarted?.Invoke();
                ScheduleWakeRecovery("ExplorerRestarted");
            };
            _power.Attach(this);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var (_, primary, _) = _topology.GetCachedWorkAreas();
            double foot = PetBrain.FootOffset(_catPhysSize);

            double startX = _settings.LastX ?? (primary.Right - _catPhysSize - 120);
            double startY = _settings.LastY ?? (primary.Bottom - _catPhysSize + foot);

            if (!_topology.IsPointOnAnyMonitor(startX + _catPhysSize * 0.5, startY + _catPhysSize * 0.5))
            {
                startX = primary.Right - _catPhysSize - 120;
                startY = primary.Bottom - _catPhysSize + foot;
            }

            _brain.X = startX;
            _brain.Y = startY;
            ForceTopmostAndPosition(_brain.X, _brain.Y);

            _lastTickSec = _clock.Elapsed.TotalSeconds;
            UpdateTimerCadence();
            _timer.Start();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _recoveryTimer.Stop();
            _timer.Stop();
            _power.Dispose();
            _topology.Dispose();
            SaveSnapshotToSettings();
        }

        /// <summary>
        /// Runs multi-stage post-wake / post-display-change recovery (immediate, +1.5s, +4.0s)
        /// so the overlay stays alive, topmost, on-screen, and freshly rendered after lid reopen.
        /// </summary>
        public void ScheduleWakeRecovery(string reason)
        {
            _recoveryReason = reason;
            _recoveryStage = 0;
            RecoverWindowState($"{reason}#0");

            _recoveryTimer.Stop();
            _recoveryTimer.Interval = TimeSpan.FromMilliseconds(1500);
            _recoveryTimer.Start();
        }

        private void OnRecoveryTimerTick(object? sender, EventArgs e)
        {
            _recoveryStage++;
            RecoverWindowState($"{_recoveryReason}#{_recoveryStage}");

            if (_recoveryStage == 1)
            {
                _recoveryTimer.Interval = TimeSpan.FromMilliseconds(2500);
            }
            else
            {
                _recoveryTimer.Stop();
            }
        }

        private void RecoverWindowState(string reason)
        {
            try
            {
                _topology.InvalidateCache();
                var (_, primary, _) = _topology.GetCachedWorkAreas();

                var dpi = VisualTreeHelper.GetDpi(this);
                if (dpi.DpiScaleX > 0)
                {
                    _dpiScale = dpi.DpiScaleX;
                    _catPhysSize = Math.Round(_settings.GetDisplaySizeDips() * _dpiScale);
                }

                bool offScreen = !_topology.IsPointOnAnyMonitor(_brain.X + _catPhysSize * 0.5, _brain.Y + _catPhysSize * 0.5);
                if (offScreen)
                {
                    double cx = primary.Left + (primary.Width - _catPhysSize) * 0.5;
                    double cy = primary.Top + Math.Min(120 * _dpiScale, primary.Height * 0.16);
                    _brain.TriggerParachuteDrop(cx, cy);
                    LifecycleLogger.Info($"RecoverWindowState({reason}): rescued off-screen cat to primary ({cx:0},{cy:0}) with parachute!");
                }

                if (WindowState == WindowState.Minimized)
                    WindowState = WindowState.Normal;

                bool hideNow = _settings.AutoHideOnFullscreen && NativeMethods.IsFullscreenAppActive();
                _hiddenForFullscreen = hideNow;
                if (!hideNow)
                {
                    if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;
                    if (!IsVisible) Show();
                    Topmost = true;
                    ApplyExtendedWindowStyles(force: true);
                    ForceTopmostAndPosition(_brain.X, _brain.Y);
                    CatImage.InvalidateVisual();
                }

                _lastPhysX = int.MinValue;
                _lastPhysY = int.MinValue;
                _lastTickSec = _clock.Elapsed.TotalSeconds;
                if (!_timer.IsEnabled) _timer.Start();
                UpdateTimerCadence();

                LifecycleLogger.Info($"RecoverWindowState({reason}): ok (pos={_brain.X:0},{_brain.Y:0}, dpi={_dpiScale:0.00}, hidden={hideNow}).");
            }
            catch (Exception ex)
            {
                LifecycleLogger.Error($"RecoverWindowState({reason})", ex);
            }
        }

        public void SaveSnapshotToSettings()
        {
            _settings.LastX = _brain.X;
            _settings.LastY = _brain.Y;
            _settings.SavedEnergy = _brain.Needs.Energy;
            _settings.SavedAffection = _brain.Needs.Affection;
        }

        public void ApplySettingsLive()
        {
            ApplyScale();
            ApplyExtendedWindowStyles(force: true);
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void SwitchCoat(string coatKey)
        {
            _currentPack = SpritePack.Load(coatKey);
            _settings.CoatKey = _currentPack.Key;
            _animator.SetSpritePack(_currentPack);
            CatImage.Source = _animator.GetFrame(_brain.FacingRight);
            CoatChanged?.Invoke(_currentPack);
            StateChangedForTray?.Invoke();
        }

        public void CallCatToCenter()
        {
            var (_, primary, _) = _topology.GetCachedWorkAreas();
            double cx = primary.Left + (primary.Width - _catPhysSize) * 0.5;
            double cy = primary.Top + primary.Height * 0.35;
            _brain.CallToPosition(cx, cy);
            ForceTopmostAndPosition(_brain.X, _brain.Y);
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void TriggerParachuteDrop()
        {
            Rect area = _topology.GetWorkAreaForPoint(_brain.X + _catPhysSize * 0.5, _brain.Y + _catPhysSize * 0.5);
            double x = Math.Clamp(_brain.X, area.Left + 40 * _dpiScale, Math.Max(area.Left + 40 * _dpiScale, area.Right - _catPhysSize - 40 * _dpiScale));
            double topY = area.Top + 28 * _dpiScale;
            _brain.TriggerParachuteDrop(x, topY);
            ForceTopmostAndPosition(_brain.X, _brain.Y);
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void TriggerPlayWithIcon()
        {
            var (allAreas, _, combined) = _topology.GetCachedWorkAreas();
            Rect activeArea = _topology.GetWorkAreaForPoint(_brain.X + _catPhysSize * 0.5, _brain.Y + _catPhysSize * 0.5);
            var (ledges, covering, fgLedge) = _topology.GetVisibleWindows(_hwnd);
            _cachedWindowLedges = ledges;
            _cachedCoveringWindows = covering;
            _cachedForegroundLedge = fgLedge;

            _worldReusable.ActiveWorkArea = activeArea;
            _worldReusable.CombinedWorkArea = combined;
            _worldReusable.AllWorkAreas = allAreas;
            _worldReusable.WindowLedges = ledges;
            _worldReusable.ForegroundWindowLedge = fgLedge;
            _worldReusable.VisibleDesktopIcons = _desktopIcons.GetVisibleDesktopIcons(covering);
            _worldReusable.CatSize = _catPhysSize;
            _worldReusable.DpiScale = _dpiScale;

            _brain.TriggerPlayWithIcon(_worldReusable);
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void TriggerSayHi()
        {
            RefreshWorldForAction();
            _brain.TriggerSayHi(_worldReusable);
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void TriggerBringGift()
        {
            RefreshWorldForAction();
            _brain.TriggerBringGift(_worldReusable);
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void TriggerLaserToy()
        {
            _brain.TriggerLaserToy();
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        private void RefreshWorldForAction()
        {
            var (allAreas, _, combined) = _topology.GetCachedWorkAreas();
            Rect activeArea = _topology.GetWorkAreaForPoint(_brain.X + _catPhysSize * 0.5, _brain.Y + _catPhysSize * 0.5);
            Point cursorPhys = GetCurrentCursorPhysical();
            bool cursorOnTaskbar = !_topology.IsPointOnAnyMonitor(cursorPhys.X, cursorPhys.Y)
                                   || cursorPhys.Y >= activeArea.Bottom - 2;
            _worldReusable.ActiveWorkArea = activeArea;
            _worldReusable.CombinedWorkArea = combined;
            _worldReusable.AllWorkAreas = allAreas;
            _worldReusable.WindowLedges = _cachedWindowLedges;
            _worldReusable.ForegroundWindowLedge = _cachedForegroundLedge;
            _worldReusable.CursorPosition = cursorPhys;
            _worldReusable.IsCursorOnTaskbar = cursorOnTaskbar;
            _worldReusable.CatSize = _catPhysSize;
            _worldReusable.DpiScale = _dpiScale;
        }

        public void TriggerFeedTreat()
        {
            _brain.TriggerFeedTreat();
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void ToggleSleep()
        {
            if (_brain.State is PetState.Sleeping or PetState.SleepCurl) _brain.WakeUpManually();
            else _brain.PutToSleepManually();
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        public void TogglePause()
        {
            _brain.IsPaused = !_brain.IsPaused;
            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
        }

        private void ApplyScale()
        {
            double dipSize = _settings.GetDisplaySizeDips();
            double oldPhysSize = _catPhysSize;
            Width = dipSize;
            Height = dipSize;
            _catPhysSize = Math.Round(dipSize * _dpiScale);

            if (IsLoaded)
            {
                _brain.Y += (oldPhysSize - _catPhysSize);
                _lastPhysX = int.MinValue;
                ForceTopmostAndPosition(_brain.X, _brain.Y);
            }
        }

        private void ApplyExtendedWindowStyles(bool force = false)
        {
            if (_hwnd == IntPtr.Zero) return;
            bool wantTransparent = _settings.ClickThrough || _tempTaskbarPassThrough;
            if (!force && wantTransparent == _effectiveClickThrough) return;
            _effectiveClickThrough = wantTransparent;

            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            if (wantTransparent) ex |= NativeMethods.WS_EX_TRANSPARENT;
            else ex &= ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex);
        }

        private void ForceTopmostAndPosition(double physXDouble, double physYDouble)
        {
            if (_hwnd == IntPtr.Zero) return;
            int physX = (int)Math.Round(physXDouble);
            int physY = (int)Math.Round(physYDouble);
            int size = Math.Max(16, (int)Math.Round(_catPhysSize));
            _lastPhysX = physX;
            _lastPhysY = physY;

            NativeMethods.SetWindowPos(
                _hwnd,
                NativeMethods.HWND_TOPMOST,
                physX,
                physY,
                size,
                size,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_FRAMECHANGED);
        }

        private void MoveWindowNative(double physXDouble, double physYDouble)
        {
            if (_hwnd == IntPtr.Zero) return;

            int physX = (int)Math.Round(physXDouble);
            int physY = (int)Math.Round(physYDouble);
            if (physX == _lastPhysX && physY == _lastPhysY) return;
            _lastPhysX = physX;
            _lastPhysY = physY;

            NativeMethods.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                physX,
                physY,
                0,
                0,
                NativeMethods.SWP_NOSIZE
                | NativeMethods.SWP_NOZORDER
                | NativeMethods.SWP_NOACTIVATE
                | NativeMethods.SWP_NOOWNERZORDER
                | NativeMethods.SWP_NOSENDCHANGING);
        }

        private void UpdateTimerCadence()
        {
            TickRateMode desired = _isDragging ? TickRateMode.Active60Fps : _brain.RecommendedTickRate;
            if (desired == _currentTickMode) return;
            _currentTickMode = desired;

            _timer.Interval = desired switch
            {
                TickRateMode.Active60Fps => TimeSpan.FromMilliseconds(16),
                TickRateMode.Calm12Fps   => TimeSpan.FromMilliseconds(83),
                _                        => TimeSpan.FromMilliseconds(250),
            };
        }

        private void OnTick(object? sender, EventArgs e)
        {
            StepFrame();
        }

        private void StepFrame()
        {
            double nowSec = _clock.Elapsed.TotalSeconds;
            double dt = nowSec - _lastTickSec;
            _lastTickSec = nowSec;

            DateTime nowUtc = DateTime.UtcNow;
            _power.CheckHeartbeat();

            if ((nowUtc - _lastFullscreenCheckUtc).TotalSeconds >= 2.0)
            {
                _lastFullscreenCheckUtc = nowUtc;
                bool hideNow = _settings.AutoHideOnFullscreen && NativeMethods.IsFullscreenAppActive();
                _hiddenForFullscreen = hideNow;
                Visibility desiredVis = hideNow ? Visibility.Hidden : Visibility.Visible;
                if (Visibility != desiredVis)
                {
                    Visibility = desiredVis;
                    UpdateTimerCadence();
                }
            }

            if (Visibility != Visibility.Visible) return;

            // Lightweight 10s self-healing watchdog (handles lost topmost, minimized, or vanished window).
            if ((nowUtc - _lastWatchdogUtc).TotalSeconds >= 10.0)
            {
                _lastWatchdogUtc = nowUtc;
                if (!_hiddenForFullscreen && _hwnd != IntPtr.Zero)
                {
                    bool offScreen = !_topology.IsPointOnAnyMonitor(_brain.X + _catPhysSize * 0.5, _brain.Y + _catPhysSize * 0.5);
                    if (WindowState != WindowState.Normal || !NativeMethods.IsWindowVisible(_hwnd) || offScreen)
                    {
                        RecoverWindowState("Watchdog");
                    }
                }
            }

            var (allAreas, _, combined) = _topology.GetCachedWorkAreas();
            Rect activeArea = _topology.GetWorkAreaForPoint(_brain.X + _catPhysSize * 0.5, _brain.Y + _catPhysSize * 0.5);

            if ((_settings.SitOnWindows || _settings.InteractWithDesktopIcons)
                && (nowUtc - _lastWorldScanUtc).TotalSeconds >= 2.0)
            {
                _lastWorldScanUtc = nowUtc;
                var (ledges, covering, fgLedge) = _topology.GetVisibleWindows(_hwnd);
                _cachedWindowLedges = ledges;
                _cachedCoveringWindows = covering;
                _cachedForegroundLedge = fgLedge;
            }

            Point cursorPhys = GetCurrentCursorPhysical();
            double cursorSpeed = 0;
            if (_hasPrevCursor && dt > 0.005)
            {
                double dx = cursorPhys.X - _prevCursorPhys.X;
                double dy = cursorPhys.Y - _prevCursorPhys.Y;
                cursorSpeed = Math.Sqrt(dx * dx + dy * dy) / dt;
            }
            _prevCursorPhys = cursorPhys;
            _hasPrevCursor = true;

            // Automatically pass clicks & cursor straight through to the taskbar whenever the pointer enters any taskbar region.
            bool cursorOnTaskbar = !_topology.IsPointOnAnyMonitor(cursorPhys.X, cursorPhys.Y)
                                   || cursorPhys.Y >= activeArea.Bottom - 2;
            bool wantTempPassThrough = cursorOnTaskbar && !_isDragging && !_pointerPressed;
            if (wantTempPassThrough != _tempTaskbarPassThrough)
            {
                _tempTaskbarPassThrough = wantTempPassThrough;
                ApplyExtendedWindowStyles();
            }

            // Fun rare startle hop if the cursor zips directly across a calm cat very fast
            if (!cursorOnTaskbar && !_isDragging && cursorSpeed > 1450 * _dpiScale
                && (_brain.State is PetState.IdleSit or PetState.LoafSit))
            {
                double cx = _brain.X + _catPhysSize * 0.5;
                double cy = _brain.Y + _catPhysSize * 0.5;
                if (Math.Abs(cursorPhys.X - cx) < _catPhysSize * 0.45 && Math.Abs(cursorPhys.Y - cy) < _catPhysSize * 0.45)
                {
                    _brain.TriggerStartle(cursorPhys.X >= cx, _dpiScale);
                }
            }

            _worldReusable.ActiveWorkArea = activeArea;
            _worldReusable.CombinedWorkArea = combined;
            _worldReusable.AllWorkAreas = allAreas;
            _worldReusable.WindowLedges = _cachedWindowLedges;
            _worldReusable.ForegroundWindowLedge = _cachedForegroundLedge;
            _worldReusable.VisibleDesktopIcons = _settings.InteractWithDesktopIcons
                ? _desktopIcons.GetVisibleDesktopIcons(_cachedCoveringWindows)
                : Array.Empty<DesktopIconInfo>();
            _worldReusable.CursorPosition = cursorPhys;
            _worldReusable.CursorSpeed = cursorSpeed;
            _worldReusable.UserIdleSeconds = NativeMethods.GetUserIdleSeconds();
            _worldReusable.IsCursorOnTaskbar = cursorOnTaskbar;
            _worldReusable.CatSize = _catPhysSize;
            _worldReusable.DpiScale = _dpiScale;

            PetState prevState = _brain.State;
            _brain.Update(dt, _worldReusable, _settings);

            if (prevState != _brain.State)
                StateChangedForTray?.Invoke();

            UpdateTimerCadence();

            BitmapSource frame = _animator.GetFrame(_brain.FacingRight);
            if (!ReferenceEquals(CatImage.Source, frame))
                CatImage.Source = frame;

            MoveWindowNative(_brain.X, _brain.Y);
        }

        private Point GetCurrentCursorPhysical()
        {
            if (NativeMethods.GetCursorPos(out var pt))
                return new Point(pt.X, pt.Y);
            return new Point(_brain.X, _brain.Y);
        }

        private void CatImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _pointerPressed = true;
            _isDragging = false;
            _pressScreenPhys = GetCurrentCursorPhysical();
            _lastDragPhys = _pressScreenPhys;
            _dragVelocityX = 0;
            CatImage.CaptureMouse();
            e.Handled = true;
        }

        private void CatImage_MouseMove(object sender, MouseEventArgs e)
        {
            Point cursorPhys = GetCurrentCursorPhysical();

            if (_pointerPressed && e.LeftButton == MouseButtonState.Pressed)
            {
                if (!_isDragging && (cursorPhys - _pressScreenPhys).Length > 6.0 * _dpiScale)
                {
                    _isDragging = true;
                    CatImage.Cursor = Cursors.Hand;
                    _brain.BeginPickUp();
                    UpdateTimerCadence();
                }

                if (_isDragging)
                {
                    double dx = cursorPhys.X - _lastDragPhys.X;
                    _dragVelocityX = _dragVelocityX * 0.6 + (dx * 24.0) * 0.4;
                    _lastDragPhys = cursorPhys;

                    _brain.X = cursorPhys.X - _catPhysSize * 0.5;
                    _brain.Y = cursorPhys.Y - _catPhysSize * 0.38;
                    MoveWindowNative(_brain.X, _brain.Y);
                }
                return;
            }

            if (_tempTaskbarPassThrough) return;

            if (!_pointerPressed && !_brain.IsPaused && _brain.State is not (PetState.Petted or PetState.RollBelly))
            {
                if ((DateTime.UtcNow - _petStrokeWindowStart).TotalSeconds > 1.2)
                {
                    _petStrokeDistance = 0;
                    _petStrokeWindowStart = DateTime.UtcNow;
                }
                double step = (cursorPhys - _prevCursorPhys).Length;
                if (step < 80 * _dpiScale) _petStrokeDistance += step;
                if (_petStrokeDistance > 120 * _dpiScale)
                {
                    _petStrokeDistance = 0;
                    _brain.TriggerPetted();
                    UpdateTimerCadence();
                }
            }
        }

        private void CatImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_pointerPressed) return;
            _pointerPressed = false;
            CatImage.Cursor = null;
            CatImage.ReleaseMouseCapture();

            if (_isDragging)
            {
                _isDragging = false;
                _brain.EndPickUp(_dragVelocityX);
            }
            else
            {
                _brain.TriggerPetted();
            }

            UpdateTimerCadence();
            StateChangedForTray?.Invoke();
            e.Handled = true;
        }

        private void CatImage_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            var menu = new ContextMenu();

            var pet = new MenuItem { Header = "Pet Cat" };
            pet.Click += (_, _) => _brain.TriggerPetted();
            menu.Items.Add(pet);

            var sayHi = new MenuItem { Header = "Call Over / Say Hi" };
            sayHi.Click += (_, _) => TriggerSayHi();
            menu.Items.Add(sayHi);

            var laser = new MenuItem { Header = "Play Laser Toy (18s)" };
            laser.Click += (_, _) => TriggerLaserToy();
            menu.Items.Add(laser);

            var gift = new MenuItem { Header = "Bring Tiny Gift" };
            gift.Click += (_, _) => TriggerBringGift();
            menu.Items.Add(gift);

            var treat = new MenuItem { Header = "Give Fish Treat" };
            treat.Click += (_, _) => TriggerFeedTreat();
            menu.Items.Add(treat);

            var parachute = new MenuItem { Header = "Drop with Parachute" };
            parachute.Click += (_, _) => TriggerParachuteDrop();
            menu.Items.Add(parachute);

            var iconPlay = new MenuItem { Header = "Play with Desktop Icon" };
            iconPlay.Click += (_, _) => TriggerPlayWithIcon();
            menu.Items.Add(iconPlay);

            menu.Items.Add(new Separator());

            var sleep = new MenuItem
            {
                Header = (_brain.State is PetState.Sleeping or PetState.SleepCurl)
                    ? "Wake Up (Stretch!)" : "Put to Sleep"
            };
            sleep.Click += (_, _) => ToggleSleep();
            menu.Items.Add(sleep);

            var pause = new MenuItem { Header = _brain.IsPaused ? "Resume Cat" : "Pause Cat" };
            pause.Click += (_, _) => TogglePause();
            menu.Items.Add(pause);

            menu.Items.Add(new Separator());

            var settings = new MenuItem { Header = "Settings..." };
            settings.Click += (_, _) => SettingsRequested?.Invoke();
            menu.Items.Add(settings);

            var exit = new MenuItem { Header = "Exit" };
            exit.Click += (_, _) => ExitRequested?.Invoke();
            menu.Items.Add(exit);

            menu.IsOpen = true;
            e.Handled = true;
        }
    }
}
