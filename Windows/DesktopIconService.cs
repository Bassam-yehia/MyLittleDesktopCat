using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using MyLittleDesktopCat.Models;
using MyLittleDesktopCat.Services;

namespace MyLittleDesktopCat.Windows
{
    /// <summary>
    /// Reads real desktop icon and folder positions & bounds via Windows Shell COM interfaces.
    /// Read-only! Never moves, renames, opens, or modifies any user file or folder.
    /// </summary>
    public sealed class DesktopIconService
    {
        private static readonly Guid CLSID_ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
        private static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
        private static readonly Guid IID_IShellBrowser = new("000214E2-0000-0000-C000-000000000046");
        private static readonly Guid IID_IShellFolder = new("000214E6-0000-0000-C000-000000000046");

        private const int SWC_DESKTOP = 0x08;
        private const int SWFO_NEEDDISPATCH = 0x01;
        private const uint SVGIO_ALLVIEW = 0x00000002;
        private const uint SFGAO_STREAM = 0x00400000;
        private const uint SFGAO_FOLDER = 0x20000000;

        private readonly List<DesktopIconInfo> _cachedIcons = new();
        private readonly List<DesktopIconInfo> _visibleBuffer = new();
        private DateTime _lastComScanUtc = DateTime.MinValue;
        private DateTime _lastFilterUtc = DateTime.MinValue;

        public IReadOnlyList<DesktopIconInfo> GetVisibleDesktopIcons(IReadOnlyList<Rect> coveringWindows)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastComScanUtc).TotalSeconds >= 12.0)
            {
                _lastComScanUtc = now;
                RefreshPhysicalIcons();
                _lastFilterUtc = DateTime.MinValue;
            }

            if ((now - _lastFilterUtc).TotalSeconds < 2.0)
            {
                return _visibleBuffer;
            }
            _lastFilterUtc = now;

            _visibleBuffer.Clear();
            for (int k = 0; k < _cachedIcons.Count; k++)
            {
                var info = _cachedIcons[k];
                bool obscured = false;
                for (int i = 0; i < coveringWindows.Count; i++)
                {
                    if (coveringWindows[i].Contains(info.Center))
                    {
                        obscured = true;
                        break;
                    }
                }
                if (!obscured) _visibleBuffer.Add(info);
            }
            return _visibleBuffer;
        }

        private void RefreshPhysicalIcons()
        {
            _cachedIcons.Clear();
            object? shellWindowsObj = null, desktopDisp = null, shellBrowserObj = null, shellViewObj = null;
            IntPtr shellFolderPtr = IntPtr.Zero;
            object? shellFolderObj = null;

            try
            {
                Type? shellWindowsType = Type.GetTypeFromCLSID(CLSID_ShellWindows);
                if (shellWindowsType == null) return;
                shellWindowsObj = Activator.CreateInstance(shellWindowsType);
                if (shellWindowsObj == null) return;

                object?[] args = { null, null, SWC_DESKTOP, 0, SWFO_NEEDDISPATCH };
                var mod = new ParameterModifier(5);
                mod[0] = true; mod[1] = true; mod[3] = true;

                desktopDisp = shellWindowsType.InvokeMember(
                    "FindWindowSW", BindingFlags.InvokeMethod, null, shellWindowsObj,
                    args, new[] { mod }, null, null);

                if (desktopDisp is not IServiceProvider sp) return;

                Guid sid = SID_STopLevelBrowser, iid = IID_IShellBrowser;
                if (sp.QueryService(ref sid, ref iid, out shellBrowserObj) != 0 || shellBrowserObj is not IShellBrowser sb) return;
                if (sb.QueryActiveShellView(out shellViewObj) != 0 || shellViewObj == null) return;

                IntPtr listViewHwnd = IntPtr.Zero;
                if (shellViewObj is IOleWindow oleWin && oleWin.GetWindow(out IntPtr defViewHwnd) == 0 && defViewHwnd != IntPtr.Zero)
                    listViewHwnd = NativeMethods.FindWindowEx(defViewHwnd, IntPtr.Zero, "SysListView32", null);

                if (shellViewObj is not IFolderView folderView) return;
                if (folderView.ItemCount(SVGIO_ALLVIEW, out int count) != 0 || count <= 0) return;

                // Query icon spacing so bounding boxes match the user's real icon size.
                int tileW = 74;
                int tileH = 74;
                try
                {
                    NativeMethods.POINT spacing = default;
                    if (folderView.GetSpacing(ref spacing) == 0)
                    {
                        if (spacing.X > 0) tileW = Math.Clamp(spacing.X - 8, 48, 120);
                        if (spacing.Y > 0) tileH = Math.Clamp(spacing.Y - 12, 48, 120);
                    }
                }
                catch { }

                // Acquire IShellFolder safely to distinguish real folders from files/apps.
                IShellFolder? shellFolder = null;
                try
                {
                    Guid iidSf = IID_IShellFolder;
                    if (folderView.GetFolder(ref iidSf, out shellFolderPtr) == 0 && shellFolderPtr != IntPtr.Zero)
                    {
                        shellFolderObj = Marshal.GetObjectForIUnknown(shellFolderPtr);
                        shellFolder = shellFolderObj as IShellFolder;
                    }
                }
                catch (Exception ex)
                {
                    LifecycleLogger.Warn($"IShellFolder unavailable (continuing without IsFolder tag): {ex.Message}");
                }

                int cap = Math.Min(count, 80);
                for (int i = 0; i < cap; i++)
                {
                    if (folderView.Item(i, out IntPtr pidl) != 0 || pidl == IntPtr.Zero) continue;
                    try
                    {
                        if (folderView.GetItemPosition(pidl, out NativeMethods.POINT pt) == 0)
                        {
                            if (listViewHwnd != IntPtr.Zero)
                                NativeMethods.ClientToScreen(listViewHwnd, ref pt);

                            bool isFolder = false;
                            if (shellFolder != null)
                            {
                                try
                                {
                                    uint attrs = SFGAO_FOLDER | SFGAO_STREAM;
                                    IntPtr[] apidl = { pidl };
                                    if (shellFolder.GetAttributesOf(1, apidl, ref attrs) == 0)
                                    {
                                        // Exclude zip/archive streams that Windows also tags with SFGAO_FOLDER.
                                        isFolder = (attrs & SFGAO_FOLDER) != 0 && (attrs & SFGAO_STREAM) == 0;
                                    }
                                }
                                catch { }
                            }

                            Rect bounds = new(pt.X, pt.Y, tileW, tileH);
                            Point center = new(pt.X + tileW * 0.5, pt.Y + tileH * 0.42);
                            _cachedIcons.Add(new DesktopIconInfo(center, bounds, isFolder, string.Empty));
                        }
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(pidl);
                    }
                }
            }
            catch (Exception ex)
            {
                LifecycleLogger.Warn($"DesktopIconService scan skipped: {ex.Message}");
            }
            finally
            {
                ReleaseCom(shellFolderObj);
                if (shellFolderPtr != IntPtr.Zero)
                {
                    try { Marshal.Release(shellFolderPtr); } catch { }
                }
                ReleaseCom(shellViewObj);
                ReleaseCom(shellBrowserObj);
                ReleaseCom(desktopDisp);
                ReleaseCom(shellWindowsObj);
            }
        }

        private static void ReleaseCom(object? obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
                try { Marshal.ReleaseComObject(obj); } catch { }
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider
        {
            [PreserveSig] int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
        }

        [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IOleWindow
        {
            [PreserveSig] int GetWindow(out IntPtr phwnd);
            [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            [PreserveSig] int GetWindow(out IntPtr phwnd);
            [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);
            [PreserveSig] int InsertMenusSB(IntPtr hmenuShared, IntPtr lpMenuWidths);
            [PreserveSig] int SetMenuSB(IntPtr hmenuShared, IntPtr holemenuRes, IntPtr hwndActiveObject);
            [PreserveSig] int RemoveMenusSB(IntPtr hmenuShared);
            [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string pszStatusText);
            [PreserveSig] int EnableModelessSB([MarshalAs(UnmanagedType.Bool)] bool fEnable);
            [PreserveSig] int TranslateAcceleratorSB(IntPtr pmsg, ushort wID);
            [PreserveSig] int BrowseObject(IntPtr pidl, uint wFlags);
            [PreserveSig] int GetViewStateStream(uint grfMode, out IntPtr ppStrm);
            [PreserveSig] int GetControlWindow(uint id, out IntPtr lphwnd);
            [PreserveSig] int SendControlMsg(uint id, uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr pret);
            [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object ppshv);
        }

        [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView
        {
            [PreserveSig] int GetCurrentViewMode(out uint pViewMode);
            [PreserveSig] int SetCurrentViewMode(uint viewMode);
            [PreserveSig] int GetFolder(ref Guid riid, out IntPtr ppv);
            [PreserveSig] int Item(int iItemIndex, out IntPtr ppidl);
            [PreserveSig] int ItemCount(uint uFlags, out int pcItems);
            [PreserveSig] int Items(uint uFlags, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetSelectionMarkedItem(out int piItem);
            [PreserveSig] int GetFocusedItem(out int piItem);
            [PreserveSig] int GetItemPosition(IntPtr pidl, out NativeMethods.POINT ppt);
            [PreserveSig] int GetSpacing(ref NativeMethods.POINT ppt);
        }

        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellFolder
        {
            [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, ref uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
            [PreserveSig] int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);
            [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
            [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl, ref uint rgfInOut);
        }
    }
}
