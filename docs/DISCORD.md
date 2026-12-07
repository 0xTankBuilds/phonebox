# Discord widget

The **Discord** widget shows your current voice channel and its members, your servers and their voice channels, and
Discord notifications. With **control** turned on it also mutes, deafens, leaves and joins.

PhoneBox talks to the Discord desktop app running on the same computer, through Discord's local connection. Nothing
goes through a PhoneBox server, and the phone never contacts Discord. Discord has no shared PhoneBox login, so you
create a small Discord application of your own once (about five minutes, free).

Requirements: the Discord **desktop app** (not the browser version) running and signed in on the computer that runs the
PhoneBox agent. Windows, macOS and Linux work through Discord's local socket; the setup below was tested on Windows. On
Linux a Flatpak or Snap Discord (and Vesktop's Flatpak) is found too: its socket lives in the sandbox's runtime folder.

## 1. Create a Discord application

1. Open the [Discord Developer Portal](https://discord.com/developers/applications) and sign in.
2. Click **New Application**, name it (for example `PhoneBox`), accept the terms and click **Create**.
3. In the left menu open **OAuth2**.
4. Under **Redirects** click **Add Redirect**, enter exactly `http://127.0.0.1` and click **Save Changes**. If the
   application has other redirects, `http://127.0.0.1` must be the first one: Discord's desktop app uses the first
   redirect for the login.
5. On the same page copy the **Client ID**. Click **Reset Secret** to show the **Client Secret** and copy it too.
   Discord shows the secret only once; if you lose it, reset it again.

## 2. Enter it in PhoneBox

1. Open the PhoneBox settings page, choose **General** and find the **Discord** card.
2. Turn on **Connect to the Discord app on this PC**.
3. Paste the **Client ID** and **Client secret**, then save.
4. Discord shows an approval window ("PhoneBox wants to access your Discord"). Click **Authorize**. This happens
   once; the login is kept in `discord-token.json` next to your settings and renewed automatically.

If Discord refuses the login, open your application in the Developer Portal, go to **App Testers** and add your own
Discord account (an application can be used by its owner and testers without verification).

## 3. Add the widget

Add a **Discord** widget to a page in the editor. Options:

| Option | Meaning |
|---|---|
| Channels | Show your servers as tiles; tap one to see and join its voice channels |
| Notifications | Show recent Discord notifications. PhoneBox only asks Discord for them, and only sends them to the phone, while a Discord widget with this option on or a **Discord ping ticker** (`discord-pings`) is on an enabled page; remove the ping ticker (or disable its page) and turn **Notifications** off on any Discord widget to stop the subscription |
| Control | Allow mute, deafen, switching between voice activity and push to talk, leave and join from the phone. **Off by default** |
| Layout | **Servers and their channels in a list** (the default) or **Side by side**, made for a tablet or a large widget |

### Side by side

The **Side by side** layout (`layout: focus`) puts on the left a server switcher with the servers you used lately, the
voice channel you are in with who is there (the speaking ring as in the list), and round call buttons: mic, sound,
leave, plus **Screen** and **Chat** when screen share and the chat are on. On the right, tabs: the chosen server's voice
channels as big keys (the one you are in first), the soundboard while you are in a voice channel (see
[Soundboard](#soundboard)), the chat and the screen share. Recent notifications show under the
channels, and the push-to-talk warning under the members, as in the list. Outside a voice channel the left side offers
**Back to** the channel you were in last. The phone keeps only ids for this, in the panel's local storage: the last
channel's (`dc-last`) and the servers used lately (`dc-recent`, for the switcher); names always come from Discord. A narrow widget drops the button labels,
and a phone-sized one stacks the two sides. The chosen server's channel keys show how many people are in them (see
[below](#favourites-and-who-is-in-a-voice-channel)); favourites, the names of who is in each channel and the input mode
button stay in the list layout.

With both the widget's **Control** option and `discord.allowControl` (below) off, the widget only displays state. Joining
works only for voice channels the agent already listed.

The input mode button (🗣️ voice activity, ✋ push to talk) switches Discord's **Input Mode** and keeps your push-to-talk
key, release delay and sensitivity as they are. When push to talk is on but no key is set in Discord, nobody can hear
you; the widget then shows a warning, and one more tap switches back to voice activity. It uses the voice permission
PhoneBox already asks for, so no new approval in Discord is needed.

### Soundboard

In the **Side by side** layout, while you are in a voice channel, a **Soundboard** tab lists the sounds Discord lets
you play there: Discord's own sounds first, then each server's, the server you are in before the others, each as a key
with its emoji and name. A tap plays the sound in your voice channel, as Discord's soundboard button does.

- It uses Discord's `GET_SOUNDBOARD_SOUNDS` and `PLAY_SOUNDBOARD_SOUND` over the same local connection, covered by
  the permissions PhoneBox already has (`rpc`, `rpc.voice.write`): **Discord asks for no new approval**.
- The agent asks Discord for the list only while the tab is on screen and you are in a voice channel, and reuses it for
  30 seconds. The phone gets each sound's id, name, Unicode emoji and server, nothing else (not who made it, not
  the sound itself), at most 300 sounds.
- Playing needs the same **Control** as mute and deafen: the Discord widget's own, or `discord.allowControl`. The
  current-channel bar's Control is not enough. Without it the keys show but don't play.
- Unlike the other actions, the soundboard always needs a Discord widget on an enabled page, also with
  `discord.allowControl` on: the list is read only for the tab, and a sound plays only from that list.
- The phone sends a sound's id and server; the agent plays only a sound from the list it read itself, for the server
  it came from, and refuses anything else.
- Discord's own limits stay: its cooldown between sounds, Nitro for a sound from another server, a channel where you
  may not use the soundboard. When Discord refuses, the phone shows Discord's own words. If a Discord update no longer
  knows these commands, the tab says the soundboard is not available, and the rest of the widget works as before.

### The current-channel bar

The **Discord current channel** widget (`discord-bar`) is the voice channel you are in as a bar for any page: the
channel, who is there and mic / sound / leave. Wide it shows names and labelled buttons; narrower, round buttons and
stacked avatars; with less room it drops sound, then chat, then screen. With screen share and the chat on, **Screen**
and **Chat** open those views of a Discord widget on the first page that has one; while you share, **Screen** turns
into **Stop sharing**.

**Outside a voice channel it hides itself**, and the widgets right below it (or right above it) take its rows until
you join again; turn **Hide outside a voice channel** off to keep it showing. After you leave, or while Discord
reconnects, it waits three seconds before hiding, so the page doesn't jump for a blip. It doesn't hide in the settings'
live preview, nor as a Smart Stack card (a stack has no rows to give away).

Its own **Control** option (off by default) allows **mute, deafen and leave**, and stopping a screen share, nothing
else: joining, the input mode, starting a share, the app list and the chat stay with the Discord widget's own
**Control** (**Open in Discord** is also allowed by a **Discord quick view** widget's own **Control**).

### Quick view and ping ticker

- **Discord quick view** (`discord-chat`) is a read-only glance view that follows the chat chosen in the **Discord**
  widget (or your active voice channel / DM or group call when no text channel is chosen; needs **Show Discord chat**
  on in **Settings › General › Discord**). While its page is on screen it polls every 5 seconds without marking the
  channel seen on the agent (so the 💬 dot on the Discord widget and bar still lights for new messages), dims read
  messages locally per widget (persisted in panel storage), and offers an optional **Allow opening the channel in
  Discord from the phone** toggle (off by default; allows **Open in Discord** only, never voice or screen-share
  actions).
- **Discord ping ticker** (`discord-pings`) is a compact bar that cycles through recent Discord DMs and mentions from
  Discord's local notifications (pings older than 4 hours are dropped), with next and clear controls (the clear
  timestamp is saved per widget in panel storage). Message text is hidden by default — only the author and channel are
  shown unless **Show message text** is turned on. An optional **Hide when there are no recent pings** toggle hides the
  bar after a 3-second grace period so adjacent widgets can take its row when quiet.

### Controlling Discord without the widget

Shortcuts, scripts and custom widgets can use the same actions as the widget's buttons:
`POST /api/discord/mute`, `/deafen`, `/inputmode`, `/leave` and `/join?channel=<id>` (an id from `GET /api/discord`), and
`POST /api/discord/sound?id=<id>&guild=<server id>` (a sound from `GET /api/discord/sounds`, read while you are in a voice
channel, and only while a Discord widget is on an enabled page, even with `discord.allowControl`; no `guild` for
Discord's own sounds). By
default they work only while a Discord widget with **Control** on is on an enabled page. A current-channel bar with its
own **Control** on allows `mute`, `deafen` and `leave` only (not `inputmode` or `join`). To use them all without a
widget, turn on **Let shortcuts and custom widgets control Discord** in **Settings › General › Discord**
(`discord.allowControl`, off by default).

Who can reach these actions:

| From | How |
|---|---|
| Programs on this computer | `http://127.0.0.1:8765/api/discord/...` (the agent listens on the loopback address only) |
| The paired phone over USB | through the app's `adb reverse` tunnel, like the rest of the panel |
| The paired phone over Wi-Fi | `/api/discord` is on the Wi-Fi allow-list (`Lan.cs`), over TLS pinned to the paired certificate, with the paired key |

The switch doesn't add a path or a new way in: it only stops requiring the widget, and any of the callers above can then
act, not only the widget. With it off, the actions need a Discord widget with **Control** on, or a current-channel bar
with its own **Control** on for `mute`, `deafen` and `leave`.

### Favourites and who is in a voice channel

Tap **★ Favourites** above the servers, star the servers you use (☆ next to a server) and, inside a big server, the
voice channels you want (☆ next to a channel), then **Done**. From then on the widget shows only those servers, and a
server with starred channels shows only those channels (plus the one you are in). With no favourites, every server
shows as before. The favourites are saved in the widget's settings on the computer, so each Discord widget has its own.

The agent also reads **who is in the voice channels** of the servers you have open, and of your favourites. It reads at
most 20 channels every 10 seconds, in this order:

1. The channels of the servers unfolded in the list, or of the server chosen in **Side by side**. These go first. A big
   server is read in turns, the channels asked for longest ago first: with 60 voice channels each one is read every
   30 seconds. A channel Discord does not answer waits its turn like the others, so it cannot hold up the rest.
2. The starred channels, then the channels of favourite servers without a starred one, in what is left of the 20.

For a favourite, the names show under the channel (in **Side by side**, how many are in it). For a channel of a server
that is only open on screen, the agent sends the phone **only how many are in it** (👥 2), never names or avatars. The
server shows how many people are in voice **in the channels that were read**, which may not be all of them. A read more
than a minute old is dropped, and none of it is written to disk.

While a server is open on screen the phone sends the agent only its id (`POST /api/discord/watch`), again every 10
seconds. The agent keeps only Discord ids it listed itself, each once and at most 10 servers, only while a Discord widget
that shows channels is on an enabled page, and stops reading a server 30 seconds after the phone last sent it (you
folded it, chose another, or the widget went off screen). Watched servers share the 20 reads every 10 seconds with the
favourites, so Discord is asked no more often than before. This only changes which channels are read, never anything in Discord, so it needs no
**Control** option. Other channels are not asked, and none are while the widget's **Channels** option is off.

The phone only sends the id of a server or channel the agent itself listed, and the agent changes nothing but that
widget's two favourite lists (`favGuilds`, `favChannels`).

## Screen share

**Settings › General › Discord › Start and stop Discord screen shares from the phone** (off by default) adds a 🖥️
button to the widget. Starting a share and the list of apps need the **Control** option of a Discord widget on an
enabled page (`discord.allowControl` is not enough). Stopping a share is also allowed by a current-channel bar with its
own **Control** on, which learns only *whether* you share, never the apps or the name. While you are in a voice channel:

- **Choose on PC** asks Discord to share: it shows its own picker on the computer (screens and windows), or goes live
  with the game it detects. Discord draws the picker inside its own window, so on Windows the agent then brings the
  running Discord (stable, PTB or Canary) to the front; from the tray it starts that build's own
  `%LOCALAPPDATA%\<build>\Update.exe --processStart`, which shows the running one.
- The list below it holds the apps that have a window on this computer, **by name only** (no window titles), read only
  while the share view is open on the phone. Tapping one asks Discord to share that app. Discord shares directly only
  what it can (the games it detects); PhoneBox doesn't look games up anywhere, it watches whether the share starts and
  otherwise tells you to use **Choose on PC**. Windows only; on Linux and macOS the list is empty.
- **Stop sharing** ends the share. Discord uses one command to start and stop, so PhoneBox sends it only after Discord
  has reported whether you are sharing (it does so right after PhoneBox connects), and waits a moment before sending
  it: a share just ended on the computer is reported a little later, and the command would then start one.
- Turning it on asks Discord for `rpc.screenshare.read` and `rpc.screenshare.write`, so **Discord asks you to approve
  PhoneBox again** (the widget waits for your answer; an approval that isn't answered times out after two minutes). If you decline,
  PhoneBox goes on with the permissions it had, or asks for the base ones when it had none, and only screen share stays
  off. You are asked again when you turn the setting off and on, and once after the agent restarts; to stop being
  asked, turn the setting off.
- The commands and the permissions are not in Discord's public documentation, so a Discord update can change them. When
  Discord refuses them, only screen share is off.

## Chat (read-only)

**Settings › General › Discord › Show Discord chat** (off by default) adds a 💬 button to the widget and enables
**Discord quick view** (`discord-chat`). It shows the
text chat of the voice channel you are in, or a text channel you pick from your servers in the Discord widget, and a
red dot when a channel you opened on the phone has a message from someone else you haven't seen. The phone cannot
write: **Open in Discord** (needs the **Control** option of a Discord or Discord quick view widget on an enabled page;
`discord.allowControl` is not enough) only shows that channel in the Discord app on the computer.

- Turning it on asks Discord for one more permission, `messages.read`, so **Discord asks you to approve PhoneBox again**
  (the widget waits for your answer; an approval that isn't answered times out after two minutes). If you decline,
  PhoneBox goes on with the permissions it had, or asks for the base ones when it had none, and only the chat stays off.
  To be asked again, turn the setting off and on.
- In the **Discord** widget, the agent reads a channel only while the chat tab is open on the phone (the last 30
  messages), and follows new messages for at most 25 channels you opened. Listing the channels to pick from reads no
  messages. While a **Discord quick view** widget is on screen, it polls the active chat (the channel chosen in the
  Discord widget, or your active voice channel / DM or group call) every 5 seconds without opening the chat tab. That
  subscribes the agent to the channel's messages, and the subscription stays when the quick view leaves the screen: it
  ends when another of the 25 followed channels replaces it, the chat is turned off or the connection to Discord ends,
  and until then up to 30 of the channel's messages are kept. Message text is kept in memory only: never written
  to a file or the log, and dropped when the connection to Discord ends or the setting is turned off, when Discord is
  also told to stop sending it.
- The chat answers only while a Discord or Discord quick view widget is on an enabled page.

## What is requested

The login asks for these Discord permissions, all of them on your own account and only through the local app:
`rpc`, `rpc.voice.read`, `rpc.voice.write` and `rpc.notifications.read`, plus `rpc.screenshare.read` and
`rpc.screenshare.write` only while screen share is on, and `messages.read` only while the chat is on. Changing the
requested permissions makes Discord ask you to approve PhoneBox again. The client secret stays on the computer and is
never sent to the phone. See the Discord row in [PRIVACY.md](../PRIVACY.md) for the connections involved.

## Troubleshooting

| Problem | What to try |
|---|---|
| Widget says Discord is not connected | Start the Discord desktop app, then wait a few seconds; the agent retries on its own |
| "Invalid redirect" or similar login error | The redirect must be exactly `http://127.0.0.1` (no trailing slash, no port), and the first one in the list. Then turn **Connect to the Discord app** off and click **Save**, wait a few seconds, then turn it on and click **Save** again so PhoneBox asks again |
| Login refused with `Missing "redirect_uri"` | The application has no saved redirect. Add `http://127.0.0.1` under **OAuth2 › Redirects**, click **Save Changes**. Then, in PhoneBox, turn **Connect to the Discord app** off and click **Save**, wait a few seconds, then turn it on and click **Save** again |
| Discord refuses the login | Add your account under **App Testers** in the Developer Portal |
| Login keeps failing after changing the secret | Paste the new secret in Settings; delete `discord-token.json` next to `config.json` to force a fresh login |
| Only some servers appear | PhoneBox reads the voice channels of 20 servers at a time, so with many servers the list fills up over the first seconds after connecting; after that each server is read again about once a minute, at most 20 every 10 seconds. Servers without a voice channel you can see are not listed. The server list comes from the Discord app, which sometimes reports only the servers it has loaded: wait a little or restart Discord |
| The login is not asked again after Cancel, a timeout or a wrong secret | On purpose: PhoneBox stops instead of showing a new prompt every few seconds. Change the client ID or secret and click **Save**, or turn **Connect to the Discord app** off and click **Save**, wait a few seconds, then turn it on and click **Save** again |
| Buttons do nothing | Turn on **Control** in the widget's options |
