# Roadmap

What is planned or waiting, in one place. Issues are closed once they have an answer, so this file is where the
open work lives; each item links the issue or pull request it came from. Closed issues stay readable, and the
people who proposed or prototyped something are credited in the [changelog](../CHANGELOG.md) when it ships.

## Being built in-house

- **Kiosk page for older devices:** a panel that runs in an older browser or tablet, with a paired key that can only
  do what the panel needs ([#41](https://github.com/ersinkoc/phonebox/issues/41); reference
  [#43](https://github.com/ersinkoc/phonebox/pull/43); old iPads in [#222](https://github.com/ersinkoc/phonebox/issues/222)).
- **Plugin system:** community widgets ([#40](https://github.com/ersinkoc/phonebox/issues/40); reference
  [#46](https://github.com/ersinkoc/phonebox/pull/46)). The first stage is declarative, with no `exec` or `http`; data
  from a script the plugin ships ([#974](https://github.com/ersinkoc/phonebox/issues/974)) is judged after it ships.

- **Choosing the phone, made clearer** ([#951](https://github.com/ersinkoc/phonebox/issues/951)): device names next to
  the serials in **Phone to use** and **Ignored USB devices** (the name set on the phone, else its model), one entry
  for a phone that adb lists twice (its address and its mDNS name), the app version per phone in the Phones card, a
  warning when **Phone to use** names a phone that is not there, and a decision on whether app updates should reach
  the other phones that have the app, not only the chosen one.

- **Pairing without a camera** ([#988](https://github.com/ersinkoc/phonebox/issues/988)): the existing "Copy the
  pairing link" documented in SETUP.md with a "send it only to your own device" note; in the app, "Paste a pairing
  link" (clipboard read on tap, only a complete link, the same confirmation with the check code). No short typed code:
  it can't carry the certificate fingerprint.
- **Follow the computer lock, sleep and resume on Windows** ([#997](https://github.com/ersinkoc/phonebox/issues/997)):
  the macOS lock option on Windows too, off by default, over adb on the phone chosen in **Phone to use** only: lock
  sleeps it, unlock wakes it and brings the panel forward; suspend sends one best-effort sleep key, and resume wakes
  again a phone the agent put to sleep itself (after unlock when the lock option is on). Never past a secure lock
  screen. Shutdown stays with Standby `data`: no process starts once the session is ending (#179). Over Wi-Fi, with
  Standby on, a locked session makes the panel drop its screen hold until unlock.
- **Notifications: unread count** ([#991](https://github.com/ersinkoc/phonebox/issues/991)): one "last seen" time stored
  with the notes on the phone; a count in the widget title and a dot on unread notes, read after about 3 s on the open
  page (screen on, no night screen) or a tap; notes stored before the update count as read. A widget option, off by
  default, adds a dot on the page's dot / page-bar entry and a count beside the night clock for unread `warn` / `error`
  notes. Panel only.

## Contributions in progress

- **Spotify browser widget** ([#1283](https://github.com/ersinkoc/phonebox/issues/1283)): first a fix for an idle
  Spotify reading as disconnected and for `play-queued` losing the playlist context on a slow start; then playlists,
  their tracks and Liked songs in their own widget. The new read scopes are asked only when that widget is used, reads
  are paged and capped, play takes only URIs the agent handed out, and search comes later.
- **Terminal theme** ([#1268](https://github.com/ersinkoc/phonebox/issues/1268)): a green-phosphor terminal look
  offered by its author. Status colours (errors, warnings, waiting sessions) keep a distinct hue, the flicker and
  scanlines stay light and stop with reduced motion and e-ink, and the bundled fonts carry their licences, with the
  panel route serving only font files from `fonts/`.
- **Antigravity permission prompts on the phone** ([#1244](https://github.com/ersinkoc/phonebox/issues/1244),
  [#215](https://github.com/ersinkoc/phonebox/issues/215)): through Antigravity's `PreToolUse` hook, once its
  documentation is linked: off by default, an Install / Remove hook button with a backup, failing open to
  Antigravity's own prompt, for commands, writes, MCP calls and tools that fetch URLs (read-only tools pass through), and
  no Always allow at first.
- **Lyrics translation through a LibreTranslate server you configure** ([#1206](https://github.com/ersinkoc/phonebox/issues/1206)):
  the Synced lyrics widget translates the current song on a tap, through a LibreTranslate URL (and optional key) set
  in the agent's settings. Off while no URL is set; only the lyric lines and the target language are sent, https or
  a private address only; the key never reaches the phone. Follows #1195, which used Google's keyless web endpoint.
- **Discord voice channel counts for the server on screen** ([#1163](https://github.com/ersinkoc/phonebox/issues/1163)):
  while a Discord widget shows a server's channels, the panel names the servers on screen (ids only) and the agent
  reads who is in their voice channels for 30 s after the last call, at most 10 servers and 20 channels every 10 s,
  within the request budget of #1168. Counts only for servers that aren't favourites, nothing stored.
- **Several Claude Code accounts** ([#538](https://github.com/ersinkoc/phonebox/issues/538)): an opt-in list of extra
  Claude Code folders (`claude.extraCredentialDirs`, `{ label, dir }`), each with its own quota card as
  `claude@<label>`, read-only tokens and no fallback to another account. In three pull requests: the setting and the
  quota cards, then sessions from those folders, then the permission-prompt hook for them.
- **Discord login through the desktop app** ([#338](https://github.com/ersinkoc/phonebox/issues/338)): Discord refuses
  `AUTHORIZE` over IPC both without `redirect_uri` (0.9.24) and with it (0.9.25); the working combination is being
  tested against a real Discord client.
- **Feeding PhoneBox from MQTT**: a bridge script and a guide example for pushed values and notifications
  ([#241](https://github.com/ersinkoc/phonebox/issues/241)).
- **Corsair batteries in Device batteries** ([#773](https://github.com/ersinkoc/phonebox/issues/773)): headsets and
  mice read over USB HID like the Razer ones, from a list of known devices, with read-only battery and charging
  queries, no switch to software mode and no fight with iCUE. Pull request
  [#783](https://github.com/ersinkoc/phonebox/pull/783) is under review: off by default, and a slot that does not answer
  is not asked again until it reconnects.
- **T3 Code threads in the AI sessions widget** ([#819](https://github.com/ersinkoc/phonebox/issues/819)): read-only
  and off by default, through the `t3` command T3 Code installs (run from its install path, a time limit, about every
  15 s and only while a T3 Code server runs and a sessions widget is shown); titles only with a second switch.
- **Claude logo as text on every phone** ([#887](https://github.com/ersinkoc/phonebox/issues/887)): `✳` followed by
  U+FE0E (text presentation) in the AI quota card and the AI sessions list, so Samsung's emoji font doesn't draw it as
  a green emoji and the logo keeps its orange; the other provider glyphs checked the same way.
- **Phone as a PC speaker** ([#879](https://github.com/ersinkoc/phonebox/issues/879)): first, choosing which Windows
  output Listen to PC audio captures, so a virtual cable can feed only the phone (PR
  [#884](https://github.com/ersinkoc/phonebox/pull/884)). Playing on while another page is shown (its own option)
  and a lighter audio transport are judged after that step.
- **Minimum size for Custom HTML widgets** ([#916](https://github.com/ersinkoc/phonebox/issues/916)): "Minimum width"
  and "Minimum height" options (grid cells, default the type's 1×1) that the layout editor and the config
  normalization use like a built-in widget's own minimum.
- **Numpad widget** ([#909](https://github.com/ersinkoc/phonebox/issues/909)): the 17 keys of a PC keypad through the
  existing key sender; the phone sends only fixed key ids, and the agent presses one only while that device's enabled
  page holds the widget with Control on (off by default). One tap, one press.
- **Discord soundboard from the phone** ([#922](https://github.com/ersinkoc/phonebox/issues/922)): a Soundboard tab
  in the Side by side layout, through Discord's local RPC with the scopes mute and deafen already have; the list read
  only while the tab is shown, a sound played only with Control on and only from the list the agent read itself.
- **Grafana values** ([#863](https://github.com/ersinkoc/phonebox/issues/863)): a "Grafana value" widget showing a
  chosen dashboard panel's current value with its unit and threshold colours, read by the agent with a Viewer token
  that never leaves the computer; off until set up, polled only while shown. Firing alerts later, read-only.
- **Framing for page photo backgrounds** ([#815](https://github.com/ersinkoc/phonebox/issues/815)): `photoBg.fit`
  (`cover`, the default, or `contain`) and `photoBg.position` (`top`, `center`, the default, or `bottom`), so portrait
  photos on a landscape panel keep faces in view; invalid values read as the defaults.
- **Livelier Control Deck level meters** ([#793](https://github.com/ersinkoc/phonebox/issues/793)), each its own pull
  request: a dB scale on the phone (−60 to 0 dBFS); a read-only `/api/controls/levels` the panel polls about ten times a
  second only while a deck meter is on screen (not with the night screen or "E-ink screen"), answering the same ids and
  levels as the controls state from one shared, briefly cached reading however many phones ask; and, behind a widget
  option, a vertical meter beside each fader with peak hold. On Linux the levels come from the meters of
  [#792](https://github.com/ersinkoc/phonebox/pull/792).
- **A bigger Microphone tile** ([#766](https://github.com/ersinkoc/phonebox/issues/766)): an opt-in layout of the
  Microphone widget with a large mute button and a vertical gain slider; the current look stays the default.
- **Widgets for one orientation only** ([#897](https://github.com/ersinkoc/phonebox/issues/897)): on top of the
  upright layout of [#755](https://github.com/ersinkoc/phonebox/issues/755), a widget can be shown in landscape, upright
  or both (the default), and the open page stays open across a rotation. Older phone apps show such a widget in both.
- **Rules for pushed values**: a "not updated for N seconds" condition, `>=` / `<=`, and a separate release threshold
  ([#242](https://github.com/ersinkoc/phonebox/issues/242), pull request
  [#245](https://github.com/ersinkoc/phonebox/pull/245), in 0.9.21, did the first two).
- **Voice commands**: say what you want and a language model of your choice (local through Ollama, or a hosted one)
  picks from the shortcuts you allowed; opt-in, off by default ([#257](https://github.com/ersinkoc/phonebox/issues/257)).

- **Steam library widget** ([#344](https://github.com/ersinkoc/phonebox/issues/344)): installed games, most recently
  played first, covers and update progress, read from Steam's own files with no API key or sign-in. Starting a game
  from the phone is a separate per-widget option, off by default and asking first, and the agent starts only an
  installed game's app id through Steam's URL handler.

- **Named quota accounts through ai-usagebar** ([#371](https://github.com/ersinkoc/phonebox/issues/371)), after #351:
  an opt-in quota source, off by default, that runs `ai-usagebar usage --json` as a fixed command without a shell,
  with a timeout and an output cap, and shows accounts such as `claude@personal` and `claude@work` as separate cards.
  When it fails, the card says so; it never falls back to the built-in readers.
- **Plex playlists** ([#379](https://github.com/ersinkoc/phonebox/issues/379)), the second of the two pull requests:
  a playlist action, a playlist picker and a Plex playlists widget, on top of the Plex queue widget (#409). The token
  goes only to the Plex server, and the phone sends ids only.
- **LCD image retention protection** ([#642](https://github.com/ersinkoc/phonebox/issues/642)): an option next to OLED
  burn-in protection, off by default, that mirrors the grid every 10 minutes (by the widgets' grid positions, so the
  inside of each widget is untouched) and shifts the page up to ±4 px every 2 minutes. No per-card flip.
- **The whole title on the media widget** ([#643](https://github.com/ersinkoc/phonebox/issues/643)): the title's font
  shrinks to fit (never below 11 px, then an ellipsis) instead of cutting at two lines, also on the Control Deck
  media remote. The default, with no option.
- **Three small additions** ([#644](https://github.com/ersinkoc/phonebox/issues/644)), each its own pull request: the
  phone's battery time left or time to full; an estimated GPU power (marked "≈", on the tile only, never seen by
  rules or history as a reading) when the card reports none; and an Automatic / Dark / Light switch on the desktop
  settings page.
- **The phone as a computer camera** ([#661](https://github.com/ersinkoc/phonebox/issues/661)), Windows, off by
  default: the phone's camera over USB through the scrcpy-server the phone microphone already uses (#472), decoded
  with Windows' own H.264 decoder and delivered as an OBS source or a Windows 11 virtual camera (not by writing into
  OBS's virtual camera); no new downloads, and start, stop and state visible on the phone. A small prototype and a
  design note first.
- **The playing app's volume in Now playing** ([#673](https://github.com/ersinkoc/phonebox/issues/673)), Windows, the
  first of two pull requests: a widget option that makes the slider control the Core Audio session of the app behind
  the media session (a browser's own session; a WebView2 app through its parent process), with the master volume as a
  second slider below it. The source icon may show a known site taken from the browser's window title; the title
  itself stays on the computer. No mixer column inside Now playing: the Application mixer widget already does that.
- **A preview of the computer's own cameras** ([#673](https://github.com/ersinkoc/phonebox/issues/673)), Windows, the
  second pull request: webcams through `MediaCapture` in shared read-only mode (never taking the camera from another
  app), and DirectShow-only virtual cameras through ffmpeg's `dshow` input, as about 5 JPEG frames a second at 640 px
  in the Camera widget. Off by default behind a switch in Settings on the computer (the phone cannot turn it on),
  only while the widget is on screen, and PhoneBox lets go of the camera a few seconds after the last request (its
  light stays on only if another app is using it). Frames are not stored or logged.
- **WorkBuddy follow-ups** ([#700](https://github.com/ersinkoc/phonebox/issues/700)): the trustworthy session status
  and self-check ([#777](https://github.com/ersinkoc/phonebox/pull/777)) and the approval countdown with high-risk
  marking ([#771](https://github.com/ersinkoc/phonebox/pull/771)) are in; next, off by default, notifications and a rule
  trigger when a WorkBuddy chat fails or finishes (a fresh pull request from current `main`, after
  [#703](https://github.com/ersinkoc/phonebox/pull/703)).
- **Reliable WorkBuddy finish detection**: with WorkBuddy 5.11.3 the agent reads each chat's own files, and a file
  without an explicit completion state is shown as busy or unknown — the finish and failed
  toasts only fire when the file carries a `status` or `outcome` of `completed`, `stopped` or `failed`, so a row that
  is still running does not toast "finished". When WorkBuddy writes such a state, the toast can fire from it without a
  second source of truth ([#700](https://github.com/ersinkoc/phonebox/issues/700)).

- **Popup pages** ([#941](https://github.com/ersinkoc/phonebox/issues/941), with
  [#942](https://github.com/ersinkoc/phonebox/issues/942)): a page shown over the current one, opened by a tap on a
  widget (a per-widget option, off by default, only on widgets without a tap action) or by a rule's existing `goto`
  with *While active*; out of the dots, the page bar and the overview. Layout only: nothing new is sent to the agent.
- **Rules: more conditions** ([#943](https://github.com/ersinkoc/phonebox/issues/943)): `not`, all / any of several
  conditions and a hold after the condition ends, then new conditions one by one (window and media title matched on
  the computer only and never sent to the phone, the phone's battery from the app's own report, Discord voice state
  while connected). No "open an app" action: the `shortcut` action covers it.
- **Rules: screen off while the computer is idle** ([#944](https://github.com/ersinkoc/phonebox/issues/944)): an
  option on the `night` action, off by default, over adb on the phone chosen in **Phone to use** only; it wakes only a
  phone it put to sleep itself and never touches a secure lock screen.
- **Now Playing: skip buttons** ([#945](https://github.com/ersinkoc/phonebox/issues/945)): −30 / −10 / +10 / +30
  through the existing seek, an option off by default, after
  [#939](https://github.com/ersinkoc/phonebox/pull/939).
- **Discord: per-person volume and voice settings** ([#946](https://github.com/ersinkoc/phonebox/issues/946)): behind
  the widget's Control option, only ids the agent read itself, read only while shown; builds on the soundboard
  ([#930](https://github.com/ersinkoc/phonebox/pull/930)).
- **All apps on Windows, favourites and a screen to open on** ([#947](https://github.com/ersinkoc/phonebox/issues/947)):
  three pull requests: All apps on Windows (opened by the agent's own id), a star that edits the widget's `pinned`
  list, then a per-widget option to move the started app's window to a chosen screen.

- **Phone notifications on the panel** ([#1011](https://github.com/ersinkoc/phonebox/issues/1011)): the phone's own
  notifications in the panel's Notifications widget on the same phone, for any computer. Off by default, its own switch
  apart from the Mac bridge, only the apps on the existing allow list ("All apps" doesn't widen it), never sent to the
  agent or logged, kept only in the widget's existing list of 30 with its Clear button. A browser test and strings in
  all 24 languages.
- **Next alarm widget** ([#1003](https://github.com/ersinkoc/phonebox/issues/1003)): the phone's next alarm
  (`AlarmManager.nextAlarmClock`: usually the Clock app's, but any app can set one) with day and an optional countdown, a tap opens the Clock app's alarms, a **+** its
  new-alarm screen. Phone app only ("Only in the phone app" elsewhere), re-read every 15 s and when the panel shows
  again; the alarm never leaves the phone. The one new permission is the normal `SET_ALARM`.
- **Page change animations** ([#1044](https://github.com/ersinkoc/phonebox/issues/1044)): Slide (today's behaviour,
  the default), Fade or Zoom for page changes no finger drags (dots, overview, keys, rules, idle return,
  `/api/goto`), off with `prefers-reduced-motion`; built on #1029, so an animated change never counts as a touch. The
  swipe dimming waits for a follow-up.
- **An author guide for add-ons** ([#1057](https://github.com/ersinkoc/phonebox/issues/1057)): `docs/ADDONS.md` on
  what an add-on can use today (push API, Pushed value and Custom HTML widgets, `PUT /api/settings`, MQTT), one checked
  example, and what a README listing needs (license, platforms, what leaves the PC, settings it changes, removal
  steps). A list of add-ons inside Settings waits for the plugin work in #40.
- **OpenCode Go plan quota** ([#1066](https://github.com/ersinkoc/phonebox/issues/1066)): a card with the paid Go plan's
  5-hour, weekly and monthly windows from OpenCode's usage endpoint, on the Grok card's rails: off by default, asked
  only while shown (at most every 5 minutes), the key read only from `OPENCODE_API_KEY`, `opencode.json` or `auth.json`
  (no SQLite), never logged or sent to the phone. Zen, a balance with no limit, stays out.

## Open for a contributor

Agreed in principle, not being built in-house. Say so on the issue before starting.

- **Kodi in Now playing** ([#1278](https://github.com/ersinkoc/phonebox/issues/1278)): Kodi's JSON-RPC API as a Now
  playing source, since Kodi on Windows doesn't publish to the system media session. Off by default; address, port,
  optional username and a write-only password in Settings; local addresses only; read-only, polled only while a media
  widget is on screen; a PRIVACY row and tests against recorded answers.
- **Home Assistant voice commands, tap to talk** ([#1271](https://github.com/ersinkoc/phonebox/issues/1271)): a
  widget button that recognizes speech on the phone (Dictation's code) and has the agent send the text to Home
  Assistant's conversation API with its own token; HA's reply on the card, spoken only if a widget option says so. No
  wake word or audio streaming in this step.
- **qBittorrent widget** ([#1243](https://github.com/ersinkoc/phonebox/issues/1243)): speeds, counts and a short
  torrent list through the Web API, read only while shown; pause and resume behind a switch, remove with a second tap
  and never deleting files unless that is switched on too. Address, user and password stay on the computer.
- **Tap the finished toast to bring the session's window forward** ([#1164](https://github.com/ersinkoc/phonebox/issues/1164)):
  tapping "Session finished" brings the window that holds that session to the front on the computer: the VS Code
  window for an extension session, the terminal for a CLI session, falling back to the editor or terminal app when
  the exact window cannot be found. Needs a window lookup per OS (Windows, macOS, Linux); the panel sends only the
  session id, and the agent picks the window. (How long the toast stays shipped separately.)
- **Open a YouTube video on the phone** ([#1130](https://github.com/ersinkoc/phonebox/issues/1130)): a bridge call
  `openYouTubeVideo(key, videoId)` in the Android app on the pattern of #825: an 11-character id checked against a
  fixed pattern, the address built by the app, `ACTION_VIEW` only on a tap; plain text in desktop panels, the
  editor preview and iOS.
- **The PC's screen in the Camera widget** ([#1131](https://github.com/ersinkoc/phonebox/issues/1131)): a camera
  source that captures this computer's desktop (Windows, ffmpeg `gdigrab`, no RTSP server or network) through the
  existing camera path, kept alive by `CameraFeeds`. Off by default behind its own switch, a visible sign on the
  panel while the screen is shown, not over Wi-Fi unless that is allowed separately, and a PRIVACY row: everything
  on the screen reaches the phone.
- **Claude quota card when the sign-in has ended** ([#1121](https://github.com/ersinkoc/phonebox/issues/1121)):
  past the sign-in's own end (`loginExpiresAt`), the card says to sign in to Claude Code again instead of waiting
  for Claude Code to run, and a tap on the card reads the usage again without waiting for the next poll. PhoneBox
  still never renews the token, nor asks Claude Code to.
- **Media remote follow-ups** ([#1086](https://github.com/ersinkoc/phonebox/issues/1086)): after the source picker
  (#1043), each judged on its own: application icons resolved once in the background and sent by reference, artwork
  of the chosen session (opt-in where Windows thumbnail providers go online), a position display and seeking with
  capability checks, and hiding the title while the controls keep their names.
- **Audio devices card** ([#1037](https://github.com/ersinkoc/phonebox/issues/1037)): one panel-only widget with an
  Output and a Microphone section from the devices the agent already reports, reusing the rows and the default-device
  switching of the existing audio widgets (switching stays Windows-only), with their existing options. The separate
  widgets stay. A browser test and strings in all 24 languages.

- **TSX symbols in Stocks** ([#1061](https://github.com/ersinkoc/phonebox/issues/1061)): Tencent's feed has no
  Toronto quotes, so a second, keyless source whose terms allow this use, asked only for `tsx:` symbols on the
  watchlist, with the same 15 s cache and limits, a PRIVACY.md row, and parsing tests from a saved response.

- **CPU details** ([#1013](https://github.com/ersinkoc/phonebox/issues/1013)): a widget like GPU details for the
  processor: load and per-core load, temperature, package power and the current clock, from the readers PhoneBox
  already has (LibreHardwareMonitor on Windows, RAPL and sysfs on Linux, what macOS gives without root). Voltage only
  where LibreHardwareMonitor reports it; a missing value is left out, not shown as 0. Read only while the widget is
  shown, with tests for each reader and strings in all 24 languages.

- **A larger pixel shift for OLED** ([#986](https://github.com/ersinkoc/phonebox/issues/986)): a "Pixel shift distance"
  of 2 px (default), 4 px or 8 px, the same 2-minute loop scaled to it, never past the page margins; the LCD option of
  #642 uses the same distance. A browser test and strings in all 24 languages.

- **Pages with the mouse wheel** ([#966](https://github.com/ersinkoc/phonebox/issues/966)): a wheel step over the panel
  turns one page like the arrow keys (one per gesture, about 300 ms of quiet before the next); never over a widget that
  scrolls or uses the wheel itself, not even at the end of its scroll. Panel only, with a browser test.
- **Website status** ([#979](https://github.com/ersinkoc/phonebox/issues/979)): HTTP checks of URLs set on the computer
  (names and results to the phone, never the URLs), only while a widget or rule uses them, at least 30 s apart,
  certificates validated (a pinned fingerprint for self-signed sites), and a "website is down" rule condition. Uptime
  Kuma users can use its webhook into `/api/push` instead.
- **Task board: Trello cards** ([#980](https://github.com/ersinkoc/phonebox/issues/980)): a read-only widget of the cards
  assigned to me by due date, with the key and token kept on the computer, read only while shown or used by a rule;
  titles, dates, labels and board/list names only. Opening a card on the PC is an option (by id); there's also an
  "overdue / due today" rule condition. Jira or Linear only as separate issues.
- **Mail: unread counts** ([#981](https://github.com/ersinkoc/phonebox/issues/981)): IMAP accounts set on the computer
  (password write-only, TLS validated), folders opened read-only and nothing marked read, counts only; then latest
  senders and subjects behind a widget option, off by default and never logged; an "unread mail from…" rule matched on
  the computer. Read only while shown or used by a rule. OAuth providers later, if asked.
- **Rules: a calendar event starts in N minutes** ([#982](https://github.com/ersinkoc/phonebox/issues/982)): a condition
  next to "a calendar event is on", from N minutes before an event (optionally matched by title) until it starts,
  all-day events excluded; with `notify`, a meeting reminder from the calendars already set up. No `/api/remind`: a
  scheduler calling `/api/notify` covers one-off reminders.

- **Claude Code subagents in AI sessions** ([#928](https://github.com/ersinkoc/phonebox/issues/928)): under their
  session, from the subagent transcripts Claude Code writes next to it: type, elapsed time and state (running, just
  finished, or unknown after a long time); the task description only while session titles are shown. A widget option.
- **The audio spectrum for Custom HTML widgets** ([#917](https://github.com/ersinkoc/phonebox/issues/917)): band levels
  only, about 15 a second, through `window.phonebox`, for a widget with "Receive the audio spectrum" on (off by
  default); it counts toward the capture like Spectrum bars, only while on screen.
- **Discord bar: reach the buttons a small bar hides** ([#890](https://github.com/ersinkoc/phonebox/issues/890)): a
  narrow current-channel bar drops Deafen, then Chat and Screen, to keep Mute and Leave; a `⋯` button in their place
  that shows the hidden ones.
- **Rates for currencies the ECB does not publish** ([#767](https://github.com/ersinkoc/phonebox/issues/767)): the
  Exchange rates widget uses Frankfurter (ECB reference rates), which has had no ruble since March 2022. A second,
  optional source, such as the Central Bank of Russia's daily rates, behind its own switch (off by default) and with
  a PRIVACY.md row.
- **Typing from the phone's keyboard**: a text field and a row of keys (Enter, Backspace, Esc, Tab, arrows, optionally
  Ctrl / Alt / Shift) on the Dictation widget, behind its **Type the text on the computer** switch and through
  `/api/dictate`; nothing logged or stored ([#320](https://github.com/ersinkoc/phonebox/issues/320)).
- **Android screen saver (DreamService)** ([#287](https://github.com/ersinkoc/phonebox/issues/287)): show the panel as
  the phone's screen saver while it charges or docks, with the lock screen left in place. With Keep awake on, the
  agent turns the phone's screen saver off over adb, so that has to follow the new setting.
- **Headless Linux server and container image** ([#281](https://github.com/ersinkoc/phonebox/issues/281)): a documented
  way to run the Linux agent without a desktop session, an address to advertise for Wi-Fi pairing from behind
  container networking (also for a LAN outside the private address ranges, which the agent does not offer by itself:
  [#614](https://github.com/ersinkoc/phonebox/issues/614)), and persistent data. Remote access to the settings page needs its own sign-in first; until
  then an SSH tunnel to the loopback port is the safe way.
- **Pushed values without refetching the whole list** ([#329](https://github.com/ersinkoc/phonebox/issues/329)): the
  change event carries the key and its new value, and the phone fetches all of `/api/push` again only when it missed a
  version. A value pushed every second, such as a game's FPS, then costs one small event instead of the full list.

- **Synced lyrics** ([#339](https://github.com/ersinkoc/phonebox/issues/339)): a widget next to Now playing that shows
  the timed lyric of the current track and follows the playback position. The agent looks the track up on LRCLIB
  (title, artist, album, duration) only when the user turns the lookup on and only while such a widget is on an enabled
  page; results stay in memory, and the phone never contacts LRCLIB.
- **Several Codex profiles** ([#633](https://github.com/ersinkoc/phonebox/issues/633)): like the Claude Code
  accounts in #538, an opt-in list of extra Codex homes (`{ label, dir }`, each a `CODEX_HOME`), each with its own
  quota card as `codex@<label>`, sessions marked with their profile, and the live quota lookup run with that profile's
  `CODEX_HOME`. Paths and tokens stay on the computer, with no fallback to another profile.
- **Synced lyrics from files on the computer** ([#669](https://github.com/ersinkoc/phonebox/issues/669)): `.lrc`
  files from a folder chosen in Settings on the computer, matched by artist and title, as a source before or instead
  of LRCLIB in the Synced lyrics widget. Off until a folder is set; the agent reads only `.lrc` files inside that
  folder (no path patterns from the phone), and the folder's path never goes to the phone.
- **Another agent port than 8765** ([#682](https://github.com/ersinkoc/phonebox/issues/682)): one saved port the
  installed agent reads at startup (`--port` stays the development option). Setup offers a free port only when 8765
  is taken, or takes `-Port` / `--port` for scripted installs, and keeps it on update. Changing it later updates the
  autostart entry and the Claude Code and Cursor hooks, and warns that the Spotify redirect URI changes too. The
  phones are unaffected: USB maps the phone's 8765 to the agent, and Wi-Fi has its own port.
- **A larger device switcher** ([#340](https://github.com/ersinkoc/phonebox/issues/340)): bigger touch targets for the
  computers in the all-pages overview, each with an icon (emoji or uploaded picture) and a colour set per computer.
- **macOS: Now playing without a helper start per reading** ([#695](https://github.com/ersinkoc/phonebox/issues/695)):
  read Now Playing from one long-running helper that reports changes (or in-process) instead of starting
  `nowplaying-cli` every few seconds. Each start adds to WindowServer's Mach ports, which macOS does not give back, until the user is logged
  out after days.
- **Say why the agent can't start when its port is taken** ([#710](https://github.com/ersinkoc/phonebox/issues/710)):
  before the host starts, check the local port the agent is about to listen on (8765, or `--port`) the way
  `Lan.PortProblem` checks the Wi-Fi port. When it is taken,
  log one `crit` line naming the port and, where it can be found, the program holding it, and show it (Windows: a
  message box in the tray's language, macOS/Linux: stderr and a notification) instead of exiting silently; the
  background services' cancellations during that shutdown stay out of the log.

## Waiting on someone else

- **A browser as a panel client** ([#1242](https://github.com/ersinkoc/phonebox/issues/1242)): a Steam Deck, laptop
  or tablet browser against a real agent. Needs a design first: today the app's proxy pins the agent's certificate and
  holds the paired key out of the page's reach, and a browser has neither (a pairing step, short-lived per-browser
  credentials, certificates on LAN or Tailscale addresses, revocation).
- **Windows notifications on the phone** ([#975](https://github.com/ersinkoc/phonebox/issues/975)): the reverse of the
  phone bridge. Toasts from apps on an allow-list (empty by default, off by default) go to the paired phones like
  `/api/notify`, in memory only, never logged and not stored on the phone. Windows grants the notification listener to
  packaged apps, so this likely needs the agent signed (#56) and a package with external location; a prototype comes
  first.

- **Signed Windows agent** ([#56](https://github.com/ersinkoc/phonebox/issues/56),
  [#69](https://github.com/ersinkoc/phonebox/issues/69)): SignPath Foundation approved the project and the release
  pipeline already signs `PhoneBoxAgent.exe`. The release certificate, which SignPath Foundation issues in its own
  name, is still pending on their side. The first release after it is issued ships a signed agent.
- **Approving Antigravity tool permissions from the phone**
  ([#215](https://github.com/ersinkoc/phonebox/issues/215)): needs a documented Antigravity hook that waits for an
  answer, like the one Claude Code has. A permission gate built on undocumented internals could approve the wrong
  thing after an Antigravity update.

## Waiting on a report

- **The phone app stops after hours without the agent** ([#1035](https://github.com/ersinkoc/phonebox/issues/1035)):
  Android killed it for too many open file descriptors. The panel now asks an unreachable agent less often, and it logs
  its open descriptors by kind as the count climbs, and the last count after a restart. That log line tells which
  kind leaks.

- **Claude quota on an Enterprise plan** ([#1028](https://github.com/ersinkoc/phonebox/issues/1028)): Anthropic's
  usage reply for an Enterprise sign-in has neither the `limits` list nor `five_hour` / `seven_day`, so the card says
  the reply isn't recognized. The reply's key names and value types (no values) decide whether there are limits to
  show or the card should say that the plan reports none.

- **Where Claude Code 2.1.x keeps a claude.ai sign-in on macOS** ([#994](https://github.com/ersinkoc/phonebox/issues/994)):
  the plain Keychain item had no `claudeAiOauth` (the card now says so instead of disappearing). Its top-level key
  names, the `Claude Code-credentials…` service names, `CLAUDE_CONFIG_DIR` / `CLAUDE_SECURESTORAGE_CONFIG_DIR`, and
  whether Claude Desktop's Code tab runs tell whether it is a suffixed item (then a Keychain read for the matching
  folder under Other accounts, with a PRIVACY.md change) or Desktop's rewrite (nothing for PhoneBox to read).

- **Screen blackouts with an NVIDIA card while the agent runs** ([#902](https://github.com/ersinkoc/phonebox/issues/902),
  [#924](https://github.com/ersinkoc/phonebox/issues/924), after [#716](https://github.com/ersinkoc/phonebox/issues/716)): rarer with nvidia-smi off, gone with the agent closed.
  Left are the GPU readings through Windows (`D3DKMT` and the GPU counters, every 2 s, even with LibreHardwareMonitor)
  and monitor brightness over DDC/CI (at most every 30 s, whenever the controls' state is asked for: any Control
  Deck widget on screen, such as a volume or mixer, or the settings page). Whether such a widget is on a page, and
  whether Task Manager's GPU tab left open does the same, tell which needs a switch.
- **Windows CPU usage lower than Task Manager** ([#891](https://github.com/ersinkoc/phonebox/issues/891)): the agent
  measures CPU time (like Resource Monitor), Task Manager shows "% Processor Utility", which is scaled by the clock
  speed; that explains about 1.3x on a boosting Ryzen, not the 2x total and 8x per process reported. The two
  counters and Resource Monitor's figures while the game runs are needed to tell which.
- **Razer BlackShark V2 Pro missing from Device batteries after 0.9.24**
  ([#326](https://github.com/ersinkoc/phonebox/issues/326)): dongle or Bluetooth, Synapse, and what Windows reports are
  needed to tell whether the new filter for disconnected Bluetooth devices hides it.
- **Intel GPU load on Linux** ([#224](https://github.com/ersinkoc/phonebox/issues/224)): in 0.9.20, to be confirmed
  on real hardware.
- **Claude Code prompts not reaching the phone** ([#497](https://github.com/ersinkoc/phonebox/issues/497)): the hook
  gets an empty answer in a few milliseconds while the panel looks connected. Since 0.9.30 `agent.log` says why a
  prompt was left to the computer; that line, the `live stream opened (…)` lines, and whether two `PhoneBoxAgent.exe`
  run (a sandboxed copy has its own instance lock) are needed.
- **Home Assistant tiles not vibrating on one phone** ([#464](https://github.com/ersinkoc/phonebox/issues/464)): the
  panel calls the same 14 ms haptic for every widget, and `dumpsys vibrator` showed no vibration from the app at all,
  so whether the phone drops short vibrations needs `adb shell dumpsys vibrator` right after a shortcut tap and an HA
  tap, and MIUI's touch-vibration setting.
- **Spotify queue: a tapped track still replaces what is playing in 0.9.31**
  ([#668](https://github.com/ersinkoc/phonebox/issues/668)): since 0.9.30 a tapped track starts inside the playing
  playlist or album, but the Web API takes a starting track only there, so Liked Songs, an artist, a radio or mix and
  hand-queued tracks still play it on its own. Where the music was playing from, and `agent.log` right after a tap,
  are needed.

## How to help

Comment on the linked issue (a closed issue can be reopened) or open a draft pull request. For a larger feature,
please say so before building it, so two people don't build the same thing. See [CONTRIBUTING.md](../CONTRIBUTING.md).
