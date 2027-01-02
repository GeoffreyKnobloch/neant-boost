# NEANT BOOST v3.0

**The free, zero-telemetry, MIT open-source Windows 10/11 PC & Developer Optimizer by [Neant TV](https://neant.tv/boost).**

No paywalls, no "PRO" upsells, no background adware, no placebo snake-oil scripts. **NEANT BOOST v3.0** ships in **two native editions powered by the exact same audited open-source engine**:

1. **NEANT BOOST (`NeantBoost.exe`, 213 KB)** — Clean, beginner-friendly **Quick Boost** Home interface (pick **Gaming**, **Balanced & Safe**, or **Work & Dev** -> click **BOOST MY PC**) with full power-user control neatly organized under **Advanced** menus (*Custom Tweaks*, *Startup & RAM*, *Hardware & Proof*, *Activity Log*).
2. **NEANT BOOST Express (`NeantBoost-Express.exe`, 153 KB)** — Zero-menu 1-click companion. Double-click once: creates automatic backup + Restore Point, applies every safe optimization for your hardware, flushes Windows Standby RAM, shows your Before -> After score, and closes automatically in 4 seconds.

![NEANT BOOST v3.0 Quick Boost Home](docs/media/01-neant-boost-home.png)

---

## Two Editions, One Audited Engine

### 1. Visual App — `NeantBoost.exe` (213 KB · Recommended First Download)
Download from **[neant.tv/boost](https://neant.tv/boost)** or **[GitHub Releases](https://github.com/GeoffreyKnobloch/neant-boost/releases)** (native `.NET Framework 4.8` WPF — pre-installed on every Windows 10 & Windows 11 PC, zero runtime install).

- **Beginner-friendly Quick Boost Home**: Plain-English health summary, honest **0–100 Boost Score**, 3 simple mode cards, and one big **BOOST MY PC** button — zero technical jargon or terminal walls.
- **Full Advanced Menus (1 click away)**:
  - **Custom Tweaks**: Individually toggle every Core & Developer module, click **Inspect** to see exact Registry/Win32 calls, or run **Dry-Run Preview**.
  - **Startup & RAM**: Live In-Use / Standby Cache / Free RAM visualizer, 1-click **Flush Standby RAM**, and Task-Manager-synced Startup Manager.
  - **Hardware & Proof**: RAM channel & XMP/EXPO radar, GPU PCIe MSI Mode check, EDID monitor Hz audit, on-demand DNS ping test, and **1200x630 Proof Card PNG** export.
  - **Activity Log**: Complete transparent execution log, manual update check, and backups shortcut.
- Starts **non-elevated** and **100% offline** (zero startup network calls). Prompts for Windows UAC only when you apply changes, flush Standby RAM, or undo.

![NEANT BOOST v3.0 Advanced Custom Tweaks](docs/media/02-neant-boost-advanced-tweaks.png)

### 2. Zero-Menu 1-Click — `NeantBoost-Express.exe` (153 KB · Click, Boost & Bye)
Once you trust NEANT BOOST, keep `NeantBoost-Express.exe` on your desktop as a 1-click pre-game launcher:

- Double-click -> single UAC prompt -> sleek Obsidian & Gold floating status card -> auto-backup + Restore Point -> applies all safe hardware-matched tweaks + flushes Standby RAM -> displays exact score jump -> auto-closes in 4 seconds (with `Keep Open`, `Undo`, and `Full App` micro-controls).
- Supports CLI flags: `--silent` (0s exit), `--no-restore-point`, `--rollback` (instant undo), `--preview` (read-only visual preview), `--audit` (`--json`).

![NEANT BOOST v3.0 Express Mini-Card](docs/media/05-neant-boost-express.png)

### 3. Scoop Package Manager (Both Editions)
```powershell
scoop bucket add neant https://github.com/GeoffreyKnobloch/neant-boost
scoop install neant/neant-boost
scoop install neant/neant-boost-express
```

### 4. Zero-Install Inspectable PowerShell Edition
Inspect every line at [`https://neant.tv/boost.ps1`](https://neant.tv/boost.ps1), or run directly:

```powershell
irm https://neant.tv/boost.ps1 | iex
```

```powershell
.\NeantBoost.ps1 -Audit                  # Read-only hardware audit & 0-100 score
.\NeantBoost.ps1 -DryRun -Preset Gamer   # Preview exact changes (zero mutations)
.\NeantBoost.ps1 -UnlockHz               # Unlock 120/144/165/240+ Hz displays
.\NeantBoost.ps1 -FlushStandbyRam        # Purge DX12-stuttering Standby RAM cache
.\NeantBoost.ps1 -Apply -Preset Gamer    # Apply Gamer / Creator / Developer / Minimal
.\NeantBoost.ps1 -Rollback               # Restore latest automatic backup snapshot
```

---

## Core & Developer Optimizations

| Module | What It Optimizes | Persistence |
|---|---|---|
| **Native Monitor Hz Unlocker** | Resolves EDID monitor names, unlocks 120 / 144 / 165 / 240+ Hz panels stuck at 60 Hz | `CDS_UPDATEREGISTRY` |
| **GPU HAGS, MSI Mode & MMCSS** | `HwSchMode=2`, discrete GPU PCIe `MSISupported=1`, Game Mode ON, GameDVR OFF, Games MMCSS High, `NetworkThrottlingIndex=0xFFFFFFFF`, `Win32PrioritySeparation=38` | HKLM / HKCU Registry |
| **Raw 1:1 Mouse Input** | Disables Enhance Pointer Precision live via `SPI_SETMOUSE` (zero reboot; untouched in Balanced/Creator modes) | Immediate + HKCU |
| **Competitive Network Stack** | Disables Nagle's algorithm (`TCPNoDelay=1`, `TcpAckFrequency=1`) on active physical NICs + QoS `NonBestEffortLimit=0` | Active NIC TCPIP Registry |
| **Power & USB Anti-Stutter** | Desktop: SSD sleep OFF, USB Selective Suspend OFF, PCIe ASPM Off, `PowerThrottlingOff=1`. Laptop: AC-only, battery-safe! | Active `powercfg` + HKLM |
| **SSD, NTFS I/O & Smart Pagefile** | `DisableLastAccess=1`, `8dot3name=1`, `LongPathsEnabled=1`, SSD `ReTrim`, smart managed pagefile when Windows bloats it | Kernel / NTFS persistent |
| **Standby RAM & Safe Cleanup** | Native `NtSetSystemInformation` Standby RAM purge + >24h `%TEMP%`, `Windows\Temp`, WER & DeliveryOpt cleanup | Immediate RAM & SSD space |
| **Persistent Privacy Lockdown** | Locks P2P Delivery Optimization, Widgets, Bing Start search, WER & AppCompat off via `HKLM\SOFTWARE\Policies`; disables telemetry tasks | `HKLM\SOFTWARE\Policies` |
| **Auto-Detected Developer Pack** | Visual Studio 2026, VS Code watchers/search, Git global speedups (`commitGraph`, `fscache`, `untrackedCache`), WSL2 `.wslconfig` RAM cap, COM Windows Search exclusions, opt-in scoped Defender dev exclusions | Native configs + COM `SaveAll()` |

---

## Safety & Anti-Greed Guarantees

- **Never disables** Windows Defender, Windows Firewall, Windows Update security patches, Audio, Bluetooth, or Print Spooler when a physical printer is installed.
- **Double Safety Net**: Creates a Windows System Restore Point **plus** a full snapshot backup (`.reg` hives + VS/VS Code/WSL configs) in `Documents\NeantBoost-Backups\<timestamp>\`.
- **Zero Telemetry & Zero Startup Network Calls**: Runs 100% offline. Update checks and DNS pings run only when explicitly clicked.
- **100% MIT Open Source**: Built in the open by [Neant TV](https://neant.tv) (`GeoffreyKnobloch/neant-boost`).

---

## Building From Source

```powershell
dotnet build src\NeantBoost\NeantBoost.csproj -c Release
dotnet build src\NeantBoost.Express\NeantBoost.Express.csproj -c Release
.\test\smoke.ps1
```

---

## More Free Zero-Dep Tools by Neant TV

| Project | What It Does |
| :--- | :--- |
| **[ZeroBloc MCP](https://github.com/GeoffreyKnobloch/zerobloc-mcp)** | Zero-dependency AI game studio MCP & CLI: 6 playable 3D/2D starters, level reachability prover, offline PBR/sprite/SFX/music synths, GLB audit & itch.io ZIP export. |
| **[DropBridge MCP](https://github.com/GeoffreyKnobloch/dropbridge-mcp)** | Zero-dependency, sandbox-jailed MCP server for reliable AI browser file uploads, file-chooser interception & HTML5 drag-and-drop over official CDP. |
| **[ConfigSkiff MCP](https://github.com/GeoffreyKnobloch/configskiff-mcp)** | Offline CLI & read-only MCP server that converts Antigravity `mcp_config.json` entries into selective Codex TOML blocks with zero dependencies. |
| **[Neant Boost](https://github.com/GeoffreyKnobloch/neant-boost)** | Free, zero-telemetry MIT Windows 10/11 PC & Developer Optimizer (213 KB): 0-100 score, 1-click Express Boost, EDID Hz unlocker, Standby RAM purge & instant rollback. |
| **[Neant TV MCP](https://github.com/GeoffreyKnobloch/neant-tv-mcp-skill)** | Official Streamable HTTP MCP server & skill for Watch Together rooms (up to 5,000 viewers), hidden-gem live discovery, 8-language Secret Santa & Smart TV casting. |
| **[Play Car Soccer on neant.tv](https://neant.tv/game/soccer-pro)** | Jump straight into zero-download browser 3D Car Soccer and the Game Vault directly on [neant.tv](https://neant.tv). |
