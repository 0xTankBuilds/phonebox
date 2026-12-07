# Appearance

Appearance is optional. Existing settings without appearance overrides retain their original theme, spacing,
widget-specific padding and responsive corner radii.

## Desktop editor

Open **General → Appearance** for global defaults. Choose a surface preset, then adjust:

| Setting | Range | Scope |
|---|---|---|
| Font | Original / sans / rounded / condensed / serif / mono | Global, page, widget |
| Font size | 50–200% | Global, page, widget |
| Corner radius | 0–32 CSS pixels | Global, page, widget |
| Widget spacing | 0–24 CSS pixels | Global, page |
| Widget inner padding | 0–24 CSS pixels | Global, page, widget |
| Page edge padding | 0–32 CSS pixels | Global, page |
| Widget border | Inherit / on / off | Global, page, widget |
| Widget shadow | Inherit / on / off | Global, page, widget |

Use **Show live appearance preview** and choose a page to see unsaved settings in the real panel renderer.
Save applies changes to connected phones. The preview does not save the settings by itself.

In **Pages**, open **Page appearance** to override global defaults. Select a widget and open **Widget appearance**
in its inspector to override that page. Widget duplication and page export/import keep these settings; Smart Stack
children inherit their stack's appearance.

## Presets and inheritance

- **Original appearance** restores the original renderer at that scope, including responsive corners and each
  widget's original padding. It can restore one original page or widget underneath a customized global preset.
- **Rounded cards** uses 18px corners, 12px spacing/padding, borders and no shadow.
- **Flat surfaces** uses solid surfaces, 12px corners/spacing/padding, no border and no shadow. Radius and spacing
  remain independent controls: a flat surface can have rounded corners.
- **Content only** uses transparent surfaces, square corners, 12px spacing/padding and no border/shadow.
- **Seamless panel** uses square corners, zero grid spacing, 12px inner padding and borders.
- **Glass** uses translucent cards with a light rim, a top sheen and a soft shadow, 20px corners, 10px spacing and
  12px padding, over a colourful background (or your wallpaper). The background is drawn only behind a page that has
  glass widgets, so the other pages keep theirs. Shortcut keys, process rows and AI quota cards get the glass, not the
  widget around them. Note, Image and the Discord bar keep their own colours. It does not blur what is behind the
  cards, so it stays smooth on older phones. Glass draws its own rim and shadow: a border or shadow switched off by a
  parent's preset (Flat, Content only) does not carry over, while one set on the same scope or below still applies.

Choosing a preset replaces overrides at that scope. Individual adjustments then override its defaults. **Inherit**
on an individual control removes only that explicit adjustment, restoring the preset/parent value.
**Reset to inherited appearance** removes all appearance overrides at that scope.

Theme and accent remain under Display. Flat removes decorative surface gradients/blur/shadow defaults while
retaining meaningful content such as album art, signal-meter colors and circular dials. Explicit shadow and border
choices take precedence over a preset. Page edge padding always reserves the device safe area and page-navigation
space. Grid spacing uses CSS grid gap, keeping widget coordinates unchanged.

## Terminal theme

**Settings › Display › Theme › Terminal** turns the panel into an old green-phosphor terminal.

![Terminal theme: clock, media and PC stats](screenshots/terminal-theme-home.png)

- **Type.** Three monospace fonts ship with the panel, so no network is needed: JetBrains Mono for text, VT323 for the
  big pixel numerals (clock, stats, quota percentages) and Share Tech Mono for labels. All three are under the SIL
  Open Font License; the licences are next to the fonts in `fonts/`.
- **Colours.** Text and lines are phosphor green with a soft glow. Each metric gets its own phosphor shade, so CPU,
  GPU and memory still tell apart. Status colours keep their meaning: warnings are amber, errors and a session waiting
  for an answer are red, and information is cyan. An AI quota dial still turns amber at 80 % and red at 95 %.
- **Screen.** Static scanlines and a vignette lie over the panel. They are drawn once, without an animation and
  without a filter. Album art
  and shortcut icons are tinted green.
- **Loading bars.** Memory, disk, media progress and volume bars become a framed track of green blocks with a black
  gap, like an old "LOADING…" screen. Sliders use the same blocks.
- **Prompts.** Widget titles start with `>`, stat labels with `$`, shortcut keys with `./`, AI quota names are wrapped
  in `[ ]`, the date ends in a blinking block cursor and the clock's colon blinks. With no album art the media card
  shows `[ NO SIGNAL ]`.
- **Cards.** Square cards with corner ticks. A pressed key inverts to dark on green.

| AI quotas | Sessions (status colours kept) |
|---|---|
| ![AI quotas in the Terminal theme](screenshots/terminal-theme-ai-quotas.png) | ![Sessions in the Terminal theme: waiting in red, working in amber](screenshots/terminal-theme-sessions.png) |
| **System** | **Shortcuts** |
| ![System page in the Terminal theme](screenshots/terminal-theme-system.png) | ![Shortcuts in the Terminal theme](screenshots/terminal-theme-shortcuts.png) |

The screenshots use the web demo's sample data.

It goes best with the **Seamless panel** preset, the **Mono** font and square corners (radius 0). With the accent left
at the default teal the theme uses phosphor green; a chosen accent is kept. With reduced motion on (Android: Remove
animations) nothing blinks and the scanlines are left out. With **e-ink** on (Settings › Display), the scanlines,
vignette and glow are left out.

## Neumorphism theme

**Settings › Display › Theme › Neumorphism** is soft UI in dark graphite (`#2b2e33`). Cards are the colour of the page
and stand out only by light: one light source at the top left gives every raised surface a highlight on its top left
and a shadow on its bottom right, and every recessed one the same pair inset.

![Neumorphism theme: clock, media and PC stats](screenshots/neumorphism-theme-home.png)

- **Raised:** widget cards, AI quota cards, process rows, shortcut keys and the widgets' own buttons and chips
  (Pomodoro, water intake, Rules, Control Deck buttons and the like). A pressed button sinks; a toggle that is on, or
  the chosen Control Deck button, stays sunk and shows the accent in its label.
- **Recessed:** media, volume, memory and disk tracks, sliders, segmented switches, list rows, the permission
  prompt's command, and native progress bars and text fields inside widgets.
- **Colour stays meaningful:** metric colours, a session waiting for you (red) and the permission prompt's green
  **Allow** keep their colour. The main action of a widget (play, start the timer) keeps it in its icon.
- **Spacing:** the theme widens the grid gap to 16px, because a card's shadow reaches about 14px past its edge and the
  stock 8px gap would let neighbouring shadows cancel out. **Widget spacing** and **Page edge padding** in Appearance
  still win.

It goes best with **Original appearance** and the shadow left on. Presets that switch the shadow off (Rounded cards,
Flat, Content only, Seamless panel) also switch the relief off, and **Glass** and **Content only** widgets keep their
own look. With **Disable shadows** on (Settings › Display) the cards get a hairline instead, so they don't vanish into the
page. With **e-ink** on, every shadow is replaced by a plain border.

| Gauges and shortcut keys | Media and volume |
|---|---|
| ![Gauges and shortcut keys in the Neumorphism theme](screenshots/neumorphism-theme-dashboard.png) | ![Media, volume and output choice in the Neumorphism theme](screenshots/neumorphism-theme-music.png) |
| **Permission prompt** | |
| ![A Claude Code permission prompt in the Neumorphism theme](screenshots/neumorphism-theme-approval.png) | |

The screenshots use the web demo's sample data.

## Wallpaper

**Settings › Display › Wallpaper** puts a picture of your own (JPEG, PNG or WEBP, up to 4 MB) behind every page.
**Darken** (0–90 %, default 45) lays black over it and **Blur** (0–20 px) softens it, so the widgets stay readable
on a busy photo. The picture is saved as soon as you choose it; Darken and Blur are saved with the other settings.
The widgets' surfaces are translucent, so the wallpaper shows through them; **Content only** or **Flat** lets more of
it through. While a wallpaper is set, the album-art tint of the background is not drawn.

The picture is kept next to the settings as `wallpaper.<ext>`. The panel asks the agent for it (`/api/wallpaper`) with
its revision in the address: a browser keeps it until the picture changes, while the Android app loads it again each
time the panel reloads (over USB or Wi-Fi), so a picture about the size of the phone's screen is the better choice.
Blur is redrawn by the phone; on older phones keep it at 0. In `config.json` the look is `display.wallpaper`:
`{ "dim": 45, "blur": 0 }`.

## Page photo background

A page can have a background of its own: in **Settings › Pages**, turn on **Photo background** under the page's name
and choose its **Picture**:

- **Photo frame pictures** (the default): the pictures of the Photo frame's source (Settings › General › Photo frame),
  a new one fading in every minute, only on the page being shown.
- **A picture for this page**: one JPEG, PNG or WEBP picture (up to 4 MB, no SVG) for this page only, saved as soon as
  you choose it, like the wallpaper. The page must have been saved once first, so the agent knows it. Until a picture
  is chosen the page keeps the wallpaper. Turning the photo background off keeps the picture and its options for
  when it is turned on again; removing the page deletes its picture when the settings are saved, also when a new page
  saved at the same time gets the removed page's id. A picture that can't be deleted at once (a file held open by
  another program on Windows) is no longer shown, and the deletion is retried the next time the picture is requested or
  the settings are saved. If even a marker for it can't be written, it is still not shown for the rest of that run.

**Dim** (0–90 %, default 45) lays black over the picture and **Blur** (0–20 px, default 0) softens it, as for the
wallpaper; both are saved with the other settings. On a page with its own picture, the picture covers the wallpaper.

Click the thumbnail of a page's own picture to choose its **crop**: drag the picture (or use the arrow keys) to pick the
part that fills the page, and zoom in up to 400 % with the slider or the mouse wheel. The frame has the shape of the
screen being edited. The crop is saved with the other settings and the uploaded picture stays whole, so it can be changed
at any time; choosing another picture starts again from the middle.

Page pictures are kept next to the settings as `page-pictures/<page id>.<ext>`. The panel asks the agent for one with
the page and its revision in the address (`/api/wallpaper?page=<id>&v=<revision>`), like the wallpaper: a browser
keeps it until the picture changes, while the Android app loads it again each time the panel reloads. The panel asks
for the pictures of all its pages that use one when it builds its pages, not only for the page on screen. Uploading
and removing stay on this computer
(`/api/settings/wallpaper?page=<id>`). In `config.json` the options are the page's `photoBg`:
`{ "enabled": true, "dim": 45, "blur": 0, "source": "photos", "cropX": 50, "cropY": 50, "cropZoom": 100 }`, where
`source` is `photos` or `image`; any other value reads as `photos`. `cropX` and `cropY` (0–100, from the left and top
edge to the right and bottom one) and `cropZoom` (100–400) are used by the page's own picture only.

## Configuration

The same optional object is supported at `display.appearance`, `pages[].appearance` and
`pages[].widgets[].appearance`. Grid spacing and page edge padding are ignored at widget scope.

```json
{
  "display": {
    "appearance": {
      "style": "flat",
      "font": "sans",
      "fontScale": 120,
      "radius": 18,
      "gap": 12,
      "padding": 10,
      "border": false,
      "shadow": false
    }
  }
}
```

Supported style values are `default`, `cards`, `flat`, `borderless`, `seamless` and `glass`. Supported font values are
`default`, `sans`, `rounded`, `condensed`, `serif` and `mono`, and `fontScale` is clamped between `50` and `200`.
Omitted/null properties inherit. Zero and false are explicit choices. Imported numeric values are bounded;
unknown style or font names are discarded, and appearance does not accept arbitrary CSS.
