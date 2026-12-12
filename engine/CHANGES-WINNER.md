# Zarp-GTA6 1.1.0 (8 December 2026), against larp V4.0.4

Entries marked "after 1.0.0" are what 1.1.0 adds, with the section "Graphics levels for slower
cards" at the end.

Each entry: what changed, the switch in `bin\extra-env.txt` (or the default in the exe), and how it
was checked. "Measured" means bench laps and play sessions on the one build PC named in README.md.

## On by default

| Change | Switch | Checked |
|---|---|---|
| The NVIDIA driver keeps its own shader cache per exe; a saved pipeline loads in milliseconds only when that cache holds it. New code loads every saved pipeline once at the start (a list remembers which) so none is a hitch in play. | `LARP_DRIVER_FILL=1` | Measured: 67,912 pipelines filled, 5,981 of them took 30 ms or more each (each a hitch otherwise); the lap after it had 0 waits for pipelines, worst frame 43.9 ms against 55-80 ms. |
| The state siblings of the pipelines you drew stay made after the start (same shaders, other state). | `LARP_KEEP_SIBLINGS=1` | Measured with the above. |
| A draw whose pipeline is still being made is left out for that frame instead of freezing the game; urgent pipeline threads at top priority. These are larp's own switches, off in the base package. | `LARP_COMPILE_ASYNC=1`, `LARP_URGENT_THREADS=1` | Measured: 8 in 10 freezes of 120 ms and more had a game thread waiting for a pipeline; none after. |
| New code: idle pipeline makers help the urgent threads with first draws; a pipeline that loads quickly is waited for up to 8 ms a frame so the object does not show a frame late. | `LARP_URGENT_HELP=1`, `LARP_ASYNC_GRACE=8` | In use in play sessions; no A/B run of its own. |
| The game's 25 static samplers are made first, in a fixed order, at every start. On NVIDIA a saved pipeline otherwise reads through whatever sampler sits at its saved place in that run (black or blocky shadows, dark surfaces, from the second start on). The code came with larp V4 (from DelusionFix), switched off there. | `LARP_SAMPLER_ORDER=1` | Offline: all 60,411 translated shaders of the build PC's cache use only those 25 samplers. Played since: the black shadows are gone on the build PC. |
| New code: a texture slot written while its streamed texture was still loading read nothing until the game wrote it again. It is now filled by the same step that sends the texture's first levels. | in the exe; `LARP_CREATION_SLOTS=0` turns it off | Unit test; played since, the log shows it filling slots. |
| DLSS frame generation is not switched off and on while another program's window has the focus (it pauses by itself there). | in the exe | Code review against a session log that showed four such cycles. Not yet run in game. |
| CPU fixes in the layer: the freed-slot cursor, the write-watch gap scan and its binary search, a half-size FFT convolver for audio. | in the exe | Bench laps. |
| The log lists the game's own value of every known setting at the first apply. | in the exe | In use. |

`configure.cmd` also takes a dragged folder (into its window or onto the file), the game's exe
itself as an answer, and asks again after a wrong answer instead of closing.

After 1.0.0: the log says every 5 s how busy the card is by Windows' own count, for this process by
engine kind and for other programs (`LARP_CARD_BUSY=0` turns it off). One thread, nothing on a frame's path. The same look lists the threads that used most of a core, so a log
shows whether a frame rate is held by the card or by one thread of the processor.

After 1.0.0, fixed: `LARP_DRIVER_FILL` judged the driver's cache emptied from one slow probe at a
start and then created every saved pipeline again during play (seen once: 79,912 pipelines, though
the cache still held every entry). It now takes three slow probes in a row. Unit-tested.

## Optional, off unless set

- `LARP_UI_PLANE=on`: with frame generation, the HUD and minimap in their own 4K layer.
- `LARP_STREAM_FOLLOW=1` (new after 1.0.0): the game's own streaming budgets follow the video memory
  Windows gives, a sixteenth at a time, down to half; for playing beside a program that holds part
  of the card. Unit-tested, not yet run in game.
- `LARP_SWAP_BUFFERS=2..4`, `LARP_LEGACY_MUL=near|plain`: tried, no measurable gain.
- `LARP_FILE_PATCH_DIR=<folder>`: serves replaced pieces of the game's archives from a folder.
- A `native` Cargo profile (the builder's own CPU): not for sharing, not used for this exe.

## Not changed

Everything else is larp V4.0.4 as shipped: `CHANGES.txt` is the base layer's list and its known issues
still apply. The MFG Unlocker is someone else's mod and is not included, as in the base package.

## Graphics levels for slower cards

The Graphics setting (F10, `graphics` in settings.ini, `LARP_GRAPHICS`) has two new values beside
`default` and `ultra`:

- `performance`: the game's heavy quality settings (lighting, global illumination, volumetrics, water,
  particles, reflections, shadows and others) one level under the game's own, detail distances at 0.75.
- `low`: the same settings at their lowest, detail distances at 0.5.

Ray tracing keeps its own setting; textures are left alone. A value you set yourself on the Untested
page wins. Unit-tested; not yet measured or looked at in game.

# Zarp-GTA6 (9-10 December 2026), against Zarp-GTA6 1.1.0

The overlay, presets, defaults, naming, the loading-hang fix and the cache chooser change; the rest of the game's code paths are Zarp-GTA6 1.1.0's.

## On by default

| Change | Switch | Checked |
|---|---|---|
| **Liquid-glass panels**: the F9 panel, F10 menu and other overlays are alpha-blended D3D12 draws over the finished frame (`crates\larp-gpu\src\overlay\glass.rs`) instead of opaque copies. A panel's pixels are rasterised once with a baked rounded rim, uploaded into an `R8G8B8A8_UNORM` texture in a COMMON-bracketed copy, and drawn through a full-screen triangle with ONE / INV_SRC_ALPHA blending, a 64-slot SRV heap and one root signature and PSO per back-buffer format. The pixel shader eases the fill toward a light sheet (frosted look without a blur pass) and, on HDR10, converts BT.709 sRGB to BT.2020 PQ at paper white exactly as the retired copy path did. | in the exe; nothing to turn off | Compiles clean for `x86_64-pc-windows-gnu` (workspace including tests); not yet seen on a screen. |
| **`smooth` graphics preset** (F10 Graphics, `graphics = smooth`): the heaviest settings (global illumination, volumetrics, water, reflections, shadows, tessellation, and the rest of `SMOOTH_HEAVY`) at their lowest, lighting/particles/hair one level down (`SMOOTH_MID`), detail distances at 1.0 so nothing pops in. Added as the fourth choice in the menu; `options.ini` ships with it on. | `LARP_GRAPHICS=smooth`, `graphics` in options.ini | Unit-tested (every key yields a valid quality choice); not yet measured or looked at in game. |
| **Defaults for a 6-core / 12 GB PC** in `options.ini`: `stream_budget = 5120`, `recording_threads = 6`, `ray_tracing = reduced`. | the file itself | Reads back as set; the choices are Zarp-GTA6's own settings. |
| **Rebrand to Zarp-GTA6**: window title (`host.rs`), overlay brand line (`overlay::BRAND`), F9 perf panel, picture-browser title, launcher banners, log lines and folder names in `bin\*.ps1`. Data folder moves `%APPDATA%\Zarp-GTA6-legacy` to `%APPDATA%\Zarp-GTA6` and the cache to `Zarp-GTA6Cache`, with a one-time `Move-Item` migration; `larp.exe` and the `LARP_*` names stay for driver profiles and the crash tooling. | in the scripts and exe | Full workspace `cargo check --tests` for the Windows target clean. |
| **Mouse and keyboard in the GTA V style**: `default-bindings.ini` (embedded and shipped as `bin\bindings.ini`) binds WASD to movement and driving, Mouse1 to fire/accelerate, Mouse2 to aim/brake, Shift tapped while moving to sprint (`SprintMode = tap`, A tapped), Space to jump, Ctrl to crouch and horn, Q to cover and handbrake, R to reload, F to enter/exit vehicles, Mouse3 to look behind, Tab to the weapon wheel, V to the camera and Esc to pause. The F10 Keybinds tab is grouped into four sections and Delete unbinds; the choices are still pad outputs only, so keys with no pad button (1-9, Caps Lock, the numpad flight set) are documented in `KEYBOARD.txt` as not possible. | the file; F10 > Keybinds | `cargo check --tests` for the Windows target clean; not yet seen in game. |
| **Loading-hang fix**: the title waited with no timeout for every queued pipeline before its render phases were built. A worker killed by a fault in one pipeline's compile (a driver crash, out of memory) left that pipeline counted as queued forever and the title on its loading screen. Each worker now survives a failed make (it is counted as made and its draw is left out), and the wait gives up after 3 s with nothing being made while work is still queued, saying so in the log. | in the exe | `cargo check --tests` for the Windows target clean; not yet run in game. |
| **Shader-cache chooser**: `shaders.cmd` (and `change-cache.cmd`) now show the cache folders that are already there with what each holds (shaders, compiled pipelines, size) and let you keep one as it is, or start a new one in the game folder or another drive. A folder that already holds a cache is never overwritten or moved into; `shaders.cmd D:\ZarpCache` uses that folder directly. | the scripts | PowerShell parse-checked; branches tried against a stand-in tree. |
| **`native` Cargo profile**: `lto = "fat"`, one codegen unit, built with `-C target-cpu=znver3` for the 5600X (AVX2, FMA, BMI2; no AVX-512). | n/a (build-time) | Profile parses; not built here (cross-check builds the release profile). |

## Not changed

The console translation, stutter, sampler, streaming and frame-generation code paths are
Zarp-GTA6 1.1.0's own; the entries above are the overlay, menus, defaults and naming.
