using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyLittleDesktopCat.Models
{
    public sealed class SpriteClipManifest
    {
        [JsonPropertyName("row")] public int Row { get; set; }
        [JsonPropertyName("frames")] public int Frames { get; set; }
        [JsonPropertyName("fps")] public double Fps { get; set; } = 8.0;
        [JsonPropertyName("loop")] public bool Loop { get; set; } = true;
    }

    public sealed class SpritePackManifest
    {
        [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
        [JsonPropertyName("key")] public string Key { get; set; } = string.Empty;
        [JsonPropertyName("frameWidth")] public int FrameWidth { get; set; } = 48;
        [JsonPropertyName("frameHeight")] public int FrameHeight { get; set; } = 48;
        [JsonPropertyName("clips")] public Dictionary<string, SpriteClipManifest> Clips { get; set; } = new();
    }

    public sealed class LoadedClip
    {
        public string Name { get; }
        public double Fps { get; }
        public bool Loop { get; }
        public BitmapSource[] RightFrames { get; }
        public BitmapSource[] LeftFrames { get; }

        public LoadedClip(string name, double fps, bool loop, BitmapSource[] rightFrames, BitmapSource[] leftFrames)
        {
            Name = name;
            Fps = Math.Max(0.5, fps);
            Loop = loop;
            RightFrames = rightFrames;
            LeftFrames = leftFrames;
        }
    }

    /// <summary>
    /// Pre-slices and pre-flips every sprite frame into frozen BitmapSources once on load.
    /// Zero runtime allocations and zero ScaleTransform GPU overhead during playback.
    /// </summary>
    public sealed class SpritePack
    {
        public string Key { get; }
        public string DisplayName { get; }
        public int FrameWidth { get; }
        public int FrameHeight { get; }
        public IReadOnlyDictionary<string, LoadedClip> Clips { get; }

        private SpritePack(string key, string displayName, int fw, int fh, Dictionary<string, LoadedClip> clips)
        {
            Key = key;
            DisplayName = displayName;
            FrameWidth = fw;
            FrameHeight = fh;
            Clips = clips;
        }

        public static List<(string Key, string DisplayName)> DiscoverAvailablePacks()
        {
            var result = new List<(string, string)>();
            string spritesDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sprites");
            if (!Directory.Exists(spritesDir)) return result;

            foreach (string dir in Directory.GetDirectories(spritesDir))
            {
                string manifestPath = Path.Combine(dir, "manifest.json");
                string sheetPath = Path.Combine(dir, "spritesheet.png");
                if (!File.Exists(manifestPath) || !File.Exists(sheetPath)) continue;

                try
                {
                    var manifest = JsonSerializer.Deserialize<SpritePackManifest>(File.ReadAllText(manifestPath));
                    if (manifest != null)
                    {
                        string key = string.IsNullOrWhiteSpace(manifest.Key) ? Path.GetFileName(dir) : manifest.Key;
                        string name = string.IsNullOrWhiteSpace(manifest.Name) ? key : manifest.Name;
                        result.Add((key, name));
                    }
                }
                catch { }
            }

            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["Mochi"] = 0, ["Oreo"] = 1, ["Shadow"] = 2, ["Miso"] = 3, ["Snowball"] = 4
            };
            result.Sort((a, b) =>
            {
                int oa = order.TryGetValue(a.Item1, out int va) ? va : 99;
                int ob = order.TryGetValue(b.Item1, out int vb) ? vb : 99;
                int cmp = oa.CompareTo(ob);
                return cmp != 0 ? cmp : string.Compare(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static SpritePack Load(string coatKey)
        {
            string spritesRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Sprites");
            string packDir = Path.Combine(spritesRoot, coatKey);
            if (!File.Exists(Path.Combine(packDir, "spritesheet.png")))
            {
                packDir = Path.Combine(spritesRoot, "Mochi");
                coatKey = "Mochi";
            }

            string manifestPath = Path.Combine(packDir, "manifest.json");
            string sheetPath = Path.Combine(packDir, "spritesheet.png");

            var manifest = JsonSerializer.Deserialize<SpritePackManifest>(File.ReadAllText(manifestPath))
                ?? throw new InvalidDataException("Invalid sprite manifest.json");

            var fullSheet = new BitmapImage();
            fullSheet.BeginInit();
            fullSheet.UriSource = new Uri(sheetPath, UriKind.Absolute);
            fullSheet.CacheOption = BitmapCacheOption.OnLoad;
            fullSheet.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            fullSheet.EndInit();
            fullSheet.Freeze();

            int fw = Math.Max(1, manifest.FrameWidth);
            int fh = Math.Max(1, manifest.FrameHeight);
            var flipTransform = new ScaleTransform(-1.0, 1.0);
            flipTransform.Freeze();

            var clips = new Dictionary<string, LoadedClip>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in manifest.Clips)
            {
                var def = kv.Value;
                int count = Math.Max(1, def.Frames);
                var rightFrames = new BitmapSource[count];
                var leftFrames = new BitmapSource[count];

                for (int i = 0; i < count; i++)
                {
                    int x = i * fw;
                    int y = def.Row * fh;
                    if (x + fw > fullSheet.PixelWidth || y + fh > fullSheet.PixelHeight) { x = 0; y = 0; }

                    var right = new CroppedBitmap(fullSheet, new Int32Rect(x, y, fw, fh));
                    right.Freeze();
                    rightFrames[i] = right;

                    var left = new TransformedBitmap(right, flipTransform);
                    left.Freeze();
                    leftFrames[i] = left;
                }

                clips[kv.Key] = new LoadedClip(kv.Key, def.Fps, def.Loop, rightFrames, leftFrames);
            }

            string key = string.IsNullOrWhiteSpace(manifest.Key) ? coatKey : manifest.Key;
            string name = string.IsNullOrWhiteSpace(manifest.Name) ? key : manifest.Name;
            return new SpritePack(key, name, fw, fh, clips);
        }

        public LoadedClip GetClip(string clipName)
        {
            if (Clips.TryGetValue(clipName, out var clip)) return clip;
            if (Clips.TryGetValue("idle_sit", out var fallback)) return fallback;
            foreach (var any in Clips.Values) return any;
            throw new InvalidOperationException("SpritePack has no clips.");
        }
    }
}
