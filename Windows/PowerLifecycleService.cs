using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using MyLittleDesktopCat.Services;

namespace MyLittleDesktopCat.Windows
{
    /// <summary>
    /// Handles legacy S3 sleep, Windows 10/11 Modern Standby (S0ix), laptop lid close/open,
    /// console/session display off/on, display topology/DWM changes, Explorer restarts,
    /// session lock/unlock, and wall-clock resume detection.
    /// </summary>
    public sealed class PowerLifecycleService : IDisposable
    {
        private HwndSource? _hwndSource;
        private IntPtr _sessionDisplayHandle = IntPtr.Zero;
        private IntPtr _lidSwitchHandle = IntPtr.Zero;
        private IntPtr _consoleDisplayHandle = IntPtr.Zero;
        private uint _taskbarCreatedMsg;

        private DateTime _lastHeartbeatUtc = DateTime.UtcNow;
        private DateTime _lastWakeEventUtc = DateTime.MinValue;
        private DateTime _lastDisplayEventUtc = DateTime.MinValue;
        private bool _isSleeping;
        private bool _disposed;

        public event Action? SystemSleeping;
        public event Action? SystemWokeUp;
        public event Action? DisplayOrDwmChanged;
        public event Action? ExplorerRestarted;

        public void Attach(Window window)
        {
            var helper = new WindowInteropHelper(window);
            IntPtr hwnd = helper.Handle;
            if (hwnd == IntPtr.Zero) return;

            _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");

            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProc);

            Guid sessionDisplayGuid = NativeMethods.GUID_SESSION_DISPLAY_STATUS;
            _sessionDisplayHandle = NativeMethods.RegisterPowerSettingNotification(
                hwnd, ref sessionDisplayGuid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            Guid lidGuid = NativeMethods.GUID_LIDSWITCH_STATE_CHANGE;
            _lidSwitchHandle = NativeMethods.RegisterPowerSettingNotification(
                hwnd, ref lidGuid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            Guid consoleDisplayGuid = NativeMethods.GUID_CONSOLE_DISPLAY_STATE;
            _consoleDisplayHandle = NativeMethods.RegisterPowerSettingNotification(
                hwnd, ref consoleDisplayGuid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            LifecycleLogger.Info($"PowerLifecycleService attached (hwnd=0x{hwnd.ToInt64():X}, taskbarMsg=0x{_taskbarCreatedMsg:X}).");
        }

        public void CheckHeartbeat()
        {
            DateTime now = DateTime.UtcNow;
            double gapSec = (now - _lastHeartbeatUtc).TotalSeconds;
            if (gapSec > 15.0)
            {
                LifecycleLogger.Info($"Heartbeat gap detected ({gapSec:0.1}s) — triggering wake recovery.");
                RaiseWake("HeartbeatGap");
            }
            _lastHeartbeatUtc = now;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                LifecycleLogger.Info("TaskbarCreated received (Explorer restarted).");
                Application.Current?.Dispatcher.BeginInvoke(() => ExplorerRestarted?.Invoke());
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_DISPLAYCHANGE || msg == NativeMethods.WM_DWMCOMPOSITIONCHANGED)
            {
                RaiseDisplayChanged(msg == NativeMethods.WM_DISPLAYCHANGE ? "WM_DISPLAYCHANGE" : "WM_DWMCOMPOSITIONCHANGED");
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_POWERBROADCAST)
            {
                int wp = unchecked((int)wParam.ToInt64());
                if (wp == NativeMethods.PBT_APMSUSPEND)
                {
                    RaiseSleep("PBT_APMSUSPEND");
                }
                else if (wp == NativeMethods.PBT_APMRESUMESUSPEND || wp == NativeMethods.PBT_APMRESUMEAUTOMATIC)
                {
                    RaiseWake(wp == NativeMethods.PBT_APMRESUMESUSPEND ? "PBT_APMRESUMESUSPEND" : "PBT_APMRESUMEAUTOMATIC");
                }
                else if (wp == NativeMethods.PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
                {
                    HandlePowerSettingChange(lParam);
                }
            }

            return IntPtr.Zero;
        }

        private void HandlePowerSettingChange(IntPtr lParam)
        {
            try
            {
                Guid settingGuid = Marshal.PtrToStructure<Guid>(lParam);
                int guidSize = Marshal.SizeOf<Guid>();
                uint dataLen = (uint)Marshal.ReadInt32(lParam, guidSize);
                if (dataLen < 4) return;

                int state = Marshal.ReadInt32(lParam, guidSize + sizeof(uint));

                if (settingGuid == NativeMethods.GUID_SESSION_DISPLAY_STATUS)
                {
                    if (state == 0) RaiseSleep("SessionDisplayOff");
                    else if (state is 1 or 2) RaiseWake($"SessionDisplayOn({state})");
                }
                else if (settingGuid == NativeMethods.GUID_LIDSWITCH_STATE_CHANGE)
                {
                    if (state == 0) RaiseSleep("LidClosed");
                    else if (state == 1) RaiseWake("LidOpened");
                }
                else if (settingGuid == NativeMethods.GUID_CONSOLE_DISPLAY_STATE)
                {
                    if (state == 0) RaiseSleep("ConsoleDisplayOff");
                    else if (state is 1 or 2) RaiseWake($"ConsoleDisplayOn({state})");
                }
            }
            catch (Exception ex)
            {
                LifecycleLogger.Error("HandlePowerSettingChange", ex);
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) RaiseSleep("PowerModes.Suspend");
            else if (e.Mode == PowerModes.Resume) RaiseWake("PowerModes.Resume");
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
                RaiseSleep("SessionLock");
            else if (e.Reason is SessionSwitchReason.SessionUnlock
                     or SessionSwitchReason.ConsoleConnect
                     or SessionSwitchReason.RemoteConnect)
                RaiseWake($"SessionSwitch.{e.Reason}");
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e)
        {
            RaiseDisplayChanged("SystemEvents.DisplaySettingsChanged");
        }

        private void RaiseSleep(string reason)
        {
            if (_isSleeping) return;
            _isSleeping = true;
            LifecycleLogger.Info($"SystemSleeping: {reason}");
            Application.Current?.Dispatcher.BeginInvoke(() => SystemSleeping?.Invoke());
        }

        private void RaiseWake(string reason)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastWakeEventUtc).TotalSeconds < 2.0 && !_isSleeping)
            {
                return;
            }
            _isSleeping = false;
            _lastWakeEventUtc = now;
            LifecycleLogger.Info($"SystemWokeUp: {reason}");
            Application.Current?.Dispatcher.BeginInvoke(() => SystemWokeUp?.Invoke());
        }

        private void RaiseDisplayChanged(string reason)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastDisplayEventUtc).TotalMilliseconds < 600.0)
            {
                return;
            }
            _lastDisplayEventUtc = now;
            LifecycleLogger.Info($"DisplayOrDwmChanged: {reason}");
            Application.Current?.Dispatcher.BeginInvoke(() => DisplayOrDwmChanged?.Invoke());
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

            UnregisterHandle(ref _sessionDisplayHandle);
            UnregisterHandle(ref _lidSwitchHandle);
            UnregisterHandle(ref _consoleDisplayHandle);

            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
        }

        private static void UnregisterHandle(ref IntPtr handle)
        {
            if (handle != IntPtr.Zero)
            {
                try { NativeMethods.UnregisterPowerSettingNotification(handle); } catch { }
                handle = IntPtr.Zero;
            }
        }
    }
}
