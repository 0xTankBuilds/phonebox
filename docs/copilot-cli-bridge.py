#!/usr/bin/env python3
"""
GitHub Copilot CLI -> PhoneBox: shows whether a Copilot CLI session is working, has finished its turn or needs your
attention, through the webhook API. Copilot CLI runs it from its hooks; see docs/COPILOT-CLI.md.

    copilot-cli-bridge.py working|finished|attention [--notify] [--check]
    copilot-cli-bridge.py approve

    --notify   also show a notification on the phone
    --check    for trying it by hand: report what happened and exit 1 on failure (hooks stay silent and exit 0)

working, finished and attention send only the state to PhoneBox, which shows how long ago it arrived. Their hook input
on stdin (prompt, folder, session) is read and thrown away, never parsed.

approve is Copilot CLI's permissionRequest hook (Remote Approval): it sends the tool and its redacted arguments to
PhoneBox, waits for Approve or Decline on the phone and prints Copilot CLI's decision as one JSON object. Anything that
is not a verified approval (a decline, the deadline, PhoneBox out of reach, an answer it cannot read) prints deny; it
never waits past the deadline. When PhoneBox says it has no phone to ask (or Ask on the phone is off), it prints nothing
and Copilot CLI asks in its own prompt. Prompts, transcripts, environment variables and tool output are never sent.

Only the Python standard library is used.

Settings (environment variables):
    PHONEBOX_URL                http://127.0.0.1:8765 (default; Windows, macOS, Linux, WSL2 with mirrored networking)
                                or https://<windows-host>:8766 (WSL2 with NAT networking, through the Wi-Fi port)
    PHONEBOX_WEBHOOK_KEY        the webhook key, needed for https only ...
    PHONEBOX_WEBHOOK_KEY_FILE   ... or a file holding it (default ~/.config/phonebox/webhook-key)
    PHONEBOX_CERT_SHA256        the SHA-256 fingerprint of the agent's certificate, needed for https
    PHONEBOX_PUSH_KEY           the key of the pushed value (default copilot)

Settings of approve:
    PHONEBOX_APPROVAL_MODE          all (default: every permission request goes to the phone) or off (print nothing)
    PHONEBOX_APPROVAL_TIMEOUT       seconds to wait for the phone, 10-300 (default 120)
    PHONEBOX_APPROVAL_POLL_INTERVAL seconds between two checks, 0.2-10 (default 1)
    PHONEBOX_APPROVAL_PUSH          true (default) also shows a notification on the phone
    PHONEBOX_APPROVAL_REDACT        a regular expression; whatever it matches in the command or paths is hidden too
"""
import hashlib, hmac, http.client, ipaddress, json, os, re, signal, ssl, sys, time, uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path
from urllib.parse import quote, urlsplit

TITLE = "Copilot CLI"
STATES = {
    "working": ("Working", "info"),
    "finished": ("Turn finished", "ok"),
    "attention": ("Needs attention", "warn"),
}
# A session closed in the middle of a turn never reports "finished"; let "Working" expire instead of staying forever.
WORKING_TTL = 4 * 3600
TIMEOUT = 2


class BridgeError(Exception):
    pass


def setting(name, default=""):
    return os.environ.get(name, "").strip() or default


def webhook_key():
    key = setting("PHONEBOX_WEBHOOK_KEY")
    if key:
        return key
    config = Path(setting("XDG_CONFIG_HOME", str(Path.home() / ".config")))
    path = Path(setting("PHONEBOX_WEBHOOK_KEY_FILE", str(config / "phonebox" / "webhook-key"))).expanduser()
    try:
        key = path.read_text(encoding="utf-8").strip()
    except OSError:
        key = ""
    if not key:
        raise BridgeError(f"https needs the webhook key: set PHONEBOX_WEBHOOK_KEY or put it in {path}")
    return key


def target():
    url = urlsplit(setting("PHONEBOX_URL", "http://127.0.0.1:8765"))
    host = url.hostname or ""
    if url.scheme not in ("http", "https") or not host or url.path not in ("", "/") or url.query or url.username:
        raise BridgeError("PHONEBOX_URL must look like http://127.0.0.1:8765 or https://<windows-host>:8766")
    port = url.port or (443 if url.scheme == "https" else 80)
    if url.scheme == "http":
        # Plain HTTP only reaches the agent on this machine, which needs no key; the key never travels unencrypted.
        try:
            loopback = host == "localhost" or ipaddress.ip_address(host).is_loopback
        except ValueError:
            loopback = False
        if not loopback:
            raise BridgeError("other machines are reached over https (port 8766); http is for 127.0.0.1 only")
        return host, port, None, None
    pin = re.sub(r"[\s:]", "", setting("PHONEBOX_CERT_SHA256")).lower()
    if not re.fullmatch(r"[0-9a-f]{64}", pin):
        raise BridgeError("https needs PHONEBOX_CERT_SHA256: the fingerprint from http://127.0.0.1:8765/api/lan on the PC")
    return host, port, pin, webhook_key()


def send(dest, method, path, body=None, timeout=TIMEOUT):
    """One request; returns (HTTP status, parsed JSON body or None)."""
    host, port, pin, key = dest
    headers = {"Content-Type": "application/json"}
    # http.client rather than urllib: no proxy from the environment and no redirects, so the key goes to this host only.
    if pin:
        # The agent's certificate is self-signed, so it is checked against the pinned fingerprint instead of a CA,
        # before the key is sent. A fresh connection per request keeps every request behind that check.
        ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
        ctx.check_hostname = False
        ctx.verify_mode = ssl.CERT_NONE
        ctx.minimum_version = ssl.TLSVersion.TLSv1_2
        conn = http.client.HTTPSConnection(host, port, timeout=timeout, context=ctx)
        conn.connect()
        der = conn.sock.getpeercert(binary_form=True) or b""
        if not hmac.compare_digest(hashlib.sha256(der).hexdigest(), pin):
            conn.close()
            raise BridgeError(f"the certificate of {host}:{port} does not match PHONEBOX_CERT_SHA256; nothing was sent")
        headers["Authorization"] = "Bearer " + key
    else:
        conn = http.client.HTTPConnection(host, port, timeout=timeout)
    try:
        data = None if body is None else json.dumps(body).encode("utf-8")
        conn.request(method, path, body=data, headers=headers)
        resp = conn.getresponse()
        raw = resp.read(1 << 20)
    finally:
        conn.close()
    try:
        parsed = json.loads(raw.decode("utf-8")) if raw.strip() else None
    except ValueError:
        parsed = None
    return resp.status, parsed


def post(dest, path, body):
    status, _ = send(dest, "POST", path, body)
    if status >= 300:
        raise BridgeError(f"POST {path} answered HTTP {status}")


# ---------------------------------------------------------------- Remote Approval (permissionRequest hook)

APPROVAL_PATH = "/api/hooks/copilot/permission"
DEFAULT_APPROVAL_TIMEOUT = 120
MAX_POLL_FAILURES = 3
TIMEOUT_MESSAGE = "Approval timed out. Automatically rejected by PhoneBox."
# What is kept of each tool's arguments: only what the decision needs. Any other tool keeps its arguments, redacted.
KEEP = {
    "bash": ("command", "description", "requestSandboxBypass"),
    "powershell": ("command", "description", "requestSandboxBypass"),
    "edit": ("path", "old_str", "new_str"),
    "create": ("path", "file_text"),
    "view": ("path",),
}
SENSITIVE_KEY = re.compile(r"pass(word|wd)?|secret|token|api[-_]?key|authorization|credential|private[-_]?key", re.I)
SENSITIVE_VALUE = [
    (re.compile(r"(?i)\b(bearer|basic)\s+[A-Za-z0-9._~+/=-]{8,}"), r"\1 [redacted]"),
    (re.compile(r"(?i)(\b[\w.-]*(?:password|passwd|pwd|secret|token|api[_-]?key|access[_-]?key)[\w.-]*(?:\\?[\"'])?\s*[=:]\s*)(\"(?:[^\"\\]|\\.)*\"|'(?:[^'\\]|\\.)*'|\S+)"), r"\1[redacted]"),
    (re.compile(r"(?i)(--?(?:password|passwd|token|secret|api-key|apikey)[= ]+)(\"(?:[^\"\\]|\\.)*\"|'(?:[^'\\]|\\.)*'|\S+)"), r"\1[redacted]"),
    (re.compile(r"(://[^/\s:@]+:)[^/\s@]+@"), r"\1[redacted]@"),
    (re.compile(r"\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|sk-[A-Za-z0-9_-]{20,}|AKIA[0-9A-Z]{16}|xox[abprs]-[A-Za-z0-9-]{10,})"), "[redacted]"),
]
MAX_TEXT = 3000
MAX_CONTENT = 1500
CONTENT_KEYS = ("file_text", "old_str", "new_str", "content")


class Expired(Exception):
    """The deadline passed without a decision."""


class Terminated(BaseException):
    """Copilot CLI ended the hook (SIGTERM / SIGHUP) while it was waiting."""


def on_signal(signum, frame):
    raise Terminated()


def number(name, default, low, high):
    try:
        value = float(setting(name, str(default)))
    except ValueError:
        return default
    return min(max(value, low), high)


def make_redactor():
    extra = setting("PHONEBOX_APPROVAL_REDACT")
    try:
        extra = re.compile(extra) if extra else None
    except re.error as e:
        # a redaction that cannot be applied must not turn into sending the text as it is
        raise BridgeError(f"PHONEBOX_APPROVAL_REDACT is not a valid regular expression: {e}")
    home = str(Path.home())

    def redact(text, limit=MAX_TEXT):
        for pattern, replacement in SENSITIVE_VALUE:
            text = pattern.sub(replacement, text)
        if extra:
            text = extra.sub("[redacted]", text)
        # the user name in the home folder stays on this computer
        if len(home) > 1:
            text = text.replace(home, "~")
        return text if len(text) <= limit else text[:limit] + "…"

    return redact


def clean(value, redact, depth=0):
    if isinstance(value, str):
        return redact(value)
    if isinstance(value, (bool, int, float)) or value is None:
        return value
    if depth >= 4:
        return "…"
    if isinstance(value, list):
        return [clean(v, redact, depth + 1) for v in value[:20]]
    if isinstance(value, dict):
        return {str(k)[:100]: "[redacted]" if SENSITIVE_KEY.search(str(k)) else clean(v, redact, depth + 1)
                for k, v in list(value.items())[:30]}
    return redact(str(value))


def first(event, *names):
    for name in names:
        if event.get(name) is not None:
            return event[name]
    return None


def build_request(event, redact, timeout):
    """The sanitized approval request for a permissionRequest event (camelCase or VS Code style input)."""
    if not isinstance(event, dict):
        raise BridgeError("the hook input is not a JSON object")
    tool = first(event, "toolName", "tool_name")
    if not isinstance(tool, str) or not tool.strip():
        raise BridgeError("the hook input has no tool name")
    tool = tool.strip()[:100]
    args = first(event, "toolInput", "toolArgs", "tool_input", "tool_args")
    if isinstance(args, str):
        try:
            args = json.loads(args)
        except ValueError:
            args = {"input": args}
    if not isinstance(args, dict):
        args = {} if args is None else {"input": args}
    keep = KEEP.get(tool.lower())
    if keep:
        args = {k: args[k] for k in keep if k in args}
    safe = {}
    for key, value in args.items():
        if SENSITIVE_KEY.search(str(key)):
            safe[str(key)[:100]] = "[redacted]"
        elif isinstance(value, str) and key in CONTENT_KEYS:
            safe[key] = redact(value, MAX_CONTENT)
        else:
            safe[str(key)[:100]] = clean(value, redact)
    session = first(event, "sessionId", "session_id")
    cwd = first(event, "cwd")
    now = datetime.now(timezone.utc)
    return {
        "request_id": str(uuid.uuid4()),
        "source": "github-copilot-cli",
        "session_id": session[:200] if isinstance(session, str) else "",
        "tool_name": tool,
        "tool_args": safe,
        "cwd": redact(cwd, 1000) if isinstance(cwd, str) else "",
        "created_at": now.isoformat(timespec="seconds"),
        "expires_at": (now + timedelta(seconds=timeout)).isoformat(timespec="seconds"),
        "timeout_sec": int(timeout),
        "status": "pending",
    }


def verdict(allow, message=None):
    if allow:
        return {"behavior": "allow"}
    return {"behavior": "deny", "message": message or "Request rejected from PhoneBox", "interrupt": False}


def summary(req):
    args = req["tool_args"]
    return str(args.get("command") or args.get("path") or args.get("url") or req["tool_name"])[:200]


def call(dest, method, path, body, deadline):
    left = deadline - time.monotonic()
    if left <= 0:
        raise Expired()
    return send(dest, method, path, body, timeout=max(0.5, min(TIMEOUT, left)))


def wait_for_decision(dest, req, deadline, interval):
    """Polls until the request is decided. Returns the JSON for Copilot CLI, or None to let Copilot CLI ask itself."""
    rid = req["request_id"]
    path = f"{APPROVAL_PATH}/{rid}?session={quote(req['session_id'], safe='')}"
    status, body = call(dest, "POST", APPROVAL_PATH, req, deadline)
    if status != 200:
        raise BridgeError(f"PhoneBox did not accept the request (HTTP {status})")
    failures = 0
    while True:
        if not isinstance(body, dict) or body.get("request_id") != rid:
            raise BridgeError("PhoneBox answered something other than this request")
        state = body.get("status")
        # an approval needs both fields to agree; anything unclear below is a denial
        if state == "approved" and body.get("decision") == "approved":
            # an approval that arrives after the deadline is too late: Copilot CLI may already have moved on
            if time.monotonic() >= deadline:
                raise Expired()
            return verdict(True)
        if state == "denied":
            return verdict(False)
        if state == "expired":
            return verdict(False, TIMEOUT_MESSAGE)
        if state == "skipped":
            return None
        if state != "pending":
            raise BridgeError(f"PhoneBox answered an unknown status: {state!r}")
        remaining = deadline - time.monotonic()
        if remaining <= 0:
            raise Expired()
        time.sleep(min(interval, remaining))
        try:
            status, body = call(dest, "GET", path, None, deadline)
        except (OSError, http.client.HTTPException, BridgeError):
            failures += 1
            if failures >= MAX_POLL_FAILURES:
                raise BridgeError("lost the connection to PhoneBox")
            body = {"request_id": rid, "status": "pending"}
            continue
        failures = 0
        if status == 404:
            raise BridgeError("PhoneBox no longer knows this request")
        if status != 200:
            raise BridgeError(f"PhoneBox answered HTTP {status}")


def cancel(dest, req):
    """Takes a request that is no longer waited for off the phone; best effort."""
    try:
        send(dest, "DELETE", f"{APPROVAL_PATH}/{req['request_id']}?session={quote(req['session_id'], safe='')}", timeout=2)
    except (BridgeError, OSError, ValueError, http.client.HTTPException):
        pass


def approve():
    """The permissionRequest hook: returns the one JSON object for stdout, or None for no decision."""
    req = dest = None
    answered = False
    try:
        if setting("PHONEBOX_APPROVAL_MODE", "all").lower() == "off":
            answered = True
            return None
        for name in ("SIGTERM", "SIGHUP"):
            if hasattr(signal, name):
                signal.signal(getattr(signal, name), on_signal)
        raw = sys.stdin.buffer.read(1 << 20) if sys.stdin is not None and not sys.stdin.isatty() else b""
        try:
            event = json.loads(raw.decode("utf-8-sig"))
        except ValueError:
            raise BridgeError("the hook input is not valid JSON")
        timeout = number("PHONEBOX_APPROVAL_TIMEOUT", DEFAULT_APPROVAL_TIMEOUT, 10, 300)
        interval = number("PHONEBOX_APPROVAL_POLL_INTERVAL", 1, 0.2, 10)
        deadline = time.monotonic() + timeout
        req = build_request(event, make_redactor(), timeout)
        dest = target()
        if setting("PHONEBOX_APPROVAL_PUSH", "true").lower() not in ("0", "false", "no", "off"):
            try:
                post(dest, "/api/notify", {"title": TITLE + " – Approval required", "level": "warn",
                                           "text": "Copilot is requesting permission to execute:\n" + summary(req)})
            except (BridgeError, OSError, ValueError, http.client.HTTPException):
                pass
        result = wait_for_decision(dest, req, deadline, interval)
        answered = True
        return result
    except Expired:
        return verdict(False, TIMEOUT_MESSAGE)
    except Terminated:
        return verdict(False, "Approval was interrupted. Automatically rejected by PhoneBox.")
    except Exception as e:
        # anything that is not a verified approval is a denial, never an allow
        print(f"copilot-cli-bridge: {e}", file=sys.stderr)
        return verdict(False, "PhoneBox could not verify an approval: the request was rejected.")
    finally:
        # a request nobody answered (deadline, interrupt, error) leaves the phone now instead of at its expiry
        if req is not None and dest is not None and not answered:
            cancel(dest, req)


def main(argv):
    if argv == ["approve"]:
        # exactly one JSON object on stdout and nothing else; diagnostics go to stderr
        result = approve()
        if result is not None:
            sys.stdout.write(json.dumps(result) + "\n")
            sys.stdout.flush()
        return 0
    args = [a for a in argv if a not in ("--notify", "--check")]
    check, notify = "--check" in argv, "--notify" in argv
    try:
        # inside the try: a hook whose stdin cannot be read still stays silent and exits 0
        if sys.stdin is not None and not sys.stdin.isatty():
            sys.stdin.buffer.read()
        if len(args) != 1 or args[0] not in STATES:
            raise BridgeError("usage: copilot-cli-bridge.py working|finished|attention [--notify] [--check] | approve")
        push_key = setting("PHONEBOX_PUSH_KEY", "copilot")
        if not re.fullmatch(r"[A-Za-z0-9._-]{1,64}", push_key):
            raise BridgeError("PHONEBOX_PUSH_KEY may only use letters, digits, '.', '_' and '-' (up to 64)")
        value, level = STATES[args[0]]
        dest = target()
        state = {"title": TITLE, "value": value, "level": level}
        if args[0] == "working":
            state["ttl"] = WORKING_TTL
        post(dest, "/api/push/" + push_key, state)
        if notify:
            post(dest, "/api/notify", {"title": TITLE, "text": value, "level": level})
    except (BridgeError, OSError, ValueError, http.client.HTTPException) as e:
        # A hook must never get in the way of Copilot CLI: when PhoneBox is not running, the hook just does nothing.
        if check:
            print(f"copilot-cli-bridge: {e}", file=sys.stderr)
            return 1
        return 0
    if check:
        print(f"copilot-cli-bridge: sent \"{value}\"" + (" and a notification" if notify else ""))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
