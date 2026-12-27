using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MyLittleDesktopCat.Core;
using MyLittleDesktopCat.Models;
using MyLittleDesktopCat.Windows;

namespace MyLittleDesktopCat.UI
{
    public partial class SettingsWindow : Window
    {
        public sealed record CoatItem(string Key, string DisplayName);

        private readonly CatSettings _settings;
        private readonly CatOverlayWindow _overlay;
        private readonly Action _saveCallback;
        private readonly DispatcherTimer _moodTimer;
        private readonly DispatcherTimer _previewTimer;
        private readonly SpriteAnimator _previewAnimator;
        private bool _suppressEvents = true;
        private int _previewCycleTick;

        private static readonly string[] PreviewClipCycle =
            { "idle_sit", "walk", "prowl_walk", "greet_wave", "knead_biscuits", "bring_gift", "parachute_glide", "roll_belly" };

        public SettingsWindow(
            CatSettings settings,
            CatOverlayWindow overlay,
            List<(string Key, string DisplayName)> coats,
            Action saveCallback)
        {
            InitializeComponent();
            _settings = settings;
            _overlay = overlay;
            _saveCallback = saveCallback;

            _previewAnimator = new SpriteAnimator(_overlay.CurrentSpritePack);
            _previewAnimator.Play("idle_sit");
            PreviewImage.Source = _previewAnimator.GetFrame(true);

            var items = new List<CoatItem>();
            foreach (var c in coats) items.Add(new CoatItem(c.Key, c.DisplayName));
            CoatCombo.ItemsSource = items;

            SyncControlsFromSettings();
            _suppressEvents = false;

            _overlay.CoatChanged += OnOverlayCoatChanged;

            _moodTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _moodTimer.Tick += (_, _) => RefreshMoodDisplay();
            _moodTimer.Start();
            RefreshMoodDisplay();

            _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            _previewTimer.Tick += OnPreviewTick;
            _previewTimer.Start();

            Closed += (_, _) =>
            {
                _moodTimer.Stop();
                _previewTimer.Stop();
                _overlay.CoatChanged -= OnOverlayCoatChanged;
            };
        }

        private void OnOverlayCoatChanged(SpritePack pack)
        {
            _previewAnimator.SetSpritePack(pack);
            PreviewImage.Source = _previewAnimator.GetFrame(true);
            if (CoatCombo.SelectedValue is not string cur || !string.Equals(cur, pack.Key, StringComparison.OrdinalIgnoreCase))
            {
                _suppressEvents = true;
                CoatCombo.SelectedValue = pack.Key;
                _suppressEvents = false;
            }
        }

        private void OnPreviewTick(object? sender, EventArgs e)
        {
            _previewCycleTick++;
            if (_previewCycleTick >= 22)
            {
                _previewCycleTick = 0;
                int nextIdx = (Array.IndexOf(PreviewClipCycle, _previewAnimator.CurrentClipName) + 1) % PreviewClipCycle.Length;
                _previewAnimator.Play(PreviewClipCycle[nextIdx], true);
            }
            _previewAnimator.Update(0.14);
            PreviewImage.Source = _previewAnimator.GetFrame(true);
        }

        private void SyncControlsFromSettings()
        {
            _suppressEvents = true;
            CoatCombo.SelectedValue = _settings.CoatKey;
            ScaleSlider.Value = _settings.Scale;
            SpeedSlider.Value = _settings.SpeedMultiplier;
            ActivitySlider.Value = _settings.ActivityLevel;

            CompanionModeCheck.IsChecked = _settings.CompanionMode;
            RespectCursorCheck.IsChecked = _settings.RespectActiveCursor;
            ParachuteCheck.IsChecked = _settings.ParachuteOnDrop;
            ChaseCursorCheck.IsChecked = _settings.ChaseCursor;
            DesktopIconsCheck.IsChecked = _settings.InteractWithDesktopIcons;
            SitOnWindowsCheck.IsChecked = _settings.SitOnWindows;
            MultiMonitorCheck.IsChecked = _settings.AllowMultiMonitor;
            FullscreenHideCheck.IsChecked = _settings.AutoHideOnFullscreen;
            ClickThroughCheck.IsChecked = _settings.ClickThrough;
            StartWithWindowsCheck.IsChecked = StartupService.IsEnabled();
            _settings.StartWithWindows = StartWithWindowsCheck.IsChecked == true;

            UpdateLabels();
            _suppressEvents = false;
        }

        private void UpdateLabels()
        {
            ScaleLabel.Text = _settings.GetSizeDisplayLabel();
            SpeedLabel.Text = $"{_settings.SpeedMultiplier:0.0}x";
            ActivityLabel.Text = _settings.ActivityLevel switch
            {
                < 0.35 => "Sleepy",
                < 0.65 => "Balanced",
                < 0.85 => "Playful",
                _ => "Zoomies!"
            };
        }

        private void RefreshMoodDisplay()
        {
            var brain = _overlay.Brain;
            StatusText.Text = brain.IsPaused ? "Paused" : brain.GetFriendlyStatus();
            int energy = (int)Math.Round(brain.Needs.Energy * 100);
            int love = (int)Math.Round(brain.Needs.Affection * 100);
            MoodText.Text = $"Mood: {brain.Mood}   •   Energy: {energy}%   •   Affection: {love}%";
        }

        private void SayHi_Click(object sender, RoutedEventArgs e) => _overlay.TriggerSayHi();
        private void LaserToy_Click(object sender, RoutedEventArgs e) => _overlay.TriggerLaserToy();
        private void BringGift_Click(object sender, RoutedEventArgs e) => _overlay.TriggerBringGift();
        private void TestParachute_Click(object sender, RoutedEventArgs e) => _overlay.TriggerParachuteDrop();
        private void PlayWithIcon_Click(object sender, RoutedEventArgs e) => _overlay.TriggerPlayWithIcon();
        private void FeedTreat_Click(object sender, RoutedEventArgs e) => _overlay.TriggerFeedTreat();

        private void CoatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            if (CoatCombo.SelectedValue is string key)
            {
                _overlay.SwitchCoat(key);
                _saveCallback();
            }
        }

        private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressEvents) return;
            _settings.Scale = (int)Math.Round(ScaleSlider.Value);
            UpdateLabels();
            _overlay.ApplySettingsLive();
            _saveCallback();
        }

        private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressEvents) return;
            _settings.SpeedMultiplier = Math.Round(SpeedSlider.Value, 1);
            UpdateLabels();
            _saveCallback();
        }

        private void ActivitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressEvents) return;
            _settings.ActivityLevel = Math.Round(ActivitySlider.Value, 2);
            UpdateLabels();
            _saveCallback();
        }

        private void OptionChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            _settings.CompanionMode = CompanionModeCheck.IsChecked == true;
            _settings.RespectActiveCursor = RespectCursorCheck.IsChecked == true;
            _settings.ParachuteOnDrop = ParachuteCheck.IsChecked == true;
            _settings.ChaseCursor = ChaseCursorCheck.IsChecked == true;
            _settings.InteractWithDesktopIcons = DesktopIconsCheck.IsChecked == true;
            _settings.SitOnWindows = SitOnWindowsCheck.IsChecked == true;
            _settings.AllowMultiMonitor = MultiMonitorCheck.IsChecked == true;
            _settings.AutoHideOnFullscreen = FullscreenHideCheck.IsChecked == true;
            _settings.ClickThrough = ClickThroughCheck.IsChecked == true;
            _overlay.ApplySettingsLive();
            _saveCallback();
        }

        private void StartupOptionChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            bool enable = StartWithWindowsCheck.IsChecked == true;
            _settings.StartWithWindows = enable;
            StartupService.SetEnabled(enable);
            _overlay.ApplySettingsLive();
            _saveCallback();
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            var defaults = new CatSettings();
            _settings.CoatKey = defaults.CoatKey;
            _settings.Scale = defaults.Scale;
            _settings.SpeedMultiplier = defaults.SpeedMultiplier;
            _settings.ActivityLevel = defaults.ActivityLevel;
            _settings.CompanionMode = defaults.CompanionMode;
            _settings.RespectActiveCursor = defaults.RespectActiveCursor;
            _settings.ParachuteOnDrop = defaults.ParachuteOnDrop;
            _settings.ChaseCursor = defaults.ChaseCursor;
            _settings.InteractWithDesktopIcons = defaults.InteractWithDesktopIcons;
            _settings.SitOnWindows = defaults.SitOnWindows;
            _settings.AllowMultiMonitor = defaults.AllowMultiMonitor;
            _settings.AutoHideOnFullscreen = defaults.AutoHideOnFullscreen;
            _settings.ClickThrough = defaults.ClickThrough;

            SyncControlsFromSettings();
            _overlay.SwitchCoat(_settings.CoatKey);
            _overlay.ApplySettingsLive();
            _saveCallback();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    }
}
