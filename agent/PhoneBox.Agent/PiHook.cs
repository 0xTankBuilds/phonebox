using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// Pi and Gentle Shell approvals: PhoneBox writes a small Pi extension into the agent's extensions folder, and that
/// extension asks the phone before a dangerous tool call runs. Deny blocks the call. Nothing else does: with PhoneBox
/// closed, no phone, or no answer in time, the call goes ahead exactly as it would without the extension, so an
/// unreachable phone can never wedge the agent. This is an addon for an agent PhoneBox already reads sessions from,
/// not another session source.
/// </summary>
public static class PiHook
{
    public const string Endpoint = "/api/hooks/pi/permission";
    /// <summary>The file PhoneBox writes into each agent's extensions folder; it is the hook.</summary>
    public const string FileName = "phonebox-approvals.ts";
    /// <summary>Only a file carrying this line is replaced or removed: a file the user wrote is theirs.</summary>
    internal const string Marker = "// phonebox:pi-approvals";
    public const string PiSource = "Pi";
    public const string GentleShellSource = "Gentle Shell";
    /// <summary>The tools that change something on this computer. Everything else runs without asking the phone.</summary>
    internal static readonly string[] DangerousTools = ["bash", "write", "edit"];

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>A folder Install writes into; Label is what the settings page shows. Gentle Shell keeps its own agent
    /// folder, so the two are listed apart — and one folder is listed once, however it is spelled.</summary>
    public sealed record HookTarget(string Label, string Path, bool Exists, bool Installed);

    /// <summary>
    /// The extensions file of each agent folder this machine has. Pi's folder is the one the session reader uses, so
    /// <c>PI_CODING_AGENT_DIR</c> is honoured (a leading <c>~</c> expanded) and it falls back to <c>~/.pi/agent</c>;
    /// Gentle Shell keeps its own agent folder, <c>~/.gentle-shell/agent</c>. A folder that is not there is not written:
    /// installing never creates an agent folder. When the two point at one folder it is one target, labelled Gentle
    /// Shell's — that folder is Gentle Shell's own, as <c>PiSources</c> treats the shared sessions root — so its prompts
    /// settle by Gentle Shell's switch.
    /// </summary>
    public static List<HookTarget> Targets(string? piAgentDir = null, string? gentleShellDir = null)
    {
        // the same resolution as the session reader: PI_CODING_AGENT_DIR, or ~/.pi/agent when it is unset
        var pi = SessionMonitor.PiAgentDir(piAgentDir ?? Environment.GetEnvironmentVariable("PI_CODING_AGENT_DIR"));
        var shell = Path.GetFullPath(gentleShellDir ?? Path.Combine(Home, ".gentle-shell", "agent"));
        // one folder, one target: it is Gentle Shell's own, so its label and its switch decide the card. A trailing
        // separator spells the same folder, so it compares out before the two are told apart.
        var piFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pi));
        if (PathComparison.Equals(piFolder, Path.TrimEndingDirectorySeparator(shell)))
            return [Target(GentleShellSource, shell)];
        return [Target(PiSource, pi), Target(GentleShellSource, shell)];

        HookTarget Target(string label, string agentDir)
        {
            var path = Path.Combine(agentDir, "extensions", FileName);
            var exists = Directory.Exists(agentDir);
            return new(label, path, exists, exists && Installed(path));
        }
    }

    /// <summary>The paths of a platform's own comparing: two spellings of one folder are one folder here.</summary>
    internal static StringComparer PathComparison => OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    public static bool Installed(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            var text = File.ReadAllText(path);
            return text.Contains(Marker, StringComparison.Ordinal) && text.Contains(Endpoint, StringComparison.Ordinal);
        }
        catch { return false; }
    }

    /// <summary>Adds (or removes) the hook in each folder that exists, so one failure doesn't leave the others without
    /// it; the first error is the one reported.</summary>
    public static string? ConfigureAll(bool install, int port, int timeoutSec, string? piAgentDir = null, string? gentleShellDir = null)
    {
        var targets = Targets(piAgentDir, gentleShellDir);
        // installing with no agent folder would report success for nothing written: name the folders it looked in.
        // removing with no folder is a success: there is nothing to delete.
        if (install && targets.All(t => !t.Exists))
        {
            var looked = targets.Select(t => Path.GetDirectoryName(Path.GetDirectoryName(t.Path))!);
            return $"No agent folder to install into: looked in {string.Join(" and ", looked)}";
        }
        string? error = null;
        foreach (var t in targets.Where(t => t.Exists))
        {
            var e = Configure(install, port, timeoutSec, t.Path, t.Label);
            if (e is not null) error ??= e;
        }
        return error;
    }

    /// <summary>Writes (or deletes) the extension file at <paramref name="path"/>: <paramref name="source"/> is the label
    /// the phone card carries, so Pi's and Gentle Shell's prompts stay apart.</summary>
    internal static string? Configure(bool install, int port, int timeoutSec, string path, string source)
    {
        try
        {
            if (!install)
            {
                // only ours is removed: a file someone else wrote there stays
                if (Installed(path)) File.Delete(path);
                return null;
            }
            if (File.Exists(path) && !Installed(path))
                return $"{path} is not PhoneBox's extension; move it away to install the hook";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // owner-only like the rest of what PhoneBox writes: the file is run as code by the agent. Written next to it
            // first (a dot name that doesn't end in .ts, so the agent never loads it) and then moved over it: a write that
            // fails halfway leaves the installed extension as it was, not an empty file the next Install calls foreign.
            var temp = Path.Combine(Path.GetDirectoryName(path)!, "." + Path.GetFileName(path) + ".tmp");
            try
            {
                AppPaths.WriteAllTextPrivate(temp, ExtensionText(port, timeoutSec, source));
                File.Move(temp, path, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>
    /// The Pi extension, written with the port and the seconds to answer it was installed with (the settings page says
    /// so). Its tool list is here rather than in the agent: a tool call that is not dangerous never makes a request.
    /// </summary>
    internal static string ExtensionText(int port, int timeoutSec, string source) => $$"""
{{Marker}}
// PhoneBox: ask on the phone before {{source}} runs a tool that changes something on this computer.
// Installed from PhoneBox's settings page; "Remove hook" there deletes this file.
//
// Fail-open: PhoneBox closed, no phone, or no answer in time, and the tool call goes ahead as usual.
const PHONEBOX_ENDPOINT = "http://127.0.0.1:{{port}}{{Endpoint}}";
const PHONEBOX_SOURCE = "{{source}}";
const PHONEBOX_TIMEOUT_MS = {{Math.Clamp(timeoutSec, 10, 3600) + 5}} * 1000;
// Pi's own tool names, mapped to the names the phone card shows. Reading is left alone.
const PHONEBOX_TOOLS: Record<string, string> = { bash: "Bash", write: "Write", edit: "Edit" };
// only the names above are dangerous: a name that merely exists on every object (toString, constructor) is not
// node:http rather than fetch: fetch goes through HTTP_PROXY when the runtime honours it, and a proxy must never see
// the command, the path or the file content this request carries. A loopback connection is made directly.
import http from "node:http";

function askPhoneBox(body: string, signal: AbortSignal): Promise<any> {
  return new Promise((resolve, reject) => {
    // host, port and path spelled out with a private Agent: no proxy is consulted, whatever the environment says
    const target = new URL(PHONEBOX_ENDPOINT);
    const req = http.request({
      host: target.hostname,
      port: target.port,
      path: target.pathname,
      method: "POST",
      headers: { "content-type": "application/json", "content-length": Buffer.byteLength(body) },
      agent: new http.Agent(),
      signal,
    }, (res) => {
      let raw = "";
      res.setEncoding("utf8");
      res.on("data", (chunk) => { raw += chunk; });
      res.on("end", () => { try { resolve(JSON.parse(raw)); } catch (e) { reject(e); } });
      // an answer cut off mid-body is not an answer: settle now, so the tool call goes ahead instead of waiting
      res.on("close", () => { if (!res.complete) reject(new Error("the answer was cut off")); });
      res.on("error", reject);
    });
    req.on("error", reject);
    req.end(body);
  });
}

export default function (pi: any) {
  // Pi passes the call's context too: Esc in Pi aborts it, and the phone's card goes with the call
  pi.on("tool_call", async (event: any, ctx: any) => {
    const tool = Object.hasOwn(PHONEBOX_TOOLS, event.toolName) ? PHONEBOX_TOOLS[event.toolName] : undefined;
    if (!tool) return;
    let answer: any;
    try {
      const aborted = AbortSignal.any([AbortSignal.timeout(PHONEBOX_TIMEOUT_MS), ctx?.signal].filter(Boolean));
      const body = await askPhoneBox(JSON.stringify({
        hook_event_name: "PermissionRequest",
        source: PHONEBOX_SOURCE,
        session_id: "",
        cwd: process.cwd(),
        tool_name: tool,
        tool_input: event.input,
      }), aborted);
      // PhoneBox answers Pi in Pi's own shape: only a Deny comes back as { block: true }
      answer = body?.block === true ? body : undefined;
    } catch {
      return; // no answer of any kind: the call goes on
    }
    if (answer) return { block: true, reason: answer.reason ?? "Denied from the PhoneBox panel." };
  });
}
""";

    /// <summary>
    /// One Pi tool call the extension sent. The phone shows it under Pi's or Gentle Shell's own label, and only a Deny
    /// is answered: everything else (Allow, no phone, the time ran out, the switch off) leaves the call alone.
    /// </summary>
    public static async Task<object?> HandleAsync(JsonElement input, ConfigStore cfg, ApprovalStore approvals,
        SessionMonitor sessions, CancellationToken aborted)
    {
        if (input.ValueKind != JsonValueKind.Object) return null;
        var source = Str(input, "source") == GentleShellSource ? GentleShellSource : PiSource;
        var c = cfg.Get();
        var on = source == GentleShellSource ? c.GentleShell.PhoneApprovals : c.Pi.PhoneApprovals;
        if (!on) { approvals.Skipped(source, "Ask on the phone is off"); return null; }
        var decision = await ClaudeHook.DecideAsync(input, cfg, approvals, sessions, aborted, source,
            sessionPrefix: null, allowQuestions: false, c.Claude.TimeoutSec);
        // allow, and every "no answer" case, leave the call as it was: this hook can stop a tool, never run one
        return decision == "deny"
            ? new { block = true, reason = "Denied from the PhoneBox panel." }
            : null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
