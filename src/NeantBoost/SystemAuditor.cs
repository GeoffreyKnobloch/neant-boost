using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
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
        public List<string> ExactActions { get; set; } = new List<string>();
        public List<string> Presets { get; set; } = new List<string>(); // "gamer","creator","developer","minimal"
        public int ScoreWeight { get; set; } = 10;
        public bool DefaultSelected { get; set; }
        public bool RequiresAdmin { get; set; }
    }

    public sealed class StartupItem
    {
        public string Name { get; set; }
        public string Command { get; set; }
        public string Scope { get; set; } // "HKCU" or "HKLM"
        public bool IsEnabled { get; set; }
        public bool IsProtected { get; set; }
    }

    public sealed class DnsPingResult
    {
        public string Provider { get; set; }
        public string Ip { get; set; }
        public double AvgMs { get; set; }
        public bool Reachable { get; set; }
    }

    public sealed class HomeHighlight
    {
        public string Status { get; set; } // "action", "good", "tip"
        public string Text { get; set; }
    }

    public sealed class SystemAuditReport
    {
        public string Version { get; set; } = Win32Native.Version;
        public string OsCaption { get; set; } = "Windows";
        public string CpuName { get; set; } = "Unknown CPU";
        public int CpuCores { get; set; }
        public int CpuThreads { get; set; }
        public string GpuName { get; set; } = "Unknown GPU";
        public string GpuPnpId { get; set; }
        public bool HasDiscreteGpu { get; set; }
        public bool GpuMsiSupported { get; set; } = true;

        public double RamTotalGb { get; set; }
        public double RamFreeGb { get; set; }
        public int RamDimms { get; set; }
        public int RamRatedMhz { get; set; }
        public int RamConfiguredMhz { get; set; }
        public string RamType { get; set; } = "DDR";
        public bool RamXmpSuspectedOff { get; set; }
        public MemoryBreakdown Memory { get; set; } = new MemoryBreakdown();

        public double SystemDriveTotalGb { get; set; }
        public double SystemDriveFreeGb { get; set; }
        public double SystemDriveFreePct => SystemDriveTotalGb > 0 ? (SystemDriveFreeGb / SystemDriveTotalGb) * 100.0 : 0;
        public double PagefileAllocatedGb { get; set; }
        public double PagefilePeakGb { get; set; }
        public bool IsLaptop { get; set; }
        public int PhysicalPrinterCount { get; set; }

        public List<DisplayInfo> Displays { get; set; } = new List<DisplayInfo>();
        public List<string> ActiveNicGuids { get; set; } = new List<string>();
        public List<string> ActiveNicNames { get; set; } = new List<string>();
        public List<StartupItem> StartupItems { get; set; } = new List<StartupItem>();

        public int StaleTempCount { get; set; }
        public double ReclaimableMb { get; set; }

        public bool HasVisualStudio2026 { get; set; }
        public string Vs2026SettingsPath { get; set; }
        public bool HasVsCode { get; set; }
        public string VsCodeSettingsPath { get; set; }
        public bool HasGit { get; set; }
        public bool HasDotNet { get; set; }
        public bool HasNode { get; set; }
        public bool HasRust { get; set; }
        public bool HasWsl { get; set; }
        public string WslConfigPath { get; set; }
        public List<string> DetectedDevFolders { get; set; } = new List<string>();

        public List<AuditFinding> Findings { get; set; } = new List<AuditFinding>();
        public int PerformanceScore { get; set; } = 100;
        public bool DevPackDetected => HasVisualStudio2026 || HasVsCode || HasGit || HasDotNet || HasNode || HasRust || HasWsl || DetectedDevFolders.Count > 0;
    }

    public static class SystemAuditor
    {
        private static readonly string[] ProtectedStartupPatterns =
        {
            "SecurityHealth", "WindowsDefender", "RtkAud", "Realtek", "NvBackend",
            "NVIDIA", "AMDRSServ", "igfx", "IntelAudio", "SynTPEnh", "WavesSvc", "ctfmon"
        };

        public static SystemAuditReport RunAudit()
        {
            var r = new SystemAuditReport();
            r.Memory = Win32Native.GetMemoryBreakdown();
            QueryHardware(r);
            r.Displays = Win32Native.GetDisplays();
            r.StartupItems = EnumerateStartupItems();
            DetectDevEnvironment(r);
            BuildFindings(r);
            ComputePerformanceScore(r);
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
                using (var s = new ManagementObjectSearcher("SELECT Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
                {
                    int dimms = 0;
                    int maxRated = 0;
                    int minConfigured = int.MaxValue;
                    int smbios = 0;
                    foreach (ManagementObject o in s.Get())
                    {
                        dimms++;
                        int sp = Convert.ToInt32(o["Speed"] ?? 0);
                        int cfg = Convert.ToInt32(o["ConfiguredClockSpeed"] ?? 0);
                        int typ = Convert.ToInt32(o["SMBIOSMemoryType"] ?? 0);
                        if (sp > maxRated) maxRated = sp;
                        if (cfg > 0 && cfg < minConfigured) minConfigured = cfg;
                        if (typ > 0) smbios = typ;
                    }
                    r.RamDimms = dimms;
                    r.RamRatedMhz = maxRated;
                    r.RamConfiguredMhz = minConfigured == int.MaxValue ? maxRated : minConfigured;
                    r.RamType = smbios == 34 ? "DDR5" : smbios == 26 ? "DDR4" : smbios == 24 ? "DDR3" : "RAM";

                    if (r.RamConfiguredMhz > 0 && r.RamRatedMhz > r.RamConfiguredMhz + 100)
                        r.RamXmpSuspectedOff = true;
                    else if (r.RamType == "DDR4" && r.RamConfiguredMhz > 0 && r.RamConfiguredMhz <= 2133 && r.HasDiscreteGpu)
                        r.RamXmpSuspectedOff = true;
                    else if (r.RamType == "DDR5" && r.RamConfiguredMhz > 0 && r.RamConfiguredMhz <= 4800 && r.RamRatedMhz > 4800)
                        r.RamXmpSuspectedOff = true;
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
                {
                    var all = new List<Tuple<string, string>>();
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = Convert.ToString(o["Name"])?.Trim();
                        string pnp = Convert.ToString(o["PNPDeviceID"])?.Trim();
                        if (!string.IsNullOrEmpty(name)) all.Add(Tuple.Create(name, pnp));
                    }
                    if (all.Count > 0)
                    {
                        var discrete = all.FirstOrDefault(g =>
                            g.Item1.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            g.Item1.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            g.Item1.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0);
                        var chosen = discrete ?? all[0];
                        r.GpuName = chosen.Item1;
                        r.GpuPnpId = chosen.Item2;
                        r.HasDiscreteGpu = discrete != null;

                        if (r.HasDiscreteGpu && !string.IsNullOrEmpty(r.GpuPnpId) &&
                            r.GpuPnpId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase))
                        {
                            string msiSubKey = $@"SYSTEM\CurrentControlSet\Enum\{r.GpuPnpId}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties";
                            object val = ReadReg(RegistryHive.LocalMachine, msiSubKey, "MSISupported");
                            r.GpuMsiSupported = (val != null && Convert.ToInt32(val) == 1);
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Description, SettingID FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string desc = Convert.ToString(o["Description"]) ?? "";
                        string guid = Convert.ToString(o["SettingID"]) ?? "";
                        if (string.IsNullOrWhiteSpace(guid)) continue;
                        if (desc.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            desc.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            desc.IndexOf("VPN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            desc.IndexOf("TAP-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            desc.IndexOf("Loopback", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        r.ActiveNicGuids.Add(guid);
                        r.ActiveNicNames.Add(desc);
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

            EstimateReclaimableStorage(r);
        }

        private static void EstimateReclaimableStorage(SystemAuditReport r)
        {
            long bytes = 0;
            int staleCount = 0;
            DateTime cutoff = DateTime.Now.AddHours(-24);
            var sw = Stopwatch.StartNew();

            try
            {
                string temp = Path.GetTempPath();
                foreach (var entry in Directory.EnumerateFileSystemEntries(temp))
                {
                    if (sw.ElapsedMilliseconds > 900 || staleCount >= 12000) break;
                    try
                    {
                        if (Directory.GetLastWriteTime(entry) >= cutoff) continue;
                        staleCount++;
                        if (File.Exists(entry)) bytes += new FileInfo(entry).Length;
                        else if (Directory.Exists(entry)) bytes += FastDirSize(entry, sw, 900);
                    }
                    catch { }
                }
            }
            catch { }

            foreach (var extraDir in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
                @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive",
                @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue",
                @"C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache"
            })
            {
                if (sw.ElapsedMilliseconds > 1200) break;
                try
                {
                    if (Directory.Exists(extraDir)) bytes += FastDirSize(extraDir, sw, 1200);
                }
                catch { }
            }

            r.StaleTempCount = staleCount;
            r.ReclaimableMb = bytes / (1024.0 * 1024.0);
        }

        private static long FastDirSize(string dir, Stopwatch sw, int budgetMs)
        {
            long sum = 0;
            try
            {
                int seen = 0;
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (++seen % 64 == 0 && sw.ElapsedMilliseconds > budgetMs) break;
                    try { sum += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return sum;
        }

        public static List<StartupItem> EnumerateStartupItems()
        {
            var list = new List<StartupItem>();
            ReadStartupHive(RegistryHive.CurrentUser, "HKCU", list);
            ReadStartupHive(RegistryHive.LocalMachine, "HKLM", list);
            return list.OrderBy(i => i.IsProtected).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void ReadStartupHive(RegistryHive hive, string scope, List<StartupItem> list)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var runKey = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (runKey == null) return;
                    using (var approvedKey = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", false))
                    {
                        foreach (string name in runKey.GetValueNames())
                        {
                            if (string.IsNullOrWhiteSpace(name)) continue;
                            string cmd = Convert.ToString(runKey.GetValue(name)) ?? "";
                            bool enabled = true;
                            if (approvedKey != null)
                            {
                                var raw = approvedKey.GetValue(name) as byte[];
                                if (raw != null && raw.Length > 0)
                                    enabled = (raw[0] % 2 == 0);
                            }
                            bool isProtected = ProtectedStartupPatterns.Any(p =>
                                name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                cmd.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0);

                            list.Add(new StartupItem
                            {
                                Name = name,
                                Command = cmd,
                                Scope = scope,
                                IsEnabled = enabled,
                                IsProtected = isProtected
                            });
                        }
                    }
                }
            }
            catch { }
        }

        private static void DetectDevEnvironment(SystemAuditReport r)
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // Visual Studio 2026 (18.0_*)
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
            string codeUserDir = Path.Combine(roamingApp, "Code", "User");
            if (Directory.Exists(codeUserDir))
            {
                r.HasVsCode = true;
                r.VsCodeSettingsPath = Path.Combine(codeUserDir, "settings.json");
            }

            r.HasGit = CommandExists("git.exe");
            r.HasDotNet = CommandExists("dotnet.exe");
            r.HasNode = CommandExists("node.exe");
            r.HasRust = CommandExists("cargo.exe");

            // WSL2 / Docker Desktop check
            string wslExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe");
            string lxssKey = @"Software\Microsoft\Windows\CurrentVersion\Lxss";
            bool hasDistros = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(lxssKey, false))
                    hasDistros = k != null && k.SubKeyCount > 0;
            }
            catch { }
            r.HasWsl = File.Exists(wslExe) && hasDistros;
            r.WslConfigPath = Path.Combine(userProfile, ".wslconfig");

            string[] candidates =
            {
                Path.Combine(userProfile, "source", "repos"),
                Path.Combine(userProfile, "Projects"),
                Path.Combine(userProfile, "dev"),
                Path.Combine(userProfile, "code"),
                Path.Combine(userProfile, "workspace"),
                Path.Combine(userProfile, "github")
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

        internal static object ReadReg(RegistryHive hive, string subKey, string valueName)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var k = baseKey.OpenSubKey(subKey, false))
                    return k?.GetValue(valueName);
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

        public static async Task<List<DnsPingResult>> BenchmarkDnsAsync()
        {
            var targets = new[]
            {
                Tuple.Create("Cloudflare", "1.1.1.1"),
                Tuple.Create("Google DNS", "8.8.8.8"),
                Tuple.Create("Quad9", "9.9.9.9"),
                Tuple.Create("OpenDNS", "208.67.222.222")
            };

            var tasks = targets.Select(async t =>
            {
                var samples = new List<long>();
                using (var ping = new Ping())
                {
                    for (int i = 0; i < 3; i++)
                    {
                        try
                        {
                            var reply = await ping.SendPingAsync(t.Item2, 1200);
                            if (reply.Status == IPStatus.Success)
                                samples.Add(reply.RoundtripTime);
                        }
                        catch { }
                    }
                }
                return new DnsPingResult
                {
                    Provider = t.Item1,
                    Ip = t.Item2,
                    Reachable = samples.Count > 0,
                    AvgMs = samples.Count > 0 ? samples.Average() : 9999
                };
            });

            var results = await Task.WhenAll(tasks);
            return results.OrderBy(x => x.AvgMs).ToList();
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
                    ? string.Join(" · ", lockedDisplays.Select(d => $"{d.ShortLabel}: {d.CurrentHz} Hz -> {d.MaxProgressiveHz} Hz"))
                    : r.Displays.Count > 0
                        ? string.Join(" · ", r.Displays.Select(d => $"{d.ShortLabel}: {d.CurrentHz} Hz (native max)"))
                        : "Virtual / headless display adapter",
                Detail = "Tests every connected monitor with Win32 CDS_TEST for the highest progressive refresh rate at your native resolution and persists via CDS_UPDATEREGISTRY.",
                ExactActions = new List<string>
                {
                    "Win32 EnumDisplayDevices + WmiMonitorID EDID friendly-name lookup",
                    "Win32 ChangeDisplaySettingsEx(CDS_TEST) verification at native resolution",
                    "Win32 ChangeDisplaySettingsEx(CDS_UPDATEREGISTRY) persistent refresh-rate commit"
                },
                Presets = new List<string> { "gamer", "creator", "developer", "minimal" },
                ScoreWeight = 16,
                DefaultSelected = lockedDisplays.Count > 0,
                RequiresAdmin = false
            });

            // 2. GPU Scheduling (HAGS), MSI Mode, Game Mode & Low-Latency MMCSS
            int hags = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") ?? 0);
            int gameMode = Convert.ToInt32(ReadReg(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") ?? 0);
            int netThrottle = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex") ?? 10);
            int prioSep = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation") ?? 2);
            bool msiNeedsEnable = r.HasDiscreteGpu && !r.GpuMsiSupported;
            bool gpuNeedsWork = (r.HasDiscreteGpu && hags != 2) || msiNeedsEnable || gameMode != 1 || netThrottle != -1 || prioSep != 38;
            r.Findings.Add(new AuditFinding
            {
                Id = "gpu_latency",
                Category = "core",
                Title = "GPU HAGS, MSI Interrupts, Game Mode & Low-Latency Scheduler",
                Status = gpuNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = gpuNeedsWork
                    ? $"HAGS={(hags == 2 ? "ON" : "OFF")} · GPU MSI={(r.GpuMsiSupported ? "ON" : "OFF")} · GameMode={(gameMode == 1 ? "ON" : "OFF")} · NetThrottle={(netThrottle == -1 ? "Off" : "On")}"
                    : "HAGS ON · GPU MSI Mode ON · Game Mode ON · MMCSS Games High · Win32PrioritySeparation 38",
                Detail = "Enables Hardware-Accelerated GPU Scheduling, verifies PCIe Message-Signaled Interrupts (MSI) on discrete GPUs to cut DPC spikes, disables GameDVR background capture, and sets Games MMCSS priority to High.",
                ExactActions = new List<string>
                {
                    @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode = 2",
                    @"PCI GPU Interrupt Management\MessageSignaledInterruptProperties\MSISupported = 1 (if discrete)",
                    @"HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled = 1, GameDVR_Enabled = 0, AppCaptureEnabled = 0",
                    @"HKLM\...\Multimedia\SystemProfile\NetworkThrottlingIndex = 0xFFFFFFFF, SystemResponsiveness = 10",
                    @"HKLM\...\Multimedia\SystemProfile\Tasks\Games -> GPU Priority=8, Priority=6, Scheduling Category=High",
                    @"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl\Win32PrioritySeparation = 38"
                },
                Presets = new List<string> { "gamer", "creator", "developer" },
                ScoreWeight = 16,
                DefaultSelected = gpuNeedsWork,
                RequiresAdmin = true
            });

            // 3. Raw 1:1 Mouse Input (Disable Enhance Pointer Precision)
            bool mouseAccelOn = Win32Native.IsMouseAccelerationEnabled();
            r.Findings.Add(new AuditFinding
            {
                Id = "mouse_raw",
                Category = "core",
                Title = "Raw 1:1 Mouse Input (Disable Enhance Pointer Precision)",
                Status = mouseAccelOn ? "ACTIONABLE" : "OPTIMAL",
                Summary = mouseAccelOn
                    ? "Windows Enhance Pointer Precision (mouse acceleration) is ON — causes inconsistent aim muscle memory"
                    : "Mouse acceleration OFF (1:1 raw linear pointer curve active)",
                Detail = "Disables Windows mouse acceleration instantaneously via Win32 SystemParametersInfo(SPI_SETMOUSE) with zero reboot required. Recommended for FPS/esports; uncheck if you prefer pointer acceleration.",
                ExactActions = new List<string>
                {
                    "Win32 SystemParametersInfo(SPI_SETMOUSE, [0, 0, 0], SPIF_UPDATEINIFILE | SPIF_SENDCHANGE)",
                    @"HKCU\Control Panel\Mouse\MouseSpeed = 0, MouseThreshold1 = 0, MouseThreshold2 = 0"
                },
                Presets = new List<string> { "gamer" },
                ScoreWeight = 6,
                DefaultSelected = mouseAccelOn,
                RequiresAdmin = false
            });

            // 4. Competitive Network Stack (Nagle TCPNoDelay + QoS Headroom)
            bool nicNeedsWork = false;
            foreach (var guid in r.ActiveNicGuids)
            {
                string key = $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{guid}";
                int nd = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, key, "TCPNoDelay") ?? 0);
                int ack = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, key, "TcpAckFrequency") ?? 0);
                if (nd != 1 || ack != 1) { nicNeedsWork = true; break; }
            }
            int qos = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit") ?? -1);
            bool netNeedsWork = (r.ActiveNicGuids.Count > 0 && nicNeedsWork) || qos != 0;
            r.Findings.Add(new AuditFinding
            {
                Id = "network_latency",
                Category = "core",
                Title = "Competitive Network Stack (Disable Nagle Coalescing & QoS Cap)",
                Status = netNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = netNeedsWork
                    ? $"Active NIC(s): {r.ActiveNicGuids.Count} — disable Nagle TCP packet batching (TCPNoDelay=1, TcpAckFrequency=1) & QoS cap"
                    : $"TCPNoDelay & TcpAckFrequency enabled on {r.ActiveNicGuids.Count} active adapter(s) · QoS reserve 0%",
                Detail = "Disables Nagle's algorithm packet batching on physical Ethernet/Wi-Fi adapters to cut online game round-trip jitter and removes Windows' default QoS reserved bandwidth cap.",
                ExactActions = new List<string>
                {
                    @"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{ActiveNIC}\TCPNoDelay = 1",
                    @"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{ActiveNIC}\TcpAckFrequency = 1",
                    @"HKLM\SOFTWARE\Policies\Microsoft\Windows\Psched\NonBestEffortLimit = 0"
                },
                Presets = new List<string> { "gamer", "creator" },
                ScoreWeight = 10,
                DefaultSelected = netNeedsWork,
                RequiresAdmin = true
            });

            // 5. Power Plan Mastery & USB Anti-Stutter
            string diskIdle = RunProcessCapture("powercfg.exe", "/q SCHEME_CURRENT SUB_DISK DISKIDLE");
            string usbSusp = RunProcessCapture("powercfg.exe", "/q SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
            int pwrThrot = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff") ?? 0);
            bool diskSleepOn = !diskIdle.Contains("Current AC Power Setting Index: 0x00000000");
            bool usbSuspOn = usbSusp.Contains("Current AC Power Setting Index: 0x00000001");
            bool powerNeedsWork = (!r.IsLaptop && (diskSleepOn || usbSuspOn || pwrThrot != 1)) || (r.IsLaptop && usbSuspOn);
            r.Findings.Add(new AuditFinding
            {
                Id = "power_usb",
                Category = "core",
                Title = r.IsLaptop ? "Laptop AC Power & USB Anti-Stutter (Battery-Safe)" : "Desktop Power Plan, USB Anti-Stutter & Zero Power Throttling",
                Status = powerNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = powerNeedsWork
                    ? $"SSD Sleep={(diskSleepOn ? "ON" : "OFF")} · USB Suspend={(usbSuspOn ? "ON" : "OFF")} · PowerThrottling={(pwrThrot == 1 ? "OFF" : "Active")}"
                    : "SSD Idle Sleep OFF · USB Selective Suspend OFF · PCIe ASPM Off · Desktop Power Throttling OFF",
                Detail = r.IsLaptop
                    ? "Laptop detected: disables AC USB Selective Suspend and AC disk spin-down while preserving DC battery life untouched."
                    : "Desktop detected: disables SSD idle sleep, USB Selective Suspend (fixes mouse/headset/DAC micro-stutters), PCIe ASPM, and Windows Power Throttling while keeping smart CPU idle cooling headroom.",
                ExactActions = new List<string>
                {
                    "powercfg /SETACVALUEINDEX SCHEME_CURRENT SUB_DISK DISKIDLE 0",
                    "powercfg /SETACVALUEINDEX SCHEME_CURRENT USB_SELECTIVE_SUSPEND 0",
                    "powercfg /SETACVALUEINDEX SCHEME_CURRENT SUB_PCIEXPRESS ASPM 0",
                    r.IsLaptop ? "Laptop battery DC profile preserved untouched" : @"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling\PowerThrottlingOff = 1"
                },
                Presets = new List<string> { "gamer", "creator", "developer" },
                ScoreWeight = 12,
                DefaultSelected = powerNeedsWork,
                RequiresAdmin = true
            });

            // 6. SSD, NTFS I/O & Long Paths
            string dlaOut = RunProcessCapture("fsutil.exe", "behavior query disablelastaccess");
            bool lastAccessOn = !dlaOut.Contains("DisableLastAccess = 1") && !dlaOut.Contains("DisableLastAccess = 3");
            int longPaths = Convert.ToInt32(ReadReg(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled") ?? 0);
            bool ssdNeedsWork = lastAccessOn || longPaths != 1;
            r.Findings.Add(new AuditFinding
            {
                Id = "ssd_ntfs",
                Category = "core",
                Title = "SSD & NTFS I/O Acceleration + TRIM + Long Paths",
                Status = ssdNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = ssdNeedsWork
                    ? $"NTFS LastAccess writes={(lastAccessOn ? "ENABLED" : "Disabled")} · LongPaths={(longPaths == 1 ? "ON" : "OFF")} · C: {r.SystemDriveFreePct:F1}% free"
                    : $"NTFS LastAccess disabled · LongPaths ON · C: {r.SystemDriveFreeGb:F1} GB ({r.SystemDriveFreePct:F1}%) free",
                Detail = "Eliminates unnecessary NTFS Last Access metadata writes on every file read, disables legacy 8.3 short filenames on C:, enables Win32 Long Paths (>260 chars), and triggers SSD ReTrim.",
                ExactActions = new List<string>
                {
                    "fsutil behavior set disablelastaccess 1",
                    "fsutil 8dot3name set C: 1",
                    @"HKLM\SYSTEM\CurrentControlSet\Control\FileSystem\LongPathsEnabled = 1",
                    "Optimize-Volume -DriveLetter C -ReTrim"
                },
                Presets = new List<string> { "gamer", "creator", "developer", "minimal" },
                ScoreWeight = 10,
                DefaultSelected = ssdNeedsWork,
                RequiresAdmin = true
            });

            // 7. Smart Pagefile Headroom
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
            int targetInitGb = r.RamTotalGb >= 31 ? 4 : 8;
            int targetMaxGb = r.RamTotalGb >= 31 ? 16 : 24;
            bool bloatedPagefile = !pfAlreadyCapped && r.PagefileAllocatedGb >= 12.0 && r.PagefileAllocatedGb > Math.Max(8.0, r.PagefilePeakGb * 1.8);
            r.Findings.Add(new AuditFinding
            {
                Id = "smart_pagefile",
                Category = "core",
                Title = "Smart Pagefile Headroom (Reclaim Bloated SSD Space)",
                Status = bloatedPagefile ? "ACTIONABLE" : "OPTIMAL",
                Summary = bloatedPagefile
                    ? $"pagefile.sys is {r.PagefileAllocatedGb:F1} GB (peak used: {r.PagefilePeakGb:F1} GB) — reclaim ~{Math.Max(0, r.PagefileAllocatedGb - targetInitGb):F1} GB on reboot"
                    : pfAlreadyCapped && r.PagefileAllocatedGb >= 12.0
                        ? $"pagefile.sys capped to {targetInitGb}-{targetMaxGb} GB (reclaims excess SSD space on next reboot)"
                        : $"pagefile.sys: {r.PagefileAllocatedGb:F1} GB allocated (peak {r.PagefilePeakGb:F1} GB)",
                Detail = $"Sets a safe managed pagefile range ({targetInitGb} GB initial, {targetMaxGb} GB max) when Windows over-allocates pagefile.sys far beyond peak demand.",
                ExactActions = new List<string>
                {
                    "Win32_ComputerSystem.AutomaticManagedPagefile = false",
                    $"Win32_PageFileSetting C:\\pagefile.sys -> InitialSize={targetInitGb * 1024} MB, MaximumSize={targetMaxGb * 1024} MB"
                },
                Presets = new List<string> { "gamer", "creator", "developer" },
                ScoreWeight = 8,
                DefaultSelected = bloatedPagefile,
                RequiresAdmin = true
            });

            // 8. Safe Deep Storage Reclaimer
            bool tempNeedsWork = r.StaleTempCount >= 200 || r.ReclaimableMb >= 250;
            r.Findings.Add(new AuditFinding
            {
                Id = "safe_cleanup",
                Category = "core",
                Title = "Deep Safe Temp, WER & Delivery Optimization Cleanup",
                Status = tempNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = $"~{r.ReclaimableMb:F0} MB reclaimable ({r.StaleTempCount:N0} stale >24h %TEMP% entries + Windows Temp, WER & DeliveryOpt caches)",
                Detail = "Deletes only stale temp entries older than 24 hours (skipping locked active files) plus Windows Error Reporting and Delivery Optimization caches. Never touches personal files, browser logins, or active GPU shader caches.",
                ExactActions = new List<string>
                {
                    "Remove %TEMP% entries older than 24 hours (skip in-use files)",
                    @"Clean C:\Windows\Temp, WER\ReportArchive, WER\ReportQueue & DeliveryOptimization\Cache"
                },
                Presets = new List<string> { "gamer", "creator", "developer", "minimal" },
                ScoreWeight = 8,
                DefaultSelected = tempNeedsWork,
                RequiresAdmin = true
            });

            // 9. Persistent Telemetry, P2P Updates, Widgets & UI Lockdown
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
                Title = "Persistent Telemetry, P2P Updates, Widgets & UI Lockdown",
                Status = bloatNeedsWork ? "ACTIONABLE" : "OPTIMAL",
                Summary = bloatNeedsWork
                    ? $"P2P Updates={(doMode == 0 ? "OFF" : "Active")} · Widgets/Ads={(widgetsOff ? "OFF" : "Active")} · MenuDelay={menuDelay}ms"
                    : "P2P Delivery OFF · Widgets/WER/AppCompat Policies Locked · MenuDelay 20ms",
                Detail = "Applies persistent HKLM Group Policies so optimizations survive reboots & Windows Updates. Leaves Defender, Firewall, Windows Update security patches, Audio, Bluetooth & physical printers 100% intact.",
                ExactActions = new List<string>
                {
                    @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization\DODownloadMode = 0",
                    @"HKLM\SOFTWARE\Policies\Microsoft\Dsh\AllowNewsAndInterests = 0 (Widgets off)",
                    @"HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent + AppCompat + WER + Windows Search web junk off",
                    @"HKCU\Control Panel\Desktop\MenuShowDelay = 20, MinAnimate = 0",
                    "Disable CEIP, Compatibility Appraiser & SoftLanding scheduled tasks; flush DNS"
                },
                Presets = new List<string> { "gamer", "creator", "developer", "minimal" },
                ScoreWeight = 14,
                DefaultSelected = bloatNeedsWork,
                RequiresAdmin = true
            });

            // ==================== DEVELOPER PACK (AUTO-DETECTED) ====================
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
                        ? "VS 2026 Unified Settings tuned (parallel builds, searchExclude, GPU accel, telemetry off)"
                        : $"Detected VS 2026 — cap parallel builds to {targetParallel} (for {r.RamTotalGb:F0} GB RAM), exclude node_modules/artifacts, prefer GPU accel",
                    Detail = "Backs up settings.json first, applies schema-verified VS 2026 Unified Settings, opts out VS telemetry via HKLM/HKCU, and cleans stale %TEMP%\\VSTelem caches.",
                    ExactActions = new List<string>
                    {
                        $"Backup & patch {r.Vs2026SettingsPath} (maxParallelBuilds={targetParallel}, searchExclude, GPU accel)",
                        "HKLM & HKCU Visual Studio TelemetryOptIn=0, TurnOffSwitch=1",
                        @"Clean %TEMP%\VSTelem log & PDB caches"
                    },
                    Presets = new List<string> { "developer" },
                    ScoreWeight = 8,
                    DefaultSelected = !vsOpt,
                    RequiresAdmin = true
                });
            }

            if (r.HasVsCode)
            {
                string raw = "";
                try { if (File.Exists(r.VsCodeSettingsPath)) raw = File.ReadAllText(r.VsCodeSettingsPath); } catch { }
                bool codeOpt = raw.Contains("\"files.watcherExclude\"") && raw.Contains("\"telemetry.telemetryLevel\"");
                r.Findings.Add(new AuditFinding
                {
                    Id = "dev_vscode",
                    Category = "dev",
                    Title = "VS Code File Watcher, Search & Telemetry Tuning",
                    Status = codeOpt ? "OPTIMAL" : "ACTIONABLE",
                    Summary = codeOpt
                        ? "VS Code watcher exclusions & telemetry opt-out already configured"
                        : "Exclude node_modules/bin/obj/dist/target from VS Code watchers & search, disable telemetry",
                    Detail = "Stops VS Code's file watcher process from pegging CPU and RAM on big repositories. Backs up Code\\User\\settings.json before merging.",
                    ExactActions = new List<string>
                    {
                        $"Backup & merge {r.VsCodeSettingsPath}",
                        "Add files.watcherExclude & search.exclude for node_modules, bin, obj, dist, target, .git/objects",
                        "Set telemetry.telemetryLevel = \"off\""
                    },
                    Presets = new List<string> { "developer" },
                    ScoreWeight = 6,
                    DefaultSelected = !codeOpt,
                    RequiresAdmin = false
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
                        ? "Git preloadIndex, fscache, untrackedCache, commitGraph & protocol v2 enabled"
                        : "Enable core.preloadIndex, fscache, untrackedCache, commitGraph & index.threads globally",
                    Detail = "Speeds up git status, diff, log, and IDE Git gutters up to 10-40x on large Windows repositories.",
                    ExactActions = new List<string>
                    {
                        "git config --global core.preloadIndex true & core.fscache true",
                        "git config --global core.untrackedCache true & core.commitGraph true",
                        "git config --global fetch.writeCommitGraph true, gc.writeCommitGraph true, index.threads true, protocol.version 2"
                    },
                    Presets = new List<string> { "developer" },
                    ScoreWeight = 6,
                    DefaultSelected = !gitOpt,
                    RequiresAdmin = false
                });
            }

            if (r.HasWsl)
            {
                string wslRaw = "";
                try { if (File.Exists(r.WslConfigPath)) wslRaw = File.ReadAllText(r.WslConfigPath); } catch { }
                bool hasMemCap = wslRaw.IndexOf("memory=", StringComparison.OrdinalIgnoreCase) >= 0;
                int capGb = r.RamTotalGb >= 30 ? 8 : Math.Max(3, (int)Math.Floor(r.RamTotalGb * 0.25));
                r.Findings.Add(new AuditFinding
                {
                    Id = "dev_wsl2",
                    Category = "dev",
                    Title = "WSL2 / Docker Desktop Smart RAM Cap (.wslconfig)",
                    Status = hasMemCap ? "OPTIMAL" : "ACTIONABLE",
                    Summary = hasMemCap
                        ? ".wslconfig already defines a memory limit for vmmem"
                        : $"WSL2 detected without memory cap — cap vmmem to {capGb} GB & enable gradual autoMemoryReclaim",
                    Detail = "By default WSL2 reserves up to 50% of Windows RAM and holds it indefinitely. Adding memory cap + autoMemoryReclaim=gradual keeps Docker/WSL snappy without starving Windows.",
                    ExactActions = new List<string>
                    {
                        $"Backup & update {r.WslConfigPath}",
                        $"[wsl2] memory={capGb}GB + [experimental] autoMemoryReclaim=gradual"
                    },
                    Presets = new List<string> { "developer" },
                    ScoreWeight = 6,
                    DefaultSelected = !hasMemCap,
                    RequiresAdmin = false
                });
            }

            if (r.DevPackDetected)
            {
                if (r.DetectedDevFolders.Count > 0)
                {
                    bool anyRepoIndexed = r.DetectedDevFolders.Any(Win32Native.IsPathIndexedByWindowsSearch);
                    r.Findings.Add(new AuditFinding
                    {
                        Id = "dev_wsearch",
                        Category = "dev",
                        Title = "Exclude Dev Repos from Windows Search Indexer (COM SaveAll)",
                        Status = anyRepoIndexed ? "ACTIONABLE" : "OPTIMAL",
                        Summary = anyRepoIndexed
                            ? $"Windows Search is crawling {r.DetectedDevFolders.Count} dev repo folder(s) — exclude permanently via COM SaveAll()"
                            : "Detected dev repo folders already excluded from Windows Search",
                        Detail = "Uses the official Windows Search COM API (ISearchCrawlScopeManager.SaveAll) so exclusions survive reboots while Start Menu & Documents search stay 100% intact.",
                        ExactActions = r.DetectedDevFolders.Select(f => $"COM ISearchCrawlScopeManager.AddUserScopeRule(\"{f}\", exclude=true) + SaveAll()").ToList(),
                        Presets = new List<string> { "developer" },
                        ScoreWeight = 6,
                        DefaultSelected = anyRepoIndexed,
                        RequiresAdmin = true
                    });
                }

                r.Findings.Add(new AuditFinding
                {
                    Id = "dev_defender",
                    Category = "dev",
                    Title = "Scoped Windows Defender Dev Exclusions (Opt-In)",
                    Status = "ACTIONABLE",
                    Summary = $"Exclude detected dev folders ({r.DetectedDevFolders.Count}), NuGet/npm/Cargo/pip caches & compiler binaries (Defender stays 100% ON)",
                    Detail = "Adds strictly scoped exclusions for your detected code folders and compiler binaries (MSBuild, dotnet, tsc, cargo, git). Never disables Real-Time Protection and never excludes %TEMP% or Downloads.",
                    ExactActions = new List<string>
                    {
                        "Add-MpPreference -ExclusionPath for detected repo folders + NuGet/npm/Cargo/VS/dotnet caches",
                        "Add-MpPreference -ExclusionProcess for devenv, MSBuild, dotnet, VBCSCompiler, tsc, cargo, rustc, node, git"
                    },
                    Presets = new List<string> { "developer" },
                    ScoreWeight = 0, // opt-in security tradeoff, never penalizes score
                    DefaultSelected = false,
                    RequiresAdmin = true
                });
            }

            // ==================== HARDWARE BOTTLENECK RADAR (ADVISORIES) ====================
            if (r.RamDimms == 1 && r.RamTotalGb <= 16.5)
            {
                r.Findings.Add(new AuditFinding
                {
                    Id = "advisory_ram_channel",
                    Category = "core",
                    Title = "Hardware Radar: Single-Channel RAM Detected",
                    Status = "ADVISORY",
                    Summary = $"1x {r.RamTotalGb:F0} GB {r.RamType}-{r.RamConfiguredMhz} stick — adding a matching stick unlocks Dual-Channel bandwidth & 32 GB RAM",
                    Detail = "Read-only hardware insight (no OS setting changed). Dual-channel RAM significantly raises 1% low FPS in CPU-heavy games and prevents IDE/browser swapping.",
                    Presets = new List<string>(),
                    ScoreWeight = 0
                });
            }

            if (r.RamXmpSuspectedOff)
            {
                r.Findings.Add(new AuditFinding
                {
                    Id = "advisory_ram_xmp",
                    Category = "core",
                    Title = "Hardware Radar: RAM Running Below Rated XMP / EXPO Speed",
                    Status = "ADVISORY",
                    Summary = $"{r.RamType} running at {r.RamConfiguredMhz} MHz (rated {r.RamRatedMhz} MHz) — enable XMP / DOCP / EXPO in BIOS for free CPU & FPS gains",
                    Detail = "Read-only BIOS insight. Enabling XMP/EXPO in motherboard UEFI unlocks full memory bandwidth.",
                    Presets = new List<string>(),
                    ScoreWeight = 0
                });
            }

            if (r.SystemDriveFreePct > 0 && r.SystemDriveFreePct < 15.0)
            {
                r.Findings.Add(new AuditFinding
                {
                    Id = "advisory_ssd_space",
                    Category = "core",
                    Title = "Hardware Radar: System SSD Below 15% Free Space",
                    Status = "ADVISORY",
                    Summary = $"C: has only {r.SystemDriveFreePct:F1}% free ({r.SystemDriveFreeGb:F1} GB) — SSDs slow down heavily when SLC write cache is starved",
                    Detail = "Keep at least 15-20% free space on your OS SSD for peak random write performance and flash longevity.",
                    Presets = new List<string>(),
                    ScoreWeight = 0
                });
            }

            int enabledNonProtectedStartup = r.StartupItems.Count(s => s.IsEnabled && !s.IsProtected);
            if (enabledNonProtectedStartup >= 5)
            {
                r.Findings.Add(new AuditFinding
                {
                    Id = "advisory_startup",
                    Category = "core",
                    Title = $"Startup Radar: {enabledNonProtectedStartup} Non-Essential Startup Apps Enabled",
                    Status = "ADVISORY",
                    Summary = "Open the 'Startup & RAM' tab to disable apps you don't need launching at every Windows boot (Task Manager compatible)",
                    Detail = "Trimming background launchers (chat clients, game stores, updaters) cuts boot time and frees 1-3 GB of RAM immediately on login.",
                    Presets = new List<string>(),
                    ScoreWeight = 0
                });
            }
        }

        private static void ComputePerformanceScore(SystemAuditReport r)
        {
            int totalWeight = 0;
            int earnedWeight = 0;
            foreach (var f in r.Findings)
            {
                if (f.ScoreWeight <= 0 || f.Status == "ADVISORY") continue;
                totalWeight += f.ScoreWeight;
                if (f.Status == "OPTIMAL") earnedWeight += f.ScoreWeight;
            }
            r.PerformanceScore = totalWeight > 0
                ? (int)Math.Round(100.0 * earnedWeight / totalWeight)
                : 100;
        }

        public static List<HomeHighlight> BuildHomeHighlights(SystemAuditReport r)
        {
            var list = new List<HomeHighlight>();
            if (r == null) return list;

            var lockedDisplays = r.Displays.Where(d => d.CanUpgradeHz).ToList();
            if (lockedDisplays.Count > 0)
            {
                var first = lockedDisplays[0];
                string extra = lockedDisplays.Count > 1 ? $" (+{lockedDisplays.Count - 1} more)" : "";
                list.Add(new HomeHighlight
                {
                    Status = "action",
                    Text = $"Monitor stuck at {first.CurrentHz} Hz — {first.MaxProgressiveHz} Hz native speed ready to unlock{extra}"
                });
            }
            else if (r.Displays.Count > 0)
            {
                string disp = string.Join(" · ", r.Displays.Take(2).Select(d => $"{d.ShortLabel} {d.CurrentHz} Hz"));
                list.Add(new HomeHighlight
                {
                    Status = "good",
                    Text = $"Displays running at native speed ({disp})"
                });
            }

            int actionableCore = r.Findings.Count(f => f.Category == "core" && f.Status == "ACTIONABLE" && f.Id != "display_hz" && f.Id != "safe_cleanup");
            if (actionableCore > 0)
            {
                list.Add(new HomeHighlight
                {
                    Status = "action",
                    Text = $"{actionableCore} safe Windows, GPU & latency speedup{(actionableCore == 1 ? "" : "s")} ready to apply"
                });
            }
            else
            {
                list.Add(new HomeHighlight
                {
                    Status = "good",
                    Text = "Core GPU, mouse, network, SSD & privacy optimizations are active"
                });
            }

            bool hasStandby = r.Memory.StandbyCacheGb >= 0.75;
            bool hasJunk = r.ReclaimableMb >= 50.0;
            if (hasStandby && hasJunk)
            {
                list.Add(new HomeHighlight
                {
                    Status = "action",
                    Text = $"{r.Memory.StandbyCacheGb:F1} GB cached Standby RAM + {r.ReclaimableMb:F0} MB old temp files ready to clear"
                });
            }
            else if (hasStandby)
            {
                list.Add(new HomeHighlight
                {
                    Status = "action",
                    Text = $"{r.Memory.StandbyCacheGb:F1} GB Standby RAM cache ready for instant 1-click refresh"
                });
            }
            else if (hasJunk)
            {
                list.Add(new HomeHighlight
                {
                    Status = "action",
                    Text = $"{r.ReclaimableMb:F0} MB of old temporary files ready to reclaim safely"
                });
            }
            else
            {
                list.Add(new HomeHighlight
                {
                    Status = "good",
                    Text = $"RAM ({r.Memory.AvailableGb:F1} GB available) & SSD ({r.SystemDriveFreeGb:F0} GB free) look clean"
                });
            }

            int actionableDev = r.Findings.Count(f => f.Category == "dev" && f.Status == "ACTIONABLE" && f.Id != "dev_defender");
            if (actionableDev > 0)
            {
                list.Add(new HomeHighlight
                {
                    Status = "action",
                    Text = $"{actionableDev} detected developer tool speedup{(actionableDev == 1 ? "" : "s")} available in Work & Dev mode"
                });
            }
            else if (r.RamDimms == 1 || r.RamXmpSuspectedOff)
            {
                string tip = r.RamDimms == 1
                    ? "Hardware tip: Single-channel RAM detected (1 stick) — see Hardware & Proof"
                    : $"Hardware tip: RAM running at {r.RamConfiguredMhz} MHz (rated {r.RamRatedMhz} MHz) — check BIOS XMP/EXPO";
                list.Add(new HomeHighlight { Status = "tip", Text = tip });
            }

            return list;
        }

        public static string FormatMarkdownReport(SystemAuditReport r, int? initialScore = null, double? initialFreeRamGb = null, double? initialFreeDiskGb = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# NEANT BOOST v{r.Version} — Windows PC Audit Report");
            if (initialScore.HasValue && initialScore.Value != r.PerformanceScore)
                sb.AppendLine($"- **NEANT BOOST Score**: **{initialScore.Value}/100 -> {r.PerformanceScore}/100 (+{r.PerformanceScore - initialScore.Value} pts)**");
            else
                sb.AppendLine($"- **NEANT BOOST Score**: **{r.PerformanceScore}/100**");

            sb.AppendLine($"- **OS**: {r.OsCaption}");
            sb.AppendLine($"- **CPU**: {r.CpuName} ({r.CpuCores}C/{r.CpuThreads}T)");
            sb.AppendLine($"- **GPU**: {r.GpuName} (MSI Mode: {(r.GpuMsiSupported ? "ON" : "OFF")})");
            sb.AppendLine($"- **RAM**: {r.RamTotalGb:F1} GB {r.RamType}-{r.RamConfiguredMhz} ({r.Memory.AvailableGb:F1} GB avail / {r.Memory.StandbyCacheGb:F1} GB standby · {r.RamDimms} DIMM{(r.RamDimms == 1 ? " — Single Channel" : "s")})");
            if (initialFreeDiskGb.HasValue && Math.Abs(r.SystemDriveFreeGb - initialFreeDiskGb.Value) >= 0.05)
                sb.AppendLine($"- **System SSD**: {initialFreeDiskGb.Value:F2} GB -> {r.SystemDriveFreeGb:F2} GB free ({r.SystemDriveFreePct:F1}%)");
            else
                sb.AppendLine($"- **System SSD**: {r.SystemDriveFreeGb:F1} GB / {r.SystemDriveTotalGb:F1} GB free ({r.SystemDriveFreePct:F1}%)");

            foreach (var d in r.Displays)
            {
                sb.AppendLine($"- **Display ({d.ShortLabel})**: {d.Width}x{d.Height} @ {d.CurrentHz} Hz (Max progressive: {d.MaxProgressiveHz} Hz)");
            }
            sb.AppendLine();
            sb.AppendLine("## Findings");
            foreach (var f in r.Findings)
            {
                sb.AppendLine($"- **[{f.Status}] {f.Title}**: {f.Summary}");
            }
            sb.AppendLine();
            sb.AppendLine("Generated by **NEANT BOOST** — 100% Free & Open Source by Neant TV (https://neant.tv/boost)");
            return sb.ToString();
        }

        public static string FormatJsonReport(SystemAuditReport r)
        {
            var root = new Dictionary<string, object>
            {
                { "version", r.Version },
                { "score", r.PerformanceScore },
                { "os", r.OsCaption },
                { "cpu", r.CpuName },
                { "cpuCores", r.CpuCores },
                { "cpuThreads", r.CpuThreads },
                { "gpu", r.GpuName },
                { "gpuMsiSupported", r.GpuMsiSupported },
                { "ramTotalGb", Math.Round(r.RamTotalGb, 2) },
                { "ramAvailableGb", Math.Round(r.Memory.AvailableGb, 2) },
                { "ramStandbyGb", Math.Round(r.Memory.StandbyCacheGb, 2) },
                { "ramDimms", r.RamDimms },
                { "ramType", r.RamType },
                { "ramConfiguredMhz", r.RamConfiguredMhz },
                { "ramRatedMhz", r.RamRatedMhz },
                { "diskFreeGb", Math.Round(r.SystemDriveFreeGb, 2) },
                { "diskTotalGb", Math.Round(r.SystemDriveTotalGb, 2) },
                { "reclaimableMb", Math.Round(r.ReclaimableMb, 1) },
                { "displays", r.Displays.Select(d => (object)new Dictionary<string, object>
                {
                    { "device", d.DeviceName },
                    { "name", d.ShortLabel },
                    { "width", d.Width },
                    { "height", d.Height },
                    { "currentHz", d.CurrentHz },
                    { "maxHz", d.MaxProgressiveHz }
                }).ToList() },
                { "findings", r.Findings.Select(f => (object)new Dictionary<string, object>
                {
                    { "id", f.Id },
                    { "category", f.Category },
                    { "status", f.Status },
                    { "title", f.Title },
                    { "summary", f.Summary }
                }).ToList() }
            };
            return SimpleJson.FormatPretty(root);
        }
    }
}
