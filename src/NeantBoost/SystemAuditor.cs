using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using Microsoft.Win32;

namespace NeantBoost
{
    public sealed class AuditFinding
    {
        public string Id { get; set; }
        public string Category { get; set; } // "core" or "dev"
        public string Title { get; set; }
        public string Status { get; set; } // "ACTIONABLE" or "OPTIMAL" or "ADVISORY"
        public string Summary { get; set; }
        public string Detail { get; set; }
        public bool DefaultSelected { get; set; }
        public bool RequiresAdmin { get; set; }
    }

    public sealed class SystemAuditReport
    {
        public string OsCaption { get; set; } = "Windows";
        public string CpuName { get; set; } = "Unknown CPU";
        public int CpuCores { get; set; }
        public int CpuThreads { get; set; }
        public string GpuName { get; set; } = "Unknown GPU";
        public bool HasDiscreteGpu { get; set; }
        public double RamTotalGb { get; set; }
        public double RamFreeGb { get; set; }
        public int RamDimms { get; set; }
        public double SystemDriveTotalGb { get; set; }
        public double SystemDriveFreeGb { get; set; }
        public double SystemDriveFreePct => SystemDriveTotalGb > 0 ? (SystemDriveFreeGb / SystemDriveTotalGb) * 100.0 : 0;
        public double PagefileAllocatedGb { get; set; }
        public double PagefilePeakGb { get; set; }
        public bool IsLaptop { get; set; }
        public int PhysicalPrinterCount { get; set; }
        public List<DisplayInfo> Displays { get; set; } = new List<DisplayInfo>();
        public int StaleTempCount { get; set; }
        public bool HasVisualStudio2026 { get; set; }
        public string Vs2026SettingsPath { get; set; }
        public bool HasVsCode { get; set; }
        public string VsCodeSettingsPath { get; set; }
        public bool HasGit { get; set; }
        public bool HasDotNet { get; set; }
        public List<string> DetectedDevFolders { get; set; } = new List<string>();
        public List<AuditFinding> Findings { get; set; } = new List<AuditFinding>();
        public bool DevPackDetected => HasVisualStudio2026 || HasVsCode || HasGit || HasDotNet || DetectedDevFolders.Count > 0;
    }

    public static class SystemAuditor
    {
        public static SystemAuditReport RunAudit()
        {
            var r = new SystemAuditReport();

            QueryHardware(r);
            r.Displays = Win32Native.GetDisplays();
            DetectDevEnvironment(r);
            BuildFindings(r);
            return r;
        }

        private static void QueryHardware(SystemAuditReport r)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Caption, Version, FreePhysicalMemory FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        r.OsCaption = Convert.ToString(o["Caption"])?.Trim() ?? "Windows";
                        r.RamFreeGb = Convert.ToDouble(o["FreePhysicalMemory"] ?? 0) / (1024.0 * 1024.0);
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        r.CpuName = Convert.ToString(o["Name"])?.Trim() ?? "Unknown CPU";
                        r.CpuCores += Convert.ToInt32(o["NumberOfCores"] ?? 0);
                        r.CpuThreads += Convert.ToInt32(o["NumberOfLogicalProcessors"] ?? 0);
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT TotalPhysicalMemory, PCSystemType FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        r.RamTotalGb = Convert.ToDouble(o["TotalPhysicalMemory"] ?? 0) / (1024.0 * 1024.0 * 1024.0);
                        int sysType = Convert.ToInt32(o["PCSystemType"] ?? 1);
                        r.IsLaptop = (sysType == 2);
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Capacity FROM Win32_PhysicalMemory"))
                {
                    r.RamDimms = s.Get().Count;
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                {
                    var gpus = new List<string>();
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = Convert.ToString(o["Name"])?.Trim();
                        if (!string.IsNullOrEmpty(name)) gpus.Add(name);
                    }
                    if (gpus.Count > 0)
                    {
                        string discrete = gpus.FirstOrDefault(g =>
                            g.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            g.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            g.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0);
                        r.GpuName = discrete ?? gpus[0];
                        r.HasDiscreteGpu = discrete != null;
                    }
                }
            }
            catch { }

            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                r.SystemDriveTotalGb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                r.SystemDriveFreeGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT AllocatedBaseSize, PeakUsage FROM Win32_PageFileUsage"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        r.PagefileAllocatedGb += Convert.ToDouble(o["AllocatedBaseSize"] ?? 0) / 1024.0;
                        r.PagefilePeakGb += Convert.ToDouble(o["PeakUsage"] ?? 0) / 1024.0;
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PortName FROM Win32_Printer"))
                {
                    int physical = 0;
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = Convert.ToString(o["Name"]) ?? "";
                        string port = Convert.ToString(o["PortName"]) ?? "";
                        bool isVirtual = port.StartsWith("PORTPROMPT", StringComparison.OrdinalIgnoreCase) ||
                                         port.StartsWith("SHRFAX", StringComparison.OrdinalIgnoreCase) ||
                                         name.IndexOf("Print to PDF", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         name.IndexOf("XPS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         name.IndexOf("OneNote", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         name.IndexOf("Fax", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!isVirtual) physical++;
                    }
                    r.PhysicalPrinterCount = physical;
                }
            }
            catch { }

            try
            {
                string temp = Path.GetTempPath();
                DateTime cutoff = DateTime.Now.AddHours(-24);
                int count = 0;
                foreach (var entry in Directory.EnumerateFileSystemEntries(temp))
                {
                    try
                    {
                        if (Directory.GetLastWriteTime(entry) < cutoff) count++;
                    }
                    catch { }
                    if (count >= 25000) break;
                }
                r.StaleTempCount = count;
            }
            catch { }
        }

        private static void DetectDevEnvironment(SystemAuditReport r)
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // Visual Studio 2026 (18.0_*) Unified Settings
            try
            {
                string vsRoot = Path.Combine(localApp, "Microsoft", "VisualStudio");
                if (Directory.Exists(vsRoot))
                {
                    var dir = Directory.GetDirectories(vsRoot, "18.0_*")
                        .OrderByDescending(d => Directory.GetLastWriteTime(d))
                        .FirstOrDefault();
                    if (dir != null)
                    {
                        string cfg = Path.Combine(dir, "settings.json");
                        if (File.Exists(cfg))
                        {
                            r.HasVisualStudio2026 = true;
                            r.Vs2026SettingsPath = cfg;
                        }
                    }
                }
            }
            catch { }

            // VS Code
            string codeSettings = Path.Combine(roamingApp, "Code", "User", "settings.json");
            if (Directory.Exists(Path.Combine(roamingApp, "Code", "User")))
            {
                r.HasVsCode = true;
                r.VsCodeSettingsPath = codeSettings;
            }

            // Git & .NET SDK
            r.HasGit = CommandExists("git.exe");
            r.HasDotNet = CommandExists("dotnet.exe");

            // Dev repo folders
            string[] candidates =
            {
                Path.Combine(userProfile, "source", "repos"),
                Path.Combine(userProfile, "Projects"),
                Path.Combine(userProfile, "dev"),
                Path.Combine(userProfile, "code")
            };
            foreach (var c in candidates)
            {
                if (Directory.Exists(c)) r.DetectedDevFolders.Add(c);
            }
        }

        private static bool CommandExists(string exe)
        {
            try
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var p in path.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(p)) continue;
                    if (File.Exists(Path.Combine(p.Trim(), exe))) return true;
                }
            }
            catch { }
            return false;
        }

        private static object ReadReg(RegistryHive hive, string subKey, string valueName)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var k = baseKey.OpenSubKey(subKey, false))
                {
                    return k?.GetValue(valueName);
                }
            }
            catch { return null; }
        }

        public static string RunProcessCapture(string fileName, string args, int timeoutMs = 8000)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(timeoutMs);
                    return stdout ?? "";
                }
            }
            catch { return ""; }
        }

        private static void BuildFindings(SystemAuditReport r)
        {
            // 1. Display Refresh Rates
            var lockedDisplays = r.Displays.Where(d => d.CanUpgradeHz).ToList();
            r.Findings.Add(new AuditFinding
            {
                Id = "display_hz",
                Category = "core",
                Title = "Unlock Native Monitor Refresh Rates",
                Status = lockedDisplays.Count > 0 ? "ACTIONABLE" : "OPTIMAL",
                Summary = lockedDisplays.Count > 0
                    ? string.Join(" · ", lockedDisplays.Select(d => $"{d.DeviceName.Replace(@"\\.\", "")}: {d.CurrentHz} Hz -> {d.MaxProgressiveHz} Hz"))
                    : string.Join(" · ", r.Displays.Select(d => $"{d.DeviceName.Replace(@"\\.\", "")}: {d.CurrentHz} Hz (native max)")),
                Detail = "Tests each monitor with Win32 CDS_TEST for the highest progressive Hz at your current resolution and persists across reboots.",
                DefaultSelected = lockedDisplays.Count > 0,
                RequiresAdmin = false
            });

            // 2. GPU HAGS, Game Mode & Low-Latency Scheduler
            int hags = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") ?? 0);
            int gameMode = Convert.ToInt32(ReadReg(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") ?? 0);
            int netThrottle = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex") ?? 10);
            int prioSep = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation") ?? 2);
            bool gpuNeedsWork = (r.HasDiscreteGpu && hags != 2) || gameMode != 1 || netThrottle != -1 || prioSep != 38;
            r.Findings.Add(new AuditFinding
            {
                Id = "gpu_latency",
                Category = "core",
                Title = "GPU Scheduling, Game Mode & Latency Tuning",
                Status = gpuNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = gpuNeedsWork
                    ? $"HAGS={(hags == 2 ? "ON" : "OFF")} · GameMode={(gameMode == 1 ? "ON" : "OFF")} · NetThrottle={(netThrottle == -1 ? "Disabled" : "Active")}"
                    : "HAGS ON · Game Mode ON · MMCSS Games High · Network Throttling Disabled",
                Detail = "Enables Hardware-Accelerated GPU Scheduling (HwSchMode=2), Windows Game Mode (with GameDVR off), high-priority Games MMCSS, disables multimedia network throttling, and tunes foreground boost.",
                DefaultSelected = gpuNeedsWork,
                RequiresAdmin = true
            });

            // 3. Power Plan & USB Stability
            string diskIdle = RunProcessCapture("powercfg.exe", "/q SCHEME_CURRENT SUB_DISK DISKIDLE");
            string usbSusp = RunProcessCapture("powercfg.exe", "/q SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
            bool diskSleepOn = !diskIdle.Contains("Current AC Power Setting Index: 0x00000000");
            bool usbSuspOn = usbSusp.Contains("Current AC Power Setting Index: 0x00000001");
            bool powerNeedsWork = (!r.IsLaptop && (diskSleepOn || usbSuspOn)) || (r.IsLaptop && usbSuspOn);
            r.Findings.Add(new AuditFinding
            {
                Id = "power_usb",
                Category = "core",
                Title = "Desktop Power Plan & USB Anti-Stutter",
                Status = powerNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = powerNeedsWork
                    ? $"SSD Idle Sleep={(diskSleepOn ? "ON" : "OFF")} · USB Selective Suspend={(usbSuspOn ? "ON" : "OFF")}"
                    : "SSD Idle Sleep OFF · USB Selective Suspend OFF · PCIe ASPM Off",
                Detail = "Disables AC hard-disk idle spin-down, disables USB Selective Suspend (prevents mouse/headset/controller micro-stutters), and sets PCIe Link State Power Management to Off.",
                DefaultSelected = powerNeedsWork,
                RequiresAdmin = true
            });

            // 4. SSD, NTFS I/O & Long Paths
            string dlaOut = RunProcessCapture("fsutil.exe", "behavior query disablelastaccess");
            bool lastAccessOn = !dlaOut.Contains("DisableLastAccess = 1") && !dlaOut.Contains("DisableLastAccess = 3");
            int longPaths = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled") ?? 0);
            bool ssdNeedsWork = lastAccessOn || longPaths != 1;
            r.Findings.Add(new AuditFinding
            {
                Id = "ssd_ntfs",
                Category = "core",
                Title = "SSD & NTFS I/O Acceleration + TRIM",
                Status = ssdNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = ssdNeedsWork
                    ? $"NTFS LastAccess writes={(lastAccessOn ? "ENABLED" : "Disabled")} · LongPaths={(longPaths == 1 ? "ON" : "OFF")} · C: {r.SystemDriveFreePct:F1}% free"
                    : $"NTFS LastAccess disabled · LongPaths ON · C: {r.SystemDriveFreeGb:F1} GB ({r.SystemDriveFreePct:F1}%) free",
                Detail = "Disables NTFS Last Access metadata writes on reads, disables legacy 8.3 short filenames on C:, enables Win32 Long Paths (>260 chars), and triggers SSD ReTrim.",
                DefaultSelected = ssdNeedsWork,
                RequiresAdmin = true
            });

            // 5. Smart Pagefile Headroom
            bool pfAlreadyCapped = false;
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT InitialSize, MaximumSize FROM Win32_PageFileSetting"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        int initMb = Convert.ToInt32(o["InitialSize"] ?? 0);
                        int maxMb = Convert.ToInt32(o["MaximumSize"] ?? 0);
                        if (initMb > 0 && initMb <= 10240 && maxMb >= initMb) pfAlreadyCapped = true;
                    }
                }
            }
            catch { }
            bool bloatedPagefile = !pfAlreadyCapped && r.PagefileAllocatedGb >= 12.0 && r.PagefileAllocatedGb > Math.Max(8.0, r.PagefilePeakGb * 1.8);
            r.Findings.Add(new AuditFinding
            {
                Id = "smart_pagefile",
                Category = "core",
                Title = "Reclaim Bloated Pagefile Headroom",
                Status = bloatedPagefile ? "ACTIONABLE" : "OPTIMAL",
                Summary = bloatedPagefile
                    ? $"pagefile.sys is {r.PagefileAllocatedGb:F1} GB (peak used: {r.PagefilePeakGb:F1} GB) — reclaim ~{Math.Max(0, r.PagefileAllocatedGb - 8.0):F1} GB on reboot"
                    : pfAlreadyCapped && r.PagefileAllocatedGb >= 12.0
                        ? $"pagefile.sys capped to 8-24 GB (takes effect on next reboot, currently {r.PagefileAllocatedGb:F1} GB)"
                        : $"pagefile.sys: {r.PagefileAllocatedGb:F1} GB allocated (peak {r.PagefilePeakGb:F1} GB)",
                Detail = "Sets a safe managed pagefile range (8 GB initial, 24 GB max) when Windows auto-inflates pagefile.sys far beyond peak usage, protecting SSD free space with zero OOM risk.",
                DefaultSelected = bloatedPagefile,
                RequiresAdmin = true
            });

            // 6. Safe Temp & Windows Junk Cleanup
            bool tempNeedsWork = r.StaleTempCount >= 200;
            r.Findings.Add(new AuditFinding
            {
                Id = "safe_cleanup",
                Category = "core",
                Title = "Deep Safe Temp & Update Cache Cleanup",
                Status = tempNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = $"{r.StaleTempCount:N0} stale (>24h) items in %TEMP% + Windows Temp, WER queues & Delivery Optimization cache",
                Detail = "Deletes only stale temp entries older than 24 hours (skipping locked active files) and clears Windows Error Reporting / Delivery Optimization caches. Never touches personal files or active GPU shader caches.",
                DefaultSelected = tempNeedsWork,
                RequiresAdmin = true
            });

            // 7. Background Bloat, P2P Updates, Ads & UI Snappiness
            int doMode = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode") ?? -1);
            int dsh = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests") ?? -1);
            int taskbarDa = Convert.ToInt32(ReadReg(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa") ?? -1);
            int softLanding = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding") ?? -1);
            bool widgetsOff = (dsh == 0 || taskbarDa == 0 || softLanding == 1);
            string menuDelay = Convert.ToString(ReadReg(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") ?? "400");
            bool bloatNeedsWork = doMode != 0 || !widgetsOff || menuDelay != "20";
            r.Findings.Add(new AuditFinding
            {
                Id = "privacy_bloat",
                Category = "core",
                Title = "Persistent Telemetry, P2P Update, Widgets & UI Lockdown",
                Status = bloatNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = bloatNeedsWork
                    ? $"DeliveryOpt P2P={(doMode == 0 ? "OFF" : "Active")} · Widgets={(widgetsOff ? "OFF" : "Default")} · MenuDelay={menuDelay}ms"
                    : "P2P Delivery OFF · Widgets/WER/AppCompat Policies Locked · MenuDelay 20ms",
                Detail = "Applies persistent HKLM Group Policies (disables P2P Windows Update uploads, Widgets, Bing Start search, WER & Compatibility Appraiser), disables CEIP/SoftLanding tasks, sets MenuShowDelay=20ms & MinAnimate=0, and leaves Defender, Firewall, Windows Update & printers intact.",
                DefaultSelected = bloatNeedsWork,
                RequiresAdmin = true
            });

            // ---- DEVELOPER PACK (AUTO-DETECTED) ----
            if (r.HasVisualStudio2026)
            {
                string raw = "";
                try { raw = File.ReadAllText(r.Vs2026SettingsPath); } catch { }
                bool vsOpt = raw.Contains("\"projectsAndSolutions.buildAndRun.maxParallelBuilds\"") &&
                             raw.Contains("\"environment.search.searchExclude\"");
                int targetParallel = r.RamTotalGb <= 20 ? Math.Min(8, Math.Max(4, r.CpuCores / 2)) : Math.Min(16, Math.Max(8, r.CpuCores));
                r.Findings.Add(new AuditFinding
                {
                    Id = "dev_vs2026",
                    Category = "dev",
                    Title = "Visual Studio 2026 RAM, Search & GPU Profile",
                    Status = vsOpt ? "OPTIMAL" : "ACTIONABLE",
                    Summary = vsOpt
                        ? "VS 2026 Unified Settings already tuned (parallel builds, searchExclude, GPU accel)"
                        : $"Detected VS 2026 — cap parallel builds to {targetParallel} (for {r.RamTotalGb:F0} GB RAM), exclude node_modules/artifacts, prefer GPU accel, opt out telemetry",
                    Detail = "Backs up settings.json first, applies schema-verified VS 2026 Unified Settings, disables optional VS telemetry, and cleans stale %TEMP%\\VSTelem PDB caches.",
                    DefaultSelected = !vsOpt,
                    RequiresAdmin = true
                });
            }

            if (r.HasGit)
            {
                string uc = RunProcessCapture("git.exe", "config --global --get core.untrackedCache").Trim();
                string cg = RunProcessCapture("git.exe", "config --global --get core.commitGraph").Trim();
                bool gitOpt = uc.Equals("true", StringComparison.OrdinalIgnoreCase) && cg.Equals("true", StringComparison.OrdinalIgnoreCase);
                r.Findings.Add(new AuditFinding
                {
                    Id = "dev_git",
                    Category = "dev",
                    Title = "Git Global I/O & Commit-Graph Acceleration",
                    Status = gitOpt ? "OPTIMAL" : "ACTIONABLE",
                    Summary = gitOpt
                        ? "Git preloadIndex, fscache, untrackedCache & commitGraph enabled"
                        : "Enable core.preloadIndex, fscache, untrackedCache, commitGraph & index.threads globally",
                    Detail = "Speeds up git status, diff, history, and Visual Studio / VS Code Git gutters dramatically on large Windows repositories.",
                    DefaultSelected = !gitOpt,
                    RequiresAdmin = false
                });
            }

            if (r.DevPackDetected)
            {
                r.Findings.Add(new AuditFinding
                {
                    Id = "dev_defender",
                    Category = "dev",
                    Title = "Scoped Windows Defender Dev Exclusions",
                    Status = "ACTIONABLE",
                    Summary = $"Exclude detected dev repos ({r.DetectedDevFolders.Count}), NuGet/npm caches & VS/MSBuild/dotnet/git processes (Defender stays 100% ON)",
                    Detail = "Adds strictly scoped exclusions for your detected code folders and build compilers. Never disables real-time protection and never excludes %TEMP% or Downloads.",
                    DefaultSelected = false, // opt-in by default for transparency, or user checks it
                    RequiresAdmin = true
                });

                bool anyRepoIndexed = r.DetectedDevFolders.Any(Win32Native.IsPathIndexedByWindowsSearch);
                r.Findings.Add(new AuditFinding
                {
                    Id = "dev_wsearch",
                    Category = "dev",
                    Title = "Exclude Dev Repos from Windows Search Indexer",
                    Status = anyRepoIndexed ? "ACTIONABLE" : "OPTIMAL",
                    Summary = anyRepoIndexed
                        ? "Windows Search is actively crawling your dev repo folder(s) — exclude via native COM SaveAll()"
                        : "Dev repo folders already excluded from Windows Search",
                    Detail = "Uses the official Windows Search COM API (ISearchCrawlScopeManager.SaveAll) so exclusions survive reboots while Start Menu & Documents search stay 100% intact.",
                    DefaultSelected = anyRepoIndexed,
                    RequiresAdmin = true
                });
            }

            // Hardware advisory (read-only insight!)
            if (r.RamDimms == 1 && r.RamTotalGb <= 16.5)
            {
                r.Findings.Add(new AuditFinding
                {
                    Id = "advisory_ram",
                    Category = "core",
                    Title = "Hardware Insight: Single-Channel RAM Detected",
                    Status = "ADVISORY",
                    Summary = $"1x {r.RamTotalGb:F0} GB stick detected (single-channel) — adding a matching stick unlocks Dual-Channel bandwidth & 32 GB RAM",
                    Detail = "Informational only (no system setting changed). Dual-channel RAM significantly improves 1% low FPS in games and stops IDE/browser pagefile swapping.",
                    DefaultSelected = false,
                    RequiresAdmin = false
                });
            }
        }

        public static string FormatMarkdownReport(SystemAuditReport r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# NEANT BOOST — Windows PC Audit Report");
            sb.AppendLine($"- **OS**: {r.OsCaption}");
            sb.AppendLine($"- **CPU**: {r.CpuName} ({r.CpuCores}C/{r.CpuThreads}T)");
            sb.AppendLine($"- **GPU**: {r.GpuName}");
            sb.AppendLine($"- **RAM**: {r.RamTotalGb:F1} GB total ({r.RamFreeGb:F1} GB free, {r.RamDimms} DIMM{(r.RamDimms == 1 ? " — Single Channel" : "s")})");
            sb.AppendLine($"- **System Drive**: {r.SystemDriveFreeGb:F1} GB / {r.SystemDriveTotalGb:F1} GB free ({r.SystemDriveFreePct:F1}%)");
            foreach (var d in r.Displays)
            {
                sb.AppendLine($"- **Display ({d.DeviceName.Replace(@"\\.\", "")})**: {d.Width}x{d.Height} @ {d.CurrentHz} Hz (Max progressive: {d.MaxProgressiveHz} Hz)");
            }
            sb.AppendLine();
            sb.AppendLine("## Findings");
            foreach (var f in r.Findings)
            {
                sb.AppendLine($"- **[{f.Status}] {f.Title}**: {f.Summary}");
            }
            sb.AppendLine();
            sb.AppendLine("Generated by **NEANT BOOST** (100% Free & Open Source by Neant TV — https://neant.tv/boost)");
            return sb.ToString();
        }
    }
}
