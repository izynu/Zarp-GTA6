<div align="center">

<img src="docs/media/launcher.gif" alt="The Zarp GTA6 launcher cycling through its Dashboard, Tuning, Saves, Live Log and Settings pages" width="100%">

# Zarp GTA6

**A Windows launcher and compatibility layer for your own Xbox Series copy of GTA VI.**

[**Live site**](https://izynu.github.io/Zarp-GTA6/) · [**Repository**](https://github.com/izynu/Zarp-GTA6) · [**Releases**](https://github.com/izynu/Zarp-GTA6/releases)

<sub>Created by [Zynu](https://github.com/izynu) and [Shraddha](https://github.com/xhraddha)</sub>

</div>

---

> **No game files are included.** You need your own legally-owned copy of the game's Xbox Series files, unpacked on your own PC. Zarp GTA6 does not download, distribute or include the game, keys or console SDK files. It is not affiliated with or endorsed by Rockstar Games, Take-Two, Microsoft, NVIDIA or AMD.

## Screenshots

Five pages, all real captures from the build.

<table>
  <tr>
    <td width="50%" valign="top">
      <b>Dashboard</b><br>
      <sub>Console switch, Play and Stop, live readouts for frame cap, graphics preset and shader cache.</sub><br>
      <a href="docs/media/dashboard.jpg"><img src="docs/media/dashboard.jpg" alt="The Zarp GTA6 dashboard: sidebar, hero with Series X and Series S switch and a Play button, three stat cards, and quick settings for frame cap, ray tracing and stream budget." width="100%"></a>
    </td>
    <td width="50%" valign="top">
      <b>Tuning</b><br>
      <sub>Every option maps onto the engine's launch configuration and is written to <code>options.ini</code>.</sub><br>
      <a href="docs/media/tuning.jpg"><img src="docs/media/tuning.jpg" alt="The Tuning page: graphics preset, recording threads, stream budget, and switches for keyboard bindings, shader compilation wait and detailed logging." width="100%"></a>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <b>Saves and cache</b><br>
      <sub>Where saves and the shader cache live. Saves are backed up before every launch, the last five kept.</sub><br>
      <a href="docs/media/saves.jpg"><img src="docs/media/saves.jpg" alt="The Saves and Cache page: the save folder path, the shader cache path, and a button to change the cache folder." width="100%"></a>
    </td>
    <td width="50%" valign="top">
      <b>Settings</b><br>
      <sub>Engine and game folder pickers, save backups and intro video handling.</sub><br>
      <a href="docs/media/settings.jpg"><img src="docs/media/settings.jpg" alt="The Settings page: engine package folder, game folder, and switches for save backups and skipping the intro video." width="100%"></a>
    </td>
  </tr>
</table>

**Live log.** The engine's output streamed as it happens, with plain-language explanations for each exit code.

<a href="docs/media/log.jpg"><img src="docs/media/log.jpg" alt="The Live Log page: a dark monospace console showing engine output." width="100%"></a>

## What's in the box

| Path | What it is |
|---|---|
| `launcher/app/` | **Zarp GTA6 Launcher**, a native C# / WPF application with a dark glass interface. This is what you run. |
| `engine/` | The **Zarp GTA6 engine**, a tuned build of the `larp` compatibility layer (V4.0.4) as a Rust workspace, plus the prebuilt `bin\larp.exe` and its runtime DLLs. |
| `docs/index.html` | The project site, served by GitHub Pages and linked above. |

## Requirements

- **Windows 10 or 11, 64-bit.**
- An NVIDIA GPU with a current driver (the layer targets NVIDIA; AMD and Intel are untested).
- Your own Xbox Series game files, build 1.0.2.1, the folder containing `game_scarlett_master.exe`.
- Roughly 12 GB of VRAM is the comfortable target for the default `smooth` preset; the launcher's Performance page adapts the engine to weaker cards.

## Quick start

### From the repository

1. Clone or download the repository into any folder you own, e.g. `D:\Zarp`.
2. Build the launcher once (or use a published `ZarpLauncher.exe` if one is attached to a release):

   ```powershell
   cd launcher\app
   dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
   ```

3. Run `ZarpLauncher.exe` from the publish output. On first run the setup dialog asks for two folders:
   - **Engine**, `<repo>\engine` (the folder that holds `bin\larp.exe`).
   - **Game files**, the folder that holds `game_scarlett_master.exe`.
4. Pick **Series X** (or Series S for a lower power envelope), then **Start playing**.
5. Press **Play** on the dashboard. The first launch compiles every shader pipeline, leave it on the compile screen; later launches load them from cache and start quickly.

### From source

Prerequisites: **.NET 8 SDK** for the launcher; **Rust 1.88+** with the MSVC toolchain for the engine.

```powershell
# launcher
cd launcher\app
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

# engine (optional - a prebuilt bin\larp.exe ships in engine\bin)
cd engine\src
cargo build --release --workspace
```

## The Launcher

The launcher is a purpose-built shell for this engine, not a downloader: it starts `bin\larp.exe` directly with the same argument list and environment `bin\launch.ps1` assembles, but streams the output live and keeps every option in one place.

- **Dashboard**, console switch, Play/Stop, live frame-cap / graphics / cache readouts, quick ray-tracing and stream-budget controls.
- **Tuning**, graphics preset, recording threads, stream budget, keyboard bindings, shader-compilation wait and detailed logging.
- **Saves & Cache**, where saves and the shader cache live, with automatic save backups (last 5 kept) before every launch.
- **Live Log**, the engine's output as it happens.
- **Settings**, engine and game folders, intro-video skip, save backups.
- **First-run setup**, validates both folders before it will let you start.

### Design system

A single deep-ink canvas with a slowly drifting aurora behind it, and every surface a sheet of frosted glass laid on top: translucent fill, a top-lit specular rim, a soft inner shade, generous radii. Colour is carried by the backdrop, so the whole UI reads as one material. The palette is a Vice City dusk, lagoon cyan, iris violet, a warm sunset low on the right. Motion is gentle and can be disabled from Windows' "reduce motion" setting.

## Engine notes

The engine is a fork of [`larp`](https://github.com/larpcity/larp) V4.0.4 tuned for stutter, pop-in and black or blocky shadows. Its own `README.txt`, `INSTALL.txt` and `CHANGES.txt` in `engine/` still apply and document every launch option and control.

Default tuning shipped in `engine/options.ini`:

| Key | Default | Meaning |
|---|---|---|
| `graphics` | `smooth` | Tuned for a 12 GB card on six cores |
| `ray_tracing` | `reduced` | Four ray-traced shadow paths at their lowest |
| `stream_budget` | `5120` | Series X budget less a slot of headroom |
| `recording_threads` | `6` | Matches a 6-core CPU |
| `frame_rate` | `60` | Seed for the in-game F10 cap |

The launcher's **Tuning** page writes these into the same configuration the engine reads, so settings survive launches and can be edited from either place.

## Credits and licensing

The engine builds on a great deal of prior GPL-3.0 work. See `engine/CREDITS.txt` and `engine/THIRD-PARTY-NOTICES.txt`, the short version:

- **[larp](https://github.com/larpcity/larp)** and its community forks, the compatibility layer base.
- **[VIctory](https://github.com/Marvisak/VIctory)** by Marvisak, the layer itself.
- **[Darner](https://git.gtahub.st/TrustNo1/Darner)**, mouse and keyboard support.
- **[CNF](https://github.com/Oryx89/cnf)**, **larp-dilih**, **DelusionFix**, **larp-amd**, **larp-weather-fix** and the larpcity pull-request authors.

Zarp GTA6's own work, the launcher, the interface, the setup flow and the bundled tuning, is by **Zynu and Shraddha**, licensed **GPL-3.0-or-later** to match the engine.

## License

GPL-3.0-or-later. See `LICENSE`.

Zarp GTA6 is an independent, non-commercial project. It does not include game files, keys or console SDK files, and nothing here is endorsed by the game's publishers.
