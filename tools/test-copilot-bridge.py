"""Checks of docs/copilot-cli-bridge.py approve (Copilot CLI Remote Approval) against a fake PhoneBox agent.

Uses only the Python standard library: python3 tools/test-copilot-bridge.py
"""
import importlib.util
import json
import os
import subprocess
import sys
import threading
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from unittest import mock

BRIDGE = Path(__file__).resolve().parents[1] / "docs" / "copilot-cli-bridge.py"
spec = importlib.util.spec_from_file_location("copilot_cli_bridge", BRIDGE)
bridge = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bridge)


class FakeAgent(BaseHTTPRequestHandler):
    """Answers like the agent: the session id picks what the poll returns (approved, denied, expired, skipped, ...)."""
    log = []
    answers = {}

    def log_message(self, *args):
        pass

    def _send(self, status, body):
        data = body if isinstance(body, bytes) else json.dumps(body).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def _body(self):
        n = int(self.headers.get("Content-Length") or 0)
        return json.loads(self.rfile.read(n) or b"null")

    def do_POST(self):
        body = self._body()
        FakeAgent.log.append(("POST", self.path, body))
        if self.path.startswith("/api/hooks/copilot/permission"):
            session = body["session_id"]
            if FakeAgent.answers.get(session) == "reject":
                return self._send(500, {})
            return self._send(200, {"request_id": body["request_id"], "status": "pending", "decision": None})
        self._send(200, {"ok": True})

    def do_GET(self):
        FakeAgent.log.append(("GET", self.path, None))
        rid = self.path.split("/")[-1].split("?")[0]
        session = self.path.split("session=")[-1]
        answer = FakeAgent.answers.get(session, "pending")
        if answer == "garbage":
            return self._send(200, b"<html>not json</html>")
        if answer == "other-id":
            return self._send(200, {"request_id": "someone-else", "status": "approved", "decision": "approved"})
        if answer == "missing":
            return self._send(404, {})
        decision = {"approved": "approved", "denied": "denied"}.get(answer)
        if answer == "approved-without-decision":
            answer = "approved"
        self._send(200, {"request_id": rid, "status": answer, "decision": decision})

    def do_DELETE(self):
        FakeAgent.log.append(("DELETE", self.path, None))
        self._send(200, {})


EVENT = {"sessionId": "s-ok", "timestamp": 1, "cwd": str(Path.home() / "work" / "infra"),
         "toolName": "bash", "toolInput": {"command": "terraform apply -var password=hunter2"}}


class ApproveTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.server = ThreadingHTTPServer(("127.0.0.1", 0), FakeAgent)
        cls.port = cls.server.server_address[1]
        threading.Thread(target=cls.server.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()

    def setUp(self):
        FakeAgent.log = []
        FakeAgent.answers = {}

    def run_bridge(self, event, port=None, **env):
        settings = {k: v for k, v in os.environ.items() if not k.startswith("PHONEBOX_")}
        settings.update(PHONEBOX_URL=f"http://127.0.0.1:{port or self.port}", PHONEBOX_APPROVAL_POLL_INTERVAL="0.2")
        settings.update(env)
        raw = event if isinstance(event, str) else json.dumps(event)
        return subprocess.run([sys.executable, str(BRIDGE), "approve"], input=raw, capture_output=True, text=True,
                              env=settings, timeout=60)

    def out(self, result):
        self.assertEqual(result.returncode, 0)
        return json.loads(result.stdout) if result.stdout.strip() else None

    def test_approval_allows(self):
        FakeAgent.answers["s-ok"] = "approved"
        result = self.run_bridge(EVENT)
        self.assertEqual(self.out(result), {"behavior": "allow"})
        self.assertEqual(result.stdout.count("\n"), 1)

    def test_decline_denies(self):
        FakeAgent.answers["s-ok"] = "denied"
        self.assertEqual(self.out(self.run_bridge(EVENT)),
                         {"behavior": "deny", "message": "Request rejected from PhoneBox", "interrupt": False})

    def test_expired_denies_with_the_timeout_message(self):
        FakeAgent.answers["s-ok"] = "expired"
        out = self.out(self.run_bridge(EVENT))
        self.assertEqual(out["behavior"], "deny")
        self.assertEqual(out["message"], bridge.TIMEOUT_MESSAGE)

    def test_no_phone_leaves_the_decision_to_copilot(self):
        FakeAgent.answers["s-ok"] = "skipped"
        self.assertIsNone(self.out(self.run_bridge(EVENT)))

    def test_mode_off_does_nothing(self):
        result = self.run_bridge(EVENT, PHONEBOX_APPROVAL_MODE="off")
        self.assertIsNone(self.out(result))
        self.assertEqual(FakeAgent.log, [])

    def test_everything_that_is_not_a_verified_approval_denies(self):
        for answer in ("garbage", "other-id", "missing", "approved-without-decision", "surprise"):
            with self.subTest(answer=answer):
                FakeAgent.answers["s-ok"] = answer
                self.assertEqual(self.out(self.run_bridge(EVENT))["behavior"], "deny")

    def test_refused_request_denies(self):
        FakeAgent.answers["s-ok"] = "reject"
        self.assertEqual(self.out(self.run_bridge(EVENT))["behavior"], "deny")

    def test_phonebox_unavailable_denies(self):
        free = ThreadingHTTPServer(("127.0.0.1", 0), FakeAgent)
        port = free.server_address[1]
        free.server_close()
        self.assertEqual(self.out(self.run_bridge(EVENT, port=port))["behavior"], "deny")

    def test_invalid_hook_input_denies_without_calling_phonebox(self):
        for raw in ("not json", "[1]", json.dumps({"sessionId": "x"})):
            with self.subTest(raw=raw):
                self.assertEqual(self.out(self.run_bridge(raw))["behavior"], "deny")
        self.assertEqual([c for c in FakeAgent.log if c[1].startswith("/api/hooks")], [])

    def test_request_holds_only_the_redacted_essentials(self):
        FakeAgent.answers["s-ok"] = "approved"
        event = dict(EVENT, prompt="my secret prompt", env={"TOKEN": "abc"}, transcriptPath="/x")
        self.run_bridge(event, PHONEBOX_APPROVAL_PUSH="false")
        body = next(c[2] for c in FakeAgent.log if c[0] == "POST")
        self.assertEqual(set(body), {"request_id", "source", "session_id", "tool_name", "tool_args", "cwd",
                                     "created_at", "expires_at", "timeout_sec", "status"})
        self.assertEqual(body["source"], "github-copilot-cli")
        self.assertEqual(body["status"], "pending")
        self.assertEqual(body["session_id"], "s-ok")
        self.assertEqual(body["tool_args"], {"command": "terraform apply -var password=[redacted]"})
        self.assertTrue(body["cwd"].startswith("~"), body["cwd"])
        self.assertNotIn("secret prompt", json.dumps(body))
        self.assertEqual(str(bridge.uuid.UUID(body["request_id"])), body["request_id"])

    def test_the_request_is_polled_with_its_session_and_notified(self):
        FakeAgent.answers["s-ok"] = "approved"
        self.run_bridge(EVENT)
        self.assertTrue(any(c[0] == "POST" and c[1] == "/api/notify" for c in FakeAgent.log))
        self.assertTrue(any(c[0] == "GET" and c[1].endswith("?session=s-ok") for c in FakeAgent.log))

    def test_concurrent_requests_do_not_mix_up(self):
        FakeAgent.answers.update({"a": "approved", "b": "denied"})
        results = {}

        def go(name):
            results[name] = self.out(self.run_bridge(dict(EVENT, sessionId=name)))

        threads = [threading.Thread(target=go, args=(n,)) for n in ("a", "b")]
        [t.start() for t in threads]
        [t.join() for t in threads]
        self.assertEqual(results["a"], {"behavior": "allow"})
        self.assertEqual(results["b"]["behavior"], "deny")
        ids = [c[2]["request_id"] for c in FakeAgent.log if c[0] == "POST" and c[1].startswith("/api/hooks")]
        self.assertEqual(len(set(ids)), 2)

    def test_the_deadline_denies_and_withdraws_the_request(self):
        # a phone that never answers: the bridge stops on its own deadline
        values = {"PHONEBOX_APPROVAL_TIMEOUT": 1, "PHONEBOX_APPROVAL_POLL_INTERVAL": 0.2}
        env = {k: v for k, v in os.environ.items() if not k.startswith("PHONEBOX_")}
        env["PHONEBOX_URL"] = f"http://127.0.0.1:{self.port}"
        with mock.patch.dict(os.environ, env, clear=True), \
                mock.patch.object(bridge, "number", lambda name, default, low, high: values[name]), \
                mock.patch.object(sys, "stdin", mock.Mock(isatty=lambda: False, buffer=mock.Mock(read=lambda n: json.dumps(EVENT).encode()))):
            result = bridge.approve()
        self.assertEqual(result["behavior"], "deny")
        self.assertEqual(result["message"], bridge.TIMEOUT_MESSAGE)
        self.assertTrue(any(c[0] == "DELETE" for c in FakeAgent.log))

    def test_an_approval_after_the_deadline_is_a_timeout(self):
        req = bridge.build_request(EVENT, bridge.make_redactor(), 120)
        late = (200, {"request_id": req["request_id"], "status": "approved", "decision": "approved"})
        with mock.patch.object(bridge, "call", return_value=late):
            self.assertEqual(bridge.wait_for_decision(None, req, bridge.time.monotonic() + 60, 0.2), {"behavior": "allow"})
            with self.assertRaises(bridge.Expired):
                bridge.wait_for_decision(None, req, bridge.time.monotonic() - 1, 0.2)


class RedactionTests(unittest.TestCase):
    def redact(self, text):
        return bridge.make_redactor()(text)

    def test_secrets_are_hidden(self):
        for text in ("curl -H 'Authorization: Bearer abcdef123456789' x", "export API_KEY=abc123", "run --token abc123 now",
                     "git clone https://user:pw123@host/x.git", "echo ghp_" + "a" * 30, "aws AKIA" + "A" * 16):
            with self.subTest(text=text):
                out = self.redact(text)
                self.assertIn("[redacted]", out)
                self.assertNotIn("abc123", out)
                self.assertNotIn("pw123", out)

    def test_secrets_in_json_content_are_hidden(self):
        req = bridge.build_request({"toolName": "create", "toolInput": {"path": "/c.json", "file_text": '{"password": "hunter2", "api_key":"abc123"}'}},
                                   bridge.make_redactor(), 120)
        text = req["tool_args"]["file_text"]
        self.assertNotIn("hunter2", text)
        self.assertNotIn("abc123", text)

    def test_a_json_value_with_an_escaped_quote_is_fully_redacted(self):
        # the quoted value must consume \" (and \\) so the rest of the string is redacted too
        text = '{"password":"s3cr3t\\"tail","ok":"fine"}'
        out = self.redact(text)
        self.assertIn("[redacted]", out)
        self.assertNotIn("s3cr3t", out)
        self.assertNotIn("tail", out)
        self.assertIn('"ok":"fine"', out)

    def test_sensitive_argument_names_are_hidden(self):
        redact = bridge.make_redactor()
        out = bridge.build_request({"toolName": "custom", "toolInput": {"password": "x", "nested": {"api_key": "y"}, "ok": "fine"}},
                                   redact, 120)["tool_args"]
        self.assertEqual(out, {"password": "[redacted]", "nested": {"api_key": "[redacted]"}, "ok": "fine"})

    def test_only_the_needed_arguments_are_kept_and_long_text_is_cut(self):
        req = bridge.build_request({"tool_name": "create", "session_id": "s", "tool_input": {"path": "/a", "file_text": "x" * 5000, "mode": "0600"}},
                                   bridge.make_redactor(), 120)
        self.assertEqual(set(req["tool_args"]), {"path", "file_text"})
        self.assertLessEqual(len(req["tool_args"]["file_text"]), bridge.MAX_CONTENT + 1)

    def test_a_custom_pattern_is_applied_and_a_broken_one_is_refused(self):
        with mock.patch.dict(os.environ, {"PHONEBOX_APPROVAL_REDACT": r"customer-\d+"}):
            self.assertEqual(bridge.make_redactor()("deploy customer-42"), "deploy [redacted]")
        with mock.patch.dict(os.environ, {"PHONEBOX_APPROVAL_REDACT": "("}):
            with self.assertRaises(bridge.BridgeError):
                bridge.make_redactor()


if __name__ == "__main__":
    unittest.main()
