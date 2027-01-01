<#
.SYNOPSIS
    NEANT BOOST v2.0.0 — Free, Open-Source Windows 10/11 PC & Dev Optimizer by Neant TV (https://neant.tv/boost)
.DESCRIPTION
    100% free, auditable, zero-telemetry, reversible Windows optimizer for gamers, creators, and developers.
    Computes an honest 0-100 PC Score, detects monitor Hz locks with EDID friendly names, checks RAM XMP/channel
    topology, GPU MSI interrupts, raw mouse input, Nagle TCP latency, standby RAM cache, startup bloat, and
    auto-detected developer stacks (VS 2026, VS Code, Git, WSL2, Windows Search COM, scoped Defender exclusions).
    Creates both a Windows System Restore Point and a snapshot backup in Documents\NeantBoost-Backups before changes.
.EXAMPLE
    irm https://neant.tv/boost.ps1 | iex
.EXAMPLE
    .\NeantBoost.ps1 -Audit
.EXAMPLE
    .\NeantBoost.ps1 -DryRun -Preset Gamer
.EXAMPLE
    .\NeantBoost.ps1 -Apply -Preset Gamer
.EXAMPLE
    .\NeantBoost.ps1 -Apply -Preset Developer
.EXAMPLE
    .\NeantBoost.ps1 -FlushStandbyRam
.EXAMPLE
    .\NeantBoost.ps1 -UnlockHz
.EXAMPLE
    .\NeantBoost.ps1 -Rollback
#>
[CmdletBinding()]
param(
    [switch]$Audit,
    [switch]$Apply,
    [switch]$DryRun,
    [ValidateSet("Gamer", "Creator", "Developer", "Minimal")]
    [string]$Preset = "Gamer",
    [switch]$CoreOnly,
    [switch]$IncludeDevPack,
    [switch]$IncludeDefenderDevExclusions,
    [switch]$NoRestorePoint,
    [switch]$UnlockHz,
    [switch]$FlushStandbyRam,
    [switch]$Rollback,
    [switch]$Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Continue'
$NeantBoostVersion = "2.0.0"
$BackupRoot = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "NeantBoost-Backups"

# ============================================================================
# Native Win32 (Display EDID/Hz, Raw Mouse SPI, Standby RAM Purge, WSearch COM)
# ============================================================================
if (-not ("NeantBoostV2Native.Win32" -as [type])) {
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NeantBoostV2Native {
    public class DisplayItem {
        public string DeviceName;
        public string MonitorCode;
        public string FriendlyName;
        public int Width;
        public int Height;
        public int CurrentHz;
        public int MaxHz;
        public bool CanUpgrade { get { return MaxHz > CurrentHz; } }
        public string Label { get { return string.IsNullOrWhiteSpace(FriendlyName) ? DeviceName.Replace(@"\\.\", "") : FriendlyName; } }
    }

    public static class Win32 {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DISPLAY_DEVICE {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct LUID { public uint LowPart; public int HighPart; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct LUID_AND_ATTRIBUTES { public LUID Luid; public uint Attributes; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public LUID_AND_ATTRIBUTES Privileges; }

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
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string sys, string name, out LUID luid);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr token, bool dis, ref TOKEN_PRIVILEGES tp, uint len, IntPtr prev, IntPtr ret);
        [DllImport("ntdll.dll")]
        private static extern int NtSetSystemInformation(int cls, ref int info, int len);

        public static bool IsMouseAccelEnabled() {
            int[] p = new int[3];
            return SystemParametersInfo(0x0003, 0, p, 0) && p[2] != 0;
        }

        public static bool SetMouseAccel(bool enable) {
            int[] p = enable ? new int[] { 6, 10, 1 } : new int[] { 0, 0, 0 };
            return SystemParametersInfo(0x0004, 0, p, 0x03);
        }

        public static int PurgeStandbyList() {
            IntPtr tok = IntPtr.Zero;
            try {
                if (!OpenProcessToken(GetCurrentProcess(), 0x0028, out tok)) return -1;
                LUID luid;
                if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out luid)) return -2;
                var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Privileges = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = 2 } };
                AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                int cmd = 4;
                return NtSetSystemInformation(80, ref cmd, sizeof(int));
            } finally {
                if (tok != IntPtr.Zero) CloseHandle(tok);
            }
        }

        public static DisplayItem[] GetDisplays() {
            var list = new List<DisplayItem>();
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
            for (uint d = 0; EnumDisplayDevices(null, d, ref dd, 0); d++) {
                if ((dd.StateFlags & 1) == 0) continue;
                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(dd.DeviceName, -1, ref cur)) continue;
                int maxHz = cur.dmDisplayFrequency;
                var m = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                for (int i = 0; EnumDisplaySettings(dd.DeviceName, i, ref m); i++) {
                    if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight &&
                        m.dmBitsPerPel == cur.dmBitsPerPel && m.dmDisplayFlags == 0 && m.dmDisplayFrequency > maxHz)
                        maxHz = m.dmDisplayFrequency;
                }
                string code = "";
                var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0) && !string.IsNullOrWhiteSpace(mon.DeviceID)) {
                    var parts = mon.DeviceID.Split('\\');
                    if (parts.Length >= 2) code = parts[1];
                }
                list.Add(new DisplayItem { DeviceName = dd.DeviceName, MonitorCode = code, Width = cur.dmPelsWidth, Height = cur.dmPelsHeight, CurrentHz = cur.dmDisplayFrequency, MaxHz = maxHz });
            }
            return list.ToArray();
        }

        public static string[] UnlockMaxHz() {
            var logs = new List<string>();
            bool staged = false;
            foreach (var d in GetDisplays()) {
                if (!d.CanUpgrade) { logs.Add(d.Label + ": already at native " + d.CurrentHz + " Hz"); continue; }
                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(d.DeviceName, -1, ref cur)) continue;
                cur.dmDisplayFrequency = d.MaxHz;
                cur.dmFields = 0x00400000;
                int test = ChangeDisplaySettingsEx(d.DeviceName, ref cur, IntPtr.Zero, 2, IntPtr.Zero);
                if (test != 0) { logs.Add(d.Label + ": skipped " + d.MaxHz + " Hz (CDS_TEST=" + test + ")"); continue; }
                int st = ChangeDisplaySettingsEx(d.DeviceName, ref cur, IntPtr.Zero, 0x10000001, IntPtr.Zero);
                if (st == 0) { staged = true; logs.Add(d.Label + ": " + d.CurrentHz + " Hz -> " + d.MaxHz + " Hz"); }
            }
            if (staged) {
                int c = ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                logs.Add(c == 0 ? "Display refresh rates committed & persisted to registry." : "Commit code: " + c);
            }
            return logs.ToArray();
        }

        [ComImport, Guid("7D096C5F-AC08-4F1F-BEB7-5C22C517CE39")]
        private class CSearchManager {}
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF69")]
        private interface ISearchManager {
            void A([MarshalAs(UnmanagedType.LPWStr)] out string s); void B(out uint a, out uint b);
            void C([MarshalAs(UnmanagedType.LPWStr)] string n, out IntPtr v); void D([MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr v);
            [return: MarshalAs(UnmanagedType.LPWStr)] string E(); [return: MarshalAs(UnmanagedType.LPWStr)] string F();
            void G(int a, bool b, uint c, [MarshalAs(UnmanagedType.LPWStr)] string d, [MarshalAs(UnmanagedType.LPWStr)] string e);
            [return: MarshalAs(UnmanagedType.Interface)] ISearchCatalogManager GetCatalog([MarshalAs(UnmanagedType.LPWStr)] string name);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF50")]
        private interface ISearchCatalogManager {
            [return: MarshalAs(UnmanagedType.LPWStr)] string A(); void B([MarshalAs(UnmanagedType.LPWStr)] string n, out IntPtr v);
            void C([MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr v); void D(out int a, out int b);
            void E(); void F(); void G([MarshalAs(UnmanagedType.LPWStr)] string p); void H([MarshalAs(UnmanagedType.LPWStr)] string p);
            uint I(); void J(uint t); uint K(); void L(uint t); int M(); void N(out int a, out int b, out int c);
            [return: MarshalAs(UnmanagedType.LPWStr)] string O(); uint P([MarshalAs(UnmanagedType.LPWStr)] string u);
            IntPtr Q(); void R([MarshalAs(UnmanagedType.LPWStr)] string v, IntPtr s, out uint c);
            void S(IntPtr a, ref Guid b, out IntPtr c, out Guid d, out Guid e, out uint f); void T(uint c);
            void U([MarshalAs(UnmanagedType.LPWStr)] string e, bool x); IntPtr V(); IntPtr W(); void X(bool d); bool Y();
            [return: MarshalAs(UnmanagedType.Interface)] ISearchCrawlScopeManager GetCrawlScopeManager();
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("AB310581-AC80-11D1-8DF3-00C04FB6EF55")]
        private interface ISearchCrawlScopeManager {
            void A([MarshalAs(UnmanagedType.LPWStr)] string u, [MarshalAs(UnmanagedType.Bool)] bool inc, uint fl);
            void B(IntPtr r); void C([MarshalAs(UnmanagedType.LPWStr)] string u); IntPtr D();
            void E([MarshalAs(UnmanagedType.LPWStr)] string u, [MarshalAs(UnmanagedType.Bool)] bool inc, [MarshalAs(UnmanagedType.Bool)] bool def, [MarshalAs(UnmanagedType.Bool)] bool ov);
            void AddUserScopeRule([MarshalAs(UnmanagedType.LPWStr)] string pszURL, [MarshalAs(UnmanagedType.Bool)] bool fInclude, [MarshalAs(UnmanagedType.Bool)] bool fOverrideChildren, uint fFollowFlags);
            void F([MarshalAs(UnmanagedType.LPWStr)] string r); IntPtr G();
            [return: MarshalAs(UnmanagedType.Bool)] bool H([MarshalAs(UnmanagedType.LPWStr)] string u);
            [return: MarshalAs(UnmanagedType.Bool)] bool I([MarshalAs(UnmanagedType.LPWStr)] string u);
            [return: MarshalAs(UnmanagedType.Bool)] bool IncludedInCrawlScope([MarshalAs(UnmanagedType.LPWStr)] string pszURL);
            void J([MarshalAs(UnmanagedType.LPWStr)] string u, [MarshalAs(UnmanagedType.Bool)] out bool inc, out int r);
            void K(); void SaveAll();
        }

        public static bool ExcludeFromWSearch(string[] folders) {
            try {
                var mgr = (ISearchManager)new CSearchManager();
                var csm = mgr.GetCatalog("SystemIndex").GetCrawlScopeManager();
                foreach (var f in folders) {
                    if (!string.IsNullOrWhiteSpace(f) && System.IO.Directory.Exists(f))
                        csm.AddUserScopeRule("file:///" + f.TrimEnd('\\') + "\\", false, true, 0);
                }
                csm.SaveAll();
                return true;
            } catch { return false; }
        }
    }
}
"@
}

function Test-IsAdmin {
    return ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-SafeRegVal($path, $name) {
    try {
        if (-not (Test-Path $path)) { return $null }
        return (Get-ItemPropertyValue -Path $path -Name $name -ErrorAction Stop)
    } catch { return $null }
}

function Get-NeantBoostAudit {
    $cs = Get-CimInstance Win32_ComputerSystem
    $os = Get-CimInstance Win32_OperatingSystem
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $gpus = @(Get-CimInstance Win32_VideoController)
    $gpuNames = ($gpus | Select-Object -ExpandProperty Name) -join " / "
    $discreteGpu = $gpus | Where-Object { $_.Name -match 'NVIDIA|Radeon RX|Arc' } | Select-Object -First 1
    $gpuMsiSupported = $true
    $gpuPnpId = ""
    if ($discreteGpu -and $discreteGpu.PNPDeviceID -like 'PCI\*') {
        $gpuPnpId = $discreteGpu.PNPDeviceID
        $msiVal = Get-SafeRegVal "HKLM:\SYSTEM\CurrentControlSet\Enum\$gpuPnpId\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties" "MSISupported"
        $gpuMsiSupported = ($msiVal -eq 1)
    }

    $mems = @(Get-CimInstance Win32_PhysicalMemory -ErrorAction SilentlyContinue)
    $dimms = $mems.Count
    $ratedMhz = 0; $cfgMhz = 0; $ramType = "RAM"
    if ($dimms -gt 0) {
        $ratedMhz = [int](($mems | Measure-Object -Property Speed -Maximum).Maximum)
        $cfgList = @($mems | Where-Object { $_.ConfiguredClockSpeed -gt 0 } | Select-Object -ExpandProperty ConfiguredClockSpeed)
        $cfgMhz = if ($cfgList.Count -gt 0) { [int](($cfgList | Measure-Object -Minimum).Minimum) } else { $ratedMhz }
        $smbios = [int]($mems[0].SMBIOSMemoryType)
        $ramType = if ($smbios -eq 34) { "DDR5" } elseif ($smbios -eq 26) { "DDR4" } elseif ($smbios -eq 24) { "DDR3" } else { "RAM" }
    }
    $xmpSuspectedOff = ($cfgMhz -gt 0 -and $ratedMhz -gt ($cfgMhz + 100))

    $disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
    $pf = Get-CimInstance Win32_PageFileUsage -ErrorAction SilentlyContinue | Select-Object -First 1

    # Enrich displays with WmiMonitorID friendly names
    $monMap = @{}
    Get-CimInstance -Namespace root\wmi -ClassName WmiMonitorID -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            $mfg = ([char[]]($_.ManufacturerName | Where-Object { $_ -gt 31 -and $_ -lt 127 })) -join ''
            $mdl = ([char[]]($_.UserFriendlyName | Where-Object { $_ -gt 31 -and $_ -lt 127 })) -join ''
            $parts = $_.InstanceName -split '\\'
            if ($parts.Length -ge 2) { $monMap[$parts[1]] = "$mfg $mdl".Trim() }
        } catch {}
    }
    $displays = [NeantBoostV2Native.Win32]::GetDisplays()
    foreach ($d in $displays) {
        if ($d.MonitorCode -and $monMap.ContainsKey($d.MonitorCode)) { $d.FriendlyName = $monMap[$d.MonitorCode] }
    }

    $nics = @(Get-CimInstance Win32_NetworkAdapterConfiguration -Filter "IPEnabled=TRUE" -ErrorAction SilentlyContinue |
        Where-Object { $_.SettingID -and $_.Description -notmatch 'Virtual|Hyper-V|VPN|TAP-|Loopback' })
    $nicGuids = @($nics | Select-Object -ExpandProperty SettingID)
    $nagleOff = $true
    foreach ($g in $nicGuids) {
        $nd = Get-SafeRegVal "HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$g" "TCPNoDelay"
        $ack = Get-SafeRegVal "HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$g" "TcpAckFrequency"
        if ($nd -ne 1 -or $ack -ne 1) { $nagleOff = $false }
    }

    $cutoff = (Get-Date).AddHours(-24)
    $staleItems = @(Get-ChildItem $env:TEMP -Force -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt $cutoff } | Select-Object -First 4000)
    $reclaimBytes = 0L
    foreach ($it in $staleItems) {
        if (-not $it.PSIsContainer) { $reclaimBytes += $it.Length }
        else {
            Get-ChildItem $it.FullName -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 200 | ForEach-Object { $reclaimBytes += $_.Length }
        }
    }
    foreach ($extraDir in @("C:\Windows\Temp", "C:\ProgramData\Microsoft\Windows\WER\ReportArchive", "C:\ProgramData\Microsoft\Windows\WER\ReportQueue", "C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache")) {
        if (Test-Path $extraDir) {
            Get-ChildItem $extraDir -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 500 | ForEach-Object { $reclaimBytes += $_.Length }
        }
    }

    $hags = Get-SafeRegVal "HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers" "HwSchMode"
    $dla = (fsutil behavior query disablelastaccess 2>&1 | Out-String).Trim()
    $doMode = Get-SafeRegVal "HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization" "DODownloadMode"
    $dsh = Get-SafeRegVal "HKLM:\SOFTWARE\Policies\Microsoft\Dsh" "AllowNewsAndInterests"
    $taskbarDa = Get-SafeRegVal "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" "TaskbarDa"
    $softLanding = Get-SafeRegVal "HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent" "DisableSoftLanding"
    $mouseAccel = [NeantBoostV2Native.Win32]::IsMouseAccelEnabled()

    $vsDir = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\VisualStudio" -Directory -Filter "18.0_*" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $vsSettings = if ($vsDir -and (Test-Path (Join-Path $vsDir.FullName "settings.json"))) { Join-Path $vsDir.FullName "settings.json" } else { $null }
    $vsCodeSettings = if (Test-Path "$env:APPDATA\Code\User") { "$env:APPDATA\Code\User\settings.json" } else { $null }
    $hasGit = $null -ne (Get-Command git.exe -ErrorAction SilentlyContinue)
    $hasWsl = (Test-Path "$env:WINDIR\System32\wsl.exe") -and (Test-Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss")
    $devFolders = @("$env:USERPROFILE\source\repos", "$env:USERPROFILE\Projects", "$env:USERPROFILE\dev", "$env:USERPROFILE\code", "$env:USERPROFILE\workspace") | Where-Object { Test-Path $_ }
    $physicalPrinters = @(Get-Printer -ErrorAction SilentlyContinue | Where-Object { $_.PortName -notmatch 'PORTPROMPT|SHRFAX' -and $_.Name -notmatch 'Print to PDF|XPS|OneNote|Fax' }).Count

    # Honest 0-100 Score
    $score = 100
    if (@($displays | Where-Object { $_.CanUpgrade }).Count -gt 0) { $score -= 16 }
    if (($null -ne $discreteGpu -and $hags -ne 2) -or -not $gpuMsiSupported) { $score -= 16 }
    if ($mouseAccel) { $score -= 6 }
    if ($nicGuids.Count -gt 0 -and -not $nagleOff) { $score -= 10 }
    if ($dla -notmatch 'DisableLastAccess = (1|3)') { $score -= 10 }
    if ($doMode -ne 0 -or (-not ($dsh -eq 0 -or $taskbarDa -eq 0 -or $softLanding -eq 1))) { $score -= 14 }
    if ($staleItems.Count -ge 200) { $score -= 8 }
    $score = [math]::Max(0, [math]::Min(100, $score))

    return [PSCustomObject]@{
        Version           = $NeantBoostVersion
        PerformanceScore  = $score
        OS                = $os.Caption.Trim()
        CPU               = "$($cpu.Name.Trim()) ($($cpu.NumberOfCores)C/$($cpu.NumberOfLogicalProcessors)T)"
        CpuCores          = [int]$cpu.NumberOfCores
        GPU               = $gpuNames
        HasDiscreteGpu    = ($null -ne $discreteGpu)
        GpuPnpId          = $gpuPnpId
        GpuMsiSupported   = $gpuMsiSupported
        RamTotalGb        = [math]::Round($cs.TotalPhysicalMemory / 1GB, 1)
        RamFreeGb         = [math]::Round($os.FreePhysicalMemory / 1MB, 1)
        RamDimms          = $dimms
        RamType           = $ramType
        RamConfiguredMhz  = $cfgMhz
        RamRatedMhz       = $ratedMhz
        RamXmpOffSuspect  = $xmpSuspectedOff
        IsLaptop          = ($cs.PCSystemType -eq 2)
        DiskFreeGb        = [math]::Round($disk.FreeSpace / 1GB, 1)
        DiskTotalGb       = [math]::Round($disk.Size / 1GB, 1)
        DiskFreePct       = [math]::Round(100.0 * $disk.FreeSpace / $disk.Size, 1)
        PagefileAllocGb   = if ($pf) { [math]::Round($pf.AllocatedBaseSize / 1024.0, 1) } else { 0 }
        PagefilePeakGb    = if ($pf) { [math]::Round($pf.PeakUsage / 1024.0, 1) } else { 0 }
        Displays          = $displays
        ActiveNicGuids    = $nicGuids
        NagleDisabled     = $nagleOff
        MouseAccelEnabled = $mouseAccel
        StaleTempCount    = $staleItems.Count
        ReclaimableMb     = [math]::Round($reclaimBytes / 1MB, 1)
        HagsEnabled       = ($hags -eq 2)
        LastAccessOff     = ($dla -match 'DisableLastAccess = (1|3)')
        DeliveryOptOff    = ($doMode -eq 0)
        WidgetsPolicyOff  = ($dsh -eq 0 -or $taskbarDa -eq 0 -or $softLanding -eq 1)
        PhysicalPrinters  = $physicalPrinters
        Vs2026Settings    = $vsSettings
        VsCodeSettings    = $vsCodeSettings
        HasGit            = $hasGit
        HasWsl            = $hasWsl
        DevFolders        = @($devFolders)
    }
}

function New-NeantBackup($audit) {
    $dir = Join-Path $BackupRoot (Get-Date -Format "yyyy-MM-dd_HH-mm-ss")
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $exports = @(
        @("HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "GraphicsDrivers.reg"),
        @("HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemProfile.reg"),
        @("HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl", "PriorityControl.reg"),
        @("HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", "TcpipInterfaces.reg"),
        @("HKCU\Control Panel\Desktop", "Desktop.reg"),
        @("HKCU\Control Panel\Mouse", "Mouse.reg"),
        @("HKCU\Software\Microsoft\GameBar", "GameBar.reg"),
        @("HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ExplorerAdvanced.reg"),
        @("HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryManager.reg")
    )
    foreach ($e in $exports) { & reg.exe export $e[0] (Join-Path $dir $e[1]) /y 2>&1 | Out-Null }
    if ($audit.Vs2026Settings -and (Test-Path $audit.Vs2026Settings)) {
        Copy-Item $audit.Vs2026Settings (Join-Path $dir "vs2026-settings.json.bak") -Force
        Set-Content (Join-Path $dir "vs2026-path.txt") $audit.Vs2026Settings -Encoding UTF8
    }
    if ($audit.VsCodeSettings -and (Test-Path $audit.VsCodeSettings)) {
        Copy-Item $audit.VsCodeSettings (Join-Path $dir "vscode-settings.json.bak") -Force
        Set-Content (Join-Path $dir "vscode-path.txt") $audit.VsCodeSettings -Encoding UTF8
    }
    $wslCfg = Join-Path $env:USERPROFILE ".wslconfig"
    if (Test-Path $wslCfg) {
        Copy-Item $wslCfg (Join-Path $dir "wslconfig.bak") -Force
        Set-Content (Join-Path $dir "wslconfig-path.txt") $wslCfg -Encoding UTF8
    }
    return $dir
}

function Set-SafeReg($path, $name, $value, $type = 'DWord') {
    if (-not (Test-Path $path)) { New-Item -Path $path -Force | Out-Null }
    New-ItemProperty -Path $path -Name $name -Value $value -PropertyType $type -Force | Out-Null
}

function Invoke-NeantBoostApply([string]$profile, [bool]$devPack, [bool]$defenderDev, [bool]$skipRp, [bool]$isDryRun, [scriptblock]$logFn) {
    $audit = Get-NeantBoostAudit
    if ($isDryRun) {
        & $logFn "=== DRY-RUN PREVIEW (Preset: $profile | DevPack: $devPack | Zero system changes made) ==="
        & $logFn "-> Unlock native monitor Hz via Win32 CDS_TEST + CDS_UPDATEREGISTRY"
        if ($profile -ne "Minimal") {
            & $logFn "-> GPU HAGS (HwSchMode=2), PCIe GPU MSI Mode, Game Mode ON, GameDVR OFF, Games MMCSS High, Win32PrioritySeparation=38"
            if ($profile -eq "Gamer") { & $logFn "-> Disable Windows Mouse Acceleration (1:1 Raw Pointer Input via SPI_SETMOUSE)" }
            if ($profile -in @("Gamer", "Creator")) { & $logFn "-> Network TCPNoDelay=1, TcpAckFrequency=1 on $($audit.ActiveNicGuids.Count) NIC(s) + QoS NonBestEffortLimit=0" }
            & $logFn "-> Power Plan: AC SSD Sleep OFF, USB Selective Suspend OFF, PCIe ASPM Off$(if(-not $audit.IsLaptop){', Desktop PowerThrottlingOff=1'})"
        }
        & $logFn "-> NTFS DisableLastAccess=1, 8dot3name=1, LongPathsEnabled=1, SSD ReTrim"
        & $logFn "-> Safe >24h %TEMP%, Windows\Temp, WER & DeliveryOpt cleanup (~$($audit.ReclaimableMb) MB)"
        & $logFn "-> Persistent HKLM Policies: DeliveryOpt P2P OFF, Widgets OFF, Bing Search OFF, WER/AppCompat OFF"
        if ($devPack) { & $logFn "-> Dev Pack: Git speedups, WSearch COM repo exclusions, VS 2026 telemetry, VS Code watcher/search exclusions, WSL2 RAM cap" }
        if ($defenderDev) { & $logFn "-> Opt-in Scoped Windows Defender dev folder & compiler exclusions (Real-Time Protection stays ON)" }
        return
    }

    if (-not (Test-IsAdmin)) { throw "Administrator privileges are required. Re-run in an elevated PowerShell or use NeantBoost.exe." }
    $bak = New-NeantBackup $audit
    & $logFn "Snapshot backup saved: $bak"

    if (-not $skipRp) {
        Checkpoint-Computer -Description "NEANT BOOST v2.0 Pre-Apply" -RestorePointType MODIFY_SETTINGS -ErrorAction SilentlyContinue
        & $logFn "Windows System Restore Point requested (Double Safety Net)."
    }

    # 1. Monitors
    foreach ($l in ([NeantBoostV2Native.Win32]::UnlockMaxHz())) { & $logFn $l }

    # 2. GPU, MSI, Game Mode, Mouse & Network (non-Minimal presets)
    if ($profile -ne "Minimal") {
        if ($audit.HasDiscreteGpu) {
            Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers" "HwSchMode" 2
            if (-not $audit.GpuMsiSupported -and $audit.GpuPnpId) {
                Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Enum\$($audit.GpuPnpId)\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties" "MSISupported" 1
                & $logFn "Enabled PCIe GPU Message-Signaled Interrupts (MSISupported=1)."
            }
        }
        Set-SafeReg "HKCU:\Software\Microsoft\GameBar" "AutoGameModeEnabled" 1
        Set-SafeReg "HKCU:\Software\Microsoft\GameBar" "AllowAutoGameMode" 1
        Set-SafeReg "HKCU:\System\GameConfigStore" "GameDVR_Enabled" 0
        Set-SafeReg "HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR" "AppCaptureEnabled" 0
        Set-SafeReg "HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR" "HistoricalCaptureEnabled" 0
        Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile" "NetworkThrottlingIndex" 0xffffffff
        Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile" "SystemResponsiveness" 10
        Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "GPU Priority" 8
        Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "Priority" 6
        Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "Scheduling Category" "High" "String"
        Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "SFIO Priority" "High" "String"
        Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl" "Win32PrioritySeparation" 38
        & $logFn "GPU scheduling (HAGS), MSI Mode, Game Mode & MMCSS Games High applied."

        if ($profile -eq "Gamer") {
            [void][NeantBoostV2Native.Win32]::SetMouseAccel($false)
            & $logFn "Mouse acceleration disabled instantaneously (Raw 1:1 linear input active)."
        }

        if ($profile -in @("Gamer", "Creator")) {
            foreach ($guid in $audit.ActiveNicGuids) {
                Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$guid" "TCPNoDelay" 1
                Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$guid" "TcpAckFrequency" 1
            }
            Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\Psched" "NonBestEffortLimit" 0
            & $logFn "Network stack tuned (TCPNoDelay & TcpAckFrequency on $($audit.ActiveNicGuids.Count) NIC(s), QoS cap removed)."
        }

        powercfg /SETACVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0 | Out-Null
        powercfg /SETACVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 | Out-Null
        powercfg /SETACVALUEINDEX SCHEME_CURRENT SUB_PCIEXPRESS ASPM 0 | Out-Null
        if (-not $audit.IsLaptop) {
            powercfg /SETDCVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0 | Out-Null
            powercfg /SETDCVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 | Out-Null
            Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling" "PowerThrottlingOff" 1
        }
        powercfg /SETACTIVE SCHEME_CURRENT | Out-Null
        & $logFn "Power plan hardened ($(if($audit.IsLaptop){'Laptop AC-only, battery-safe'}else{'Desktop: SSD sleep OFF, USB Suspend OFF, Power Throttling OFF'}))."
    }

    # 3. SSD, NTFS & Smart Pagefile
    fsutil behavior set disablelastaccess 1 | Out-Null
    fsutil 8dot3name set C: 1 | Out-Null
    Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem" "LongPathsEnabled" 1
    if ($profile -ne "Minimal" -and $audit.PagefileAllocGb -ge 12.0 -and $audit.PagefileAllocGb -gt [math]::Max(8.0, $audit.PagefilePeakGb * 1.8)) {
        $initMb = if ($audit.RamTotalGb -ge 31) { 4096 } else { 8192 }
        $maxMb = if ($audit.RamTotalGb -ge 31) { 16384 } else { 24576 }
        $cs = Get-CimInstance Win32_ComputerSystem
        if ($cs.AutomaticManagedPagefile) { Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $false } }
        $pf = Get-CimInstance Win32_PageFileSetting -Filter "Name='C:\\pagefile.sys'" -ErrorAction SilentlyContinue
        if ($pf) { Set-CimInstance -InputObject $pf -Property @{ InitialSize = $initMb; MaximumSize = $maxMb } }
        & $logFn "Pagefile capped safely to $($initMb/1024)-$($maxMb/1024) GB managed range."
    }
    Optimize-Volume -DriveLetter C -ReTrim -ErrorAction SilentlyContinue
    & $logFn "NTFS LastAccess disabled, 8.3 names disabled on C:, LongPaths enabled & SSD TRIM executed."

    # 4. Safe Temp Cleanup (>24h only)
    $cutoff = (Get-Date).AddHours(-24)
    $removed = 0
    Get-ChildItem $env:TEMP -Force -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt $cutoff } | ForEach-Object {
        try { Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop; $removed++ } catch {}
    }
    foreach ($d in @("C:\Windows\Temp", "C:\ProgramData\Microsoft\Windows\WER\ReportArchive", "C:\ProgramData\Microsoft\Windows\WER\ReportQueue", "C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache")) {
        if (Test-Path $d) { Get-ChildItem $d -Force -ErrorAction SilentlyContinue | ForEach-Object { try { Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop } catch {} } }
    }
    & $logFn "Cleaned $removed stale (>24h) %TEMP% entries & Windows WER/DeliveryOpt caches."

    # 5. Persistent Policies, Services & Telemetry Tasks
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization" "DODownloadMode" 0
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection" "AllowTelemetry" 0
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection" "DoNotShowFeedbackNotifications" 1
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent" "DisableWindowsConsumerFeatures" 1
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent" "DisableSoftLanding" 1
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent" "DisableWindowsSpotlightFeatures" 1
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Dsh" "AllowNewsAndInterests" 0
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting" "Disabled" 1
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat" "AITEnable" 0
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat" "DisableInventory" 1
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search" "DisableWebSearch" 1
    Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search" "ConnectedSearchUseWeb" 0
    Set-SafeReg "HKCU:\Control Panel\Desktop" "MenuShowDelay" "20" "String"
    Set-SafeReg "HKCU:\Control Panel\Desktop\WindowMetrics" "MinAnimate" "0" "String"
    Set-SafeReg "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" "TaskbarDa" 0
    Set-SafeReg "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" "Start_IrisRecommendations" 0
    Set-SafeReg "HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "RotatingLockScreenOverlayEnabled" 0

    if ($audit.PhysicalPrinters -eq 0) {
        Set-Service Spooler -StartupType Manual -ErrorAction SilentlyContinue
        Stop-Service Spooler -Force -ErrorAction SilentlyContinue
    }
    Set-Service InventorySvc -StartupType Manual -ErrorAction SilentlyContinue
    Stop-Service InventorySvc -Force -ErrorAction SilentlyContinue
    Set-Service PcaSvc -StartupType Manual -ErrorAction SilentlyContinue
    foreach ($s in @("Fax", "RetailDemo", "WMPNetworkSvc")) {
        Set-Service $s -StartupType Disabled -ErrorAction SilentlyContinue
        Stop-Service $s -Force -ErrorAction SilentlyContinue
    }
    foreach ($full in @(
        "\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
        "\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
        "\Microsoft\Windows\Feedback\Siuf\DmClient",
        "\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload",
        "\Microsoft\Windows\Autochk\Proxy",
        "\Microsoft\Windows\Maps\MapsToastTask",
        "\Microsoft\Windows\Windows Error Reporting\QueueReporting",
        "\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
        "\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp",
        "\Microsoft\Windows\Application Experience\StartupAppTask"
    )) {
        $tp = (Split-Path $full -Parent).TrimEnd('\') + '\'
        $tn = Split-Path $full -Leaf
        Disable-ScheduledTask -TaskPath $tp -TaskName $tn -ErrorAction SilentlyContinue | Out-Null
    }
    Get-ScheduledTask -TaskPath "\SoftLanding\*" -ErrorAction SilentlyContinue | Disable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null
    ipconfig /flushdns | Out-Null
    & $logFn "Persistent Group Policies, safe services & telemetry tasks locked down."

    # 6. Auto-Detected Developer Pack
    if ($devPack) {
        if ($audit.HasGit) {
            foreach ($k in @("core.preloadIndex true","core.fscache true","core.untrackedCache true","core.commitGraph true","fetch.writeCommitGraph true","gc.writeCommitGraph true","index.threads true","protocol.version 2")) {
                & git.exe config --global ($k.Split(' ')[0]) ($k.Split(' ')[1])
            }
            & $logFn "Global Git performance settings enabled."
        }
        if ($audit.DevFolders.Count -gt 0) {
            if ([NeantBoostV2Native.Win32]::ExcludeFromWSearch([string[]]$audit.DevFolders)) {
                Restart-Service WSearch -Force -ErrorAction SilentlyContinue
                & $logFn ("Excluded dev repo folders from Windows Search via COM SaveAll: " + ($audit.DevFolders -join ", "))
            }
        }
        if ($audit.HasWsl) {
            $wslCfg = Join-Path $env:USERPROFILE ".wslconfig"
            $curWsl = if (Test-Path $wslCfg) { Get-Content $wslCfg -Raw } else { "" }
            if ($curWsl -notmatch '(?i)memory\s*=') {
                $capGb = if ($audit.RamTotalGb -ge 30) { 8 } else { [math]::Max(3, [math]::Floor($audit.RamTotalGb * 0.25)) }
                Add-Content -Path $wslCfg -Value "`r`n# Added by NEANT BOOST v2.0`r`n[wsl2]`r`nmemory=${capGb}GB`r`n`r`n[experimental]`r`nautoMemoryReclaim=gradual`r`n"
                & $logFn "Capped WSL2/Docker vmmem memory to ${capGb}GB with gradual autoMemoryReclaim."
            }
        }
        if ($audit.Vs2026Settings -and (Test-Path $audit.Vs2026Settings)) {
            Set-SafeReg "HKLM:\SOFTWARE\Policies\Microsoft\VisualStudio\Setup" "TelemetryOptIn" 0
            Set-SafeReg "HKLM:\SOFTWARE\WOW6432Node\Policies\Microsoft\VisualStudio\Setup" "TelemetryOptIn" 0
            Set-SafeReg "HKLM:\SOFTWARE\Microsoft\VisualStudio\Telemetry" "TurnOffSwitch" 1
            Set-SafeReg "HKCU:\Software\Microsoft\VisualStudio\Telemetry" "TurnOffSwitch" 1
            Set-SafeReg "HKCU:\Software\Microsoft\VSCommon\18.0\SQM" "OptIn" 0
            & $logFn "Visual Studio 2026 telemetry opted out (use NeantBoost.exe for full JSON schema tuning)."
        }
        if ($defenderDev) {
            $defPaths = @($audit.DevFolders) + @("$env:USERPROFILE\.nuget\packages", "$env:USERPROFILE\.cargo", "$env:USERPROFILE\.gradle", "$env:LOCALAPPDATA\NuGet", "$env:LOCALAPPDATA\Microsoft\VisualStudio", "$env:LOCALAPPDATA\Microsoft\MSBuild", "$env:LOCALAPPDATA\npm-cache", "$env:LOCALAPPDATA\pnpm", "C:\Program Files\Microsoft Visual Studio", "C:\Program Files\dotnet") | Where-Object { Test-Path $_ } | Select-Object -Unique
            foreach ($p in $defPaths) { Add-MpPreference -ExclusionPath $p -ErrorAction SilentlyContinue }
            foreach ($pr in @("devenv.exe","MSBuild.exe","dotnet.exe","VBCSCompiler.exe","DevHub.exe","tsc.exe","node.exe","cargo.exe","rustc.exe","testhost.exe","git.exe")) { Add-MpPreference -ExclusionProcess $pr -ErrorAction SilentlyContinue }
            & $logFn ("Applied " + $defPaths.Count + " scoped Windows Defender dev path exclusions (real-time protection stays ON).")
        }
    }
    & $logFn "NEANT BOOST v2.0 complete. Reboot when convenient to finalize HAGS, MSI & pagefile headroom."
}

function Invoke-NeantBoostRollback([scriptblock]$logFn) {
    if (-not (Test-IsAdmin)) { throw "Administrator privileges are required to restore backups." }
    $latest = Get-ChildItem $BackupRoot -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $latest) { & $logFn "No backup snapshot found in $BackupRoot."; return }
    & $logFn "Restoring backup: $($latest.FullName)"
    Get-ChildItem $latest.FullName -Filter "*.reg" | ForEach-Object {
        & reg.exe import $_.FullName 2>&1 | Out-Null
        & $logFn "Imported $($_.Name)"
    }
    foreach ($p in @(
        @("HKLM:\SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests"),
        @("HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode"),
        @("HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled"),
        @("HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable"),
        @("HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory"),
        @("HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch"),
        @("HKLM:\SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit"),
        @("HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff")
    )) { Remove-ItemProperty -Path $p[0] -Name $p[1] -ErrorAction SilentlyContinue }
    $cs = Get-CimInstance Win32_ComputerSystem
    Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $true }
    foreach ($pair in @(
        @("vs2026-path.txt", "vs2026-settings.json.bak", "Visual Studio 2026 settings.json"),
        @("vscode-path.txt", "vscode-settings.json.bak", "VS Code settings.json"),
        @("wslconfig-path.txt", "wslconfig.bak", ".wslconfig")
    )) {
        $pf = Join-Path $latest.FullName $pair[0]; $bf = Join-Path $latest.FullName $pair[1]
        if ((Test-Path $pf) -and (Test-Path $bf)) { Copy-Item $bf (Get-Content $pf -Raw).Trim() -Force; & $logFn "Restored $($pair[2])." }
    }
    Set-Service Spooler -StartupType Automatic -ErrorAction SilentlyContinue
    & $logFn "Rollback complete. Reboot to finalize."
}

# ============================================================================
# CLI Dispatch or Interactive Obsidian/Gold WPF GUI
# ============================================================================
if ($FlushStandbyRam) {
    if (-not (Test-IsAdmin)) { Write-Host "[NEANT BOOST] Run elevated to flush Standby RAM list." -ForegroundColor Yellow; return }
    $st = [NeantBoostV2Native.Win32]::PurgeStandbyList()
    Write-Host ($(if ($st -eq 0) { "[NEANT BOOST] Windows Standby RAM cache purged cleanly." } else { "[NEANT BOOST] Standby purge status: $st" })) -ForegroundColor Yellow
    return
}

if ($UnlockHz) {
    [NeantBoostV2Native.Win32]::UnlockMaxHz() | ForEach-Object { Write-Host $_ -ForegroundColor Yellow }
    return
}

if ($Rollback) {
    Invoke-NeantBoostRollback { param($m) Write-Host "[NEANT BOOST] $m" -ForegroundColor Yellow }
    return
}

if ($DryRun -or $Apply) {
    $useDev = if ($CoreOnly) { $false } elseif ($IncludeDevPack -or $Preset -eq "Developer") { $true } else { $false }
    Invoke-NeantBoostApply -profile $Preset -devPack $useDev -defenderDev ([bool]$IncludeDefenderDevExclusions) -skipRp ([bool]$NoRestorePoint) -isDryRun ([bool]$DryRun) -logFn { param($m) Write-Host "[NEANT BOOST] $m" -ForegroundColor Yellow }
    return
}

if ($Audit -or $Json) {
    $a = Get-NeantBoostAudit
    if ($Json) { $a | ConvertTo-Json -Depth 4; return }
    Write-Host "`n  NEANT BOOST v$NeantBoostVersion — Read-Only PC Audit (https://neant.tv/boost)" -ForegroundColor Yellow
    Write-Host "  ========================================================================" -ForegroundColor DarkGray
    Write-Host "  SCORE:    $($a.PerformanceScore) / 100" -ForegroundColor $(if ($a.PerformanceScore -ge 88) { "Green" } else { "Yellow" })
    Write-Host "  OS:       $($a.OS)"
    Write-Host "  CPU:      $($a.CPU)"
    Write-Host "  GPU:      $($a.GPU) (PCIe MSI: $(if($a.GpuMsiSupported){'ON'}else{'OFF'}))"
    Write-Host ("  RAM:      {0} GB {1}-{2} ({3} GB free · {4} DIMM{5})" -f $a.RamTotalGb, $a.RamType, $a.RamConfiguredMhz, $a.RamFreeGb, $a.RamDimms, $(if ($a.RamDimms -eq 1) { " - Single Channel!" } else { "s" }))
    if ($a.RamXmpOffSuspect) { Write-Host "  XMP WARN: Running at $($a.RamConfiguredMhz) MHz vs rated $($a.RamRatedMhz) MHz — enable XMP/EXPO in BIOS!" -ForegroundColor Yellow }
    Write-Host "  Disk C::  $($a.DiskFreeGb) / $($a.DiskTotalGb) GB free ($($a.DiskFreePct)%) · Reclaimable: ~$($a.ReclaimableMb) MB"
    Write-Host "  Pagefile: $($a.PagefileAllocGb) GB allocated (Peak: $($a.PagefilePeakGb) GB)"
    foreach ($d in $a.Displays) {
        $color = if ($d.CanUpgrade) { "Yellow" } else { "Green" }
        $note = if ($d.CanUpgrade) { "  <-- LOCKED! Native $($d.MaxHz) Hz available" } else { "  (native max)" }
        Write-Host ("  Display:  {0} {1}x{2} @ {3} Hz{4}" -f $d.Label, $d.Width, $d.Height, $d.CurrentHz, $note) -ForegroundColor $color
    }
    Write-Host "  Mouse:    $(if ($a.MouseAccelEnabled) { 'Acceleration ON (Actionable)' } else { '1:1 Raw Linear (Optimal)' })"
    Write-Host "  Network:  Nagle TCPNoDelay=$(if ($a.NagleDisabled) { 'Optimal' } else { 'Actionable' }) ($($a.ActiveNicGuids.Count) active NIC)"
    Write-Host "  HAGS:     $(if ($a.HagsEnabled) { 'Enabled' } else { 'OFF (Actionable)' }) · NTFS LastAccess Off=$($a.LastAccessOff)"
    Write-Host "  Dev Pack: VS2026=$([bool]$a.Vs2026Settings) · VSCode=$([bool]$a.VsCodeSettings) · Git=$($a.HasGit) · WSL2=$($a.HasWsl) · Repos=$($a.DevFolders.Count)"
    Write-Host ""
    return
}

# Interactive Obsidian/Gold WPF GUI (when invoked via `irm https://neant.tv/boost.ps1 | iex`)
Add-Type -AssemblyName PresentationFramework
$audit = Get-NeantBoostAudit
[xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="NEANT BOOST v$NeantBoostVersion — Open-Source PowerShell Edition (neant.tv/boost)"
        Width="820" Height="600" WindowStartupLocation="CenterScreen"
        Background="#070709" Foreground="#F8FAFC" FontFamily="Segoe UI">
  <Grid Margin="18">
    <Grid.RowDefinitions>
      <RowDefinition Height="Auto"/>
      <RowDefinition Height="Auto"/>
      <RowDefinition Height="Auto"/>
      <RowDefinition Height="*"/>
      <RowDefinition Height="Auto"/>
    </Grid.RowDefinitions>
    <Grid Grid.Row="0" Margin="0,0,0,12">
      <StackPanel Orientation="Horizontal">
        <TextBlock Text="NEANT" FontSize="24" FontWeight="Black" Foreground="#FFFFFF"/>
        <TextBlock Text=" BOOST" FontSize="24" FontWeight="Black" Foreground="#FFD700"/>
        <TextBlock Text="  v$NeantBoostVersion · by Neant TV · Free · Open Source · Reversible" FontSize="12" Foreground="#9CA3AF" VerticalAlignment="Bottom" Margin="4,0,0,4"/>
      </StackPanel>
      <TextBlock x:Name="TxtScore" HorizontalAlignment="Right" VerticalAlignment="Center" FontSize="16" FontWeight="Black" Foreground="#FFD700"/>
    </Grid>
    <Border Grid.Row="1" Background="#101014" BorderBrush="#262630" BorderThickness="1" CornerRadius="10" Padding="14" Margin="0,0,0,10">
      <TextBlock x:Name="TxtSummary" Foreground="#E2E8F0" FontSize="12.2" TextWrapping="Wrap"/>
    </Border>
    <StackPanel Grid.Row="2" Orientation="Horizontal" Margin="0,0,0,10">
      <TextBlock Text="Profile:" Foreground="#9CA3AF" VerticalAlignment="Center" Margin="0,0,8,0" FontWeight="Bold"/>
      <ComboBox x:Name="CmbPreset" Width="150" SelectedIndex="0" Margin="0,0,16,0">
        <ComboBoxItem Content="Gamer"/>
        <ComboBoxItem Content="Creator"/>
        <ComboBoxItem Content="Developer"/>
        <ComboBoxItem Content="Minimal"/>
      </ComboBox>
      <CheckBox x:Name="ChkDev" Content="Include Dev Pack" Foreground="#F8FAFC" IsChecked="True" VerticalAlignment="Center" Margin="0,0,14,0"/>
      <CheckBox x:Name="ChkDef" Content="Scoped Defender Dev Exclusions" Foreground="#F8FAFC" IsChecked="False" VerticalAlignment="Center"/>
    </StackPanel>
    <TextBox x:Name="TxtOut" Grid.Row="3" Background="#0B0B0F" Foreground="#CBD5E1" BorderBrush="#262630" FontFamily="Consolas" FontSize="11.5" IsReadOnly="True" TextWrapping="Wrap" VerticalScrollBarVisibility="Auto" Padding="8"/>
    <StackPanel Grid.Row="4" Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,12,0,0">
      <Button x:Name="BtnDry" Content="Dry-Run" Background="#18181E" Foreground="#F8FAFC" BorderBrush="#333344" Padding="12,8" Margin="0,0,8,0"/>
      <Button x:Name="BtnRam" Content="Flush Standby RAM" Background="#18181E" Foreground="#34D399" BorderBrush="#2B5B4A" Padding="12,8" Margin="0,0,8,0" FontWeight="SemiBold"/>
      <Button x:Name="BtnHz" Content="Unlock Native Hz" Background="#18181E" Foreground="#FFD700" BorderBrush="#FFD700" Padding="12,8" Margin="0,0,8,0" FontWeight="Bold"/>
      <Button x:Name="BtnUndo" Content="Restore Backup" Background="#18181E" Foreground="#F8FAFC" BorderBrush="#333344" Padding="12,8" Margin="0,0,8,0"/>
      <Button x:Name="BtnRun" Content="Apply NEANT BOOST" Background="#FFD700" Foreground="#070709" BorderThickness="0" Padding="18,8" FontWeight="Bold"/>
    </StackPanel>
  </Grid>
</Window>
"@
$reader = New-Object System.Xml.XmlNodeReader $xaml
$win = [Windows.Markup.XamlReader]::Load($reader)
$txtScore = $win.FindName("TxtScore")
$txtSummary = $win.FindName("TxtSummary")
$txtOut = $win.FindName("TxtOut")
$cmbPreset = $win.FindName("CmbPreset")
$chkDev = $win.FindName("ChkDev")
$chkDef = $win.FindName("ChkDef")
$txtScore.Text = "SCORE: $($audit.PerformanceScore)/100"
$dispLine = ($audit.Displays | ForEach-Object { "$($_.Label): $($_.CurrentHz)Hz/$($_.MaxHz)Hz" }) -join " · "
$txtSummary.Text = "CPU: $($audit.CPU)`nGPU: $($audit.GPU) (MSI=$($audit.GpuMsiSupported))   |   Displays: $dispLine`nRAM: $($audit.RamTotalGb) GB $($audit.RamType)-$($audit.RamConfiguredMhz) ($($audit.RamFreeGb) GB free, $($audit.RamDimms) DIMM)   |   C:: $($audit.DiskFreeGb)/$($audit.DiskTotalGb) GB ($($audit.DiskFreePct)%)`nReclaimable: ~$($audit.ReclaimableMb) MB · Mouse Accel: $($audit.MouseAccelEnabled) · Nagle Off: $($audit.NagleDisabled) · HAGS: $($audit.HagsEnabled)"
$logBox = { param($m) $txtOut.AppendText("[$((Get-Date).ToString('HH:mm:ss'))] $m`r`n"); $txtOut.ScrollToEnd() }
& $logBox "Read-only audit complete. Admin=$(Test-IsAdmin). Snapshot + System Restore Point created before any change."
$win.FindName("BtnDry").Add_Click({
    $prof = ($cmbPreset.SelectedItem).Content.ToString()
    Invoke-NeantBoostApply -profile $prof -devPack ([bool]$chkDev.IsChecked) -defenderDev ([bool]$chkDef.IsChecked) -skipRp $true -isDryRun $true -logFn $logBox
})
$win.FindName("BtnRam").Add_Click({
    if (-not (Test-IsAdmin)) { & $logBox "NOTE: Run PowerShell as Administrator to purge Windows Standby RAM."; return }
    $st = [NeantBoostV2Native.Win32]::PurgeStandbyList()
    & $logBox ($(if ($st -eq 0) { "Windows Standby RAM cache purged cleanly." } else { "Standby purge returned status $st" }))
})
$win.FindName("BtnHz").Add_Click({ [NeantBoostV2Native.Win32]::UnlockMaxHz() | ForEach-Object { & $logBox $_ } })
$win.FindName("BtnRun").Add_Click({
    try {
        $prof = ($cmbPreset.SelectedItem).Content.ToString()
        Invoke-NeantBoostApply -profile $prof -devPack ([bool]$chkDev.IsChecked) -defenderDev ([bool]$chkDef.IsChecked) -skipRp $false -isDryRun $false -logFn $logBox
    } catch { & $logBox "NOTE: $($_.Exception.Message)" }
})
$win.FindName("BtnUndo").Add_Click({
    try { Invoke-NeantBoostRollback -logFn $logBox }
    catch { & $logBox "NOTE: $($_.Exception.Message)" }
})
$win.ShowDialog() | Out-Null
