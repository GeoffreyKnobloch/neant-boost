using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace NeantBoost
{
    public sealed class DisplayInfo
    {
        public string DeviceName { get; set; }
        public string FriendlyName { get; set; }
        public string AdapterName { get; set; }
        public bool IsPrimary { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int BitsPerPel { get; set; }
        public int CurrentHz { get; set; }
        public int MaxProgressiveHz { get; set; }
        public List<int> SupportedHz { get; set; } = new List<int>();
        public bool CanUpgradeHz => MaxProgressiveHz > CurrentHz;
        public string ShortLabel => !string.IsNullOrWhiteSpace(FriendlyName)
            ? FriendlyName
            : DeviceName.Replace(@"\\.\", "");
    }

    public sealed class MemoryBreakdown
    {
        public double TotalGb { get; set; }
        public double InUseGb { get; set; }
        public double StandbyCacheGb { get; set; }
        public double AvailableGb { get; set; }
        public int MemoryLoadPct { get; set; }
        public uint ProcessCount { get; set; }
        public uint ThreadCount { get; set; }
        public uint HandleCount { get; set; }
    }

    public static class Win32Native
    {
        public const string Version = "3.0.0";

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

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PERFORMANCE_INFORMATION
        {
            public uint cb;
            public UIntPtr CommitTotal;
            public UIntPtr CommitLimit;
            public UIntPtr CommitPeak;
            public UIntPtr PhysicalTotal;
            public UIntPtr PhysicalAvailable;
            public UIntPtr SystemCache;
            public UIntPtr KernelTotal;
            public UIntPtr KernelPaged;
            public UIntPtr KernelNonpaged;
            public UIntPtr PageSize;
            public uint HandleCount;
            public uint ProcessCount;
            public uint ThreadCount;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct LUID_AND_ATTRIBUTES
        {
            public LUID Luid;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TOKEN_PRIVILEGES
        {
            public uint PrivilegeCount;
            public LUID_AND_ATTRIBUTES Privileges;
        }

        private const int ENUM_CURRENT_SETTINGS = -1;
        private const int DM_DISPLAYFREQUENCY = 0x00400000;
        private const int CDS_UPDATEREGISTRY = 0x00000001;
        private const int CDS_TEST = 0x00000002;
        private const int CDS_NORESET = 0x10000000;
        private const int DISP_CHANGE_SUCCESSFUL = 0;

        private const uint SPI_GETMOUSE = 0x0003;
        private const uint SPI_SETMOUSE = 0x0004;
        private const uint SPIF_UPDATEINIFILE = 0x01;
        private const uint SPIF_SENDCHANGE = 0x02;

        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint TOKEN_QUERY = 0x0008;
        private const uint SE_PRIVILEGE_ENABLED = 0x00000002;
        private const int SystemMemoryListInformation = 80;
        private const int MemoryPurgeStandbyList = 4;

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, IntPtr lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, int[] pvParam, uint fWinIni);

        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint size);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

        [DllImport("ntdll.dll")]
        private static extern int NtSetSystemInformation(int SystemInformationClass, ref int SystemInformation, int SystemInformationLength);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void EnableDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            }
            catch { }
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static MemoryBreakdown GetMemoryBreakdown()
        {
            var mb = new MemoryBreakdown();
            try
            {
                var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref ms))
                {
                    mb.TotalGb = ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    mb.AvailableGb = ms.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                    mb.InUseGb = Math.Max(0, mb.TotalGb - mb.AvailableGb);
                    mb.MemoryLoadPct = (int)ms.dwMemoryLoad;
                }
            }
            catch { }

            try
            {
                var pi = new PERFORMANCE_INFORMATION();
                uint sz = (uint)Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION));
                if (GetPerformanceInfo(out pi, sz))
                {
                    double pageBytes = (double)pi.PageSize.ToUInt64();
                    double gbDiv = 1024.0 * 1024.0 * 1024.0;
                    mb.StandbyCacheGb = Math.Min(mb.AvailableGb, (pi.SystemCache.ToUInt64() * pageBytes) / gbDiv);
                    mb.ProcessCount = pi.ProcessCount;
                    mb.ThreadCount = pi.ThreadCount;
                    mb.HandleCount = pi.HandleCount;
                }
            }
            catch { }

            return mb;
        }

        public static string FlushStandbyMemoryList()
        {
            if (!IsAdministrator())
                return "Administrator privileges are required to flush the Windows Standby RAM list.";

            var before = GetMemoryBreakdown();
            IntPtr hToken = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out hToken))
                    return "Could not open process token for standby purge.";

                if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out LUID luid))
                    return "Could not resolve SeProfileSingleProcessPrivilege.";

                var tp = new TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Privileges = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = SE_PRIVILEGE_ENABLED }
                };
                AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);

                int cmd = MemoryPurgeStandbyList;
                int ntStatus = NtSetSystemInformation(SystemMemoryListInformation, ref cmd, sizeof(int));
                if (ntStatus != 0)
                    return $"NtSetSystemInformation returned status 0x{ntStatus:X8} (standby purge skipped).";

                var after = GetMemoryBreakdown();
                double reclaimedMb = Math.Max(0, (after.AvailableGb - before.AvailableGb) * 1024.0);
                double cacheDropMb = Math.Max(0, (before.StandbyCacheGb - after.StandbyCacheGb) * 1024.0);
                double reportedMb = Math.Max(reclaimedMb, cacheDropMb);
                return $"Purged Windows Standby RAM list cleanly — ~{reportedMb:F0} MB cache released (Available RAM: {before.AvailableGb:F2} GB -> {after.AvailableGb:F2} GB).";
            }
            catch (Exception ex)
            {
                return "Standby RAM purge warning: " + ex.Message;
            }
            finally
            {
                if (hToken != IntPtr.Zero) CloseHandle(hToken);
            }
        }

        public static bool IsMouseAccelerationEnabled()
        {
            try
            {
                int[] mouseParams = new int[3];
                if (SystemParametersInfo(SPI_GETMOUSE, 0, mouseParams, 0))
                    return mouseParams[2] != 0;
            }
            catch { }
            return false;
        }

        public static bool SetMouseAcceleration(bool enabled)
        {
            try
            {
                int[] mouseParams = enabled ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 };
                return SystemParametersInfo(SPI_SETMOUSE, 0, mouseParams, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            }
            catch { return false; }
        }

        private static Dictionary<string, string> QueryMonitorFriendlyNames()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, ManufacturerName, UserFriendlyName FROM WmiMonitorID"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string inst = Convert.ToString(o["InstanceName"]) ?? "";
                        string mfg = DecodeWmiChars(o["ManufacturerName"] as ushort[]);
                        string model = DecodeWmiChars(o["UserFriendlyName"] as ushort[]);
                        string friendly = (mfg + " " + model).Trim();
                        if (string.IsNullOrWhiteSpace(friendly)) continue;

                        // Extract PnP Monitor Code like "AUS25B4" from "DISPLAY\AUS25B4\5&..."
                        string[] parts = inst.Split('\\');
                        if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]))
                            map[parts[1]] = friendly;
                    }
                }
            }
            catch { }
            return map;
        }

        private static string DecodeWmiChars(ushort[] arr)
        {
            if (arr == null || arr.Length == 0) return "";
            var sb = new StringBuilder();
            foreach (ushort c in arr)
            {
                if (c == 0) break;
                if (c >= 32 && c < 127) sb.Append((char)c);
            }
            return sb.ToString().Trim();
        }

        public static List<DisplayInfo> GetDisplays()
        {
            var list = new List<DisplayInfo>();
            var friendlyMap = QueryMonitorFriendlyNames();
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };

            for (uint d = 0; EnumDisplayDevices(null, d, ref dd, 0); d++)
            {
                if ((dd.StateFlags & 1) == 0) continue; // active displays only
                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref cur)) continue;

                int maxHz = cur.dmDisplayFrequency;
                var hzSet = new HashSet<int> { cur.dmDisplayFrequency };
                var m = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                for (int i = 0; EnumDisplaySettings(dd.DeviceName, i, ref m); i++)
                {
                    if (m.dmPelsWidth == cur.dmPelsWidth &&
                        m.dmPelsHeight == cur.dmPelsHeight &&
                        m.dmBitsPerPel == cur.dmBitsPerPel &&
                        m.dmDisplayFlags == 0)
                    {
                        hzSet.Add(m.dmDisplayFrequency);
                        if (m.dmDisplayFrequency > maxHz)
                            maxHz = m.dmDisplayFrequency;
                    }
                }

                string friendly = null;
                try
                {
                    var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                    if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0) && !string.IsNullOrWhiteSpace(mon.DeviceID))
                    {
                        // e.g. MONITOR\AUS25B4\{...}\0001
                        string[] parts = mon.DeviceID.Split('\\');
                        if (parts.Length >= 2 && friendlyMap.TryGetValue(parts[1], out string name))
                            friendly = name;
                    }
                }
                catch { }

                list.Add(new DisplayInfo
                {
                    DeviceName = dd.DeviceName,
                    FriendlyName = friendly,
                    AdapterName = dd.DeviceString,
                    IsPrimary = (dd.StateFlags & 4) != 0,
                    Width = cur.dmPelsWidth,
                    Height = cur.dmPelsHeight,
                    BitsPerPel = cur.dmBitsPerPel,
                    CurrentHz = cur.dmDisplayFrequency,
                    MaxProgressiveHz = maxHz,
                    SupportedHz = hzSet.OrderByDescending(x => x).ToList()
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
                    logs.Add($"{disp.ShortLabel}: already at native {disp.CurrentHz} Hz ({disp.Width}x{disp.Height}).");
                    continue;
                }

                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(disp.DeviceName, ENUM_CURRENT_SETTINGS, ref cur)) continue;

                cur.dmDisplayFrequency = disp.MaxProgressiveHz;
                cur.dmFields = DM_DISPLAYFREQUENCY;

                int test = ChangeDisplaySettingsEx(disp.DeviceName, ref cur, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
                if (test != DISP_CHANGE_SUCCESSFUL)
                {
                    logs.Add($"{disp.ShortLabel}: skipped {disp.MaxProgressiveHz} Hz (CDS_TEST returned {test}).");
                    continue;
                }

                int stage = ChangeDisplaySettingsEx(disp.DeviceName, ref cur, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
                if (stage == DISP_CHANGE_SUCCESSFUL)
                {
                    anyStaged = true;
                    logs.Add($"{disp.ShortLabel}: {disp.CurrentHz} Hz -> {disp.MaxProgressiveHz} Hz staged.");
                }
                else
                {
                    logs.Add($"{disp.ShortLabel}: failed staging {disp.MaxProgressiveHz} Hz (code {stage}).");
                }
            }

            if (anyStaged)
            {
                int commit = ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                logs.Add(commit == DISP_CHANGE_SUCCESSFUL
                    ? "Committed native display refresh rates and persisted to Windows registry."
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
            catch { return false; }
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
                    logs.Add("Saved Windows Search scope rules permanently (COM SaveAll).");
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
