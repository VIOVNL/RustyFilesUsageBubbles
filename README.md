# RustyFiles Usage Bubbles

A plugin for [rustyfiles](https://github.com/gelenmedya/rustyfiles) that puts [UsageBubbles](https://github.com/VIOVNL/UsageBubbles) on the Dock: its own island immediately to the left of the right island, on every monitor, with the same height, corner roundness, gap and background theme as the left and right islands.

![The Usage Bubbles island left of the rustyfiles right island](docs/island.png)

Right-click the island, then **Settings**:

![The Usage Bubbles settings flyout growing above the island](docs/settings.png)

![The custom hover card for one bubble](docs/tooltip.png)

## What it does

- **Its own island** on the left of the Dock's right island on every monitor that has a Dock. It uses the Dock's side-island height (including *side islands as tall as the Dock*), size, corner radius and gap, and it moves and resizes with the right island.
- **Your UsageBubbles accounts**: Claude, Codex and OpenCode, read by UsageBubbles' own readers from the same `.usage-bubbles\settings.json`. Each account is a live bubble with liquid, waves, drops and provider logo.
- **Custom hover card**: rest the pointer on a bubble for a moment to see a compact square (272 × 272), theme-matched card for that account only: provider logo and account name, a large ticking dial balanced against the coloured percentage, label and progress rail, the reset date/time in bold and the remaining time in words such as "3 days 2 hours 5 minutes remaining". A second limit sits in its own compact row with a mini clock; limits the account does not have are left out. The clock and countdown keep ticking while the card is open. The settings flyout's account list uses the same provider logos.
- **UsageBubbles settings in it**: right-click the island and choose **Settings**. The flyout grows above the island and has:
  - Show the 5-hour limit
  - which accounts appear on the island (they all stay in UsageBubbles)
  - update interval, **Refresh now**, **Open UsageBubbles**
  - bubble theme: Windows / Light / Dark
  - **Island background**: follow RustyFiles, or force Mica, Mica Alt, Acrylic, Glass or Solid
  - colour thresholds (draggable handles) and the three colours (click a segment to pick)
  - **Start with Windows**
- **Follows rustyfiles' Dock theme and materials** for the background: dark / light, app theme, solid mode, opacity, corner radius, dock size and side-island size. Materials:
  - **Glass**: the clearest frosted glass — the pixels behind the island are captured live, blurred and lightly tinted, with extra colour, a quiet bottom shade and a bright rim — light sits on the edges, never as a wash across the interior
  - **Mica** and **Mica Alt**: the same live backdrop blurred wider and tinted more heavily towards the theme colour, so it sits quietly behind the bubbles
  - **Acrylic**: in between — a clear blur with a firmer theme tint
  - **Solid**: an opaque theme fill
- **Right-click menu**: Settings, Refresh now, Open UsageBubbles, Exit. There is no visible settings button on the island.
- **Vanishes when the Dock vanishes** (fullscreen app, auto-hide, Dock switched off) and follows monitors being added, removed or rearranged.
- **Light**: one small native `.exe`, no .NET runtime needed, one idle poller thread and no UI thread work while the bubbles rest fully or sleep.

## Install into your existing rustyfiles

Nothing in your rustyfiles installation is patched or replaced. The plugin is a separate companion that watches the running Dock, so rustyfiles updates do not remove it.

### One-line install (recommended)

In PowerShell:

```powershell
irm https://raw.githubusercontent.com/VIOVNL/RustyFilesUsageBubbles/main/install.ps1 | iex
```

It downloads the latest release to `%LOCALAPPDATA%\RustyFilesUsageBubbles`, adds it to your user startup apps (HKCU Run, no administrator rights) and starts it. No RustyFiles restart is needed.

### Manual install

1. Download `RustyFilesUsageBubbles.exe` from [Releases](https://github.com/VIOVNL/RustyFilesUsageBubbles/releases/latest).
2. Put it in a folder of its own, for example `%LOCALAPPDATA%\RustyFilesUsageBubbles\`.
3. Run it. To start it with Windows, either turn on **Start with Windows** in right-click › Settings, or run `install.ps1` once.
4. Make sure rustyfiles' Dock is on (Settings › Dock) and UsageBubbles is already signed in to your accounts.

Requirements: 64-bit Windows 10 (1803+) or Windows 11, rustyfiles with its Dock enabled, and the Claude Code / Codex / OpenCode programs UsageBubbles already uses. If `claude`, `codex` or `opencode` is missing, that bubble shows the same "not installed" state as UsageBubbles.

## Use

- **Right-click the island** › **Settings** opens the settings flyout.
- **Right-click** › **Refresh now** asks every account for fresh usage immediately.
- Left-click does nothing; rest the pointer on a bubble to see its square hover card.
- Click outside the settings flyout (or press Escape) to close it.
- Changes in the flyout apply immediately and are saved to the same files UsageBubbles uses.

## How the background follows RustyFiles

| rustyfiles setting | Island background |
|---|---|
| Settings › Dock › *solid background* / *performance mode* | Solid |
| *One bar follows the app's theme* on, app theme **Light** or **Dark** | App palette colour, material from Appearance › backdrop |
| *One bar follows the app's theme* on, app theme **OLED black** | Solid black |
| *One bar follows the app's theme* on, backdrop **Mica** / **Mica Alt** / **Acrylic** / **Glass** / **Solid** | The same material (blurred and tinted to the palette) |
| Any other time (the default Dock) | Glass (live blurred backdrop with the Dock's dark/light tint) |
| *Dock opacity* override | Applied to the tint or solid fill |
| *Dock size*, *side islands same size* / *independent side size*, *side islands as tall as the Dock*, *corner radius* | Followed for the island's height, roundness, gap and bubble size |

If you want a different material than the one rustyfiles picks, open **Settings › Island background** and click **Mica**, **Mica Alt**, **Acrylic**, **Glass** or **Solid**; click **RustyFiles** to go back to following the Dock. The Dock's solid-background switch still wins.

The material is read from the Appearance backdrop when *One bar follows the app's theme* is active. When it is not active, rustyfiles' own left and right islands use HyperGlass regardless of the Appearance backdrop, so the plugin follows them with Glass; use the flyout's **Island background** chips to pick Mica, Mica Alt, Acrylic or Solid explicitly.

## How it attaches (no rustyfiles changes)

- **Window discovery**: the plugin enumerates visible top-level `Zed::Window` windows owned by `rustyfiles.exe` with tool-window + no-activate styles. The visible glass rectangle is derived from each window's client area inset by `EDGE_MARGIN (4) × dock unit`, the same arithmetic rustyfiles' layout uses, which works at every DPI and per-monitor scaling.
- **Right island**: on each monitor the rightmost side-height island is the right island; the middle (taller) and left islands are kept so the plugin never covers them.
- **Placement**: immediately left of the right island with `MIN_GAP (8) × dock unit`, bottom-aligned, same glass height. If a wide middle island or narrow monitor leaves no room, it moves to the free side of the island it would cover; if there is no free room it stays hidden rather than covering anything.
- **Background**: one layered, never-activated top-level window holds the whole pill. To see what is behind it without ever capturing itself, it reads the two narrow strips of real screen in the Dock's gaps immediately left and right of the pill (`BitBlt` with `CAPTUREBLT`, about nine times a second), rebuilds the hidden rows by interpolating each row between those strips, and hands that to `MaterialRenderer`. The renderer downsamples, runs a three-pass frosted blur, upsamples it with a little saturation and the material's theme tint, and paints it inside an anti-aliased rounded pill computed from a signed-distance mask, with a quiet bottom shade and a rim that is brightest along the top edge. Bubbles are composited over the result. Solid (or the fallback when reading the screen fails) paints the palette fill instead. The window is never excluded from capture, so it does not flicker and stays in your screenshots and screen recordings. Because the pill is drawn with per-pixel coverage, corners are smooth at every DPI and nothing paints outside the shape.
- **Adaptive tone**: like the Dock's own glass (`dock_adaptive_tone`), the island turns to its light look over a bright backdrop (darker rim, light tint) and its dark look over a dark one; with *One bar follows the app's theme* the app palette's tone is used instead.
- **Settings**: `%APPDATA%\rustyfiles\settings.toml` is read (and re-read when it changes) for Dock and Appearance settings. `USAGE_BUBBLES_HOME` / `.usage-bubbles\settings.json` are shared with UsageBubbles; the plugin never creates or modifies accounts and never reads provider credentials itself.

Tested on Windows 11 (build 26xxx) against rustyfiles **1.3.0-beta.2** with three monitors at mixed 100 % / 150 % scaling. rustyfiles' internal window layout can change between releases; if a future build stops being found, open an issue with your rustyfiles version.

## Files the plugin writes

- `%USERPROFILE%\.usage-bubbles\settings.json` — shared with UsageBubbles, and only when you change something in the flyout.
- `%APPDATA%\RustyFilesUsageBubbles\plugin.json` — plugin-only preferences: `HiddenAccounts`, `MaterialOverride`, optional `UsageBubblesExe`.
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\RustyFilesUsageBubbles` — only when *Start with Windows* is on (the installer turns it on).

## Build from source

Requires the .NET 10 SDK (and the MSVC toolchain for Native AOT):

```powershell
git clone https://github.com/VIOVNL/RustyFilesUsageBubbles
cd RustyFilesUsageBubbles
dotnet publish src/RustyFilesUsageBubbles.csproj -c Release -r win-x64 -o dist
.\dist\RustyFilesUsageBubbles.exe --self-test   # pure rules, writes %TEMP%\RustyFilesUsageBubbles-selftest.txt
.\dist\RustyFilesUsageBubbles.exe --demo        # sample bubbles on the real Dock, never writes settings
.\install.ps1 -FromLocal .\dist\RustyFilesUsageBubbles.exe
```

Install locally without touching startup: `.\install.ps1 -FromLocal .\dist\RustyFilesUsageBubbles.exe -InstallDir C:\temp\rfub -NoStartup -NoLaunch`.

## Uninstall

```powershell
irm https://raw.githubusercontent.com/VIOVNL/RustyFilesUsageBubbles/main/uninstall.ps1 | iex
```

Or run `uninstall.ps1` from the repo. It stops the plugin, removes the Run entry, its plugin folder and `%APPDATA%\RustyFilesUsageBubbles`; UsageBubbles' own `.usage-bubbles` settings are left alone.

## Limitations and notes

- rustyfiles' HyperGlass is a GPU refraction engine inside rustyfiles; an external companion cannot load it. **Glass**, **Mica**, **Mica Alt** and **Acrylic** here are real frosted blurs of the pixels behind the island (not flat tints), tuned with tint strength, blur radius, gloss and rim to match the Dock's side islands; they are close visually, but not the same refraction shader. Mica and Mica Alt blur and tint whatever is behind the island (windows included) rather than sampling only the desktop wallpaper.
- The frosted backdrop is rebuilt from the screen strips immediately left and right of the pill (the Dock's gaps), because reading the pixels directly under the island would require hiding or capture-excluding the island itself. Gradients, wallpaper and window edges behind the Dock match well; an object sitting entirely underneath the pill is approximated smoothly rather than sampled pixel-for-pixel.
- Custom `theme.toml` palettes and accent-colour formulas from rustyfiles are not reproduced; the built-in Light, Dark and OLED palettes are.
- Adding, removing, renaming and grouping accounts and signing in stay in UsageBubbles (the flyout's **Open UsageBubbles** button starts it). The flyout toggles which accounts are shown on the island.
- If rustyfiles itself is in the One bar style with islands merged into one bar, the plugin stays a separate pill next to the right side of the bar; it follows the right island's glass position and height.
- The plugin expects `settings.toml` in `%APPDATA%\rustyfiles` (or `RUSTYFILES_CONFIG_DIR`). A portable rustyfiles copy with its own data folder is not auto-detected; set `RUSTYFILES_CONFIG_DIR` before starting the plugin if you use one.

## Credits and licence

MIT. Bubble drawing, usage readers and the settings model come from [UsageBubbles](https://github.com/VIOVNL/UsageBubbles) (MIT); logos from [Lobe Icons](https://github.com/lobehub/lobe-icons) (MIT). See [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
