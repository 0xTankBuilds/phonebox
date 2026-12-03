# GitHub Copilot CLI status and Remote Approval

PhoneBox can show whether a [GitHub Copilot CLI](https://docs.github.com/en/copilot/how-tos/copilot-cli) session is
**Working**, has **Turn finished** or **Needs attention** (a permission prompt or a question waiting for you), and how
long ago that changed. Copilot CLI runs a small script from its hooks, and the script sends the state to the agent's
[webhook API](GUIDE.md#webhooks). A **Pushed value** widget shows it; the **Notifications** widget keeps the recent
changes as a short history.

With **Remote Approval** (section 5) the phone can also **approve or decline** Copilot CLI's permission requests. The
status part on its own is read-only: nothing on the phone can answer Copilot CLI or send it anything.

Requirements: Copilot CLI with hooks, and Python 3.8 or later where Copilot CLI runs (no extra packages). It works
wherever Copilot CLI runs: on the computer with the PhoneBox agent (Windows, macOS or Linux) and in WSL2 on that
computer.

## What it sends

Only the state: `Working`, `Turn finished` or `Needs attention`. The agent adds the time it arrived. The script reads
the hook input (which holds your prompt, folder and session) and throws it away without parsing it, so prompts,
replies, folder paths, session names, tool names, arguments and output never leave Copilot CLI. Webhooks are inbound
only; see the Webhooks row in [PRIVACY.md](../PRIVACY.md). (Remote Approval is different: see "What Remote Approval
sends" in section 5.)

With several sessions open, the widget shows the latest change from any of them.

## 1. Install the script

Copy [copilot-cli-bridge.py](copilot-cli-bridge.py) into Copilot CLI's user hooks folder:

```sh
mkdir -p ~/.copilot/hooks
curl -fsSL -o ~/.copilot/hooks/copilot-cli-bridge.py \
     https://raw.githubusercontent.com/ersinkoc/phonebox/main/docs/copilot-cli-bridge.py
```

Copilot CLI only loads `*.json` files from that folder, and a hook may always read the folder it was loaded from, so
the script keeps working in sandboxed sessions. If you set `COPILOT_HOME`, use `$COPILOT_HOME/hooks` instead.

## 2. Add the hooks

Create `~/.copilot/hooks/phonebox.json`:

```json
{
  "version": 1,
  "hooks": {
    "userPromptSubmitted": [
      { "type": "command", "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py working", "timeoutSec": 5 }
    ],
    "agentStop": [
      { "type": "command", "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py finished --notify", "timeoutSec": 5 }
    ],
    "notification": [
      { "type": "command", "matcher": "permission_prompt|elicitation_dialog",
        "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py attention --notify", "timeoutSec": 5 }
    ]
  }
}
```

These three only show the status. To answer permission requests from the phone, add the `permissionRequest` hook of
section 5 as well.

`--notify` also shows a notification on the phone; remove it from the entries where you only want the widget to
change. Then start a new Copilot CLI session.

When Copilot CLI runs on Windows, give each entry a `powershell` field next to `bash`, for example
`"powershell": "python \"$HOME/.copilot/hooks/copilot-cli-bridge.py\" working"`.

## 3. Connect it to PhoneBox

| Where Copilot CLI runs | `PHONEBOX_URL` | Webhook key |
|---|---|---|
| The computer with the PhoneBox agent (Windows, macOS, Linux) | `http://127.0.0.1:8765` (the default) | Not needed |
| WSL2 with mirrored networking | `http://127.0.0.1:8765` (the default) | Not needed |
| WSL2 with NAT networking (WSL's default) | `https://<windows-host>:8766` | Needed |

In WSL2, `wslinfo --networking-mode` prints `mirrored` or `nat`. Mirrored networking (Windows 11 22H2 or later: set
`networkingMode=mirrored` under `[wsl2]` in `%USERPROFILE%\.wslconfig`, then run `wsl --shutdown`) is the simplest:
nothing to set up.

In NAT mode `127.0.0.1` in WSL is WSL's own loopback, not Windows, so the script goes through the agent's Wi-Fi port,
over HTTPS and with the webhook key. That key opens only the webhook endpoints, never the phone API.

1. In the PhoneBox settings, turn on **Wi-Fi & Tailscale** under **General**, click **Save**, then **Restart to apply**
   at the top.
2. Under **Webhooks**, click **Copy key**. In WSL, save it in a file only you can read (paste, press Enter, then
   Ctrl+D):

   ```sh
   (umask 077; d="${XDG_CONFIG_HOME:-$HOME/.config}/phonebox"; mkdir -p "$d"; touch "$d/webhook-key"; chmod 600 "$d/webhook-key"; cat > "$d/webhook-key")
   ```

3. On Windows, open `http://127.0.0.1:8765/api/lan` and copy the `fingerprint` value. The agent's certificate is
   self-signed; the script sends the key only after checking the certificate against this fingerprint.
4. Add to `~/.bashrc` (or the profile of the shell you start Copilot CLI from), then open a new terminal:

   ```sh
   export PHONEBOX_URL="https://$(ip route show default | awk '{print $3; exit}'):8766"   # Windows as seen from WSL
   export PHONEBOX_CERT_SHA256="<the fingerprint>"
   ```

| Variable | Meaning |
|---|---|
| `PHONEBOX_URL` | Where the agent is. `http://` is accepted for `127.0.0.1` only |
| `PHONEBOX_WEBHOOK_KEY` | The webhook key, for `https://` only. Read from `PHONEBOX_WEBHOOK_KEY_FILE` when not set |
| `PHONEBOX_WEBHOOK_KEY_FILE` | The file holding the key (default `$XDG_CONFIG_HOME/phonebox/webhook-key`, or `~/.config/phonebox/webhook-key` without it) |
| `PHONEBOX_CERT_SHA256` | The agent's certificate fingerprint, required for `https://` |
| `PHONEBOX_PUSH_KEY` | The key of the pushed value (default `copilot`), for example one per computer. Set the same key in the **Pushed value** widget's options, since the example page reads `copilot` |

Try it by hand; `--check` reports what happened instead of staying silent:

```sh
python3 ~/.copilot/hooks/copilot-cli-bridge.py finished --notify --check
```

## 4. Add the page

In the settings, open **Pages**, click **Import** and choose [copilot-cli-page.json](copilot-cli-page.json), then
save. It holds one page with a **Pushed value** widget (key `copilot`) and a **Notifications** widget. You can also add
the two widgets to a page of your own.

## 5. Remote Approval

With the `permissionRequest` hook, a permission request of Copilot CLI (running a command, editing or creating a file,
fetching a page…) becomes a card on the phone with **Allow** and **Deny** buttons, the same card Claude Code, Codex and
Cursor use: it comes up on whatever page the phone shows, buzzes, counts down the time left, asks for a second tap on
a high-risk request, and several waiting requests queue up (**1 of N**). Each tap answers only its own request.

Add the hook to `~/.copilot/hooks/phonebox.json`, next to the others:

```json
{
  "version": 1,
  "hooks": {
    "permissionRequest": [
      { "type": "command", "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py approve", "timeoutSec": 135 }
    ]
  }
}
```

On Windows add `"powershell": "python \"$HOME/.copilot/hooks/copilot-cli-bridge.py\" approve"` to the entry. Start a
new Copilot CLI session afterwards.

| | |
|---|---|
| Time to answer | 120 seconds (`PHONEBOX_APPROVAL_TIMEOUT`, 10 to 300). The agent keeps the clock, the card's countdown follows it |
| No answer in time | **Denied** with the message "Approval timed out. Automatically rejected by PhoneBox." A timeout never approves |
| `timeoutSec` | 135 for the default 120 seconds. If you change `PHONEBOX_APPROVAL_TIMEOUT`, set `timeoutSec` to it plus 15: 15 seconds more than the deadline, so the bridge can still print its denial. Copilot CLI ends a hook that runs past `timeoutSec` and then carries on with its normal prompt (a timeout is fail-open), so this is a safety margin, not a second deadline |
| Scope | Every request the hook sees. Copilot CLI answers `read` and `hook` requests itself, before the hook runs. A request to leave the sandbox is marked on the card, and Copilot CLI still asks you for it in its own prompt whatever the phone says |
| Several sessions | Supported: every request has its own id and card, bound to its session |

What happens when the phone cannot answer:

| Situation | Result |
|---|---|
| The phone taps **Allow** | Copilot CLI continues with that request only |
| The phone taps **Deny** | Denied |
| The time runs out | Denied |
| The bridge cannot reach PhoneBox, or reads an answer it does not understand, or the request is no longer known (for example after the agent restarted) | Denied |
| The hook input is not valid | Denied |
| **Ask on the phone** is off, **Only when I am away** is on while you use the computer, or no phone is connected | Nothing is printed: Copilot CLI asks in its own prompt as usual |
| `PHONEBOX_APPROVAL_MODE=off` | Nothing is printed: the hook is switched off without removing it |

"Denied" tells Copilot CLI to skip that tool call and carry on with the turn (it does not stop the session). Turn
**Ask on the phone** off in the PhoneBox settings (or set `PHONEBOX_APPROVAL_MODE=off`) to go back to answering in the
terminal. If you answer in the terminal first, Copilot CLI ends the hook and the card leaves the phone within about 15
seconds.

### What Remote Approval sends

The tool's name, its main argument (the command, or the file path with the start of the text to write), the folder
Copilot CLI works in and the session id. Secrets are hidden before they leave the script: values of `password`,
`token`, `secret`, `api key` and similar names, bearer tokens, passwords in URLs and the usual access-key formats, and
your home folder shows as `~`. `PHONEBOX_APPROVAL_REDACT` takes one more regular expression whose matches are hidden.
Your prompts, the conversation, environment variables, credentials and tool output are never sent. A request lives in
the agent's memory only while it waits, and the agent keeps a short history of finished ones (tool, session, answer, time;
no arguments or paths) for an hour, at `GET /api/hooks/copilot/permission/history`.

### How it is secured

- The phone decides only through its own key (`POST /api/approvals/{id}`). The **webhook key** the script uses in WSL2 NAT
  mode opens only `/api/hooks/copilot/permission`: it can register, read and withdraw a request, never decide one, and
  it never reaches the phone.
- The script picks a random UUID for each request and the agent refuses a repeated one; a request can be read only
  with the session id it was made for, is decided once (the first answer wins, a duplicate is refused) and is checked
  against the agent's clock.
- Over the network it is HTTPS with the pinned certificate (section 3); plain HTTP is for `127.0.0.1` only. There are no
  "always allow" or blanket approvals: each answer covers one request.

| Variable | Meaning |
|---|---|
| `PHONEBOX_APPROVAL_MODE` | `all` (default) sends every request to the phone; `off` prints nothing |
| `PHONEBOX_APPROVAL_TIMEOUT` | Seconds to wait for the phone: 120 by default |
| `PHONEBOX_APPROVAL_POLL_INTERVAL` | Seconds between two checks: 1 by default |
| `PHONEBOX_APPROVAL_PUSH` | `true` (default) also shows a notification on the phone ("Copilot CLI – Approval required") |
| `PHONEBOX_APPROVAL_REDACT` | A regular expression for more text to hide |

The status variables of section 3 (`PHONEBOX_URL`, `PHONEBOX_WEBHOOK_KEY`, `PHONEBOX_WEBHOOK_KEY_FILE`,
`PHONEBOX_CERT_SHA256`) apply to Remote Approval too.

There is no push service in the middle: the phone sees a request because it is connected to the agent (USB or Wi-Fi),
so it has to be connected and showing the panel; the card appears there by itself, on any page. Nothing reaches a
closed app.

Try it: in a Copilot CLI session ask for something that needs permission, for example to run `echo hello`, and answer
on the phone.

## Troubleshooting

| Problem | What to try |
|---|---|
| The widget says it has no data yet | Run the `--check` command above; it names the problem. Restart Copilot CLI after adding the hook file |
| `--check` works but Copilot CLI sends nothing | With the session sandbox on, hooks run inside it: allow the connection (and reading `~/.config/phonebox`, or set `PHONEBOX_WEBHOOK_KEY` instead) in the sandbox settings. See [Using hooks](https://docs.github.com/en/copilot/how-tos/copilot-cli/customize-copilot/use-hooks) |
| NAT mode: `timed out` | Windows Firewall may treat the WSL network as public while PhoneBox is allowed on private networks only. Mirrored networking avoids this |
| `does not match PHONEBOX_CERT_SHA256` | The agent has a new certificate: copy the fingerprint from `/api/lan` again |
| **Needs attention** stays after you answered | It changes with the next state: when the turn ends or you send a new prompt. If you deny the request, Copilot CLI cancels the turn without running `agentStop`, so it changes with your next prompt |
| Every permission request is denied | The `permissionRequest` hook is on but PhoneBox is not reachable or is answering with an error: run the agent, or set `PHONEBOX_APPROVAL_MODE=off`. A denial prints the reason to stderr |
| The card never reaches the phone, and Copilot CLI asks in the terminal | The phone is not connected (open the panel), **Ask on the phone** is off, or **Only when I am away** is on. The agent log says which |
| **Working** disappears during a very long turn | A state of **Working** expires after 4 hours, so a session closed mid-turn does not show it forever |
