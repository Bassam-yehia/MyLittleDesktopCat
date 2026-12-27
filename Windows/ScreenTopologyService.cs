using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using MyLittleDesktopCat.Services;
using WinForms = System.Windows.Forms;

namespace MyLittleDesktopCat.Windows
{
    /// <summary>
    /// Operates purely in native Windows physical virtual-screen pixels so coordinates
    /// never jump or oscillate when crossing between mixed-DPI monitors.
    /// Resilient against transient display-reconfiguration errors on lid open / wake.
    /// </summary>
    public sealed class ScreenTopologyService : IDisposable
    {
        private readonly List<Rect> _cachedAreas = new();
        private Rect _primaryArea = new(0, 0, 1920, 1040);
        private Rect _cachedCombined = new(0, 0, 1920, 1040);
        private bool _dirty = true;

        public ScreenTopologyService()
        {
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        }

        private void OnDisplayChanged(object? sender, EventArgs e) => _dirty = true;
        public void InvalidateCache() => _dirty = true;

        public void EnsureCache()
        {
            if (!_dirty && _cachedAreas.Count > 0) return;
            _dirty = false;

            var nextAreas = new List<Rect>();
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            bool foundPrimary = false;
            Rect nextPrimary = _primaryArea;

            try
            {
                foreach (var screen in WinForms.Screen.AllScreens)
                {
                    var wa = screen.WorkingArea;
                    if (wa.Width <= 0 || wa.Height <= 0) continue;

                    Rect r = new(wa.Left, wa.Top, Math.Max(1, wa.Width), Math.Max(1, wa.Height));
                    nextAreas.Add(r);

                    if (screen.Primary)
                    {
                        nextPrimary = r;
                        foundPrimary = true;
                    }

                    minX = Math.Min(minX, r.Left);
                    minY = Math.Min(minY, r.Top);
                    maxX = Math.Max(maxX, r.Right);
                    maxY = Math.Max(maxY, r.Bottom);
                }
            }
            catch (Exception ex)
            {
                LifecycleLogger.Error("ScreenTopologyService.EnsureCache", ex);
            }

            if (nextAreas.Count == 0)
            {
                // Preserve last known valid monitor layout during mid-wake reconfiguration.
                if (_cachedAreas.Count > 0)
                {
                    _dirty = true; // retry next tick
                    return;
                }

                Rect fallback = new(0, 0, 1920, 1040);
                _cachedAreas.Add(fallback);
                _primaryArea = fallback;
                _cachedCombined = fallback;
                return;
            }

            _cachedAreas.Clear();
            _cachedAreas.AddRange(nextAreas);
            _primaryArea = foundPrimary ? nextPrimary : _cachedAreas[0];
            _cachedCombined = new Rect(minX, minY, Math.Max(1, maxX - minX), Math.Max(1, maxY - minY));
        }

        public (IReadOnlyList<Rect> AllAreas, Rect Primary, Rect Combined) GetCachedWorkAreas()
        {
            EnsureCache();
            return (_cachedAreas, _primaryArea, _cachedCombined);
        }

        public Rect GetWorkAreaForPoint(double physX, double physY)
        {
            EnsureCache();

            for (int i = 0; i < _cachedAreas.Count; i++)
            {
                Rect r = _cachedAreas[i];
                if (physX >= r.Left && physX <= r.Right && physY >= r.Top && physY <= r.Bottom)
                    return r;
            }

            Rect? bestColumn = null;
            double bestColDist = double.MaxValue;
            for (int i = 0; i < _cachedAreas.Count; i++)
            {
                Rect r = _cachedAreas[i];
                if (physX >= r.Left && physX <= r.Right)
                {
                    double dy = physY < r.Top ? r.Top - physY : (physY > r.Bottom ? physY - r.Bottom : 0);
                    if (dy < bestColDist)
                    {
                        bestColDist = dy;
                        bestColumn = r;
                    }
                }
            }
            if (bestColumn.HasValue) return bestColumn.Value;

            Rect best = _primaryArea;
            double bestDistSq = double.MaxValue;
            for (int i = 0; i < _cachedAreas.Count; i++)
            {
                Rect r = _cachedAreas[i];
                double cx = Math.Clamp(physX, r.Left, r.Right);
                double cy = Math.Clamp(physY, r.Top, r.Bottom);
                double dx = physX - cx;
                double dy = physY - cy;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = r;
                }
            }
            return best;
        }

        public bool IsPointOnAnyMonitor(double physX, double physY)
        {
            EnsureCache();
            for (int i = 0; i < _cachedAreas.Count; i++)
            {
                Rect r = _cachedAreas[i];
                if (physX >= r.Left && physX <= r.Right && physY >= r.Top && physY <= r.Bottom)
                    return true;
            }
            return false;
        }

        public (List<Rect> OpenWindowLedges, List<Rect> CoveringWindows, Rect? ForegroundWindowLedge) GetVisibleWindows(IntPtr selfHwnd)
        {
            EnsureCache();
            var ledges = new List<Rect>(8);
            var covering = new List<Rect>(12);
            Rect? foregroundLedge = null;
            IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
            var sb = new StringBuilder(64);

            NativeMethods.EnumWindows((hWnd, _) =>
            {
                if (hWnd == selfHwnd || !NativeMethods.IsWindowVisible(hWnd) || NativeMethods.IsIconic(hWnd))
                    return true;

                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0)
                    return true;

                sb.Clear();
                NativeMethods.GetClassName(hWnd, sb, sb.Capacity);
                string cls = sb.ToString();
                if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow")
                    return true;

                NativeMethods.RECT rect;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<NativeMethods.RECT>()) != 0)
                {
                    if (!NativeMethods.GetWindowRect(hWnd, out rect)) return true;
                }

                double w = Math.Max(0, rect.Right - rect.Left);
                double h = Math.Max(0, rect.Bottom - rect.Top);
                if (w < 180 || h < 100) return true;

                Rect physRect = new(rect.Left, rect.Top, w, h);
                covering.Add(physRect);

                if (!NativeMethods.IsZoomed(hWnd))
                {
                    Rect hostMon = GetWorkAreaForPoint(physRect.Left + physRect.Width * 0.5, physRect.Top + 10);
                    if (physRect.Top > hostMon.Top + 60)
                    {
                        ledges.Add(physRect);
                        if (hWnd == fgHwnd && w >= 260)
                        {
                            foregroundLedge = physRect;
                        }
                    }
                }

                return ledges.Count < 10;
            }, IntPtr.Zero);

            return (ledges, covering, foregroundLedge);
        }

        public void Dispose()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        }
    }
}
