//! Panels of text the layer draws over the frame it presents: the settings
//! menu (`larp_hle::settings`) in the middle, the performance panel
//! ([`perf`]) in the top left corner, and the pipelines' progress
//! (`crate::pipeline`) in the middle of the top, each shown and hidden on
//! its own.
//! Drawn on the host side, at the output size, after the title's frame is
//! copied into the swap chain's buffer.
//!
//! A panel is opaque. It is drawn into pixels on the processor once per
//! change of its content, into an upload buffer of its own, and each
//! present while it shows copies that buffer into the back buffer
//! (`CopyTextureRegion`), on either path a picture reaches the swap chain
//! by (`Host::present`, and frame generation's own presents). With none
//! shown, the present reads one flag and nothing else is done; nothing runs
//! on the recording threads.

mod font;
mod glass;
pub mod perf;
mod picture;

use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};

/// The colour of a span of text.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Tone {
    Heading,
    Text,
    Dim,
    /// A value as it stands.
    Value,
    /// A value fixed elsewhere (by the environment).
    Fixed,
    /// "Takes effect at once".
    Now,
    /// "Takes effect at the next start".
    Later,
    /// A colour of its own (the performance panel's memory pools).
    Rgb([u8; 3]),
}

/// What a row is, which sets its height and its background.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Band {
    Plain,
    /// The panel's title row.
    Title,
    /// The row the cursor is on.
    Selected,
    /// A thin row with a line across.
    Rule,
    /// A bar graph across the row, oldest bar first, the newest against
    /// the right margin: each bar's height (255 the row's) and colour.
    /// Its spans are not drawn.
    Bars(Vec<(u8, Tone)>),
    /// A row of two lines' height whose first span is drawn at twice the
    /// size (each of its characters takes two columns); the other spans
    /// stand on its baseline.
    Head,
    /// A thin bar across the row, `thick` pixels high before scaling, a
    /// pixel below the row's top: a dim track, the parts laid on it from
    /// the left (each's length in 65,535ths of the track, and its colour),
    /// and a light mark across the row's height at `mark` (the same
    /// scale). The row is three pixels higher than the bar. Its spans are
    /// not drawn.
    Meter { parts: Vec<(u16, [u8; 3])>, mark: Option<u16>, thick: u8 },
    /// Zarp-GTA6: a row of tab names, a filled pill under the one `width` columns from `column`.
    Tabs { column: u16, width: u16 },
    /// Zarp-GTA6: a title row with a button's pill `width` columns from `column`, filled when `lit`.
    Header { column: u16, width: u16, lit: bool },
}

/// Text at a column of the panel's grid.
#[derive(Debug, Clone, PartialEq)]
pub struct Span {
    pub column: u16,
    pub text: String,
    pub tone: Tone,
}

#[derive(Debug, Clone, PartialEq)]
pub struct Row {
    pub band: Band,
    pub spans: Vec<Span>,
}

/// A panel: rows of spans on a grid `columns` characters wide (what is
/// past the edge is cut).
#[derive(Debug, Clone, PartialEq)]
pub struct Panel {
    pub columns: u16,
    pub rows: Vec<Row>,
}

/// A place a panel is drawn at, each with a panel of its own: the middle
/// of the output (the menu's, [`show`]), its top left corner
/// ([`show_in_corner`]) and the middle of its top ([`show_at_top`]).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Place {
    Middle = 0,
    Corner = 1,
    Top = 2,
}

const PLACES: [Place; 3] = [Place::Middle, Place::Corner, Place::Top];

/// A place's panel: whether it shows, and the panel with its number (one
/// more at each show, over all places).
struct Slot {
    shown: AtomicBool,
    panel: Mutex<Option<(u64, Panel)>>,
}

static SLOTS: [Slot; 3] = [const { Slot { shown: AtomicBool::new(false), panel: Mutex::new(None) } }; 3];
/// Whether any panel shows: the one thing the present reads while none does.
static SHOWN: AtomicBool = AtomicBool::new(false);
/// Held while a place's flag and [`SHOWN`] change together, so that one
/// place hiding does not clear [`SHOWN`] while the other is being shown.
static CHANGING: Mutex<()> = Mutex::new(());
static NUMBER: AtomicU64 = AtomicU64::new(0);

fn put(place: Place, panel: Panel) {
    let slot = &SLOTS[place as usize];
    let number = NUMBER.fetch_add(1, Ordering::Relaxed) + 1;
    *slot.panel.lock().unwrap_or_else(|e| e.into_inner()) = Some((number, panel));
    let _changing = CHANGING.lock().unwrap_or_else(|e| e.into_inner());
    slot.shown.store(true, Ordering::Release);
    SHOWN.store(true, Ordering::Release);
}

fn take_away(place: Place) {
    let _changing = CHANGING.lock().unwrap_or_else(|e| e.into_inner());
    SLOTS[place as usize].shown.store(false, Ordering::Release);
    SHOWN.store(SLOTS.iter().any(|s| s.shown.load(Ordering::Acquire)), Ordering::Release);
}

/// Shows `panel` in the middle from the next present on, in place of the
/// one shown there.
pub fn show(panel: Panel) {
    put(Place::Middle, panel);
}

/// Shows no panel in the middle from the next present on.
pub fn hide() {
    take_away(Place::Middle);
}

/// Shows `panel` in the top left corner from the next present on, in place
/// of the one shown there.
pub(crate) fn show_in_corner(panel: Panel) {
    put(Place::Corner, panel);
}

/// Shows no panel in the corner from the next present on.
pub(crate) fn hide_corner() {
    take_away(Place::Corner);
}

/// Shows `panel` in the middle of the top from the next present on, in
/// place of the one shown there.
pub(crate) fn show_at_top(panel: Panel) {
    put(Place::Top, panel);
}

/// Shows no panel at the top from the next present on.
pub(crate) fn hide_top() {
    take_away(Place::Top);
}

/// Whether a panel is to be drawn.
pub(crate) fn shown() -> bool {
    SHOWN.load(Ordering::Acquire)
}

/// A cell of the grid before scaling: the smoothed glyph (10 x 18) and a
/// pixel of space on either side and below it.
const CELL_W: u32 = 12;
const GLYPH_H: u32 = 18;
/// Rows' heights before scaling, and the panel's margin.
const ROW_H: u32 = 26;
const TITLE_H: u32 = 46;
const TABS_H: u32 = 38;
const RULE_H: u32 = 12;
const MARGIN: u32 = 20;

/// How a panel is drawn: the scale of its pixels, and its spacing before
/// scaling.
#[derive(Debug, Clone, Copy, PartialEq)]
struct Look {
    /// Pixels of the picture for one before scaling; need not be whole.
    scale: f32,
    /// Around the rows, and between the panel's sides and its text.
    margin: u32,
    /// A plain row's height.
    row: u32,
    /// A line around the panel.
    border: bool,
}

impl Look {
    /// The settings menu's, at a whole scale.
    fn menu(scale: u32) -> Look {
        Look { scale: scale as f32, margin: MARGIN, row: ROW_H, border: true }
    }

    /// The corner panel's: closer set, with no line around it.
    fn corner(scale: f32) -> Look {
        Look { scale, margin: 12, row: 22, border: false }
    }

    /// A length before scaling, in the picture's pixels.
    fn px(&self, v: u32) -> u32 {
        (v as f32 * self.scale).round() as u32
    }
}

/// The picked background and colour, as indices into [`BACKGROUNDS`] and
/// [`ACCENTS`]; the menu, the compiling panel and F9 are all painted with them.
static THEME: [std::sync::atomic::AtomicUsize; 2] = [const { std::sync::atomic::AtomicUsize::new(0) }; 2];

/// dark, black, navy, purple, green, red, gray.
const BACKGROUNDS: [[u8; 3]; 7] =
    [[15, 16, 21], [0, 0, 0], [10, 18, 40], [24, 12, 36], [10, 26, 18], [34, 10, 14], [36, 38, 42]];
/// Zarp's teal (GTA 6 key art: Florida-teal with a coral edge), blue, cyan,
/// green, red, orange, purple, white.
const ACCENTS: [[u8; 3]; 8] = [
    [24, 204, 212], [40, 120, 240], [0, 180, 200], [40, 180, 90],
    [220, 50, 50], [240, 130, 20], [150, 80, 230], [190, 195, 205],
];

/// The background choice that is the user's own picture.
const PICTURE: usize = BACKGROUNDS.len();
/// That picture, while it is the choice; read again each time it is chosen.
static IMAGE: Mutex<Option<picture::Image>> = Mutex::new(None);

/// Sets the background (`which` 0) or the colour (1) of every panel.
/// Choosing the picture in the menu opens a window to browse for it.
/// The brand the window title, the menu header and the panels carry.
pub const BRAND: &str = "Zarp-GTA6";

pub fn set_theme(which: usize, index: usize) {
    let Some(slot) = THEME.get(which) else { return };
    if slot.swap(index, Ordering::Relaxed) == index || which != 0 {
        return;
    }
    let image = if index == PICTURE { picture::load() } else { None };
    *IMAGE.lock().unwrap_or_else(|e| e.into_inner()) = image;
    // Not at the start, where no menu shows.
    if index == PICTURE && SLOTS[Place::Middle as usize].shown.load(Ordering::Acquire) {
        browse();
    }
}

/// The browse window on a thread of its own: the game goes on meanwhile.
fn browse() {
    static OPEN: AtomicBool = AtomicBool::new(false);
    if OPEN.swap(true, Ordering::AcqRel) {
        return;
    }
    std::thread::spawn(|| {
        if picture::browse().is_some() && picked(0) == PICTURE {
            let image = picture::load();
            *IMAGE.lock().unwrap_or_else(|e| e.into_inner()) = image;
            // The menu drawn again, now with the picture.
            let panel = SLOTS[Place::Middle as usize].panel.lock().unwrap_or_else(|e| e.into_inner()).clone();
            if let Some((_, panel)) = panel.filter(|_| SLOTS[Place::Middle as usize].shown.load(Ordering::Acquire)) {
                show(panel);
            }
        }
        OPEN.store(false, Ordering::Release);
    });
}

fn picked(which: usize) -> usize {
    THEME[which].load(std::sync::atomic::Ordering::Relaxed)
}

/// The background, `by` steps lighter.
fn shade(by: u8) -> [u8; 3] {
    BACKGROUNDS.get(picked(0)).unwrap_or(&BACKGROUNDS[0]).map(|c| c.saturating_add(by))
}

fn accent() -> [u8; 3] {
    ACCENTS[picked(1).min(ACCENTS.len() - 1)]
}

const MARK: [u8; 3] = [238, 241, 246];

fn tone(tone: Tone) -> [u8; 3] {
    match tone {
        Tone::Heading => [238, 241, 246],
        Tone::Text => [214, 220, 230],
        Tone::Dim => [128, 138, 152],
        // The picked colour, half way to white, so it reads on the background.
        Tone::Value => accent().map(|c| c / 2 + 127),
        Tone::Fixed => [228, 182, 100],
        Tone::Now => [132, 204, 148],
        Tone::Later => [212, 170, 112],
        Tone::Rgb(colour) => colour,
    }
}

fn row_height(band: &Band, look: &Look) -> u32 {
    match band {
        Band::Title | Band::Header { .. } => TITLE_H,
        Band::Rule => RULE_H,
        Band::Tabs { .. } => TABS_H,
        Band::Bars(_) | Band::Head => 2 * look.row,
        Band::Meter { thick, .. } => u32::from(*thick) + 3,
        Band::Plain | Band::Selected => look.row,
    }
}

/// Where the first row starts before scaling: a title row against the
/// border, any other a margin below it.
fn top(panel: &Panel, look: &Look) -> u32 {
    if panel.rows.first().is_some_and(|r| matches!(r.band, Band::Title | Band::Header { .. })) { 1 } else { look.margin }
}

/// The panel's size in pixels before scaling.
fn size(panel: &Panel, look: &Look) -> (u32, u32) {
    let width = 2 * look.margin + u32::from(panel.columns) * CELL_W;
    let height = top(panel, look) + look.margin + panel.rows.iter().map(|r| row_height(&r.band, look)).sum::<u32>();
    (width, height)
}

/// The largest whole scale at which the menu's panel fits the output, from
/// one for each 1080 rows of it; 0 if it does not fit at 1.
fn scale(panel: &Panel, width: u32, height: u32) -> u32 {
    let (w, h) = size(panel, &Look::menu(1));
    let mut s = (height / 1080).max(1);
    while s > 0 && (w * s > width || h * s > height) {
        s -= 1;
    }
    s
}

/// A panel drawn: `width` x `height` pixels, RGBA straight (not
/// premultiplied), rows top to bottom. The alpha carries the rounded panel
/// outline (soft at the corners) the glass draw blends over the frame.
pub(crate) struct Picture {
    pub(crate) width: u32,
    pub(crate) height: u32,
    pub(crate) pixels: Vec<[u8; 4]>,
}

/// A rectangle with corners of radius `r`, filled a row at a time.
fn rounded(fill: &mut impl FnMut(u32, u32, u32, u32, [u8; 3]), x0: u32, y0: u32, x1: u32, y1: u32, r: u32, colour: [u8; 3]) {
    let r = r.min(y1.saturating_sub(y0) / 2).min(x1.saturating_sub(x0) / 2);
    for y in y0..y1 {
        let from_edge = (y - y0).min(y1 - 1 - y);
        let inset = if from_edge < r {
            let d = (r - from_edge) as f32 - 0.5;
            (r as f32 - (r as f32 * r as f32 - d * d).max(0.0).sqrt()).round() as u32
        } else {
            0
        };
        fill(x0 + inset, y, x1 - inset, y + 1, colour);
    }
}

/// Draws `panel` as `look` has it. An edge is its place before scaling
/// times the look's scale, rounded to a pixel. A glyph's pixels are laid
/// over the picture by how much of each of the picture's they cover, so
/// text keeps its shape at a scale that is not whole; at a whole scale
/// every pixel is covered wholly or not at all.
fn raster(panel: &Panel, look: Look) -> Picture {
    let (w, h) = size(panel, &look);
    let px = |v: u32| look.px(v);
    let (width, height) = (px(w).max(1), px(h).max(1));
    let one = px(1).max(1);
    // RGB first (opaque colours); alpha is baked from the panel's rounded
    // outline once the rows are down.
    let mut pixels = vec![shade(0); (width * height) as usize];
    if let Some(image) = IMAGE.lock().unwrap_or_else(|e| e.into_inner()).as_ref()
    {
        for (at, pixel) in pixels.iter_mut().enumerate() {
            let under = image.fit(at as u32 % width, at as u32 / width, width, height);
            // Low bits dropped: fewer colours for the HDR encoder to work out.
            *pixel = std::array::from_fn(|n| ((u16::from(under[n]) * 45 + u16::from(pixel[n]) * 55) / 100) as u8 & 0xFC);
        }
    }
    let mut fill = |x0: u32, y0: u32, x1: u32, y1: u32, colour: [u8; 3]| {
        let (x0, x1) = (x0.min(width), x1.min(width));
        for y in y0..y1.min(height) {
            let row = (y * width) as usize;
            if x0 < x1 {
                pixels[row + x0 as usize..row + x1 as usize].fill(colour);
            }
        }
    };
    if look.border {
        fill(0, 0, width, one, shade(30));
        fill(0, height - one, width, height, shade(30));
        fill(0, 0, one, height, shade(30));
        fill(width - one, 0, width, height, shade(30));
    }
    let mut y = top(panel, &look);
    // Text, drawn once the bands are down: column, top before scaling, the
    // glyphs' size (1, or 2 for a head row's first span), text, colour.
    let mut texts: Vec<(u32, u32, u32, &str, [u8; 3])> = Vec::new();
    for row in &panel.rows {
        let rh = row_height(&row.band, &look);
        let (y0, y1) = (px(y), px(y + rh));
        match &row.band {
            Band::Title => {
                fill(one, y0, width - one, y1, shade(9));
                fill(one, y0, width - one, y0 + px(3), accent());
            }
            Band::Header { column, width: columns, lit } => {
                fill(one, y0, width - one, y1, shade(9));
                fill(one, y0, width - one, y0 + px(3), accent());
                let left = px(look.margin + u32::from(*column) * CELL_W);
                let right = px(look.margin + u32::from(*column + *columns) * CELL_W);
                rounded(&mut fill, left, px(y + 10), right, px(y + rh - 7), px(9), if *lit { accent() } else { shade(30) });
            }
            Band::Tabs { column, width: columns } => {
                let left = px(look.margin + u32::from(*column) * CELL_W);
                let right = px(look.margin + u32::from(*column + *columns) * CELL_W);
                rounded(&mut fill, left, px(y + 5), right, px(y + rh - 5), px(9), accent());
            }
            Band::Selected => {
                let (left, right) = (px(look.margin / 2), width - px(look.margin / 2));
                rounded(&mut fill, left, y0, right, y1, px(7), shade(22));
                fill(left, y0 + px(5), left + px(4), y1 - px(5), accent());
            }
            Band::Rule => {
                let line = px(y + rh / 2);
                fill(px(look.margin), line, width - px(look.margin), line + one, shade(21));
            }
            Band::Bars(bars) => {
                // A baseline, and the bars standing on it in slots of three
                // (two of bar, one of gap) before scaling.
                let (left, right) = (look.margin, w - look.margin);
                let base = y + rh - 1;
                fill(px(left), px(base), px(right), y1, shade(21));
                let shown = bars.len().min(((right - left) / 3) as usize);
                let mut x = right - shown as u32 * 3;
                for &(tall, tone_of) in &bars[bars.len() - shown..] {
                    let bar = (u32::from(tall) * (rh - 2) / 255).max(u32::from(tall > 0));
                    fill(px(x), px(base - bar), px(x + 2), px(base), tone(tone_of));
                    x += 3;
                }
                y += rh;
                continue;
            }
            Band::Meter { parts, mark, thick } => {
                let (left, right) = (px(look.margin), px(w - look.margin));
                let (top, bottom) = (px(y + 1), px(y + 1 + u32::from(*thick)));
                let bottom = bottom.max(top + 1);
                fill(left, top, right, bottom, shade(21));
                let along = |at: u64| left + (at * u64::from(right - left) / u64::from(u16::MAX)) as u32;
                let mut at = 0u64;
                for &(len, colour) in parts {
                    let next = (at + u64::from(len)).min(u64::from(u16::MAX));
                    fill(along(at), top, along(next), bottom, colour);
                    at = next;
                }
                if let Some(mark) = mark {
                    let x = along(u64::from(*mark)).min(right - one);
                    fill(x, y0, x + one, y1, MARK);
                }
                y += rh;
                continue;
            }
            Band::Plain | Band::Head => {}
        }
        // Glyphs sit in the middle of their row. In a head row the first
        // span's are twice the size and the others stand on its baseline (a
        // glyph's is 14 of its 18 rows down).
        let head = row.band == Band::Head;
        let first = y + rh.saturating_sub(GLYPH_H * if head { 2 } else { 1 }) / 2;
        for (n, span) in row.spans.iter().enumerate() {
            let (big, at) = match (head, n) {
                (true, 0) => (2, first),
                (true, _) => (1, first + 14),
                (false, _) => (1, first),
            };
            texts.push((u32::from(span.column), at, big, span.text.as_str(), tone(span.tone)));
        }
        y += rh;
    }
    for (column, top, big, text, colour) in texts {
        for (i, c) in text.chars().enumerate() {
            let column = column + i as u32 * big;
            if column + big > u32::from(panel.columns) {
                break;
            }
            if c == ' ' {
                continue;
            }
            let glyph = font::glyph(c);
            let left = look.margin + column * CELL_W + big;
            // The picture's pixels for one of the glyph's.
            let k = look.scale * big as f32;
            let (x0, y0) = (px(left), px(top));
            let x1 = px(left + glyph[0].len() as u32 * big).min(width);
            let y1 = px(top + GLYPH_H * big).min(height);
            for y in y0..y1 {
                let (v0, v1) = ((y - y0) as f32 / k, (y + 1 - y0) as f32 / k);
                for x in x0..x1 {
                    let (u0, u1) = ((x - x0) as f32 / k, (x + 1 - x0) as f32 / k);
                    let mut cover = 0.0f32;
                    for gy in (v0 as usize)..glyph.len().min(v1.ceil() as usize) {
                        let tall = v1.min(gy as f32 + 1.0) - v0.max(gy as f32);
                        for gx in (u0 as usize)..glyph[gy].len().min(u1.ceil() as usize) {
                            if glyph[gy][gx] {
                                cover += tall * (u1.min(gx as f32 + 1.0) - u0.max(gx as f32));
                            }
                        }
                    }
                    let cover = (cover / ((u1 - u0) * (v1 - v0))).clamp(0.0, 1.0);
                    if cover > 0.0 {
                        let at = (y * width + x) as usize;
                        let under = pixels[at];
                        pixels[at] = std::array::from_fn(|n| {
                            (f32::from(under[n]) + (f32::from(colour[n]) - f32::from(under[n])) * cover).round() as u8
                        });
                    }
                }
            }
        }
    }
    let rgb = pixels;
    let (fw, fh) = (width as f32, height as f32);
    let radius_c = if look.border { 10.0f32 } else { 7.0f32 };
    let a = |x: u32, y: u32| -> u8 {
        let (pxf, pyf) = (x as f32 + 0.5, y as f32 + 0.5);
        let cx = pxf.min(fw - pxf).max(0.0);
        let cy = pyf.min(fh - pyf).max(0.0);
        let d = if cx < radius_c && cy < radius_c {
            let cxf = radius_c - cx;
            let cyf = radius_c - cy;
            radius_c - (cxf * cxf + cyf * cyf).sqrt()
        } else {
            radius_c
        };
        (d * 255.0 / radius_c).clamp(0.0, 255.0) as u8
    };
    let pixels: Vec<[u8; 4]> = (0..height)
        .flat_map(|y| (0..width).map(move |x| (x, y)))
        .map(|(x, y)| {
            let [r, g, b] = rgb[(y * width + x) as usize];
            [r, g, b, a(x, y)]
        })
        .collect();
    Picture {
        width,
        height,
        pixels,
    }
}

/// Writes `picture` into `to`, rows `pitch` bytes apart, as premultiplied
/// RGBA8 (the glass draw's texture format). A panel pixel's colours are
/// display values, taken straight (the draw puts them into PQ itself over an
/// HDR10 output, at paper white).
///
/// # Safety
/// `to` must be writable for `pitch * picture.height` bytes, and `pitch`
/// at least `picture.width * 4`.
pub(crate) unsafe fn encode(picture: &Picture, to: *mut u8, pitch: usize) {
    for y in 0..picture.height as usize {
        let row = &picture.pixels[y * picture.width as usize..(y + 1) * picture.width as usize];
        // SAFETY: inside the caller's rows.
        let out = unsafe { to.add(y * pitch) };
        for (x, &[r, g, b, a]) in row.iter().enumerate() {
            let a = u16::from(a);
            let pm = |v: u8| (u16::from(v) * a / 255) as u8;
            // Premultiplied: one, one minus source alpha.
            let v = [pm(r), pm(g), pm(b), a as u8];
            // SAFETY: as above; `x` is below the width.
            unsafe { out.add(4 * x).cast::<[u8; 4]>().write_unaligned(v) };
        }
    }
}

/// The panel to draw at `place`: its number, its picture and the look it
/// was drawn with (`look_of` gives it, or none if the panel does not fit),
/// unless it is the one numbered `drawn`. Drawn outside the place's lock,
/// which [`show`] takes.
fn picture(place: Place, drawn: u64, look_of: impl FnOnce(&Panel) -> Option<Look>) -> Option<(u64, Picture, Look)> {
    let (number, panel) = {
        let panel = SLOTS[place as usize].panel.lock().unwrap_or_else(|e| e.into_inner());
        let (number, panel) = panel.as_ref()?;
        if *number == drawn {
            return None;
        }
        (*number, panel.clone())
    };
    let look = look_of(&panel)?;
    Some((number, raster(&panel, look), look))
}

pub(crate) use copy::record;

/// Zarp-GTA6: where the middle panel was last copied: its left and top in the back buffer, its scale,
/// and the back buffer's size. For the mouse on its button.
static PLACED_AT: Mutex<Option<(u32, u32, f32, u32, u32)>> = Mutex::new(None);

/// Whether the point `(x, y)` of a window's client area of `client` size is on the button of the
/// panel in the middle (a [`Band::Header`] row, the panel's first).
pub fn on_header_button(x: i32, y: i32, client: (i32, i32)) -> bool {
    let Some(placed) = *PLACED_AT.lock().unwrap_or_else(|e| e.into_inner()) else { return false };
    let panel = SLOTS[Place::Middle as usize].panel.lock().unwrap_or_else(|e| e.into_inner());
    let Some((_, panel)) = panel.as_ref() else { return false };
    let Some(Band::Header { column, width, .. }) = panel.rows.first().map(|r| &r.band) else { return false };
    button_hit(placed, (*column, *width), (x, y), client)
}

fn button_hit(placed: (u32, u32, f32, u32, u32), button: (u16, u16), at: (i32, i32), client: (i32, i32)) -> bool {
    let (left, top, scale, back_w, back_h) = placed;
    if client.0 <= 0 || client.1 <= 0 || scale <= 0.0 {
        return false;
    }
    // The window's point in the back buffer, then in the panel before scaling.
    let u = (at.0 as f32 * back_w as f32 / client.0 as f32 - left as f32) / scale;
    let v = (at.1 as f32 * back_h as f32 / client.1 as f32 - top as f32) / scale;
    let from = (MARGIN + u32::from(button.0) * CELL_W) as f32;
    let to = from + (u32::from(button.1) * CELL_W) as f32;
    // The title row starts a pixel down; the pill stands inside it.
    (from..to).contains(&u) && (11.0..(1 + TITLE_H - 7) as f32).contains(&v)
}

#[cfg(test)]
mod button_tests {
    use super::*;

    #[test]
    fn a_click_is_found_through_the_windows_stretch() {
        // A panel at (500, 200) of a 2560x1440 picture at scale 1, in a 1280x720 window.
        let placed = (500, 200, 1.0, 2560, 1440);
        let button = (16, 13);
        let middle = ((500 + MARGIN + 22 * CELL_W) as i32 / 2, (200 + 24) / 2);
        assert!(button_hit(placed, button, middle, (1280, 720)));
        assert!(!button_hit(placed, button, (middle.0 - 100, middle.1), (1280, 720)));
        assert!(!button_hit(placed, button, (middle.0, middle.1 + 40), (1280, 720)));
    }
}
/// The draw of the drawn panels over the frame (D3D12), as glass: each
/// panel uploaded into a texture of its own when it changes, then alpha-
/// blended over the back buffer by [`glass`].
mod copy {
    use std::sync::Mutex;

    use windows::Win32::Graphics::Direct3D12::*;
    use windows::Win32::Graphics::Dxgi::Common::*;

    use super::{Look, PLACES, Panel, Place, SLOTS, encode, glass, picture, scale, size};

    /// A place's drawn panel: a texture of the back buffer's size at the
    /// place's look, for one output, and the number of the panel in it. A
    /// changed panel is uploaded again; the texture is kept and reused.
    struct Drawn {
        output: (u32, u32, i32),
        texture: Option<ID3D12Resource>,
        number: u64,
        /// How far the picture stands in from the output's edges (the
        /// corner's panel).
        inset: u32,
        /// The scale it was drawn at.
        scale: f32,
    }

    /// Between the corner's panel and the output's edges, before scaling.
    const CORNER_INSET: u32 = 16;

    /// The scale the corner's panel is drawn at: the monitor's scale for
    /// text (its DPI over 96) times how much the picture is stretched into
    /// the window, so that the panel is as large on the screen as the
    /// system's setting asks of text. At 96 DPI it is 3/4: the font's lines
    /// are 18 pixels, a little above the system's own text. In eighths, so
    /// that the panel's edges fall the same from one drawing to the next.
    fn corner_scale(back_height: u32) -> f32 {
        const AT_96_DPI: f32 = 0.75;
        let (dpi, client_height) = crate::host::shown_dpi().unwrap_or((96, back_height));
        let stretch = if client_height > 0 { back_height as f32 / client_height as f32 } else { 1.0 };
        ((dpi as f32 / 96.0 * AT_96_DPI * stretch * 8.0).round() / 8.0).clamp(0.5, 4.0)
    }

    static DRAWN: [Mutex<Option<Drawn>>; 3] = [const { Mutex::new(None) }; 3];

    /// Records into `list` the draw of the panels shown over `back`, the
    /// frame already in it (`back` a render target of `size` and `format`),
    /// drawing a panel first if it changed. Returns the textures the draws
    /// read, which the caller keeps until the list has run; `None` if
    /// nothing was drawn.
    pub(crate) fn record(
        host: &crate::host::Host,
        list: &ID3D12GraphicsCommandList,
        back: &ID3D12Resource,
        format: DXGI_FORMAT,
        width: u32,
        height: u32,
    ) -> Option<Vec<ID3D12Resource>> {
        let mut draws = Vec::new();
        let mut buffers = Vec::new();
        for &place in &PLACES {
            if !SLOTS[place as usize].shown.load(std::sync::atomic::Ordering::Acquire) {
                continue;
            }
            if let Some(draw) = record_one(host, list, format, width, height, place, &mut buffers) {
                draws.push(draw);
            }
        }
        if draws.is_empty() {
            return None;
        }
        glass::record(host, list, back, [width, height], format, &draws);
        // The textures, and the upload buffers the list copies from until it runs.
        let mut keep: Vec<ID3D12Resource> = draws.into_iter().map(|d| d.texture).collect();
        keep.append(&mut buffers);
        Some(keep)
    }

    /// [`record`] for the panel at `place`: uploads it if it changed, and
    /// returns its draw with the upload buffer appended to `buffers`.
    fn record_one(
        host: &crate::host::Host,
        list: &ID3D12GraphicsCommandList,
        format: DXGI_FORMAT,
        width: u32,
        height: u32,
        place: Place,
        buffers: &mut Vec<ID3D12Resource>,
    ) -> Option<glass::Draw> {
        let mut drawn = DRAWN[place as usize].lock().unwrap_or_else(|e| e.into_inner());
        let output = (width, height, format.0);
        if drawn.as_ref().is_some_and(|d| d.output != output) {
            *drawn = None;
        }
        let d = drawn.get_or_insert_with(|| Drawn { output, texture: None, number: 0, inset: 0, scale: 0.0 });
        let look_of = |panel: &Panel| match place {
            Place::Middle => {
                let s = scale(panel, width, height);
                (s > 0).then(|| Look::menu(s))
            }
            Place::Corner | Place::Top => {
                let look = Look::corner(corner_scale(height));
                let (w, h) = size(panel, &look);
                (look.px(w + 2 * CORNER_INSET) <= width && look.px(h + 2 * CORNER_INSET) <= height).then_some(look)
            }
        };
        if let Some((number, pic, look)) = picture(place, d.number, look_of) {
            // A texture of the panel's size for the new picture (a menu move
            // to a longer page grows it), made once.
            if d.texture.is_none()
                || d.texture.as_ref().is_some_and(|t| {
                    // SAFETY: a live texture.
                    let desc = unsafe { t.GetDesc() };
                    desc.Width != u64::from(pic.width) || desc.Height != pic.height
                })
            {
                d.texture = glass::texture(host, pic.width, pic.height);
            }
            let texture = d.texture.clone()?;
            let pitch = (u64::from(pic.width) * 4)
                .next_multiple_of(u64::from(D3D12_TEXTURE_DATA_PITCH_ALIGNMENT));
            let (upload, data) = host.upload_buffer(crate::hostmem::Pool::Upload, pitch * u64::from(pic.height))?;
            let footprint = D3D12_PLACED_SUBRESOURCE_FOOTPRINT {
                Offset: 0,
                Footprint: D3D12_SUBRESOURCE_FOOTPRINT {
                    Format: DXGI_FORMAT_R8G8B8A8_UNORM,
                    Width: pic.width,
                    Height: pic.height,
                    Depth: 1,
                    RowPitch: pitch as u32,
                },
            };
            // SAFETY: the new buffer, mapped, is `pitch` bytes a row for the
            // picture's rows, and nothing reads it yet.
            unsafe { encode(&pic, data, pitch as usize) };
            glass::upload(list, &texture, &upload, &footprint);
            buffers.push(upload);
            d.number = number;
            d.scale = look.scale;
            d.inset = if place == Place::Middle { 0 } else { look.px(CORNER_INSET) };
        }
        let texture = d.texture.clone()?;
        let look_scale = d.scale;
        let inset = d.inset;
        // Its size, for the draw: the texture's own.
        // SAFETY: a live texture.
        let desc = unsafe { texture.GetDesc() };
        let (tw, th) = (desc.Width as u32, desc.Height as u32);
        if tw + inset > width || th + inset > height {
            return None;
        }
        let (x, y) = match place {
            Place::Middle => ((width - tw) / 2, (height - th) / 2),
            Place::Corner => (inset, inset),
            Place::Top => ((width - tw) / 2, inset),
        };
        if place == Place::Middle {
            *super::PLACED_AT.lock().unwrap_or_else(|e| e.into_inner()) = Some((x, y, look_scale, width, height));
        }
        // The texture is already at its final size (`raster` scaled it), so it is
        // drawn one texel to a pixel; `look_scale` above is only for the mouse hit-test.
        Some(glass::Draw { texture, x: x as f32, y: y as f32, scale: 1.0, w: tw, h: th })
    }
}
