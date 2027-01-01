using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace NeantBoost
{
    public static class OptimizationEngine
    {
        public static string BackupRoot =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NeantBoost-Backups");

        public static string GetLatestBackupDir()
        {
            if (!Directory.Exists(BackupRoot)) return null;
            return Directory.GetDirectories(BackupRoot)
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        public static string FormatDryRunPlan(SystemAuditReport audit, IEnumerable<string> selectedIds)
        {
            var ids = new HashSet<string>(selectedIds ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            sb.AppendLine($"NEANT BOOST v{Win32Native.Version} — DRY-RUN PREVIEW (Zero system changes made)");
            sb.AppendLine(new string('=', 72));
            foreach (var f in audit.Findings.Where(x => ids.Contains(x.Id)))
            {
                sb.AppendLine($"[{f.Category.ToUpperInvariant()}] {f.Title}");
                foreach (var act in f.ExactActions)
                    sb.AppendLine($"   -> {act}");
            }
            if (ids.Count == 0)
                sb.AppendLine("No optimizations currently selected.");
            return sb.ToString();
        }

        public static bool SetStartupItemEnabled(StartupItem item, bool enable, Action<string> log)
        {
            if (item == null || item.IsProtected) return false;
            try
            {
                RegistryHive hive = item.Scope == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = root.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true))
                {
                    byte[] data = new byte[12];
                    if (enable)
                    {
                        data[0] = 0x02; // Official Task Manager Enabled flag
                    }
                    else
                    {
                        data[0] = 0x03; // Official Task Manager Disabled flag + FILETIME timestamp
                        byte[] ft = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
                        Buffer.BlockCopy(ft, 0, data, 4, 8);
                    }
                    key.SetValue(item.Name, data, RegistryValueKind.Binary);
                }
                item.IsEnabled = enable;
                log?.Invoke($"Startup [{item.Scope}] {item.Name} -> {(enable ? "ENABLED" : "DISABLED")} (Task Manager synced).");
                return true;
            }
            catch (Exception ex)
            {
                log?.Invoke($"Startup toggle requires Administrator for HKLM or failed: {ex.Message}");
                return false;
            }
        }

        public static List<string> SelectGoalPlan(SystemAuditReport audit, string goal)
        {
            var result = new List<string>();
            if (audit == null) return result;
            string g = (goal ?? "gaming").ToLowerInvariant();

            if (g == "express")
            {
                string coreTag = (audit.HasDiscreteGpu && !audit.IsLaptop) ? "gamer" : "creator";
                foreach (var f in audit.Findings)
                {
                    if (f.Status != "ACTIONABLE") continue;
                    if (f.Id == "dev_defender") continue;
                    if (f.Category == "core" && f.Presets != null && f.Presets.Contains(coreTag))
                        result.Add(f.Id);
                    else if (f.Category == "dev")
                        result.Add(f.Id);
                }
                return result;
            }

            if (g == "balanced")
            {
                var safeCore = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "display_hz", "gpu_latency", "power_usb", "ssd_ntfs", "smart_pagefile", "safe_cleanup", "privacy_bloat"
                };
                foreach (var f in audit.Findings)
                {
                    if (f.Status == "ACTIONABLE" && safeCore.Contains(f.Id))
                        result.Add(f.Id);
                }
                return result;
            }

            string presetTag = g == "workdev" ? "developer"
                             : g == "creator" ? "creator"
                             : g == "minimal" ? "minimal"
                             : "gamer";
            foreach (var f in audit.Findings)
            {
                if (f.Status != "ACTIONABLE") continue;
                if (f.Id == "dev_defender") continue;
                if (f.Presets != null && f.Presets.Contains(presetTag))
                    result.Add(f.Id);
            }
            return result;
        }

        public static void ApplyPlan(
            IEnumerable<string> selectedIds,
            bool createRestorePoint,
            Action<string> log,
            bool flushStandbyRam = false,
            Action<int, string> progress = null)
        {
            var ids = new HashSet<string>(selectedIds ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (ids.Count == 0 && !flushStandbyRam)
            {
                log("No optimizations selected.");
                return;
            }

            progress?.Invoke(8, "Verifying hardware & safety checks...");
            var audit = SystemAuditor.RunAudit();
            bool needsAdmin = flushStandbyRam || audit.Findings.Any(f => ids.Contains(f.Id) && f.RequiresAdmin);
            if (needsAdmin && !Win32Native.IsAdministrator())
            {
                log("ERROR: Administrator privileges are required for the selected system optimizations.");
                return;
            }

            // Fast maintenance path when PC is already peak-tuned (0 tweaks needed, just Standby RAM + stale temp)
            if (ids.Count == 0 && flushStandbyRam)
            {
                if (audit.ReclaimableMb >= 25.0)
                {
                    progress?.Invoke(45, "Cleaning old temporary files...");
                    CleanStaleTemp(log);
                }
                progress?.Invoke(78, "Flushing Windows Standby RAM cache...");
                log(Win32Native.FlushStandbyMemoryList());
                progress?.Invoke(100, "Quick RAM & cache refresh complete.");
                log($"=== NEANT BOOST v{Win32Native.Version} QUICK REFRESH COMPLETE ===");
                return;
            }

            progress?.Invoke(14, "Saving automatic snapshot backup...");
            string backupDir = CreateBackupSnapshot(audit, log);
            log($"Snapshot backup saved: {backupDir}");

            if (createRestorePoint && needsAdmin && Win32Native.IsAdministrator())
            {
                progress?.Invoke(24, "Creating Windows System Restore Point...");
                log("Creating Windows System Restore Point (Double Safety Net)...");
                RunPowerShell($"Checkpoint-Computer -Description 'NEANT BOOST v{Win32Native.Version} Pre-Apply' -RestorePointType MODIFY_SETTINGS -ErrorAction SilentlyContinue", log);
                log("System Restore Point checkpoint requested (skipped silently if System Restore is disabled on C:).");
            }

            if (ids.Contains("display_hz"))
            {
                progress?.Invoke(34, "Unlocking native monitor refresh rates...");
                log("=== Unlocking Native Monitor Refresh Rates ===");
                foreach (var line in Win32Native.UnlockMaxRefreshRates()) log(line);
            }

            if (ids.Contains("gpu_latency"))
            {
                progress?.Invoke(44, "Tuning GPU HAGS, MSI Mode & game scheduler...");
                if (audit.HasDiscreteGpu)
                {
                    SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, log);
                    if (!audit.GpuMsiSupported && !string.IsNullOrEmpty(audit.GpuPnpId) &&
                        audit.GpuPnpId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase))
                    {
                        string msiKey = $@"SYSTEM\CurrentControlSet\Enum\{audit.GpuPnpId}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties";
                        SetRegDword(RegistryHive.LocalMachine, msiKey, "MSISupported", 1, log);
                    }
                }
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1, log);
                SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", 10, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", 8, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority", 6, log);
                SetRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Scheduling Category", "High", log);
                SetRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "SFIO Priority", "High", log);
                SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38, log);
            }

            if (ids.Contains("mouse_raw"))
            {
                progress?.Invoke(52, "Applying 1:1 raw mouse input...");
                log("=== Applying Raw 1:1 Mouse Input (Disabling Enhance Pointer Precision) ===");
                bool ok = Win32Native.SetMouseAcceleration(false);
                log(ok ? "Mouse acceleration disabled live (1:1 linear pointer input active immediately)." : "Mouse accel update skipped.");
            }

            if (ids.Contains("network_latency"))
            {
                progress?.Invoke(58, "Optimizing low-latency network stack...");
                log("=== Tuning Competitive Network Stack (TCPNoDelay & QoS) ===");
                foreach (var guid in audit.ActiveNicGuids)
                {
                    string key = $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{guid}";
                    SetRegDword(RegistryHive.LocalMachine, key, "TCPNoDelay", 1, log);
                    SetRegDword(RegistryHive.LocalMachine, key, "TcpAckFrequency", 1, log);
                }
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit", 0, log);
                RunSilent("ipconfig.exe", "/flushdns");
                log($"Applied TCPNoDelay + TcpAckFrequency across {audit.ActiveNicGuids.Count} active NIC(s) and set QoS reserve to 0%.");
            }

            if (ids.Contains("power_usb"))
            {
                progress?.Invoke(64, "Tuning power plan & USB anti-stutter...");
                log("=== Tuning Power Plan & USB Anti-Stutter ===");
                RunSilent("powercfg.exe", "/SETACVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0");
                RunSilent("powercfg.exe", "/SETACVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                RunSilent("powercfg.exe", "/SETACVALUEINDEX SCHEME_CURRENT SUB_PCIEXPRESS ASPM 0");
                if (!audit.IsLaptop)
                {
                    RunSilent("powercfg.exe", "/SETDCVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0");
                    RunSilent("powercfg.exe", "/SETDCVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                    SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1, log);
                }
                RunSilent("powercfg.exe", "/SETACTIVE SCHEME_CURRENT");
                log(audit.IsLaptop
                    ? "Laptop AC profile tuned (battery DC savings preserved)."
                    : "Desktop power plan tuned: SSD sleep OFF, USB Selective Suspend OFF, PCIe ASPM Off, Power Throttling OFF.");
            }

            if (ids.Contains("ssd_ntfs"))
            {
                progress?.Invoke(70, "Accelerating SSD & NTFS I/O...");
                log("=== Applying SSD & NTFS I/O Acceleration ===");
                log("NTFS LastAccess: " + RunCapture("fsutil.exe", "behavior set disablelastaccess 1").Trim());
                log("NTFS 8.3 names: " + RunCapture("fsutil.exe", "8dot3name set C: 1").Trim());
                SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", 1, log);
                RunPowerShell("Optimize-Volume -DriveLetter C -ReTrim -ErrorAction SilentlyContinue", log);
                log("SSD ReTrim requested on C:.");
            }

            if (ids.Contains("smart_pagefile"))
            {
                int initMb = audit.RamTotalGb >= 31 ? 4096 : 8192;
                int maxMb = audit.RamTotalGb >= 31 ? 16384 : 24576;
                log($"=== Configuring Smart Managed Pagefile ({initMb / 1024} GB - {maxMb / 1024} GB) ===");
                RunPowerShell(
                    "$cs = Get-CimInstance Win32_ComputerSystem; " +
                    "if ($cs.AutomaticManagedPagefile) { Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $false } }; " +
                    "$pf = Get-CimInstance Win32_PageFileSetting -Filter \"Name='C:\\\\pagefile.sys'\" -ErrorAction SilentlyContinue; " +
                    $"if ($pf) {{ Set-CimInstance -InputObject $pf -Property @{{ InitialSize = {initMb}; MaximumSize = {maxMb} }} }} " +
                    $"else {{ New-CimInstance -ClassName Win32_PageFileSetting -Property @{{ Name='C:\\\\pagefile.sys'; InitialSize={initMb}; MaximumSize={maxMb} }} | Out-Null }}",
                    log);
                log($"Pagefile configured to {initMb:N0} MB initial / {maxMb:N0} MB max (takes effect on next reboot).");
            }

            if (ids.Contains("safe_cleanup"))
            {
                progress?.Invoke(76, "Cleaning stale temporary files (>24h)...");
                log("=== Running Deep Safe Temp & Cache Cleanup (>24h only) ===");
                CleanStaleTemp(log);
                CleanDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), log);
                CleanDir(@"C:\ProgramData\Microsoft\Windows\WER\ReportArchive", log);
                CleanDir(@"C:\ProgramData\Microsoft\Windows\WER\ReportQueue", log);
                CleanDir(@"C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache", log);
            }

            if (ids.Contains("privacy_bloat"))
            {
                progress?.Invoke(82, "Locking telemetry, P2P updates & widgets off...");
                log("=== Applying Persistent Telemetry, P2P Update, Widgets & UI Lockdown ===");
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsSpotlightFeatures", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", 0, log);

                SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "20", log);
                SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338393Enabled", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDeviceSearchHistoryEnabled", 0, log);

                if (audit.PhysicalPrinterCount == 0)
                    ConfigureService("Spooler", "Manual", true, log);
                else
                    log($"Kept Print Spooler intact ({audit.PhysicalPrinterCount} physical printer(s) detected).");

                ConfigureService("InventorySvc", "Manual", true, log);
                ConfigureService("PcaSvc", "Manual", false, log);
                ConfigureService("Fax", "Disabled", true, log);
                ConfigureService("RetailDemo", "Disabled", true, log);
                ConfigureService("WMPNetworkSvc", "Disabled", true, log);

                DisableTelemetryTasks(log);
                RunSilent("ipconfig.exe", "/flushdns");
            }

            if (ids.Contains("dev_vs2026") && audit.HasVisualStudio2026)
            {
                log("=== Optimizing Visual Studio 2026 Unified Settings & Telemetry ===");
                ApplyVisualStudio2026Optimizations(audit, log);
            }

            if (ids.Contains("dev_vscode") && audit.HasVsCode)
            {
                log("=== Optimizing VS Code File Watchers, Search & Telemetry ===");
                ApplyVsCodeOptimizations(audit, log);
            }

            if (ids.Contains("dev_git") && audit.HasGit)
            {
                log("=== Applying Global Git Performance Settings ===");
                string[] pairs =
                {
                    "core.preloadIndex true",
                    "core.fscache true",
                    "core.untrackedCache true",
                    "core.commitGraph true",
                    "fetch.writeCommitGraph true",
                    "gc.writeCommitGraph true",
                    "index.threads true",
                    "protocol.version 2"
                };
                foreach (var pair in pairs)
                {
                    RunSilent("git.exe", "config --global " + pair);
                    log("git config --global " + pair);
                }
            }

            if (ids.Contains("dev_wsl2") && audit.HasWsl)
            {
                log("=== Applying Smart WSL2 / Docker Desktop Memory Cap (.wslconfig) ===");
                ApplyWsl2MemoryCap(audit, log);
            }

            if (ids.Contains("dev_defender"))
            {
                log("=== Adding Scoped Windows Defender Dev Exclusions (Real-Time Protection Stays ON) ===");
                ApplyDefenderDevExclusions(audit, log);
            }

            if (ids.Contains("dev_wsearch") && audit.DetectedDevFolders.Count > 0)
            {
                progress?.Invoke(89, "Excluding dev folders from Windows Search...");
                log("=== Excluding Dev Repo Folders from Windows Search (COM SaveAll) ===");
                foreach (var line in Win32Native.ExcludePathsFromWindowsSearch(audit.DetectedDevFolders)) log(line);
                RunPowerShell("Restart-Service WSearch -Force -ErrorAction SilentlyContinue", log);
            }

            if (flushStandbyRam && Win32Native.IsAdministrator())
            {
                progress?.Invoke(94, "Flushing Windows Standby RAM cache...");
                log("=== Flushing Windows Standby RAM Cache ===");
                log(Win32Native.FlushStandbyMemoryList());
            }

            progress?.Invoke(100, "Optimization complete.");
            log($"=== NEANT BOOST v{Win32Native.Version} COMPLETE — Reboot when convenient to finalize kernel/pagefile/HAGS changes ===");
        }

        public static void RestoreLatestBackup(Action<string> log)
        {
            string dir = GetLatestBackupDir();
            if (string.IsNullOrEmpty(dir))
            {
                log("No NEANT BOOST backup snapshot found in Documents\\NeantBoost-Backups.");
                return;
            }
            if (!Win32Native.IsAdministrator())
            {
                log("ERROR: Administrator privileges are required to restore registry & service backups.");
                return;
            }

            log($"=== Restoring Backup Snapshot: {dir} ===");
            foreach (var regFile in Directory.GetFiles(dir, "*.reg"))
            {
                RunSilent("reg.exe", $"import \"{regFile}\"");
                log("Imported registry backup: " + Path.GetFileName(regFile));
            }

            // Restore policy keys added by NEANT BOOST
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit");
            DeleteRegValueIfPresent(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff");

            RunPowerShell("$cs = Get-CimInstance Win32_ComputerSystem; Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $true }", log);
            log("Restored Windows automatic pagefile management.");

            RestoreConfigPair(dir, "vs2026-path.txt", "vs2026-settings.json.bak", "Visual Studio 2026 settings.json", log);
            RestoreConfigPair(dir, "vscode-path.txt", "vscode-settings.json.bak", "VS Code settings.json", log);
            RestoreConfigPair(dir, "wslconfig-path.txt", "wslconfig.bak", ".wslconfig", log);

            ConfigureService("Spooler", "Automatic", false, log);
            log("=== Rollback complete. Reboot to finalize restored settings. ===");
        }

        private static void RestoreConfigPair(string dir, string pathFile, string bakFile, string label, Action<string> log)
        {
            string p = Path.Combine(dir, pathFile);
            string b = Path.Combine(dir, bakFile);
            if (File.Exists(p) && File.Exists(b))
            {
                string dest = File.ReadAllText(p, Encoding.UTF8).Trim();
                if (!string.IsNullOrEmpty(dest) && Directory.Exists(Path.GetDirectoryName(dest)))
                {
                    File.Copy(b, dest, true);
                    log("Restored original " + label + ".");
                }
            }
        }

        private static string CreateBackupSnapshot(SystemAuditReport audit, Action<string> log)
        {
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string dir = Path.Combine(BackupRoot, stamp);
            Directory.CreateDirectory(dir);

            var exports = new[]
            {
                new[] { @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "GraphicsDrivers.reg" },
                new[] { @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemProfile.reg" },
                new[] { @"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl", "PriorityControl.reg" },
                new[] { @"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", "TcpipInterfaces.reg" },
                new[] { @"HKCU\Control Panel\Desktop", "Desktop.reg" },
                new[] { @"HKCU\Control Panel\Mouse", "Mouse.reg" },
                new[] { @"HKCU\Software\Microsoft\GameBar", "GameBar.reg" },
                new[] { @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ExplorerAdvanced.reg" },
                new[] { @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryManager.reg" },
                new[] { @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "StartupApprovedHKCU.reg" }
            };
            foreach (var e in exports)
                RunSilent("reg.exe", $"export \"{e[0]}\" \"{Path.Combine(dir, e[1])}\" /y");

            if (audit.HasVisualStudio2026 && File.Exists(audit.Vs2026SettingsPath))
            {
                File.Copy(audit.Vs2026SettingsPath, Path.Combine(dir, "vs2026-settings.json.bak"), true);
                File.WriteAllText(Path.Combine(dir, "vs2026-path.txt"), audit.Vs2026SettingsPath, Encoding.UTF8);
            }
            if (audit.HasVsCode && File.Exists(audit.VsCodeSettingsPath))
            {
                File.Copy(audit.VsCodeSettingsPath, Path.Combine(dir, "vscode-settings.json.bak"), true);
                File.WriteAllText(Path.Combine(dir, "vscode-path.txt"), audit.VsCodeSettingsPath, Encoding.UTF8);
            }
            if (audit.HasWsl && File.Exists(audit.WslConfigPath))
            {
                File.Copy(audit.WslConfigPath, Path.Combine(dir, "wslconfig.bak"), true);
                File.WriteAllText(Path.Combine(dir, "wslconfig-path.txt"), audit.WslConfigPath, Encoding.UTF8);
            }
            return dir;
        }

        public static async Task<string> CheckLatestReleaseAsync()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/GeoffreyKnobloch/neant-boost/releases/latest");
                req.UserAgent = "NeantBoost/" + Win32Native.Version;
                req.Timeout = 5000;
                using (var resp = await req.GetResponseAsync())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = await sr.ReadToEndAsync();
                    var m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([^\"]+)\"");
                    if (!m.Success) return "Could not parse latest release version.";
                    string latest = m.Groups[1].Value.Trim();
                    return string.Equals(latest, Win32Native.Version, StringComparison.OrdinalIgnoreCase)
                        ? $"You are up to date (NEANT BOOST v{Win32Native.Version})."
                        : $"Update available: v{latest} (you have v{Win32Native.Version}) — download at https://neant.tv/boost";
                }
            }
            catch (Exception ex)
            {
                return "Update check skipped (offline or rate-limited): " + ex.Message;
            }
        }

        private static void ApplyVisualStudio2026Optimizations(SystemAuditReport audit, Action<string> log)
        {
            try
            {
                string raw = File.ReadAllText(audit.Vs2026SettingsPath, Encoding.UTF8);
                var dict = SimpleJson.ParseObject(raw);

                int maxBuilds = audit.RamTotalGb <= 20
                    ? Math.Min(8, Math.Max(4, audit.CpuCores / 2))
                    : Math.Min(16, Math.Max(8, audit.CpuCores));

                dict["projectsAndSolutions.buildAndRun.maxParallelBuilds"] = maxBuilds;
                dict["projectsAndSolutions.buildAndRun.stopOnFirstBuildFailure"] = true;
                dict["projectsAndSolutions.general.reopenDocsOnLoad"] = false;
                dict["projectsAndSolutions.general.restoreExplorerStateOnLoad"] = false;
                dict["projectsAndSolutions.general.showLanguageSymbolsInsideSolutionExplorerFiles"] = false;
                dict["projectsAndSolutions.general.trackActiveItem"] = false;
                dict["projectsAndSolutions.sdkStyleProjects.multiTargetingSettings.preferSingleTargetBuilds"] = true;
                dict["environment.visualExperience.effects.hardwareAcceleration"] = audit.HasDiscreteGpu ? "prefer" : "auto";
                dict["environment.visualExperience.effects.richVisuals"] = "never";
                dict["environment.autoRecover.backupIntervalMinutes"] = 10;
                dict["environment.search.searchExclude"] = new object[]
                {
                    new Dictionary<string, object> { { "pattern", @"*\bin\*" } },
                    new Dictionary<string, object> { { "pattern", @"*\obj\*" } },
                    new Dictionary<string, object> { { "pattern", @"*\.*\*" } },
                    new Dictionary<string, object> { { "pattern", @"*\node_modules\*" } },
                    new Dictionary<string, object> { { "pattern", @"*\artifacts\*" } },
                    new Dictionary<string, object> { { "pattern", @"*\dist\*" } },
                    new Dictionary<string, object> { { "pattern", @"*\build\*" } },
                    new Dictionary<string, object> { { "pattern", @"*\TestResults\*" } }
                };
                dict["textEditor.advanced.rtfCopy"] = false;
                dict["textEditor.advanced.textMateParserLineLimit"] = 5000;
                dict["languages.csharp.intellisense.codeLensOnFields"] = false;
                dict["textEditor.codeLens.typeScriptReferencesCodeLensProvider"] = false;
                dict["textEditor.codeLens.requests"] = false;
                dict["textEditor.codeLens.exceptions"] = false;
                dict["textEditor.codeLens.optimizeBenchmark"] = false;
                dict["languages.typescript.project.noClosedFileDiagnostics"] = true;
                dict["languages.typescript.project.onlyAnalyzeProjectsWithOpenDocuments"] = true;
                dict["languages.typescript.project.typeAcquisitionEnable"] = false;
                dict["languages.typescript.project.showVirtualProjectsWhenSolutionOpen"] = false;
                dict["languages.typescript.project.automaticallyCompileOnSave"] = false;
                dict["languages.typescript.formatting.general.packageJsonAutoImports"] = "off";
                dict["windowsFormsDesigner.general.toolbox.autoToolboxPopulate"] = false;
                dict["containerTools.warmup.pullImagesOnProjectLoad"] = false;
                dict["containerTools.warmup.startContainersInBackground"] = false;
                dict["test.realTimeDiscovery"] = false;
                dict["test.loggingLevel"] = "error";
                dict["test.testExecutionEngine.keepHostProcessAlive"] = false;
                dict["intellicode.advanced.internal.intellicodeTraceLevel"] = "off";
                dict["copilot.general.chat.enableWorkspaceIndexing"] = false;
                dict["copilot.featureFlags.context.enableSemanticIndexing"] = false;
                dict["copilot.general.logging.conversationsTraceLevel"] = "off";
                dict["copilot.general.logging.instrumentationVerbosity"] = "off";
                dict["copilot.general.logging.enableSendCopilotTelemetryToGitHub"] = false;
                dict["copilot.general.logging.enableTokenConsumptionTelemetry"] = false;

                string json = "/* Visual Studio Settings File */\r\n" + SimpleJson.FormatPretty(dict);
                File.WriteAllText(audit.Vs2026SettingsPath, json, new UTF8Encoding(false));
                log($"Updated VS 2026 settings.json (maxParallelBuilds={maxBuilds}, GPU accel={(audit.HasDiscreteGpu ? "prefer" : "auto")}).");

                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\VisualStudio\Setup", "TelemetryOptIn", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\VisualStudio\Telemetry", "TurnOffSwitch", 1, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\VSCommon\18.0\SQM", "OptIn", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\VisualStudio\Setup", "TelemetryOptIn", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Policies\Microsoft\VisualStudio\Setup", "TelemetryOptIn", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\VisualStudio\Telemetry", "TurnOffSwitch", 1, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\VSCommon\18.0\SQM", "OptIn", 0, log);

                string vsTelem = Path.Combine(Path.GetTempPath(), "VSTelem");
                if (Directory.Exists(vsTelem)) CleanDir(vsTelem, log);
            }
            catch (Exception ex) { log("VS 2026 optimization warning: " + ex.Message); }
        }

        private static void ApplyVsCodeOptimizations(SystemAuditReport audit, Action<string> log)
        {
            try
            {
                string raw = File.Exists(audit.VsCodeSettingsPath) ? File.ReadAllText(audit.VsCodeSettingsPath, Encoding.UTF8) : "{}";
                var dict = SimpleJson.ParseObject(raw);
                var watcher = dict.ContainsKey("files.watcherExclude") && dict["files.watcherExclude"] is Dictionary<string, object> w
                    ? w : new Dictionary<string, object>();
                watcher["**/.git/objects/**"] = true;
                watcher["**/.git/subtree-cache/**"] = true;
                watcher["**/node_modules/**"] = true;
                watcher["**/bin/**"] = true;
                watcher["**/obj/**"] = true;
                watcher["**/dist/**"] = true;
                watcher["**/target/**"] = true;
                dict["files.watcherExclude"] = watcher;

                var search = dict.ContainsKey("search.exclude") && dict["search.exclude"] is Dictionary<string, object> s
                    ? s : new Dictionary<string, object>();
                search["**/node_modules"] = true;
                search["**/bin"] = true;
                search["**/obj"] = true;
                search["**/dist"] = true;
                search["**/target"] = true;
                dict["search.exclude"] = search;
                dict["telemetry.telemetryLevel"] = "off";

                File.WriteAllText(audit.VsCodeSettingsPath, SimpleJson.FormatPretty(dict), new UTF8Encoding(false));
                log("Updated VS Code settings.json (watcher/search exclusions & telemetry off).");
            }
            catch (Exception ex) { log("VS Code optimization warning: " + ex.Message); }
        }

        private static void ApplyWsl2MemoryCap(SystemAuditReport audit, Action<string> log)
        {
            try
            {
                int capGb = audit.RamTotalGb >= 30 ? 8 : Math.Max(3, (int)Math.Floor(audit.RamTotalGb * 0.25));
                string existing = File.Exists(audit.WslConfigPath) ? File.ReadAllText(audit.WslConfigPath, Encoding.UTF8) : "";
                if (existing.IndexOf("memory=", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    log(".wslconfig already has a memory limit configured — preserved.");
                    return;
                }
                string block = $"# Added by NEANT BOOST v{Win32Native.Version}\r\n[wsl2]\r\nmemory={capGb}GB\r\n\r\n[experimental]\r\nautoMemoryReclaim=gradual\r\n";
                File.WriteAllText(audit.WslConfigPath, string.IsNullOrWhiteSpace(existing) ? block : existing.TrimEnd() + "\r\n\r\n" + block, new UTF8Encoding(false));
                log($"Updated {audit.WslConfigPath} (memory={capGb}GB, autoMemoryReclaim=gradual).");
            }
            catch (Exception ex) { log("WSL2 config warning: " + ex.Message); }
        }

        private static void ApplyDefenderDevExclusions(SystemAuditReport audit, Action<string> log)
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var paths = new List<string>(audit.DetectedDevFolders);
            string[] knownDevDirs =
            {
                Path.Combine(userProfile, ".nuget", "packages"),
                Path.Combine(userProfile, ".cargo"),
                Path.Combine(userProfile, ".gradle"),
                Path.Combine(userProfile, "go", "pkg"),
                Path.Combine(localApp, "NuGet"),
                Path.Combine(localApp, "Microsoft", "VisualStudio"),
                Path.Combine(localApp, "Microsoft", "MSBuild"),
                Path.Combine(localApp, "npm-cache"),
                Path.Combine(localApp, "pnpm"),
                Path.Combine(localApp, "pip", "Cache"),
                @"C:\Program Files\Microsoft Visual Studio",
                @"C:\Program Files\dotnet"
            };
            foreach (var d in knownDevDirs)
                if (Directory.Exists(d)) paths.Add(d);

            string[] procs =
            {
                "devenv.exe", "MSBuild.exe", "dotnet.exe", "VBCSCompiler.exe", "DevHub.exe",
                "ServiceHub.RoslynCodeAnalysisService.exe", "ServiceHub.Host.dotnet.x64.exe",
                "ServiceHub.IndexingService.exe", "tsc.exe", "node.exe", "cargo.exe", "rustc.exe",
                "testhost.exe", "vstest.console.exe", "git.exe"
            };

            var sb = new StringBuilder();
            foreach (var p in paths.Distinct(StringComparer.OrdinalIgnoreCase))
                sb.AppendLine($"Add-MpPreference -ExclusionPath '{p.Replace("'", "''")}' -ErrorAction SilentlyContinue;");
            foreach (var pr in procs)
                sb.AppendLine($"Add-MpPreference -ExclusionProcess '{pr}' -ErrorAction SilentlyContinue;");

            RunPowerShell(sb.ToString(), log);
            log($"Applied {paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()} scoped dev path exclusions & {procs.Length} compiler process exclusions.");
        }

        private static void DisableTelemetryTasks(Action<string> log)
        {
            string ps =
                "$tasks = @(" +
                "'\\Microsoft\\Windows\\Customer Experience Improvement Program\\Consolidator'," +
                "'\\Microsoft\\Windows\\Customer Experience Improvement Program\\UsbCeip'," +
                "'\\Microsoft\\Windows\\Feedback\\Siuf\\DmClient'," +
                "'\\Microsoft\\Windows\\Feedback\\Siuf\\DmClientOnScenarioDownload'," +
                "'\\Microsoft\\Windows\\Autochk\\Proxy'," +
                "'\\Microsoft\\Windows\\Maps\\MapsToastTask'," +
                "'\\Microsoft\\Windows\\Windows Error Reporting\\QueueReporting'," +
                "'\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser'," +
                "'\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser Exp'," +
                "'\\Microsoft\\Windows\\Application Experience\\StartupAppTask'" +
                ");" +
                "foreach ($full in $tasks) { $p = Split-Path $full -Parent; if ($p -notmatch '\\\\$') { $p += '\\' }; $n = Split-Path $full -Leaf; " +
                "Disable-ScheduledTask -TaskPath $p -TaskName $n -ErrorAction SilentlyContinue | Out-Null }; " +
                "Get-ScheduledTask -TaskPath '\\SoftLanding\\*' -ErrorAction SilentlyContinue | Disable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null";
            RunPowerShell(ps, log);
            log("Disabled Windows telemetry & SoftLanding promo scheduled tasks.");
        }

        private static void CleanStaleTemp(Action<string> log)
        {
            string temp = Path.GetTempPath();
            DateTime cutoff = DateTime.Now.AddHours(-24);
            int removed = 0;
            long freedBytes = 0;
            foreach (var entry in Directory.EnumerateFileSystemEntries(temp))
            {
                try
                {
                    if (Directory.GetLastWriteTime(entry) >= cutoff) continue;
                    if (Directory.Exists(entry))
                    {
                        freedBytes += SafeDirSize(entry);
                        Directory.Delete(entry, true);
                        removed++;
                    }
                    else if (File.Exists(entry))
                    {
                        freedBytes += new FileInfo(entry).Length;
                        File.Delete(entry);
                        removed++;
                    }
                }
                catch { }
            }
            log($"Cleaned {removed:N0} stale (>24h) %TEMP% entries (~{freedBytes / (1024.0 * 1024.0):F1} MB freed).");
        }

        private static void CleanDir(string dir, Action<string> log)
        {
            if (!Directory.Exists(dir)) return;
            int removed = 0;
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
            {
                try
                {
                    if (Directory.Exists(entry)) Directory.Delete(entry, true);
                    else File.Delete(entry);
                    removed++;
                }
                catch { }
            }
            if (removed > 0) log($"Cleaned {removed} entries in {dir}.");
        }

        private static long SafeDirSize(string dir)
        {
            long sum = 0;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                    try { sum += new FileInfo(f).Length; } catch { }
            }
            catch { }
            return sum;
        }

        private static void ConfigureService(string name, string startMode, bool stopNow, Action<string> log)
        {
            try
            {
                string scMode = startMode.Equals("Disabled", StringComparison.OrdinalIgnoreCase) ? "disabled" :
                                startMode.Equals("Automatic", StringComparison.OrdinalIgnoreCase) ? "auto" : "demand";
                RunSilent("sc.exe", $"config {name} start= {scMode}");
                if (stopNow)
                {
                    using (var sc = new ServiceController(name))
                    {
                        if (sc.Status == ServiceControllerStatus.Running)
                        {
                            sc.Stop();
                            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5));
                        }
                    }
                }
                log($"Service {name} -> {startMode}");
            }
            catch { }
        }

        private static void SetRegDword(RegistryHive hive, string subKey, string name, int value, Action<string> log)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = baseKey.CreateSubKey(subKey, true))
                {
                    key?.SetValue(name, value, RegistryValueKind.DWord);
                    log($"REG {hive}\\{subKey}\\{name} = {value}");
                }
            }
            catch (Exception ex) { log($"WARN REG {name}: {ex.Message}"); }
        }

        private static void SetRegString(RegistryHive hive, string subKey, string name, string value, Action<string> log)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = baseKey.CreateSubKey(subKey, true))
                {
                    key?.SetValue(name, value, RegistryValueKind.String);
                    log($"REG {hive}\\{subKey}\\{name} = \"{value}\"");
                }
            }
            catch (Exception ex) { log($"WARN REG {name}: {ex.Message}"); }
        }

        private static void DeleteRegValueIfPresent(RegistryHive hive, string subKey, string name)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = baseKey.OpenSubKey(subKey, true))
                    key?.DeleteValue(name, false);
            }
            catch { }
        }

        private static void RunSilent(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo { FileName = exe, Arguments = args, UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) { p?.WaitForExit(15000); }
            }
            catch { }
        }

        private static string RunCapture(string exe, string args) =>
            SystemAuditor.RunProcessCapture(exe, args, 15000);

        private static void RunPowerShell(string script, Action<string> log)
        {
            try
            {
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi)) { p?.WaitForExit(60000); }
            }
            catch (Exception ex) { log("PowerShell step warning: " + ex.Message); }
        }
    }
}
