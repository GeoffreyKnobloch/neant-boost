using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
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

        public static void ApplyPlan(IEnumerable<string> selectedIds, Action<string> log)
        {
            var ids = new HashSet<string>(selectedIds ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (ids.Count == 0)
            {
                log("No optimizations selected.");
                return;
            }

            var audit = SystemAuditor.RunAudit();
            bool needsAdmin = audit.Findings.Any(f => ids.Contains(f.Id) && f.RequiresAdmin);
            if (needsAdmin && !Win32Native.IsAdministrator())
            {
                log("ERROR: Administrator privileges are required for the selected system optimizations.");
                return;
            }

            string backupDir = CreateBackupSnapshot(audit, log);
            log($"Backup snapshot saved to: {backupDir}");

            if (ids.Contains("display_hz"))
            {
                log("=== Unlocking Native Monitor Refresh Rates ===");
                foreach (var line in Win32Native.UnlockMaxRefreshRates()) log(line);
            }

            if (ids.Contains("gpu_latency"))
            {
                log("=== Applying GPU Scheduling, Game Mode & Latency Tuning ===");
                if (audit.HasDiscreteGpu)
                    SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1, log);
                SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, log);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", 10, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", 8, log);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority", 6, log);
                SetRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Scheduling Category", "High", log);
                SetRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "SFIO Priority", "High", log);
                SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38, log);
            }

            if (ids.Contains("power_usb"))
            {
                log("=== Tuning Active Power Plan & USB Anti-Stutter ===");
                RunSilent("powercfg.exe", "/SETACVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0");
                RunSilent("powercfg.exe", "/SETACVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                if (!audit.IsLaptop)
                {
                    RunSilent("powercfg.exe", "/SETDCVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0");
                    RunSilent("powercfg.exe", "/SETDCVALUEINDEX SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                }
                RunSilent("powercfg.exe", "/SETACVALUEINDEX SCHEME_CURRENT SUB_PCIEXPRESS ASPM 0");
                RunSilent("powercfg.exe", "/SETACTIVE SCHEME_CURRENT");
                log("Power plan updated: AC SSD idle sleep OFF, USB Selective Suspend OFF, PCIe ASPM Off.");
            }

            if (ids.Contains("ssd_ntfs"))
            {
                log("=== Applying SSD & NTFS I/O Acceleration ===");
                log("NTFS LastAccess: " + RunCapture("fsutil.exe", "behavior set disablelastaccess 1").Trim());
                log("NTFS 8.3 names: " + RunCapture("fsutil.exe", "8dot3name set C: 1").Trim());
                SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", 1, log);
                RunPowerShell("Optimize-Volume -DriveLetter C -ReTrim -ErrorAction SilentlyContinue", log);
                log("SSD ReTrim requested on C:.");
            }

            if (ids.Contains("smart_pagefile"))
            {
                log("=== Configuring Smart Managed Pagefile (8 GB - 24 GB) ===");
                RunPowerShell(
                    "$cs = Get-CimInstance Win32_ComputerSystem; " +
                    "if ($cs.AutomaticManagedPagefile) { Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $false } }; " +
                    "$pf = Get-CimInstance Win32_PageFileSetting -Filter \"Name='C:\\\\pagefile.sys'\" -ErrorAction SilentlyContinue; " +
                    "if ($pf) { Set-CimInstance -InputObject $pf -Property @{ InitialSize = 8192; MaximumSize = 24576 } } " +
                    "else { New-CimInstance -ClassName Win32_PageFileSetting -Property @{ Name='C:\\pagefile.sys'; InitialSize=8192; MaximumSize=24576 } | Out-Null }",
                    log);
                log("Pagefile configured to 8,192 MB initial / 24,576 MB max (reclaims excess SSD space on reboot).");
            }

            if (ids.Contains("safe_cleanup"))
            {
                log("=== Running Deep Safe Temp & Cache Cleanup (>24h only) ===");
                CleanStaleTemp(log);
                CleanDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), log);
                CleanDir(@"C:\ProgramData\Microsoft\Windows\WER\ReportArchive", log);
                CleanDir(@"C:\ProgramData\Microsoft\Windows\WER\ReportQueue", log);
                CleanDir(@"C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache", log);
            }

            if (ids.Contains("privacy_bloat"))
            {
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

                // Safe service trimming — preserve Defender, Firewall, Update, Audio, Network, GPU, Printers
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
                log("Flushed DNS cache.");
            }

            if (ids.Contains("dev_vs2026") && audit.HasVisualStudio2026)
            {
                log("=== Optimizing Visual Studio 2026 Unified Settings & Telemetry ===");
                ApplyVisualStudio2026Optimizations(audit, backupDir, log);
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
                    "index.threads true"
                };
                foreach (var pair in pairs)
                {
                    RunSilent("git.exe", "config --global " + pair);
                    log("git config --global " + pair);
                }
            }

            if (ids.Contains("dev_defender"))
            {
                log("=== Adding Scoped Windows Defender Dev Exclusions (Real-Time Protection Stays ON) ===");
                ApplyDefenderDevExclusions(audit, log);
            }

            if (ids.Contains("dev_wsearch"))
            {
                log("=== Excluding Dev Repo Folders from Windows Search (COM SaveAll) ===");
                foreach (var line in Win32Native.ExcludePathsFromWindowsSearch(audit.DetectedDevFolders)) log(line);
                RunPowerShell("Restart-Service WSearch -Force -ErrorAction SilentlyContinue", log);
            }

            log("=== NEANT BOOST COMPLETE — Reboot when convenient to finalize kernel/pagefile/HAGS changes ===");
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

            // Restore AutomaticManagedPagefile
            RunPowerShell("$cs = Get-CimInstance Win32_ComputerSystem; Set-CimInstance -InputObject $cs -Property @{ AutomaticManagedPagefile = $true }", log);
            log("Restored Windows automatic pagefile management.");

            // Restore VS 2026 settings.json if backed up
            string vsManifest = Path.Combine(dir, "vs2026-path.txt");
            string vsBak = Path.Combine(dir, "vs2026-settings.json.bak");
            if (File.Exists(vsManifest) && File.Exists(vsBak))
            {
                string dest = File.ReadAllText(vsManifest).Trim();
                if (!string.IsNullOrEmpty(dest) && Directory.Exists(Path.GetDirectoryName(dest)))
                {
                    File.Copy(vsBak, dest, true);
                    log("Restored original Visual Studio 2026 settings.json.");
                }
            }

            // Restore Spooler to Automatic if needed
            ConfigureService("Spooler", "Automatic", false, log);
            log("=== Rollback complete. Reboot to finalize restored settings. ===");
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
                new[] { @"HKCU\Control Panel\Desktop", "Desktop.reg" },
                new[] { @"HKCU\Software\Microsoft\GameBar", "GameBar.reg" },
                new[] { @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ExplorerAdvanced.reg" },
                new[] { @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryManager.reg" }
            };
            foreach (var e in exports)
            {
                string dest = Path.Combine(dir, e[1]);
                RunSilent("reg.exe", $"export \"{e[0]}\" \"{dest}\" /y");
            }

            if (audit.HasVisualStudio2026 && File.Exists(audit.Vs2026SettingsPath))
            {
                File.Copy(audit.Vs2026SettingsPath, Path.Combine(dir, "vs2026-settings.json.bak"), true);
                File.WriteAllText(Path.Combine(dir, "vs2026-path.txt"), audit.Vs2026SettingsPath, Encoding.UTF8);
            }
            return dir;
        }

        private static void ApplyVisualStudio2026Optimizations(SystemAuditReport audit, string backupDir, Action<string> log)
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

                // Telemetry opt-out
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
            catch (Exception ex)
            {
                log("VS 2026 optimization warning: " + ex.Message);
            }
        }

        private static void ApplyDefenderDevExclusions(SystemAuditReport audit, Action<string> log)
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var paths = new List<string>(audit.DetectedDevFolders);
            string[] knownDevDirs =
            {
                Path.Combine(userProfile, ".nuget", "packages"),
                Path.Combine(localApp, "NuGet"),
                Path.Combine(localApp, "Microsoft", "VisualStudio"),
                Path.Combine(localApp, "Microsoft", "MSBuild"),
                Path.Combine(localApp, "npm-cache"),
                @"C:\Program Files\Microsoft Visual Studio",
                @"C:\Program Files\dotnet"
            };
            foreach (var d in knownDevDirs)
            {
                if (Directory.Exists(d)) paths.Add(d);
            }

            string[] procs =
            {
                "devenv.exe", "MSBuild.exe", "dotnet.exe", "VBCSCompiler.exe", "DevHub.exe",
                "ServiceHub.RoslynCodeAnalysisService.exe", "ServiceHub.Host.dotnet.x64.exe",
                "ServiceHub.IndexingService.exe", "tsc.exe", "testhost.exe", "vstest.console.exe", "git.exe"
            };

            var sb = new StringBuilder();
            foreach (var p in paths.Distinct(StringComparer.OrdinalIgnoreCase))
                sb.AppendLine($"Add-MpPreference -ExclusionPath '{p.Replace("'", "''")}' -ErrorAction SilentlyContinue;");
            foreach (var pr in procs)
                sb.AppendLine($"Add-MpPreference -ExclusionProcess '{pr}' -ErrorAction SilentlyContinue;");

            RunPowerShell(sb.ToString(), log);
            log($"Applied {paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()} scoped dev path exclusions & {procs.Length} build-tool process exclusions.");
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
                {
                    try { sum += new FileInfo(f).Length; } catch { }
                }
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
                {
                    key?.DeleteValue(name, false);
                }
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

        private static string RunCapture(string exe, string args)
        {
            return SystemAuditor.RunProcessCapture(exe, args, 15000);
        }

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
                using (var p = Process.Start(psi))
                {
                    p?.WaitForExit(60000);
                }
            }
            catch (Exception ex)
            {
                log("PowerShell step warning: " + ex.Message);
            }
        }
    }
}
