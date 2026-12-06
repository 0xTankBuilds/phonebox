# Website status

The **Website status** widget shows whether your websites are up: a green or red dot per site, the response time and,
for a site that is down, its status code and why. The **a website is down** rule condition reacts to the same checks.

The agent on the computer makes the checks, never the phone: a plain HTTP GET, like opening the address in a browser
without its cookies. The phone gets each site's name and result, never its address.

## Set it up

1. In **Settings › General › Website status**, press **Add a site** and enter a **Name** (what the phone shows) and the
   **Address**, `http://` or `https://`. The address can be anything this computer reaches: a public site, a service on
   your network (`http://192.168.1.20:8096`) or one behind Tailscale. An address with a user name and password inside it
   (`http://user:pass@host`) is not supported.
2. Optionally:
   - **Expected status**: the status code of the final answer, after redirects, that means "up", for a page that answers
     something other than 2xx on purpose (a login page that answers `401`, say). A `301` that redirects to a `200` is
     judged by the `200`. Empty, any 2xx or 3xx final answer is up.
   - **Must contain**: a word the page must hold, in any letter case, for a site that answers 200 with an error page. Only
     the first 64 KB of the page are read for it.
   - **Pinned certificate**: for a site with a self-signed certificate (see below).
3. Press **Test**. It checks the address once, with what is on the page (even before you save), and says the status code
   and the response time, or what went wrong.
4. Turn on **Check websites** and save. **Check every** sets how often a site is checked: 60 seconds by default, never
   less than 30.
5. Add the **Website status** widget to a page (**Web & data**). With **Sites to show** empty it shows every site; list
   names (or ids, the name in lower case with dashes) separated by commas to show only those. An id is kept when
   another site is added or removed; renaming the site in Settings gives it a new one. When an entry is both one site's id and
   another site's name, the id wins.

Up to eight sites can be added.

### Widget options

| Option | What it does |
|---|---|
| Sites to show | Names separated by commas; empty = every site |
| Show the response times | The time to the answer's headers, next to each site that is up (otherwise its status code) |
| Hide while every site is up | The widget gives its place to the widgets next to it while every site it shows is up, and comes back as soon as one is down, not checked yet or the agent can't be reached. Handy on a crowded page: the widget appears only when something needs you |

### The rule condition

In **Settings › Rules**, **a website is down** holds while a site's last check said it is down; **for** adds the usual
hold, so a single failed check can be ignored. Enter names (or ids) separated by `|` to watch only those, or leave it
empty for any site. The rule's detail (`{detail}` in a notification) is "*name* is down", never the address.

## What counts as up

- With no **Expected status**, the answer's status code is 2xx or 3xx.
- With an **Expected status**, the answer's status code is exactly that one; any other, a 200 included, is down.
- With **Must contain**, the word is in the first 64 KB of the page.

Anything else is down, with a reason:

| Reason | Means |
|---|---|
| unexpected status | The site answered, with another code (it is shown next to it) |
| word not found | The page does not hold the **Must contain** word |
| certificate refused | The certificate is not valid for the address, or not the pinned one |
| name not found | The name does not resolve |
| connection refused | Nothing listens on that address and port |
| no answer | No connection, or no answer within 15 seconds |

## How it checks

- A `GET` with no cookies (any the site sets are never sent back), following at most 3 redirects. An `https` site that
  redirects to `http` is not followed. The agent's version is in the `User-Agent`.
- The certificate is always checked. With no pin, the normal system/browser validation applies. With a pin, that pin replaces the normal check: the exact certificate is accepted even if its name, dates or chain would fail validation. There is no switch to skip the check.
- The body is read only for **Must contain**, up to 64 KB, and is never sent to the phone or kept.
- A site is checked only while a **Website status** widget on an enabled page (or in an enabled Smart Stack) shows it or
  an enabled **a website is down** rule names it (a rule or widget that names no site uses them all). Remove the widget,
  turn the page or the rule off, or turn off **Check websites**, and the checks stop.
- Each site is checked on its own, one check at a time, however many phones show it.

### Self-signed certificates

A service on your network often has a certificate it made itself, which no browser trusts. Press **Test**: the answer is
"certificate refused" with the certificate's SHA-256 fingerprint and a **Pin this certificate** button. Pressing it fills
in **Pinned certificate** and tests again. From then on that certificate, and only that one, is accepted for the site,
whatever its name or dates; a different one is refused. When the service renews its certificate, pin the new one the
same way.

### Uptime Kuma

If you already run [Uptime Kuma](https://github.com/louislam/uptime-kuma), you don't need these checks: a **Webhook**
notification in Uptime Kuma can post to `/api/push/<key>` or `/api/notify` with the webhook key, so the **Pushed value**
widget and a **push** rule show its monitors. See [Webhooks](GUIDE.md#webhooks).

## Privacy

The addresses stay in `config.json` on this computer: they are left out of what the phone gets and out of the log, since
an address can carry a token. The phone asks `/api/websites` (over Wi-Fi with the phone's key) and gets each site's id,
name, state, status code, response time, the reason it is down and when it was checked. **Test** stays on this computer.
See [PRIVACY.md](../PRIVACY.md).
