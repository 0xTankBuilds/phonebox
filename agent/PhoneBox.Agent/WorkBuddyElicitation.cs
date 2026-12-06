using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// WorkBuddy's Elicitation hook: a form or question the chat puts up while its user is away, which
/// otherwise just hangs the chat as "waiting" on the phone's session row. When the switches are on,
/// the question text and the option labels are all that leaves this computer — no conversation
/// context, no prompt text and no descriptions. The input and output shapes are read from the
/// WorkBuddy 5.12.3 bundled engine (versions/5.12.3/resources/app.asar.unpacked/cli/dist/
/// codebuddy-lite-wb.mjs, executeElicitationHooks), not wire-captured. The hook receives the
/// question as "message" and the form as "requested_schema"; the engine reads back only
/// hookSpecificOutput.action ("accept") and hookSpecificOutput.content, the answer keyed by the
/// schema's property name. oneOf and other forms were not observed and fall back: anything this
/// does not recognize answers with no output at all, and the engine treats the empty output as
/// malformed and cancels the form — the chat is never wedged, and the model goes on as if no
/// input had arrived. The typed answer goes back but is never logged; the question and the
/// labels land in the approval card the phone already sees.
/// </summary>
internal static class WorkBuddyElicitation
{
    /// <summary>Tighter caps than Claude's question cards: the text is written by another program and
    /// is only for a glance on the phone. A choice past a cap is never cut — the
    /// label is the answer, and a cut string would answer the form wrong — so a
    /// form that does not fit a card is left to WorkBuddy.</summary>
    internal const int MaxQuestion = 300, MaxLabel = 80, MaxOptions = 6;

    internal static async Task<object?> HandleAsync(JsonElement input, ConfigStore cfg, ApprovalStore approvals,
        SessionMonitor sessions, CancellationToken aborted)
    {
        // Off, or nothing recognizable: no output at all, so the engine cancels the form and
        // the chat goes on. The switches are read again once the answer is in, the way Claude's are.
        if (input.ValueKind != JsonValueKind.Object)
        {
            approvals.Skipped("WorkBuddy", "the elicitation input is not a JSON object, so the form is left to WorkBuddy");
            return null;
        }
        var w = cfg.Get().WorkBuddy;
        if (!w.PhoneApprovals || !w.AnswerElicitations) return null; // off: no card, no wait, no log line
        // the same per-widget gate the permission hook goes through: a card may only be
        // offered while an enabled page's sessions widget allows WorkBuddy approvals, and
        // the gate is checked again before an answer is accepted — a widget disabled
        // while the card waited drops the answer (the card on the phone is a guard
        // rail; the checks here are the security ones)
        if (!WorkBuddyHook.Allowed(cfg.Get()))
        {
            approvals.Skipped("WorkBuddy", "No enabled AI sessions widget allows WorkBuddy phone approvals");
            return null;
        }
        if (w.OnlyWhenAway && Idle.Seconds() < 60)
        { approvals.Skipped("WorkBuddy", "the computer is in use (Only when I am away)"); return null; }
        // the question text: "message" in the engine's input shape
        if (Str(input, "message") is not { Length: > 0 } question)
        {
            approvals.Skipped("WorkBuddy", "the elicitation carries no question text this reads, so the form is left to WorkBuddy");
            return null;
        }
        // the form: "requested_schema" with exactly one string property — an "enum" of
        // choices to pick from, or no enum and a typed answer instead. An empty
        // "properties" is the A2A approval form: WorkBuddy's own dialog, never
        // answered by a typed card here.
        if (ReadForm(input, out var field, out var choices) is { } why)
        {
            approvals.Skipped("WorkBuddy", why);
            return null;
        }

        question = question.Length > MaxQuestion ? question[..(MaxQuestion - 1)] + "…" : question;
        // the cwd and the session id stay on this computer: they name the user's home
        // folder and the chat, and the card is about the question, not about where it
        // was asked. The session id is read only to find the project: the project is
        // the workspace's own display name (a name the user gave, already
        // phone-visible on the sessions rows), or nothing.
        var sessionId = Str(input, "session_id") ?? "";
        var project = sessions.Snapshot().FirstOrDefault(s => s.Id == "workbuddy:" + sessionId)?.Name ?? "";
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var a = new Approval(ApprovalStore.NewId(), "WorkBuddy", "", project,
            "", "WorkBuddy has a question", question, null,
            now, now + Math.Clamp(w.TimeoutSec, 10, 3600) * 1000L, "question",
            Options: choices is { Count: > 0 } ? choices.ToArray() : null, Custom: choices is null);
        // no phone, or no answer in time: null, and the engine cancels the form
        var answer = await approvals.AskAsync(a, aborted);
        if (answer is null) return null;
        var after = cfg.Get().WorkBuddy;
        if (!after.PhoneApprovals || !after.AnswerElicitations || !WorkBuddyHook.Allowed(cfg.Get()))
        {
            approvals.Skipped("WorkBuddy", "a switch for answers on the phone was turned off while the card waited; the answer is dropped");
            return null;
        }
        // The engine reads back only the action and the answer, keyed by the schema's
        // property name. The answer is the picked enum value or the typed text; a
        // value never leaves here.
        return new
        {
            hookSpecificOutput = new
            {
                action = "accept",
                content = new Dictionary<string, string> { [field] = answer },
            },
        };
    }

    /// <summary>
    /// The form the engine sends: "requested_schema", an object schema whose "properties" hold
    /// exactly one field of type "string" — with a non-empty "enum" of strings (the choices,
    /// and the card's labels are the values themselves) or without one and without an
    /// oneOf/anyOf (the phone types the answer). The field's name is the key the answer goes
    /// back under. A null error with null choices means the typed-input form; a non-null
    /// error is why the form is not one this reads.
    /// </summary>
    private static string? ReadForm(JsonElement input, out string field, out List<ApprovalOption>? choices)
    {
        field = "";
        choices = null;
        if (!input.TryGetProperty("requested_schema", out var schema))
            return "the elicitation carries no requested_schema, so the form is left to WorkBuddy";
        if (schema.ValueKind != JsonValueKind.Object || Str(schema, "type") != "object"
            || !schema.TryGetProperty("properties", out var props) || props.ValueKind != JsonValueKind.Object)
            return "the elicitation's requested_schema is not an object schema this reads, so the form is left to WorkBuddy";
        var fields = props.EnumerateObject().ToList();
        if (fields.Count == 0)
            return "the form's schema has no properties (the A2A approval form, which stays WorkBuddy's own), so the form is left to WorkBuddy";
        if (fields.Count > 1)
            return "the form's schema has more than one field, which is not a form this reads, so the form is left to WorkBuddy";
        field = fields[0].Name;
        var spec = fields[0].Value;
        if (spec.ValueKind != JsonValueKind.Object || Str(spec, "type") != "string")
        {
            field = "";
            return "the form's only field is not a string field this reads, so the form is left to WorkBuddy";
        }
        // an oneOf/anyOf field is a form of another shape the engine can put up:
        // not observed in its real input, so not answered here
        if (spec.TryGetProperty("oneOf", out _) || spec.TryGetProperty("anyOf", out _))
            return "the form's only field is an oneOf/anyOf form, which is not one this handler answers, so the form is left to WorkBuddy";
        if (!spec.TryGetProperty("enum", out var offered)) return null; // no enum: the phone types the answer
        if (offered.ValueKind != JsonValueKind.Array)
        {
            field = "";
            return "the form's choices are not a list this reads, so the form is left to WorkBuddy";
        }
        var values = offered.EnumerateArray().ToList();
        if (values.Count == 0 || values.Any(v => v.ValueKind != JsonValueKind.String))
        {
            field = "";
            return "the form's choices are not a non-empty list of strings this reads, so the form is left to WorkBuddy";
        }
        // a card offers at most MaxOptions choices: a form with more would
        // hide the rest of its choices on the card, so the whole form is
        // left to WorkBuddy rather than silently dropping a choice
        if (values.Count > MaxOptions)
        {
            field = "";
            return "the form has more than six choices, which is more than a card can offer, so the form is left to WorkBuddy";
        }
        var options = new List<ApprovalOption>();
        foreach (var v in values)
        {
            // the label is the value: the card shows what comes back, no
            // mapping, and a value that would be cut is never shown as a
            // shorter label — the cut string is not the enum value, so it
            // would answer the form wrong. A card cannot show this choice,
            // and two choices that read the same once cut cannot both be
            // picked — either way the form is not one this handler can
            // show, so no output rather than a dropped or a wrong choice
            var label = v.GetString()!;
            if (label.Length > MaxLabel)
            {
                field = "";
                return "a choice is longer than a card can show, so the form is left to WorkBuddy";
            }
            if (options.Any(x => x.Value == label))
            {
                field = "";
                return "two of the form's choices read the same once the labels are capped, so the form is left to WorkBuddy";
            }
            options.Add(new ApprovalOption(label, label, null));
        }
        choices = options;
        return null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;
}
