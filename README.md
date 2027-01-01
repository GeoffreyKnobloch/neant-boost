# NEANT BOOST

**Free, open-source Windows 10/11 PC & Developer Optimizer by [Neant TV](https://neant.tv/boost).**

No paywalls, no "PRO" upsells, no telemetry, no black-box registry hacks. **NEANT BOOST** runs a read-only hardware audit first, shows you real bottlenecks on your actual PC, backs up every touched registry hive and config automatically, and lets you undo changes in one click.

---

## Download or Run (Two Ways)

### 1. Native Windows App (`NeantBoost.exe`, ~150 KB — Zero Runtime Required)
Download the latest single-file executable from **[neant.tv/boost](https://neant.tv/boost)** or **[GitHub Releases](https://github.com/GeoffreyKnobloch/neant-boost/releases)** (built on `.NET Framework 4.8`, pre-installed on every Windows 10 & Windows 11 PC).

- Starts **without Admin** so you can inspect your PC read-only first.
- Prompts for Windows UAC **only** when you click **Apply Selected** or **Restore Backup**.

### 2. Zero-Install Inspectable PowerShell Edition
Read every line first at [`https://neant.tv/boost.ps1`](https://neant.tv/boost.ps1), or run directly in PowerShell:

```powershell
irm https://neant.tv/boost.ps1 | iex
```

Or run headless CLI modes:

```powershell
# Read-only hardware & bottleneck audit (zero admin required)
.\NeantBoost.ps1 -Audit

# Unlock monitors stuck at 60 Hz to their native 144/165/240 Hz
.\NeantBoost.ps1 -UnlockHz

# Apply Gamers & Creators Core + Auto-Detected Dev Pack (elevated PowerShell)
.\NeantBoost.ps1 -Apply -IncludeDevPack

# Restore your latest automatic backup snapshot
.\NeantBoost.ps1 -Rollback
```

---

## What NEANT BOOST Audits & Optimizes

### Gamers & Creators Core
| Module | What It Checks & Fixes | Reboot Persistence |
|---|---|---|
| **Native Monitor Refresh Rates** | Detects 120 / 144 / 165 / 240 Hz displays stuck at 60 Hz, tests with Win32 `CDS_TEST`, switches cleanly to max progressive Hz | `CDS_UPDATEREGISTRY` |
| **GPU, Game Mode & Latency** | Enables Hardware-Accelerated GPU Scheduling (`HwSchMode=2`) on discrete GPUs, Game Mode ON, GameDVR OFF, Games MMCSS High, disables `NetworkThrottlingIndex`, tunes `Win32PrioritySeparation` | HKLM / HKCU Registry |
| **Desktop Power & USB Stability** | Disables SSD idle sleep (`DISKIDLE=0`), disables USB Selective Suspend (fixes mouse/headset/controller micro-stutters), PCIe ASPM Off (laptop battery-safe) | Active `powercfg` scheme |
| **SSD & NTFS I/O + TRIM** | Disables NTFS Last Access metadata writes (`DisableLastAccess=1`), disables legacy 8.3 names on `C:`, enables Win32 `LongPathsEnabled=1`, runs SSD `ReTrim` | Kernel / NTFS persistent |
| **Smart Pagefile Headroom** | Detects Windows auto-bloating `pagefile.sys` far above peak usage (e.g., 23 GB allocated vs 6 GB peak) and sets a safe `8–24 GB` managed range | `Win32_PageFileSetting` |
| **Safe Storage Cleanup** | Removes only stale `%TEMP%` items older than 24h (skips locked active files), `Windows\Temp`, WER queues & Delivery Optimization cache — never touches personal files or active GPU shader caches | Immediate SSD space |
| **Telemetry, P2P & Ads Lockdown** | Locks Delivery Optimization P2P off (`DODownloadMode=0`), Widgets off (`AllowNewsAndInterests=0`), WER/AppCompat/Bing Start Search off via `HKLM\SOFTWARE\Policies`, disables CEIP/SoftLanding tasks, sets `MenuShowDelay=20ms` & `MinAnimate=0` | `HKLM\SOFTWARE\Policies` & Task Scheduler |

### Developer Pack *(Auto-Detected)*
| Module | What It Checks & Fixes |
|---|---|
| **Visual Studio 2026** | Backs up `settings.json`, scales `maxParallelBuilds` to your actual RAM/CPU cores, excludes `node_modules`/`artifacts`/`dist`/`build` from Search, prefers GPU hardware acceleration, trims idle CodeLens/TS/Copilot indexing, opts out telemetry & clears `%TEMP%\VSTelem` |
| **Git Speedups** | Enables `core.preloadIndex`, `core.fscache`, `core.untrackedCache`, `core.commitGraph`, `fetch.writeCommitGraph`, `gc.writeCommitGraph`, `index.threads` globally |
| **Windows Search Repo Exclusion** | Excludes detected `source\repos` / dev folders using the official COM `ISearchCrawlScopeManager.SaveAll()` API so exclusions survive reboots while Start Menu search stays intact |
| **Scoped Defender Dev Exclusions** *(Opt-in)* | Adds strictly scoped exclusions for your detected repo/NuGet/VS/dotnet/npm-cache directories & build executables — **Defender real-time protection stays 100% ON** |

---

## Safety & Anti-Greed Guarantees

- **Never disables** Windows Defender, Windows Firewall, Windows Update security patches, Audio, Bluetooth, or Print Spooler when a physical printer is installed.
- **Automatic Backups**: Every apply saves `.reg` hive exports and original Visual Studio `settings.json` under `Documents\NeantBoost-Backups\<timestamp>\`.
- **1-Click Rollback**: Click **Restore Last Backup** in the app or run `.\NeantBoost.ps1 -Rollback`.
- **100% MIT Open Source**: Built in the open by [Neant TV](https://neant.tv) (`GeoffreyKnobloch/neant-boost`).

---

## Building From Source

```powershell
dotnet build src\NeantBoost\NeantBoost.csproj -c Release
```

Output binary: `src\NeantBoost\bin\Release\net48\NeantBoost.exe`
