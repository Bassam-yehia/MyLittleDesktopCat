using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using MyLittleDesktopCat.Services;

namespace MyLittleDesktopCat.Windows
{
    public static class StartupService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppValueName = "MyLittleDesktopCat";

        public static string? GetCurrentExePath()
        {
            try
            {
                return Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            }
            catch
            {
                return null;
            }
        }

        public static string? GetRegisteredPath()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
                if (key?.GetValue(AppValueName) is string val && !string.IsNullOrWhiteSpace(val))
                {
                    return val.Trim().Trim('"');
                }
            }
            catch { }
            return null;
        }

        public static bool IsEnabled()
        {
            return !string.IsNullOrWhiteSpace(GetRegisteredPath());
        }

        /// <summary>
        /// If startup is enabled in Windows Registry but still points to an older/moved folder
        /// (e.g. an older edition like MyLittleDesktopCat_Plush), automatically repair it
        /// to point to the currently running executable.
        /// </summary>
        public static void EnsureCurrentPathIfEnabled()
        {
            string? registered = GetRegisteredPath();
            if (string.IsNullOrWhiteSpace(registered)) return;

            string? current = GetCurrentExePath();
            if (string.IsNullOrWhiteSpace(current)) return;

            try
            {
                string normReg = Path.GetFullPath(registered);
                string normCur = Path.GetFullPath(current);
                if (!string.Equals(normReg, normCur, StringComparison.OrdinalIgnoreCase))
                {
                    SetEnabled(true);
                    LifecycleLogger.Info($"Repaired stale Startup registry path: '{normReg}' -> '{normCur}'.");
                }
            }
            catch
            {
                // If registered path is malformed, overwrite with current path.
                SetEnabled(true);
                LifecycleLogger.Info($"Repaired malformed Startup registry path to '{current}'.");
            }
        }

        public static void SetEnabled(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
                if (key == null) return;

                if (enable)
                {
                    string? exePath = GetCurrentExePath();
                    if (!string.IsNullOrWhiteSpace(exePath))
                    {
                        key.SetValue(AppValueName, $"\"{exePath}\"");
                    }
                }
                else
                {
                    key.DeleteValue(AppValueName, throwOnMissingValue: false);
                }
            }
            catch (Exception ex)
            {
                LifecycleLogger.Error("StartupService.SetEnabled", ex);
            }
        }
    }
}
