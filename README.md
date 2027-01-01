# NEANT BOOST v2.1

![NEANT BOOST Proof Card](docs/media/01-neant-boost-proof-card.png)

**The free, zero-telemetry, open-source Windows 10/11 PC & Developer Optimizer by [Neant TV](https://neant.tv/boost).**

No paywalls, no "PRO" upsells, no background adware, no placebo snake-oil scripts. **NEANT BOOST v2.0** audits your actual hardware first, computes an honest **0â€“100 Boost Score**, catches hidden bottlenecks (60 Hz-locked 144/240/360 Hz displays, disabled RAM XMP/EXPO, single-channel RAM, legacy GPU IRQ mode, standby RAM cache stutter, startup bloat), previews every exact Registry & Win32 change via **Dry-Run**, creates a **Double Safety Net** (Windows System Restore Point + snapshot backup), and lets you undo everything in one click.

---

## Download or Run (Four Ways)

### 1. Native Windows App (`NeantBoost.exe`, ~186 KB â€” Zero Runtime Required)
Download the single-file native WPF executable from **[neant.tv/boost](https://neant.tv/boost)** or **[GitHub Releases](https://github.com/GeoffreyKnobloch/neant-boost/releases)** (built on `.NET Framework 4.8`, pre-installed on every Windows 10 & Windows 11 PC).

- Starts **without Admin** and **zero network requests** so you can audit offline and read-only first.
- Prompts for Windows UAC **only** when you click **Apply Selected Boosts**, **Flush Standby RAM**, or **Restore Last Backup**.
- Export a 1-click **1200Ã—630 Obsidian/Gold Proof Card PNG** (`Proof Card PNG` button or `NeantBoost.exe --export-card proof.png`) to share your real Before â†’ After Boost Score.

### 2. Scoop Package Manager (Works Today)
```powershell
scoop bucket add neant https://github.com/GeoffreyKnobloch/neant-boost
scoop install neant/neant-boost
```

### 3. Windows Package Manager (`winget`)
```powershell
winget install NeantCorp.NeantBoost
```

### 4. Zero-Install Inspectable PowerShell Edition
Inspect every line at [`https://neant.tv/boost.ps1`](https://neant.tv/boost.ps1), or run directly in PowerShell:

```powershell
irm https://neant.tv/boost.ps1 | iex
```

Or use headless CLI flags:

```powershell
# Read-only hardware & bottleneck audit with 0-100 Boost Score (no Admin required)
.\NeantBoost.ps1 -Audit

# Dry-run preview of every exact change for a profile (zero system mutations)
.\NeantBoost.ps1 -DryRun -Preset Gamer

# Unlock monitors stuck at 60 Hz to their native 144/165/240 Hz
.\NeantBoost.ps1 -UnlockHz

# Purge Windows Standby RAM cache cleanly (eliminates DX12 cache stutter)
.\NeantBoost.ps1 -FlushStandbyRam

# Apply Gamer, Creator, Developer, or Minimal preset (elevated PowerShell)
.\NeantBoost.ps1 -Apply -Preset Gamer
.\NeantBoost.ps1 -Apply -Preset Developer

# Restore your latest automatic backup snapshot
.\NeantBoost.ps1 -Rollback
```

---

## What Makes NEANT BOOST v2.0 Different

### 1. Hardware Bottleneck Radar & Honest 0â€“100 Score
- **EDID Monitor Friendly-Name Detection & Hz Unlocker**: Resolves exact monitor model names via `WmiMonitorID` (e.g., `AUS ROG PG259QN`, `IVM PLG2488H`), verifies maximum progressive Hz with `CDS_TEST`, and persists via `CDS_UPDATEREGISTRY`.
- **RAM Channel & XMP/EXPO Speed Radar**: Detects single-channel DIMM configurations AND DDR4/DDR5 sticks running below rated XMP/DOCP/EXPO speeds.
- **GPU PCIe MSI Interrupt Audit**: Checks `MSISupported` on discrete NVIDIA/AMD/Intel GPUs and enables Message-Signaled Interrupts where needed to eliminate legacy IRQ DPC latency spikes.
- **Before â†’ After Performance Proof**: Tracks session delta across Score, Free RAM, Free SSD GB, and Monitor Hz with 1-click **Copy Proof** & **Export JSON**.
- **On-Demand DNS Latency Benchmark**: Zero network traffic on startup; click **Run DNS Ping Test** to live-benchmark Cloudflare (`1.1.1.1`), Google (`8.8.8.8`), Quad9 (`9.9.9.9`), and OpenDNS (`208.67.222.222`).

### 2. Four One-Click Presets + Expandable Per-Card Action Inspector
- **Competitive Gamer** Â· **Creator & Streamer** Â· **Pro Developer** Â· **Safe Minimal**
- Click **Inspect** on any optimization card (or **Dry-Run Preview**) to see the exact Registry path, Win32 call, or config key before applying.

### 3. Startup Apps Manager & Native Standby RAM Purger
- **Task Managerâ€“Synced Startup Manager**: Toggle `HKCU`/`HKLM` Run apps via Windows' official `StartupApproved\Run` flags (never deletes registry entries; shields Windows Security, audio, and GPU drivers).
- **Live RAM Composition Bar + 1-Click Standby RAM Purge**: Visualizes In-Use / Standby Cache / Free RAM and calls `NtSetSystemInformation(SystemMemoryListInformation, MemoryPurgeStandbyList)` cleanly without closing apps.

### 4. Core Boost Modules
| Module | What It Optimizes | Persistence |
|---|---|---|
| **Native Monitor Hz Unlocker** | Unlocks 120 / 144 / 165 / 240+ Hz monitors stuck at 60 Hz | `CDS_UPDATEREGISTRY` |
| **GPU HAGS, MSI Mode & MMCSS** | `HwSchMode=2`, GPU `MSISupported=1`, Game Mode ON, GameDVR OFF, Games MMCSS High, `NetworkThrottlingIndex=0xFFFFFFFF`, `Win32PrioritySeparation=38` | HKLM / HKCU Registry |
| **Raw 1:1 Mouse Input** | Disables Enhance Pointer Precision live via `SPI_SETMOUSE` (zero reboot required) | Immediate + HKCU |
| **Competitive Network Stack** | Disables Nagle's algorithm (`TCPNoDelay=1`, `TcpAckFrequency=1`) on active physical NICs + QoS `NonBestEffortLimit=0` | Active NIC TCPIP Registry |
| **Power & USB Anti-Stutter** | Desktop: SSD sleep OFF, USB Selective Suspend OFF, PCIe ASPM Off, `PowerThrottlingOff=1`. Laptop: AC-only, battery-safe! | Active `powercfg` + HKLM |
| **SSD, NTFS I/O & Smart Pagefile** | `DisableLastAccess=1`, `8dot3name=1`, `LongPathsEnabled=1`, SSD `ReTrim`, smart `4â€“16 GB` / `8â€“24 GB` managed pagefile when Windows bloats it | Kernel / NTFS persistent |
| **Deep Safe Junk Reclaimer** | Pre-measures reclaimable MB; removes only >24h `%TEMP%`, `Windows\Temp`, WER & DeliveryOpt caches (never touches logins or active GPU shaders) | Immediate SSD space |
| **Persistent Privacy & UI Lockdown** | Locks P2P Delivery Optimization, Widgets, Bing Start search, WER & AppCompat off via `HKLM\SOFTWARE\Policies`; disables telemetry tasks; `MenuShowDelay=20ms` | `HKLM\SOFTWARE\Policies` |

### 5. Auto-Detected Developer Pack
- **Visual Studio 2026 (`18.0_*`)**: Schema-validated `settings.json` tuning scaled to your RAM/CPU cores, search exclusions, GPU acceleration, telemetry opt-out & `%TEMP%\VSTelem` cleanup.
- **VS Code**: Merges `files.watcherExclude` & `search.exclude` for `node_modules`/`bin`/`obj`/`dist`/`target`/`.git/objects` + disables telemetry (backed up first).
- **Git Global Speedups**: `preloadIndex`, `fscache`, `untrackedCache`, `commitGraph`, `fetch.writeCommitGraph`, `gc.writeCommitGraph`, `index.threads`, `protocol.version 2`.
- **WSL2 / Docker Desktop Smart RAM Cap (`.wslconfig`)**: Caps runaway `vmmem` RAM usage + enables `autoMemoryReclaim=gradual`.
- **Windows Search Repo Exclusions**: Native COM `ISearchCrawlScopeManager.SaveAll()` exclusions that survive reboots while keeping Start Menu search 100% intact.
- **Opt-In Scoped Defender Dev Exclusions**: Excludes detected repo folders, NuGet/npm/Cargo/Gradle/pip caches & compiler binaries while keeping **Defender Real-Time Protection 100% ON**.

---

## Safety & Anti-Greed Guarantees

- **Never disables** Windows Defender, Windows Firewall, Windows Update security patches, Audio, Bluetooth, or Print Spooler when a physical printer is installed.
- **Double Safety Net**: Creates a Windows System Restore Point **plus** a full snapshot backup (`.reg` hives + VS/VS Code/WSL configs) in `Documents\NeantBoost-Backups\<timestamp>\`.
- **Zero Telemetry & Zero Startup Network Calls**: Runs 100% offline. Update checks and DNS pings only run when you explicitly click their buttons.
- **100% MIT Open Source**: Built in the open by [Neant TV](https://neant.tv) (`GeoffreyKnobloch/neant-boost`).

---

## Building From Source

```powershell
dotnet build src\NeantBoost\NeantBoost.csproj -c Release
```
