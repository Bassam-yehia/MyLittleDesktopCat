using System;
using System.IO;

namespace MyLittleDesktopCat.Services
{
    /// <summary>
    /// Lightweight, thread-safe rolling diagnostic logger for power/sleep/display recovery
    /// and unhandled exception tracking. Writes to %APPDATA%\MyLittleDesktopCat\lifecycle.log.
    /// </summary>
    public static class LifecycleLogger
    {
        private const long MaxLogBytes = 128 * 1024;
        private static readonly object Sync = new();
        private static readonly string LogDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MyLittleDesktopCat");
        private static readonly string LogPath = Path.Combine(LogDir, "lifecycle.log");

        public static string LogFilePath => LogPath;

        public static void Info(string message) => Write("INFO", message);

        public static void Warn(string message) => Write("WARN", message);

        public static void Error(string context, Exception ex) =>
            Write("ERROR", $"{context}: {ex.GetType().Name} — {ex.Message}\n{ex.StackTrace}");

        private static void Write(string level, string message)
        {
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(LogDir);
                    if (File.Exists(LogPath))
                    {
                        var info = new FileInfo(LogPath);
                        if (info.Length > MaxLogBytes)
                        {
                            string backupPath = LogPath + ".old";
                            File.Move(LogPath, backupPath, overwrite: true);
                        }
                    }

                    string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}{Environment.NewLine}";
                    File.AppendAllText(LogPath, line);
                }
            }
            catch
            {
                // Never throw from logging.
            }
        }
    }
}
