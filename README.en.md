[Português](README.md) | **English** | [Español](README.es.md)

<p align="center">
  <img src="docs/assets/logo.png" alt="Tosco OptmZDebloatW11 logo" width="128">
</p>

<h1 align="center">Tosco OptmZDebloatW11</h1>

<p align="center"><b>Tosco — transparent Windows gaming optimizer: only what measurement proves</b><br>
Every tweak says what it does, what it does NOT do, and how much real gain to expect. Open source (MIT).</p>

<p align="center">
  <a href="https://github.com/otosco/ToscoOptmZDebloatW11/releases/latest"><b>Download ToscoOptmZDebloatW11.exe</b></a> ·
  <a href="docs/ANALISE_CONCORRENTES.md">Analysis of similar tools (Portuguese)</a> ·
  <a href="CONTRIBUTING.md">Contribute</a>
</p>

![Tosco OptmZDebloatW11 dashboard](docs/screenshots/dashboard.en.png)

> The screenshots use fictitious demo data (hardware, paths, snapshot) through a fake bridge in `docs/screenshots/mock-bridge.js`. The tweak catalog shown is the real one.

## What it runs on

Everything is local and telemetry-free: no accounts, no automatic updates, no remote scripts and no dependencies downloaded at runtime.

- **C# / .NET 8** (single self-contained executable): tweak engine, backup, revert and measurement.
- **WinForms + WebView2**: the window hosts the web interface embedded in the executable (plain HTML, CSS and JavaScript, no CDN).
- **WMI**: reads hardware, Windows and firmware information (read-only).
- **NVAPI DRS**: NVIDIA driver global profile through the installed driver's own API.
- **Windows registry, services and tasks**: where the declarative tweaks write, always backing up the original value.
- **PowerShell**: only to list/remove/reinstall Appx apps and to create the restore point.
- **Network**: the only activity is the optional ping/jitter test in the Diagnostics / Cleanup tab, triggered by you (ICMP or TCP 443 to public servers); nothing is sent.

The interface has an **About** screen with these same details, the version and links.

## The idea

Most "optimizers" sell quantity: hundreds of tweaks, without telling you which ones matter. Tosco does the opposite: **full transparency per tweak**.

- **What it does / what it does NOT do / real gain / when to use / metrics**: every card answers this with specific text (the validator rejects generic text).
- **Honest gain classification**: `ganho_comprovado` (proven gain), `marginal`, `placebo` or `risco_seguranca` (security risk), each with a justification. In the 154-tweak catalog: **3 proven gain, 62 marginal, 86 placebo, 3 security risk**. We tell the user to their face, and the UI filters by classification.
- **Atomic backup and full revert**: the original value of every target (including "did not exist") is captured before the first change and restored on revert. There is a "Restore factory defaults" button on the Dashboard.
- **Anti-cheat Safe Mode** (Vanguard, FACEIT, Easy Anti-Cheat, BattlEye): hides and blocks tweaks that touch HVCI, VBS, CPU mitigations, TPM, DEP, CFG or test-signing, and asks for extra confirmation on the others when an anti-cheat is detected.
- **Snapshot Extractor**: capture the Windows state, run another tool, compare. Tosco shows what it really changed, filters noise, flags known placebos and exports the valid keys as new tweaks.
- **Game Booster**: when it detects the game, it raises priority, sets affinity, clears the Standby List and reverts everything when the game closes. It never touches anti-cheat processes. Optional: it holds the Windows timer at 0.5 ms only while the game is open (no scheduled task and nothing installed; the real gain varies by Windows version and CPU, and on recent Windows 11 it is usually small).
- **Restart reminder**: on the Dashboard and before starting the Game Booster, Tosco warns when the PC has been on for more than 7 days. Restarting is one of the real causes of perceived improvement after "optimizing".
- **Cache cleanup**: temp files, NVIDIA, AMD and Intel shader caches (checked by default) and, optional and unchecked, the Windows font cache (Tosco stops the FontCache service, cleans and restarts it; if it will not stop, the item is skipped). Deleting shaders can cause a one-time stutter on the first launch of games.
- **Profiles**: Maximum Competitive, Balanced (Anti-Cheat Safe), **Only what has gain** (only proven-gain and safe marginal tweaks, no placebo, no security risk, anti-cheat safe) and Windows Default (revert everything); performance profiles do not apply placebos.
- **NVIDIA driver (global profile)**: 5 settings read and written through the API of your installed driver (`nvapi64.dll`, the same global profile as the NVIDIA Control Panel): power at maximum performance, VSync off, pre-rendered frames = 1, highest refresh rate and unlimited shader cache. Nothing is downloaded or bundled; the original value (or "no override") goes into the backup before writing and revert restores exactly that. The gain is consistency and latency, not average FPS. Without an NVIDIA GPU or `nvapi64.dll`, the section is disabled with the reason. Details and IDs in [docs/NVIDIA_DRS.md](docs/NVIDIA_DRS.md).
- **Command line** for automation (`--apply`, `--revert-all`, `--list-profiles`).
- **Multilingual**: Portuguese (Brazil), English and Spanish, switched instantly.
- **Nothing is applied without your click.** Closing the window ends the process completely; there is no resident service.

## Diagnostic and Before/After Measurement

- **System diagnostic** (read-only): power plan, Game Mode, Game DVR, MPO, HAGS, mouse acceleration, timer resolution, VBS/HVCI, uptime, RAM, top consumers (names only), startup programs, services, video driver age, disk space and temperature/clock when available without a driver. Each finding has a status (ok, attention, problem), an explanation and a suggested action tied to a catalog tweak, saying whether it is proven gain, marginal or placebo. Placebo is never recommended as a gain; when a tweak is already applied or will not help on your hardware, the diagnostic says so.
- **Quick latency test** (about 10 s, read-only): scheduler jitter (Sleep 1 ms: mean, p95, p99, max), effective timer resolution, system-call latency, CPU time variation and a memory copy to detect throttling. Each run is saved locally (date and before/after label, no personal data) and two runs can be compared with delta, percentage and margin of error; variation within noise is shown as "within the margin of error". Guided flow: measure before, apply, measure after, see the report (repeat 3 times for more confidence).
- **This does NOT measure FPS or frametime.** For FPS use CapFrameX or PresentMon.
- **Export report**: self-contained HTML and/or Markdown (in 3 languages), without user name, machine name, serial or personal paths.
- Command line: `ToscoOptmZDebloatW11.exe --diagnose` and `ToscoOptmZDebloatW11.exe --measure [--label before|after] [--no-save]`.

## What is new in v1.4.1

- **New icon and identity**: a gauge with a check mark (measured and proven), in cyan and lime, legible from 16 to 256 px. The interface follows the new palette.
- **Tagline** in 3 languages: "transparent Windows gaming optimizer: only what measurement proves".
- **About screen**: version, purpose, technologies used, inspirations (Win11Debloat, winutil, Atlas), license and usage notice.
- The window title follows the selected language.

## What is new in v1.4.0

- **Apps tab**: detects (via `Get-AppxPackage`) and removes Windows preinstalled apps for your user only. Three groups (Safe, Optional, Not recommended), a checkbox per app, essential apps protected (Store, runtimes, Xbox Identity, system shell, Windows Security) and a list of what Tosco removed, with **Reinstall** and **Open in Store**. Removal is **only partly reversible** (app data may be lost) and the UI says so before you confirm.
- **Privacy & AI** (19 tweaks) and **Interface & Start** (16 tweaks): ads and suggestions, cloud search, Copilot/Edge/Paint/Notepad, Explorer, Start menu and taskbar. They are classified as `placebo` for performance on purpose: the value is privacy and comfort, not FPS. Those that touch Explorer say they need an Explorer restart or logoff.
- **Preview (dry run)**: before applying or reverting, see current value -> target value for each item, without writing anything.
- **Export and import profile** as JSON: carry your selection to another PC (unknown or incompatible ids are skipped).
- **New interface**: SVG icons, dark and light theme, global search (Ctrl+K), filters (category, classification, risk, anti-cheat, applied or not), a side detail panel (what it does, what it does NOT do, real gain, when to use, how to revert), a selection summary bar and a first-run tour.
- **3 languages** (Português, English, Español) with a visible selector; the whole catalog and UI are translated.
- Total: **154 tweaks** (3 `ganho_comprovado`, 62 `marginal`, 86 `placebo`, 3 `risco_seguranca`) in 8 categories: debloat 41, GPU 23, privacy 19, interface 16, CPU 15, network 15, kernel 13, input 12.

## Screenshots

| | |
|---|---|
| ![Tweak catalog with classification badges](docs/screenshots/catalog.png) **Catalog with classification badges** | ![Classification filter: placebos](docs/screenshots/filter.en.png) **Filter by classification** |
| ![Expanded card: what it does, what it does not do, real gain](docs/screenshots/card.en.png) **Card: what it does / does NOT do / real gain** | ![Temporary cache cleanup](docs/screenshots/cache.png) **Cache cleanup with measured sizes** |
| ![Snapshot extractor](docs/screenshots/extractor.en.png) **Snapshot Extractor** | ![Ready-made profiles](docs/screenshots/profiles.png) **Ready-made profiles and full revert** |

| | |
|---|---|
| ![Apps tab](docs/screenshots/apps.en.png) **Apps: removal with groups and protection** | ![Detail panel](docs/screenshots/detail.png) **Tweak detail panel** |
| ![System diagnostic](docs/screenshots/analise.png) **Diagnostic** | ![Before/after measurement](docs/screenshots/medicao.png) **Before/after measurement** |
| ![Light theme with selection bar](docs/screenshots/light.png) **Light theme and selection bar** | ![Dashboard in Spanish](docs/screenshots/dashboard.es.png) **Spanish** |
| ![About screen](docs/screenshots/about.en.png) **About screen: purpose, what it runs on and references** | ![Dashboard in Portuguese](docs/screenshots/dashboard.png) **Portuguese** |

Some screenshots are in Portuguese (the default language); see also the [Portuguese dashboard](docs/screenshots/dashboard.png).

## Installation

1. Open the [**Releases**](https://github.com/otosco/ToscoOptmZDebloatW11/releases/latest) tab and download `ToscoOptmZDebloatW11.exe` (version v1.4.1).
2. Check the hash (optional, recommended):
   ```
   certutil -hashfile ToscoOptmZDebloatW11.exe SHA256
   ```
   SHA256 of v1.4.1: `404e17c7b629f78506fde368b7f7fb821b3fc55b67ba2ed45c52ff5ff7ee159c`
3. Right-click `ToscoOptmZDebloatW11.exe` and choose **Run as administrator**. The manifest already requests administrator privileges.
4. Windows may show a **SmartScreen** warning ("Windows protected your PC"): the executable is **not code-signed** (a signing certificate costs money) and it is a new file without reputation. If you trust the source and checked the hash, use "More info" and "Run anyway". If you would rather not, build it yourself (below).

Requirements: Windows 10/11 x64 with the WebView2 runtime (included in Windows 11 and most Windows 10 installs). .NET does not need to be installed: the executable is self-contained.

## Why other tools are not very interesting (or full of placebo)

This is not about any specific product and makes no security judgment about anyone; these are patterns of the genre that you can verify yourself. The data from our analysis is in [docs/ANALISE_CONCORRENTES.md](docs/ANALISE_CONCORRENTES.md) (Portuguese).

1. **Inflated counts.** Every Registry value or variant counts as one "tweak", so "+1000 tweaks" becomes a few dozen distinct changes with a measurable effect. In our analysis, the EXM Tweaks manifest lists 695 items, of which roughly 215 to 230 are distinct tweaks after removing duplicates and aliases; the rest are BIOS items, fixes, cleanups and links.
2. **Windows XP/7 placebos still on sale.** Nagle/`TcpNoDelay`, `NetworkThrottlingIndex`, `IRQ8Priority`, `IoPageLockLimit` and similar have no measured gain in current games (online games use UDP; modern Windows manages these things by itself). The current Atlas, for example, no longer applies several of them.
3. **Real gain is concentrated in a few items.** In our 154-tweak catalog: 3 `ganho_comprovado`, 62 `marginal`, 86 `placebo`, 3 `risco_seguranca`. An honest tool would say so; ours does.
4. **Opacity.** In some tools of the genre, scripts are downloaded from a server, with no diff of what will be applied, no reliable revert and, sometimes, telemetry or ads. In Tosco everything is local, visible on the card ("Technical detail") and reversible.
5. **Tweaks that break anti-cheat sold as "boost".** Turning off VBS/HVCI and kernel mitigations can conflict with anti-cheats that require them on (the game may refuse to start), for doubtful gain. Here they are marked `risco_seguranca` and hidden by Anti-cheat Safe Mode.

### Open projects worth knowing

We used them as research references (facts only: key, value, effect; no code or text was copied): [winutil](https://github.com/ChrisTitusTech/winutil), [Atlas](https://github.com/Atlas-OS/Atlas) and Exoptimizer. Thanks to the authors for their open work.

## Inspirations

Some v1.4.0 ideas (preinstalled app removal, privacy/AI and interface tweaks, exporting and importing settings) were inspired by the publicly described features of [Win11Debloat](https://github.com/Raphire/Win11Debloat) (MIT). We only read the public description; no script was run and no code or text was copied. Everything was reimplemented from scratch on Tosco's declarative engine, with backup, revert and honest classification. Thanks to the author.

## Building

Prerequisites: Windows 10/11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet build -v q --nologo
dotnet test  -v q --nologo
dotnet publish src/Tosco.App/Tosco.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The executable lands in `publish/ToscoOptmZDebloatW11.exe`. Tests use a fake runner for `bcdedit`/`powercfg` and temporary keys under `HKCU\Software\ToscoOptimizerTest_{guid}`, removed afterwards.

Layout: `src/Tosco.Core` (engine, catalog, backup, profiles, diagnostics), `src/Tosco.App` (WinForms + WebView2, SPA in `wwwroot`), `tests/Tosco.Tests`. The specification is in [SPEC_TOSCO.md](SPEC_TOSCO.md) (Portuguese).

To regenerate the screenshots (needs Node and Microsoft Edge): `node docs/screenshots/serve-and-shoot.mjs`.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). In short: open an issue describing the tweak, the exact key and the source (vendor documentation or reproducible measurement); every new tweak needs `o_que_faz`, `o_que_nao_faz`, `ganho_real`, `quando_usar`, a justified `classificacao` and a revert.

## Technical documentation

### Gain classification

| Value | Meaning |
|---|---|
| `ganho_comprovado` | Effect confirmed by vendor documentation or reproducible measurement, in the described scenario. Rare on purpose. |
| `marginal` | Real improvement, but small or conditional. |
| `placebo` | Does not measurably improve game performance; the benefit, if any, is privacy, cleanup or convenience. |
| `risco_seguranca` | Lowers a system protection (HVCI, VBS, CPU mitigations) for a possible gain; requires `avancado` risk and is not anti-cheat safe. |

The catalog validator rejects inconsistent classifications (for example, a `placebo` cannot promise more than +1% average FPS).

### Command line

```
ToscoOptmZDebloatW11.exe --list-profiles
ToscoOptmZDebloatW11.exe --apply competitivo_maximo
ToscoOptmZDebloatW11.exe --apply my_profile.json --silent
ToscoOptmZDebloatW11.exe --revert-all
ToscoOptmZDebloatW11.exe --help
```

`--lang pt|en|es` forces the language. Exit codes: `0` success; `1` errors while applying/reverting; `2` invalid arguments, profile or ids. Log at `%APPDATA%\ToscoOptimizer\cli.log`.

### Custom tweaks and data files

| Path | Contents |
|---|---|
| `%APPDATA%\ToscoOptimizer\backups\factory_backup.json` | Original values captured at the first change (atomic write, never overwritten) |
| `%APPDATA%\ToscoOptimizer\custom_tweaks.json` | Tweaks exported by the Extractor or written by hand (same schema as `tweaks.json`) |
| `%APPDATA%\ToscoOptimizer\cli.log` | CLI mode log |

### BIOS Guide and BIOS reference (PDF)

The **BIOS Guide** section is **read-only**: Tosco never writes to the BIOS/UEFI, does not use SCEWIN and installs no drivers. It shows what Windows can see and what to check in the BIOS:

- **XMP/EXPO/DOCP**: compares the configured speed with the modules' rated one and says "probably active", "probably disabled" or "could not determine" (Windows cannot always tell a JEDEC profile from XMP).
- **Resizable BAR**: reads the BAR1 window against VRAM on NVIDIA GPUs (via `nvidia-smi -q`, read-only); on other GPUs it says it is not detectable by Windows and where to check.
- BIOS version/date/vendor and board model (no serial number), UEFI vs Legacy, Secure Boot, TPM, virtualization, CPU and GPU.

The **BIOS reference** has 251 options (what they do, what they do not, honest gaming gain, risk, recommended and default value), written by the project, as PDFs in three languages (`docs/bios/BIOS_Reference.pt-BR.pdf`, `.en.pdf`, `.es.pdf`) and also searchable inside the section. The **Open BIOS reference (PDF)** button extracts the PDF for the current language to `%TEMP%\ToscoOptimizer\bios` and opens it in the default viewer (falling back to Edge, and showing the path if nothing opens). To regenerate: `node tools/bios/build_bios.js` (uses headless Edge).

### Honest limits

Latency tweaks mainly improve 1% Low and input delay in specific scenarios; none replaces hardware, updated drivers or a good network route.

## Disclaimer

**Use at your own risk.** This software changes Windows settings (Registry, services, BCD, power plan). **Create a restore point** before applying tweaks (there is a button for it in the header). Nothing is applied without your click and every tweak has a revert, but there is no warranty of any kind. Tweaks classified `risco_seguranca` lower system protections. Not affiliated with Microsoft, NVIDIA, AMD, Riot Games, FACEIT or any other company mentioned; trademarks belong to their owners.

## License

[MIT](LICENSE).
