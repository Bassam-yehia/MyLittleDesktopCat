using System;
using System.IO;
using System.Text.Json;
using MyLittleDesktopCat.Models;

namespace MyLittleDesktopCat.Services
{
    public sealed class SettingsService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public string SettingsDirectory { get; }
        public string SettingsFilePath { get; }

        public SettingsService()
        {
            SettingsDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MyLittleDesktopCat");
            SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
        }

        public CatSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath);
                    var loaded = JsonSerializer.Deserialize<CatSettings>(json);
                    if (loaded != null)
                    {
                        loaded.Clamp();
                        return loaded;
                    }
                }
            }
            catch
            {
                // Fall back to defaults cleanly if file was corrupted
            }

            var defaults = new CatSettings();
            defaults.Clamp();
            return defaults;
        }

        public void Save(CatSettings settings)
        {
            try
            {
                settings.Clamp();
                Directory.CreateDirectory(SettingsDirectory);
                string tempFile = SettingsFilePath + ".tmp";
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                File.WriteAllText(tempFile, json);
                File.Move(tempFile, SettingsFilePath, overwrite: true);
            }
            catch
            {
                // Non-fatal persistence failure
            }
        }
    }
}
