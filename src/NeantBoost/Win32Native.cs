using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace NeantBoost
{
    public sealed class DisplayInfo
    {
        public string DeviceName { get; set; }
        public string AdapterName { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int BitsPerPel { get; set; }
        public int CurrentHz { get; set; }
        public int MaxProgressiveHz { get; set; }
        public bool CanUpgradeHz => MaxProgressiveHz > CurrentHz;
    }

    public static class Win32Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        private const int ENUM_CURRENT_SETTINGS = -1;
        private const int DM_DISPLAYFREQUENCY = 0x00400000;
        private const int CDS_UPDATEREGISTRY = 0x00000001;
        private const int CDS_TEST = 0x00000002;
        private const int CDS_NORESET = 0x10000000;
        private const int DISP_CHANGE_SUCCESSFUL = 0;

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, IntPtr lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int dwProcessId);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void EnableDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static List<DisplayInfo> GetDisplays()
        {
            var list = new List<DisplayInfo>();
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
            for (uint d = 0; EnumDisplayDevices(null, d, ref dd, 0); d++)
            {
                if ((dd.StateFlags & 1) == 0) continue; // active displays only
                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref cur)) continue;

                int maxHz = cur.dmDisplayFrequency;
                var m = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                for (int i = 0; EnumDisplaySettings(dd.DeviceName, i, ref m); i++)
                {
                    if (m.dmPelsWidth == cur.dmPelsWidth &&
                        m.dmPelsHeight == cur.dmPelsHeight &&
                        m.dmBitsPerPel == cur.dmBitsPerPel &&
                        m.dmDisplayFlags == 0 &&
                        m.dmDisplayFrequency > maxHz)
                    {
                        maxHz = m.dmDisplayFrequency;
                    }
                }

                list.Add(new DisplayInfo
                {
                    DeviceName = dd.DeviceName,
                    AdapterName = dd.DeviceString,
                    Width = cur.dmPelsWidth,
                    Height = cur.dmPelsHeight,
                    BitsPerPel = cur.dmBitsPerPel,
                    CurrentHz = cur.dmDisplayFrequency,
                    MaxProgressiveHz = maxHz
                });
            }
            return list;
        }

        public static List<string> UnlockMaxRefreshRates()
        {
            var logs = new List<string>();
            var displays = GetDisplays();
            bool anyStaged = false;

            foreach (var disp in displays)
            {
                if (!disp.CanUpgradeHz)
                {
                    logs.Add($"{disp.DeviceName}: already at native {disp.CurrentHz} Hz ({disp.Width}x{disp.Height}).");
                    continue;
                }

                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(disp.DeviceName, ENUM_CURRENT_SETTINGS, ref cur)) continue;

                cur.dmDisplayFrequency = disp.MaxProgressiveHz;
                cur.dmFields = DM_DISPLAYFREQUENCY;

                int test = ChangeDisplaySettingsEx(disp.DeviceName, ref cur, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
                if (test != DISP_CHANGE_SUCCESSFUL)
                {
                    logs.Add($"{disp.DeviceName}: skipped {disp.MaxProgressiveHz} Hz (CDS_TEST returned {test}).");
                    continue;
                }

                int stage = ChangeDisplaySettingsEx(disp.DeviceName, ref cur, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
                if (stage == DISP_CHANGE_SUCCESSFUL)
                {
                    anyStaged = true;
                    logs.Add($"{disp.DeviceName}: {disp.CurrentHz} Hz -> {disp.MaxProgressiveHz} Hz staged.");
                }
                else
                {
                    logs.Add($"{disp.DeviceName}: failed staging {disp.MaxProgressiveHz} Hz (code {stage}).");
                }
            }

            if (anyStaged)
            {
                int commit = ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                logs.Add(commit == DISP_CHANGE_SUCCESSFUL
                    ? "Committed display refresh rates and persisted to Windows registry."
                    : $"Display commit returned code {commit}.");
            }
            return logs;
        }

        // Native Windows Search COM API so folder exclusions persist across reboots
        [ComImport, Guid("7D096C5F-AC08-4F1F-BEB7-5C22C517CE39")]
        private class CSearchManager { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF69")]
        private interface ISearchManager
        {
            void GetIndexerVersionStr([MarshalAs(UnmanagedType.LPWStr)] out string ppszVersionString);
            void GetIndexerVersion(out uint pdwMajor, out uint pdwMinor);
            void GetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, out IntPtr ppValue);
            void SetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, IntPtr pValue);
            [return: MarshalAs(UnmanagedType.LPWStr)] string get_ProxyName();
            [return: MarshalAs(UnmanagedType.LPWStr)] string get_BypassList();
            void SetProxy(int sUseProxy, bool fLocalByPassProxy, uint dwPortNumber, [MarshalAs(UnmanagedType.LPWStr)] string pszProxyName, [MarshalAs(UnmanagedType.LPWStr)] string pszByPassList);
            [return: MarshalAs(UnmanagedType.Interface)] ISearchCatalogManager GetCatalog([MarshalAs(UnmanagedType.LPWStr)] string pszCatalog);
            [return: MarshalAs(UnmanagedType.LPWStr)] string get_UserAgent();
            void put_UserAgent([MarshalAs(UnmanagedType.LPWStr)] string pszUserAgent);
            bool get_UseProxy();
            bool get_LocalBypass();
            uint get_PortNumber();
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF50")]
        private interface ISearchCatalogManager
        {
            [return: MarshalAs(UnmanagedType.LPWStr)] string get_Name();
            void GetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, out IntPtr ppValue);
            void SetParameter([MarshalAs(UnmanagedType.LPWStr)] string pszName, IntPtr pValue);
            void GetCatalogStatus(out int pStatus, out int pPausedReason);
            void Reset();
            void Reindex();
            void ReindexMatchingURLs([MarshalAs(UnmanagedType.LPWStr)] string pszPattern);
            void ReindexSearchRoot([MarshalAs(UnmanagedType.LPWStr)] string pszRootURL);
            uint get_ConnectTimeout();
            void put_ConnectTimeout(uint dwConnectTimeout);
            uint get_DataTimeout();
            void put_DataTimeout(uint dwDataTimeout);
            int NumberOfItems();
            void NumberOfItemsToIndex(out int plIncrementalCount, out int plNotificationQueue, out int plHighPriorityQueue);
            [return: MarshalAs(UnmanagedType.LPWStr)] string URLBeingIndexed();
            uint GetURLIndexingState([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
            IntPtr GetPersistentItemsChangedSink();
            void RegisterViewForNotification([MarshalAs(UnmanagedType.LPWStr)] string pszView, IntPtr pViewChangedSink, out uint pdwCookie);
            void GetItemsChangedSink(IntPtr pISearchNotifyInlineSite, ref Guid riid, out IntPtr ppv, out Guid pGUIDCatalogResetSignature, out Guid pGUIDCheckPointSignature, out uint pdwLastCheckPointNumber);
            void UnregisterViewForNotification(uint dwCookie);
            void SetExtensionClusion([MarshalAs(UnmanagedType.LPWStr)] string pszExtension, bool fExclude);
            IntPtr EnumerateExcludedExtensions();
            IntPtr GetQueryHelper();
            void put_DiacriticSensitivity(bool fDiacriticSensitive);
            bool get_DiacriticSensitivity();
            [return: MarshalAs(UnmanagedType.Interface)] ISearchCrawlScopeManager GetCrawlScopeManager();
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF55")]
        private interface ISearchCrawlScopeManager
        {
            void AddDefaultScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL, [MarshalAs(UnmanagedType.Bool)] bool fInclude, uint fFollowFlags);
            void AddRoot(IntPtr pSearchRoot);
            void RemoveRoot([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
            IntPtr EnumerateRoots();
            void AddHierarchicalScope([MarshalAs(UnmanagedType.LPWStr)] string pszURL, [MarshalAs(UnmanagedType.Bool)] bool fInclude, [MarshalAs(UnmanagedType.Bool)] bool fDefault, [MarshalAs(UnmanagedType.Bool)] bool fOverrideChildren);
            void AddUserScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL, [MarshalAs(UnmanagedType.Bool)] bool fInclude, [MarshalAs(UnmanagedType.Bool)] bool fOverrideChildren, uint fFollowFlags);
            void RemoveScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszRule);
            IntPtr EnumerateScopeRules();
            [return: MarshalAs(UnmanagedType.Bool)] bool HasParentScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
            [return: MarshalAs(UnmanagedType.Bool)] bool HasChildScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
            [return: MarshalAs(UnmanagedType.Bool)] bool IncludedInCrawlScope([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
            void IncludedInCrawlScopeEx([MarshalAs(UnmanagedType.LPWStr)] string pszURL, [MarshalAs(UnmanagedType.Bool)] out bool pfIsIncluded, out int pReason);
            void RevertToDefaultScopes();
            void SaveAll();
            void GetParentScopeVersionId([MarshalAs(UnmanagedType.LPWStr)] string pszURL, out int plScopeId);
            void RemoveDefaultScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
        }

        public static bool IsPathIndexedByWindowsSearch(string folderPath)
        {
            try
            {
                string url = "file:///" + folderPath.TrimEnd('\\') + "\\";
                var mgr = (ISearchManager)new CSearchManager();
                var cat = mgr.GetCatalog("SystemIndex");
                var csm = cat.GetCrawlScopeManager();
                return csm.IncludedInCrawlScope(url);
            }
            catch
            {
                return false;
            }
        }

        public static List<string> ExcludePathsFromWindowsSearch(IEnumerable<string> folders)
        {
            var logs = new List<string>();
            try
            {
                var mgr = (ISearchManager)new CSearchManager();
                var cat = mgr.GetCatalog("SystemIndex");
                var csm = cat.GetCrawlScopeManager();
                int count = 0;
                foreach (var folder in folders)
                {
                    if (string.IsNullOrWhiteSpace(folder) || !System.IO.Directory.Exists(folder)) continue;
                    string url = "file:///" + folder.TrimEnd('\\') + "\\";
                    csm.AddUserScopeRule(url, false, true, 0);
                    count++;
                    logs.Add($"WSearch excluded: {folder}");
                }
                if (count > 0)
                {
                    csm.SaveAll();
                    logs.Add("Saved Windows Search scope rules permanently (SaveAll).");
                }
            }
            catch (Exception ex)
            {
                logs.Add($"WSearch COM exclusion skipped: {ex.Message}");
            }
            return logs;
        }
    }
}
