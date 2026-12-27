using System;

namespace MyLittleDesktopCat.Models
{
    public sealed class CatSettings
    {
        public string CoatKey { get; set; } = "Mochi";
        public int Scale { get; set; } = 3; // 1=Mini(48), 2=Small(72), 3=Cozy(96 - Default), 4=Medium(120), 5=Big(144)
        public double SpeedMultiplier { get; set; } = 1.0;
        public double ActivityLevel { get; set; } = 0.65;

        public bool ChaseCursor { get; set; } = true;
        public bool InteractWithDesktopIcons { get; set; } = true;
        public bool SitOnWindows { get; set; } = true;
        public bool ParachuteOnDrop { get; set; } = true;
        public bool AllowMultiMonitor { get; set; } = true;
        public bool AutoHideOnFullscreen { get; set; } = true;
        public bool ClickThrough { get; set; } = false;
        public bool StartWithWindows { get; set; } = false;
        public bool CompanionMode { get; set; } = true;
        public bool RespectActiveCursor { get; set; } = true;

        public double? LastX { get; set; }
        public double? LastY { get; set; }
        public double SavedEnergy { get; set; } = 0.85;
        public double SavedAffection { get; set; } = 0.60;

        public double GetDisplaySizeDips() => Math.Clamp(Scale, 1, 5) switch
        {
            1 => 48.0,   // Mini (1x native 48px)
            2 => 72.0,   // Small (1.5x)
            3 => 96.0,   // Cozy (2x integer scale — crisp default!)
            4 => 120.0,  // Medium (2.5x)
            _ => 144.0   // Big (3x integer scale)
        };

        public string GetSizeDisplayLabel() => Math.Clamp(Scale, 1, 5) switch
        {
            1 => "Mini (48 px)",
            2 => "Small (72 px)",
            3 => "Cozy (96 px)",
            4 => "Medium (120 px)",
            _ => "Big (144 px)"
        };

        public void Clamp()
        {
            Scale = Math.Clamp(Scale, 1, 5);
            SpeedMultiplier = Math.Clamp(SpeedMultiplier, 0.5, 2.0);
            ActivityLevel = Math.Clamp(ActivityLevel, 0.1, 1.0);
            SavedEnergy = Math.Clamp(SavedEnergy, 0.05, 1.0);
            SavedAffection = Math.Clamp(SavedAffection, 0.0, 1.0);
            if (string.IsNullOrWhiteSpace(CoatKey)) CoatKey = "Mochi";
        }
    }
}
