# Zarp-GTA6

An optimised build of the **larp** compatibility layer (larp V4.0.4), tuned against stutter,
pop-in and black or blocky shadows. Same launcher, same menus (F9 panel, F10 settings).
Zarp-GTA6 adds a **liquid-glass interface**, presets and build tuning for a 6-core / 12 GB PC, and
brings the game up while **keeping your saves, settings and shader cache** (they move across
automatically on the first start).

**No game files are in this package.** You need your own copy of the game's Xbox Series files.

## Start

1. Download the repository (or `git clone` it) into any folder. Nothing in it is tied to a path.
2. `configure.cmd` once: it asks for the game's folder (the one holding
   `game_scarlett_master.exe`). Type or paste the path, or drag the folder from Explorer into
   the window and press Enter; dragging the folder onto `configure.cmd` works too. Then it asks
   where the shader cache goes.
3. `play.cmd` starts the game.

The first start compiles every shader pipeline. That takes long, once; leave it at the compile
screen. Later starts load them.

Needs Windows 10/11 x64 and an NVIDIA card with a current driver, as the larp layer does.
`README.txt` is the layer's own guide (options, keys, troubleshooting) and still applies.

## New in 1.1.0

- **Graphics levels for slower cards**: the Graphics setting (F10) has `performance` and `low` beside
  `default` and `ultra`. They lower the game's own heavy quality settings (lighting, global
  illumination, volumetrics, water, shadows and others) and the detail distances. Off unless you
  pick one.
- **The driver-cache fill no longer starts over after one slow start.** 1.0.0 could judge the
  NVIDIA cache emptied from a single slow probe and compile everything again.
- **A load line in the log every 5 s**: how busy the card is by Windows' own count and which threads
  use most of a core, so a log shows whether the card or the processor holds the frame rate.
- **Optional, off**: `LARP_STREAM_FOLLOW=1` makes the game stream less when another program holds
  part of the video memory.

## How good is it

Measured on the one build PC (RTX 5080, 4K output, DLSS performance, ray tracing on):

- Stutter: in the check run no frame waited for a shader pipeline and the worst frame was 44 ms;
  runs before the changes had worst frames of 55 to 80 ms and freezes of up to seconds.
- Black shadows and broken-looking objects: gone in play on that PC.
- Frame rate: **not higher than the base build.** The card is the limit there (84 to 97 % busy from
  the game alone) and nearly all of that is the game's own work. About 35 game frames a second in
  the city at those settings; frame generation multiplies what is shown, not that number.
- Not measured: the new graphics levels (no numbers yet, and nobody has checked how each lowered
  setting looks), anything on AMD or Intel cards, anything on a slower PC.

## What is different from the base build

Short version; `CHANGES-WINNER.md` has each change, the switch that turns it off, and how it was
checked.

- **Stutter when new areas load**: the NVIDIA driver's own shader cache is filled once at the start,
  draws no longer freeze the game while a pipeline is made, and the pipelines next to the ones you
  drew stay ready.
- **Pop-in**: idle pipeline threads help with first draws; a quick pipeline load is waited for
  briefly instead of the object showing a frame late.
- **Black or blocky shadows on NVIDIA**: the fixed sampler order, switched off in the base build, is
  on, so saved pipelines read their textures through the right samplers at every start.
- **Textures that stay black after loading**: a texture slot written while its texture was still
  loading is filled when the texture arrives.
- **Frame generation** is no longer switched off and on while another window has the focus.
- CPU-side fixes in the layer's own bookkeeping.

All of it is switched in `bin\extra-env.txt`, one line each, with a comment. Take a line out to get
the base build's behaviour for that part. `play-safe.cmd` starts with every switch off, for a comparison.

## What Zarp-GTA6 adds

- **Liquid-glass panels.** The F9 panel, the F10 menu and the other overlays are drawn as
  alpha-blended glass in a small D3D12 pass (`crates\larp-gpu\src\overlay\glass.rs`): a panel's
  pixels are rasterised once, uploaded into a texture, and drawn over the finished frame through a
  full-screen triangle with premultiplied-alpha blending. The fill is eased toward a light sheet to
  read as frosted, the rounded dark rim baked into the texture gives the sheet its edge, and HDR10
  output gets the same BT.709 to BT.2020 PQ conversion the old copy path used. There is no separate
  blur pass (it would have to sample the back buffer), so it costs one texture read per pixel and
  nothing when no panel is up.
- **Mouse and keyboard the GTA V way.** `bin\bindings.ini` now ships with the controls GTA V
  players know: WASD drives and steers, the mouse aims and fires, Shift sprints by tapping it
  while running, Space jumps, Ctrl crouches and is the horn in a car, Q takes cover and is the
  handbrake, R reloads, F enters and leaves vehicles, Tab opens the weapon wheel, Esc pauses.
  Because the title is driven as an Xbox pad, each key is a pad button: the F10 Keybinds tab
  lists them in sections ("Movement, on foot and in a car", "Aim, fire and actions", "Vehicle,
  wheel and camera", "D-pad and pause"), with Enter then a key to change one, Delete to remove
  it and a row that puts the shipped keys back. `KEYBOARD.txt` has the full table, including
  the GTA V keys a pad cannot carry (weapon slots 1-9, the Caps Lock ability, the numpad flight
  keys).
- **A `smooth` graphics preset** for a 12 GB card on 6 cores: the heaviest quality settings (global
  illumination, volumetrics, water, reflections, shadows, tessellation) at their lowest, a few mid
  ones (lighting, particles, hair) one level down, and detail distances kept whole so nothing pops
  in. The F10 menu offers it as a fourth graphics choice; `options.ini` ships with it on.
- **Defaults for this PC** in `options.ini`: `stream_budget = 5120` (the Series X budget less a
  slot, leaving VRAM headroom), `recording_threads = 6` (the 5600X's real core count), and ray
  tracing `reduced`.
- **Rebrand to Zarp-GTA6**: window title, overlays, launcher scripts, menus and folder names. The
  data folder moves from `%APPDATA%\Zarp-GTA6-legacy` to `%APPDATA%\Zarp-GTA6` on first start (saves,
  settings and shader cache included); the cache folder likewise moves to `Zarp-GTA6Cache`. The
  executable keeps the name `larp.exe` and the `LARP_*` environment switches keep their names, so
  driver profiles, crash notes and `bin\`'s tools keep working.
- **A `native` build profile** tuned for one machine: `lto = "fat"`, one codegen unit, and a
  `target-cpu` for the 5600X. See the next section.

- **A loading-hang fix.** The title used to wait, with no timeout, for every queued shader
  pipeline before its world could start. A driver fault in one pipeline's compile killed a
  worker and left the queue stuck forever, so the game sat on its loading screen. Each worker
  now survives a failed make, and the wait gives up after three seconds of no progress, logging
  it. See `CHANGES-WINNER.md`.
- **A shader-cache chooser.** `shaders.cmd` lists the cache folders already on the PC with what
  each holds and lets you keep one, start a new one, or point at another folder;
  `shaders.cmd D:\ZarpCache` uses that folder. A folder that already holds a cache is never
  overwritten.

## Building for this PC

`src\Cargo.toml` has a `native` profile for a build made for one machine, with Zen 3 code
generation (AVX2, FMA, BMI2, no AVX-512, which the 5600X does not have):

    cd src
    set RUSTFLAGS=-C target-cpu=znver3
    cargo build --profile native -p larp --target-dir target-native
    set RUSTFLAGS=

Copy `src\target-native\native\larp.exe` over `bin\larp.exe`. On any other CPU use
`-C target-cpu=native` instead of `znver3`; an exe built this way may not start on a different
processor, so keep the plain `cargo build --release` exe around for sharing.

## What was and was not tested

Built and measured on one PC only (8-core Zen 5, RTX 5080 16 GB, 32 GB, Windows 11, driver 621.47).
The stutter and pop-in changes ran in bench laps and play sessions there. The sampler order and
the texture-slot fix have since been played: black shadows and broken-looking objects are gone on
that PC. The frame-generation fix, `LARP_STREAM_FOLLOW` and the new graphics levels were checked by
code review and unit tests only. Nothing here was run on AMD or Intel cards.

## Windows Defender

On the build PC, Defender's machine-learning detection flagged `larp.exe`, the original one
and rebuilt ones alike. If that worries you, build it yourself: the full source is in `src\`.

## Building from source

Rust toolchain as named in `src\rust-toolchain.toml`, the Windows SDK and `dxc` on the path:

    cd src
    cargo build --release -p larp

Copy `src\target\release\larp.exe` over `bin\larp.exe`. For a build tuned to your own CPU (the
faster option, not for sharing), use the `native` profile above.

## Mods

The build has none. Mods are separate, one repository each. Open All Interiors:
https://github.com/Zynu/open-all-interiors

## Contributors

- **Zynu**: owner of this build; direction, play testing and reports.
- **Claude** (Anthropic's AI model, through Claude Code): the code changes, measurements and documentation.

## Licence and credits

GNU General Public License, version 3 or later (`LICENSE.txt`). The larp compatibility layer is
free software; its authors and contributors are named in `CREDITS.txt`. `COPYRIGHT-WINNER.txt`
covers Zarp-GTA6's own changes, and those changes are listed in the section above. Third-party
files in `bin\` are under `THIRD-PARTY-NOTICES.txt`.
