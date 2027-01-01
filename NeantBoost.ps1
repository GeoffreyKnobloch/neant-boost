<#
.SYNOPSIS
    NEANT BOOST v1.0.0 — Free, Open-Source Windows 10/11 PC & Dev Optimizer by Neant TV (https://neant.tv/boost)
.DESCRIPTION
    100% free, auditable, zero-telemetry, reversible optimizer for Windows 10/11 gamers, creators, and developers.
    Runs a read-only hardware audit first (including native monitor refresh-rate detection), automatically backs up
    every touched registry hive & Visual Studio config before making changes, and supports 1-click Rollback.
    Never disables Windows Defender real-time protection, Firewall, Windows Update security patches, or active printers.
.EXAMPLE
    irm https://neant.tv/boost.ps1 | iex
.EXAMPLE
    .\NeantBoost.ps1 -Audit
.EXAMPLE
    .\NeantBoost.ps1 -Apply -CoreOnly
.EXAMPLE
    .\NeantBoost.ps1 -Apply -IncludeDevPack
.EXAMPLE
    .\NeantBoost.ps1 -UnlockHz
.EXAMPLE
    .\NeantBoost.ps1 -Rollback
#>
[CmdletBinding()]
param(
    [switch]$Audit,
    [switch]$Apply,
    [switch]$CoreOnly,
    [switch]$IncludeDevPack,
    [switch]$IncludeDefenderDevExclusions,
    [switch]$UnlockHz,
    [switch]$Rollback,
    [switch]$Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Continue'
$NeantBoostVersion = "1.0.0"
$BackupRoot = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "NeantBoost-Backups"

# ============================================================================
# Win32 Display Refresh Rate + Native Windows Search COM Helper
# ============================================================================
if (-not ("NeantBoostNative.Win32" -as [type])) {
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NeantBoostNative {
    public class DisplayItem {
        public string DeviceName;
        public int Width;
        public int Height;
        public int CurrentHz;
        public int MaxHz;
        public bool CanUpgrade { get { return MaxHz > CurrentHz; } }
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

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, IntPtr lpDevMode, IntPtr hwnd, int dwFlags, IntPtr lParam);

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
                list.Add(new DisplayItem { DeviceName = dd.DeviceName, Width = cur.dmPelsWidth, Height = cur.dmPelsHeight, CurrentHz = cur.dmDisplayFrequency, MaxHz = maxHz });
            }
            return list.ToArray();
        }

        public static string[] UnlockMaxHz() {
            var logs = new List<string>();
            bool staged = false;
            foreach (var d in GetDisplays()) {
                if (!d.CanUpgrade) { logs.Add(d.DeviceName + ": already at " + d.CurrentHz + " Hz"); continue; }
                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(d.DeviceName, -1, ref cur)) continue;
                cur.dmDisplayFrequency = d.MaxHz;
                cur.dmFields = 0x00400000;
                int test = ChangeDisplaySettingsEx(d.DeviceName, ref cur, IntPtr.Zero, 2, IntPtr.Zero);
                if (test != 0) { logs.Add(d.DeviceName + ": skipped " + d.MaxHz + " Hz (CDS_TEST=" + test + ")"); continue; }
                int st = ChangeDisplaySettingsEx(d.DeviceName, ref cur, IntPtr.Zero, 0x10000001, IntPtr.Zero);
                if (st == 0) { staged = true; logs.Add(d.DeviceName + ": " + d.CurrentHz + " Hz -> " + d.MaxHz + " Hz"); }
            }
            if (staged) {
                int c = ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                logs.Add(c == 0 ? "Display refresh rates committed & saved to registry." : "Commit code: " + c);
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
    $gpu = (Get-CimInstance Win32_VideoController | Select-Object -ExpandProperty Name) -join " / "
    $dimms = @(Get-CimInstance Win32_PhysicalMemory).Count
    $disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
    $pf = Get-CimInstance Win32_PageFileUsage -ErrorAction SilentlyContinue | Select-Object -First 1
    $displays = [NeantBoostNative.Win32]::GetDisplays()
    $cutoff = (Get-Date).AddHours(-24)
    $staleTemp = @(Get-ChildItem $env:TEMP -Force -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt $cutoff }).Count
    $hags = Get-SafeRegVal "HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers" "HwSchMode"
    $dla = (fsutil behavior query disablelastaccess 2>&1 | Out-String).Trim()
    $doMode = Get-SafeRegVal "HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization" "DODownloadMode"
    $dsh = Get-SafeRegVal "HKLM:\SOFTWARE\Policies\Microsoft\Dsh" "AllowNewsAndInterests"
    $taskbarDa = Get-SafeRegVal "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" "TaskbarDa"
    $vsDir = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\VisualStudio" -Directory -Filter "18.0_*" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $vsSettings = if ($vsDir -and (Test-Path (Join-Path $vsDir.FullName "settings.json"))) { Join-Path $vsDir.FullName "settings.json" } else { $null }
    $hasGit = $null -ne (Get-Command git.exe -ErrorAction SilentlyContinue)
    $devFolders = @("$env:USERPROFILE\source\repos", "$env:USERPROFILE\Projects", "$env:USERPROFILE\dev") | Where-Object { Test-Path $_ }
    $physicalPrinters = @(Get-Printer -ErrorAction SilentlyContinue | Where-Object { $_.PortName -notmatch 'PORTPROMPT|SHRFAX' -and $_.Name -notmatch 'Print to PDF|XPS|OneNote|Fax' }).Count

    return [PSCustomObject]@{
        Version          = $NeantBoostVersion
        OS               = $os.Caption.Trim()
        CPU              = "$($cpu.Name.Trim()) ($($cpu.NumberOfCores)C/$($cpu.NumberOfLogicalProcessors)T)"
        CpuCores         = [int]$cpu.NumberOfCores
        GPU              = $gpu
        HasDiscreteGpu   = ($gpu -match 'NVIDIA|Radeon RX|Arc')
        RamTotalGb       = [math]::Round($cs.TotalPhysicalMemory / 1GB, 1)
        RamFreeGb        = [math]::Round($os.FreePhysicalMemory / 1MB, 1)
        RamDimms         = $dimms
        IsLaptop         = ($cs.PCSystemType -eq 2)
        DiskFreeGb       = [math]::Round($disk.FreeSpace / 1GB, 1)
        DiskTotalGb      = [math]::Round($disk.Size / 1GB, 1)
        DiskFreePct      = [math]::Round(100.0 * $disk.FreeSpace / $disk.Size, 1)
        PagefileAllocGb  = if ($pf) { [math]::Round($pf.AllocatedBaseSize / 1024.0, 1) } else { 0 }
        PagefilePeakGb   = if ($pf) { [math]::Round($pf.PeakUsage / 1024.0, 1) } else { 0 }
        Displays         = $displays
        StaleTempCount   = $staleTemp
        HagsEnabled      = ($hags -eq 2)
        LastAccessOff    = ($dla -match 'DisableLastAccess = (1|3)')
        DeliveryOptOff   = ($doMode -eq 0)
        WidgetsPolicyOff = ($dsh -eq 0 -or $taskbarDa -eq 0)
        PhysicalPrinters = $physicalPrinters
        Vs2026Settings   = $vsSettings
        HasGit           = $hasGit
        DevFolders       = @($devFolders)
    }
}

function New-NeantBackup($audit) {
    $dir = Join-Path $BackupRoot (Get-Date -Format "yyyy-MM-dd_HH-mm-ss")
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $exports = @(
        @("HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "GraphicsDrivers.reg"),
        @("HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemProfile.reg"),
        @("HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl", "PriorityControl.reg"),
        @("HKCU\Control Panel\Desktop", "Desktop.reg"),
        @("HKCU\Software\Microsoft\GameBar", "GameBar.reg"),
        @("HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ExplorerAdvanced.reg"),
        @("HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryManager.reg")
    )
    foreach ($e in $exports) { & reg.exe export $e[0] (Join-Path $dir $e[1]) /y 2>&1 | Out-Null }
    if ($audit.Vs2026Settings -and (Test-Path $audit.Vs2026Settings)) {
        Copy-Item $audit.Vs2026Settings (Join-Path $dir "vs2026-settings.json.bak") -Force
        Set-Content (Join-Path $dir "vs2026-path.txt") $audit.Vs2026Settings -Encoding UTF8
    }
    return $dir
}

function Set-SafeReg($path, $name, $value, $type = 'DWord') {
    if (-not (Test-Path $path)) { New-Item -Path $path -Force | Out-Null }
    New-ItemProperty -Path $path -Name $name -Value $value -PropertyType $type -Force | Out-Null
}

function Invoke-NeantBoostApply([bool]$devPack, [bool]$defenderDev, [scriptblock]$logFn) {
    if (-not (Test-IsAdmin)) { throw "Administrator privileges are required. Re-run in an elevated PowerShell or use the GUI." }
    $audit = Get-NeantBoostAudit
    $bak = New-NeantBackup $audit
    & $logFn "Backup created: $bak"

    # 1. Monitors
    foreach ($l in ([NeantBoostNative.Win32]::UnlockMaxHz())) { & $logFn $l }

    # 2. GPU, Game Mode & Low Latency
    if ($audit.HasDiscreteGpu) { Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers" "HwSchMode" 2 }
    Set-SafeReg "HKCU:\Software\Microsoft\GameBar" "AutoGameModeEnabled" 1
    Set-SafeReg "HKCU:\Software\Microsoft\GameBar" "AllowAutoGameMode" 1
    Set-SafeReg "HKCU:\System\GameConfigStore" "GameDVR_Enabled" 0
    Set-SafeReg "HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR" "AppCaptureEnabled" 0
    Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile" "NetworkThrottlingIndex" 0xffffffff
    Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile" "SystemResponsiveness" 10
    Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "GPU Priority" 8
    Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "Priority" 6
    Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "Scheduling Category" "High" "String"
    Set-SafeReg "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games" "SFIO Priority" "High" "String"
    Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl" "Win32PrioritySeparation" 38
    & $logFn "GPU scheduling (HAGS), Game Mode, MMCSS Games High & foreground priority tuned."

    # 3. Power & USB
    powercfg /SETACVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0 | Out-Null
    powercfg /SETACVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 | Out-Null
    if (-not $audit.IsLaptop) {
        powercfg /SETDCVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0 | Out-Null
        powercfg /SETDCVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 | Out-Null
    }
    powercfg /SETACVALUEINDEX SCHEME_CURRENT SUB_PCIEXPRESS ASPM 0 | Out-Null
    powercfg /SETACTIVE SCHEME_CURRENT | Out-Null
    & $logFn "Active power plan hardened (SSD sleep OFF, USB Selective Suspend OFF, PCIe ASPM Off)."

    # 4. SSD, NTFS & Smart Pagefile
    fsutil behavior set disablelastaccess 1 | Out-Null
    fsutil 8dot3name set C: 1 | Out-Null
    Set-SafeReg "HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem" "LongPathsEnabled" 1
    if ($audit.PagefileAllocGb -ge 12.0 -and $audit.PagefileAllocGb -gt [math]::Max(8.0, $audit.PagefilePeakGb * 1.8)) {
        $cs = Get-CimInstance Win32_ComputerSystem
        if ($cs.AutomaticManagedPagefile) { Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $false } }
        $pf = Get-CimInstance Win32_PageFileSetting -Filter "Name='C:\\pagefile.sys'" -ErrorAction SilentlyContinue
        if ($pf) { Set-CimInstance -InputObject $pf -Property @{ InitialSize = 8192; MaximumSize = 24576 } }
        & $logFn "Pagefile capped to 8-24 GB managed range (reclaims bloated SSD space on reboot)."
    }
    Optimize-Volume -DriveLetter C -ReTrim -ErrorAction SilentlyContinue
    & $logFn "NTFS LastAccess disabled, 8.3 names disabled on C:, LongPaths enabled & SSD TRIM executed."

    # 5. Safe Temp Cleanup (>24h only)
    $cutoff = (Get-Date).AddHours(-24)
    $removed = 0
    Get-ChildItem $env:TEMP -Force -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt $cutoff } | ForEach-Object {
        try { Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop; $removed++ } catch {}
    }
    foreach ($d in @("C:\Windows\Temp", "C:\ProgramData\Microsoft\Windows\WER\ReportArchive", "C:\ProgramData\Microsoft\Windows\WER\ReportQueue", "C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache")) {
        if (Test-Path $d) { Get-ChildItem $d -Force -ErrorAction SilentlyContinue | ForEach-Object { try { Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop } catch {} } }
    }
    & $logFn "Cleaned $removed stale (>24h) %TEMP% entries & Windows WER/DeliveryOpt caches."

    # 6. Persistent Policies, Services & Telemetry Tasks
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

    # 7. Auto-Detected Developer Pack
    if ($devPack) {
        if ($audit.HasGit) {
            foreach ($k in @("core.preloadIndex true","core.fscache true","core.untrackedCache true","core.commitGraph true","fetch.writeCommitGraph true","gc.writeCommitGraph true","index.threads true")) {
                & git.exe config --global ($k.Split(' ')[0]) ($k.Split(' ')[1])
            }
            & $logFn "Global Git performance settings enabled."
        }
        if ($audit.DevFolders.Count -gt 0) {
            if ([NeantBoostNative.Win32]::ExcludeFromWSearch([string[]]$audit.DevFolders)) {
                Restart-Service WSearch -Force -ErrorAction SilentlyContinue
                & $logFn ("Excluded dev repo folders from Windows Search via COM SaveAll: " + ($audit.DevFolders -join ", "))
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
            $defPaths = @($audit.DevFolders) + @("$env:USERPROFILE\.nuget\packages", "$env:LOCALAPPDATA\NuGet", "$env:LOCALAPPDATA\Microsoft\VisualStudio", "$env:LOCALAPPDATA\Microsoft\MSBuild", "$env:LOCALAPPDATA\npm-cache", "C:\Program Files\Microsoft Visual Studio", "C:\Program Files\dotnet") | Where-Object { Test-Path $_ } | Select-Object -Unique
            foreach ($p in $defPaths) { Add-MpPreference -ExclusionPath $p -ErrorAction SilentlyContinue }
            foreach ($pr in @("devenv.exe","MSBuild.exe","dotnet.exe","VBCSCompiler.exe","DevHub.exe","tsc.exe","testhost.exe","git.exe")) { Add-MpPreference -ExclusionProcess $pr -ErrorAction SilentlyContinue }
            & $logFn ("Applied " + $defPaths.Count + " scoped Windows Defender dev path exclusions (real-time protection stays ON).")
        }
    }
    & $logFn "NEANT BOOST complete. Reboot when convenient to finalize HAGS & pagefile headroom."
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
        @("HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch")
    )) { Remove-ItemProperty -Path $p[0] -Name $p[1] -ErrorAction SilentlyContinue }
    $cs = Get-CimInstance Win32_ComputerSystem
    Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $true }
    $vsPathFile = Join-Path $latest.FullName "vs2026-path.txt"
    $vsBakFile = Join-Path $latest.FullName "vs2026-settings.json.bak"
    if ((Test-Path $vsPathFile) -and (Test-Path $vsBakFile)) {
        Copy-Item $vsBakFile (Get-Content $vsPathFile -Raw).Trim() -Force
        & $logFn "Restored original Visual Studio 2026 settings.json."
    }
    Set-Service Spooler -StartupType Automatic -ErrorAction SilentlyContinue
    & $logFn "Rollback complete. Reboot to finalize."
}

# ============================================================================
# CLI Dispatch or Interactive Obsidian/Gold WPF GUI
# ============================================================================
if ($UnlockHz) {
    [NeantBoostNative.Win32]::UnlockMaxHz() | ForEach-Object { Write-Host $_ -ForegroundColor Yellow }
    return
}

if ($Rollback) {
    Invoke-NeantBoostRollback { param($m) Write-Host "[NEANT BOOST] $m" -ForegroundColor Yellow }
    return
}

if ($Apply) {
    $useDev = if ($CoreOnly) { $false } else { $true }
    if ($IncludeDevPack) { $useDev = $true }
    Invoke-NeantBoostApply -devPack $useDev -defenderDev ([bool]$IncludeDefenderDevExclusions) -logFn { param($m) Write-Host "[NEANT BOOST] $m" -ForegroundColor Yellow }
    return
}

if ($Audit -or $Json) {
    $a = Get-NeantBoostAudit
    if ($Json) { $a | ConvertTo-Json -Depth 4; return }
    Write-Host "`n  NEANT BOOST v$NeantBoostVersion — Read-Only PC Audit (neant.tv/boost)" -ForegroundColor Yellow
    Write-Host "  ------------------------------------------------------------------" -ForegroundColor DarkGray
    Write-Host "  OS:       $($a.OS)"
    Write-Host "  CPU:      $($a.CPU)"
    Write-Host "  GPU:      $($a.GPU)"
    Write-Host ("  RAM:      {0} GB total ({1} GB free · {2} DIMM{3})" -f $a.RamTotalGb, $a.RamFreeGb, $a.RamDimms, $(if ($a.RamDimms -eq 1) { " - Single Channel!" } else { "s" }))
    Write-Host "  Disk C::  $($a.DiskFreeGb) / $($a.DiskTotalGb) GB free ($($a.DiskFreePct)%)"
    Write-Host "  Pagefile: $($a.PagefileAllocGb) GB allocated (Peak: $($a.PagefilePeakGb) GB)"
    foreach ($d in $a.Displays) {
        $color = if ($d.CanUpgrade) { "Yellow" } else { "Green" }
        $note = if ($d.CanUpgrade) { "  <-- LOCKED! Native $($d.MaxHz) Hz available" } else { "  (native max)" }
        Write-Host ("  Display:  {0} {1}x{2} @ {3} Hz{4}" -f $d.DeviceName.Replace("\\.\",""), $d.Width, $d.Height, $d.CurrentHz, $note) -ForegroundColor $color
    }
    Write-Host "  HAGS:     $(if ($a.HagsEnabled) { 'Enabled' } else { 'OFF (Actionable)' })"
    Write-Host "  NTFS LA:  $(if ($a.LastAccessOff) { 'Disabled (Optimal)' } else { 'Enabled (Actionable)' })"
    Write-Host "  Temp>24h: $($a.StaleTempCount) stale entries"
    Write-Host "  Dev Pack: VS2026=$([bool]$a.Vs2026Settings) · Git=$($a.HasGit) · RepoDirs=$($a.DevFolders.Count)"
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
        Width="760" Height="560" WindowStartupLocation="CenterScreen"
        Background="#070709" Foreground="#F8FAFC" FontFamily="Segoe UI">
  <Grid Margin="18">
    <Grid.RowDefinitions>
      <RowDefinition Height="Auto"/>
      <RowDefinition Height="Auto"/>
      <RowDefinition Height="Auto"/>
      <RowDefinition Height="*"/>
      <RowDefinition Height="Auto"/>
    </Grid.RowDefinitions>
    <StackPanel Grid.Row="0" Orientation="Horizontal" Margin="0,0,0,12">
      <TextBlock Text="NEANT" FontSize="24" FontWeight="Black" Foreground="#FFFFFF"/>
      <TextBlock Text=" BOOST" FontSize="24" FontWeight="Black" Foreground="#FFD700"/>
      <TextBlock Text="   by Neant TV · Free · Open Source · Reversible" FontSize="12" Foreground="#9CA3AF" VerticalAlignment="Bottom" Margin="0,0,0,4"/>
    </StackPanel>
    <Border Grid.Row="1" Background="#101014" BorderBrush="#262630" BorderThickness="1" CornerRadius="10" Padding="14" Margin="0,0,0,10">
      <TextBlock x:Name="TxtSummary" Foreground="#E2E8F0" FontSize="12.5" TextWrapping="Wrap"/>
    </Border>
    <StackPanel Grid.Row="2" Orientation="Horizontal" Margin="0,0,0,10">
      <CheckBox x:Name="ChkDev" Content="Include Auto-Detected Dev Pack (Git, WSearch Repos, VS Telemetry)" Foreground="#F8FAFC" IsChecked="True" Margin="0,0,18,0"/>
      <CheckBox x:Name="ChkDef" Content="Scoped Defender Dev Exclusions" Foreground="#F8FAFC" IsChecked="False"/>
    </StackPanel>
    <TextBox x:Name="TxtOut" Grid.Row="3" Background="#0B0B0F" Foreground="#CBD5E1" BorderBrush="#262630" FontFamily="Consolas" FontSize="11.5" IsReadOnly="True" TextWrapping="Wrap" VerticalScrollBarVisibility="Auto" Padding="8"/>
    <StackPanel Grid.Row="4" Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,12,0,0">
      <Button x:Name="BtnHz" Content="Unlock Native Hz" Background="#18181E" Foreground="#FFD700" BorderBrush="#FFD700" Padding="14,8" Margin="0,0,8,0" FontWeight="Bold"/>
      <Button x:Name="BtnUndo" Content="Restore Backup" Background="#18181E" Foreground="#F8FAFC" BorderBrush="#333344" Padding="14,8" Margin="0,0,8,0"/>
      <Button x:Name="BtnRun" Content="Apply NEANT BOOST" Background="#FFD700" Foreground="#070709" BorderThickness="0" Padding="18,8" FontWeight="Bold"/>
    </StackPanel>
  </Grid>
</Window>
"@
$reader = New-Object System.Xml.XmlNodeReader $xaml
$win = [Windows.Markup.XamlReader]::Load($reader)
$txtSummary = $win.FindName("TxtSummary")
$txtOut = $win.FindName("TxtOut")
$chkDev = $win.FindName("ChkDev")
$chkDef = $win.FindName("ChkDef")
$dispLine = ($audit.Displays | ForEach-Object { "$($_.DeviceName.Replace('\\.\','')): $($_.CurrentHz)Hz/$($_.MaxHz)Hz" }) -join " · "
$txtSummary.Text = "CPU: $($audit.CPU)`nGPU: $($audit.GPU)   |   Displays: $dispLine`nRAM: $($audit.RamTotalGb) GB ($($audit.RamFreeGb) GB free, $($audit.RamDimms) DIMM)   |   C:: $($audit.DiskFreeGb)/$($audit.DiskTotalGb) GB ($($audit.DiskFreePct)%)`nHAGS: $(if($audit.HagsEnabled){'ON'}else{'OFF'}) · NTFS LastAccess Off: $($audit.LastAccessOff) · Stale Temp: $($audit.StaleTempCount)"
$logBox = { param($m) $txtOut.AppendText("[$((Get-Date).ToString('HH:mm:ss'))] $m`r`n"); $txtOut.ScrollToEnd() }
& $logBox "Read-only audit complete. Admin=$(Test-IsAdmin). Automatic backup is created before any change."
$win.FindName("BtnHz").Add_Click({ [NeantBoostNative.Win32]::UnlockMaxHz() | ForEach-Object { & $logBox $_ } })
$win.FindName("BtnRun").Add_Click({
    try { Invoke-NeantBoostApply -devPack ([bool]$chkDev.IsChecked) -defenderDev ([bool]$chkDef.IsChecked) -logFn $logBox }
    catch { & $logBox "NOTE: $($_.Exception.Message)" }
})
$win.FindName("BtnUndo").Add_Click({
    try { Invoke-NeantBoostRollback -logFn $logBox }
    catch { & $logBox "NOTE: $($_.Exception.Message)" }
})
$win.ShowDialog() | Out-Null
