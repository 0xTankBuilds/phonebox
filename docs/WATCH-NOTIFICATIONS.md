# Watch-style notifications

A full-screen page that shows a notification the way a smartwatch does: the sending app's icon large in the middle,
the app's name, the title and one line of text. A tap shows the whole text; untouched, it closes by itself after
6 seconds and the panel goes back to the home page. It is a [Custom HTML](GUIDE.md#widgets) widget fed by a
[pushed value](GUIDE.md#webhooks), so it needs no change to the agent or the app.

## Set it up

1. In the settings, open **Pages**, click **Import** and choose [watch-notification-page.json](watch-notification-page.json).
   PhoneBox asks whether to keep the Custom HTML: choose OK. Save.
2. Note the new page's id (or its number) in **Pages**; the examples below call it `watch`.

## Send a notification

Push the notification, then switch to the page. Add `/api/notify` with `wake` if the phone should light up and
vibrate too (`"seconds": 1` keeps its toast short, since the page already shows the text):

```sh
curl -X POST http://127.0.0.1:8765/api/push/watch-notify -H "Content-Type: application/json" \
     -d '{"value":"Build finished","title":"CI","sub":"All tests passed on main","img":"https://example.org/ci.png"}'
curl -X POST "http://127.0.0.1:8765/api/goto/watch?countdown=0"
curl -X POST http://127.0.0.1:8765/api/notify -H "Content-Type: application/json" \
     -d '{"title":"CI","text":"Build finished","wake":true,"seconds":1}'   # optional
```

| Field | Shown as |
|---|---|
| `value` | The title, large. |
| `title` | The app's name, under the icon. |
| `sub` | One line of text; the whole text after a tap. |
| `img` | The icon: an `https:` address or a `data:image/…` URI (plain `http:` is ignored). Without it, a bell. |
| `locked` | `true` shows the notification without opening it: a tap only says *Unlock your computer first* and the page does not change, and `sub` is never shown. Still send no title or text with it, only a generic line such as `"value":"New notification"`, so nothing private reaches the phone. |

Settings at the top of the page's script: `KEY` (the pushed value's key), `HOME` (the page to go back to),
`SHOW_MS` (6 s), `FULL_MS` (how long the whole text stays after a tap, 20 s) and `LOCKED_TEXT`.

## Good to know

- Page switches wait while the panel is in use (*Touch grace* in **Settings › Display › Page switching**), so a
  notification that arrives right after a touch opens a little later. One older than a minute is skipped and the page
  goes straight back home.
- The countdown runs only while the page is on screen: a notification pushed while another page is showing waits
  for its page, and leaving the page stops the countdown. If it waits longer than a minute, the page goes straight
  back home when it opens.
- Swiping to the page by hand shows a notification that has not been shown yet (one still waiting for its page, or
  one replayed after the panel reloads) if it is less than a minute old. A notification that has already closed is not
  shown again, even within that minute: the page shows *No recent notifications*, and a tap there goes home.
- The page builds its content with `textContent`, so text in a notification cannot add markup.
