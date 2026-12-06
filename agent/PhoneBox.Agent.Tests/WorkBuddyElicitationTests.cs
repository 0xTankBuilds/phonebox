using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// WorkBuddy's Elicitation hook (workBuddy.answerElicitations, off by default): a form or
/// question the chat puts up while its user is away is shown on the phone as a question card
/// with the choice labels — the only text that leaves the computer — and the answer goes back
/// as hookSpecificOutput (action "accept", the answer under the schema field's name).
/// The input and output shapes here are read from the WorkBuddy 5.12.3 bundled engine
/// (versions/5.12.3/resources/app.asar.unpacked/cli/dist/codebuddy-lite-wb.mjs,
/// executeElicitationHooks), not wire-captured; oneOf and other forms were not observed and
/// fall back. Anything the parser does not recognize, a switch that is off, no phone or no
/// answer in time returns no output at all, and the engine treats an empty output as
/// malformed and cancels the form: the chat is never wedged, and the model goes on as if no
/// input had arrived.
/// </summary>
[Collection("Approval request expiry")] // shares the static PhoneLastSeen with ApprovalExpiryTests
public sealed class WorkBuddyElicitationTests : IDisposable
{
    private readonly long _phone = Interlocked.Read(ref ApprovalStore.PhoneLastSeen);
    private readonly string _dir = Directory.CreateTempSubdirectory("pb-workbuddy-elicit-").FullName;
    private readonly PushStore _events;

    public WorkBuddyElicitationTests()
    {
        _events = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "events.json"));
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, long.MaxValue);
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, _phone);
        _events.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    // the engine's real input: the question rides in "message" and the form in
    // "requested_schema" (shapes read from the bundled engine, see the header);
    // the fields this test does not exercise carry their usual values
    private const string Choose = """{"session_id":"chat-42","transcript_path":"C:\\Users\\me\\t.json","cwd":"C:\\Users\\me\\work\\app","hook_event_name":"Elicitation","mcp_server_name":"a2a","message":"Which framework?","requested_schema":{"type":"object","properties":{"framework":{"type":"string","enum":["React","Vue"]}}}}""";
    private const string Describe = """{"message":"Describe the task","requested_schema":{"type":"object","properties":{"task":{"type":"string"}}}}""";
    private const string A2A = """{"message":"Approve the exchange?","requested_schema":{"type":"object","properties":{}}}""";

    private ConfigStore Config(bool answerElicitations = true, bool phoneApprovals = true, bool gate = true)
    {
        var path = Path.Combine(_dir, "config.json");
        static string B(bool b) => b ? "true" : "false";
        var widget = gate ? """{"type":"sessions","options":{"workBuddyApprovals":true}}""" : """{"type":"sessions"}""";
        File.WriteAllText(path, "{\"workBuddy\":{\"phoneApprovals\":" + B(phoneApprovals)
            + ",\"answerElicitations\":" + B(answerElicitations) + ",\"onlyWhenAway\":false,\"timeoutSec\":30},"
            + "\"pages\":[{\"enabled\":true,\"widgets\":[" + widget + "]}]}");
        return new ConfigStore(path);
    }

    private ApprovalStore Store(ILogger<ApprovalStore>? log = null) =>
        new(_events, log ?? NullLogger<ApprovalStore>.Instance);
    private static SessionMonitor Sessions() => new(NullLogger<SessionMonitor>.Instance);

    private static async Task<Approval> CardAsync(ApprovalStore store)
    {
        for (var i = 0; i < 100; i++)
        {
            if (store.Snapshot() is [var card]) return card;
            await Task.Delay(20);
        }
        throw new TimeoutException("no card reached the phone");
    }

    [Fact]
    public void TheSwitchIsOffByDefault()
    {
        var w = new WorkBuddyConfig();
        Assert.False(w.AnswerElicitations);
        // a hand-edited 0 (or any other non-true value) reads as off, like ShowProgress's
        var path = Path.Combine(_dir, "hand.json");
        File.WriteAllText(path, "{\"workBuddy\":{\"answerElicitations\":0}}");
        Assert.False(new ConfigStore(path).Get().WorkBuddy.AnswerElicitations);
    }

    [Fact]
    public async Task AChoiceFormAnswersWithThePickedEnumValue()
    {
        var store = Store();
        var asking = WorkBuddyElicitation.HandleAsync(Json(Choose), Config(), store, Sessions(), CancellationToken.None);
        var card = await CardAsync(store);
        Assert.Equal("WorkBuddy", card.Source);
        Assert.Equal("question", card.Kind);
        Assert.Equal("Which framework?", card.Detail);
        Assert.Equal(new[] { "React", "Vue" }, card.Options!.Select(o => o.Label));
        Assert.Equal(card.Options!.Select(o => o.Label), card.Options.Select(o => o.Value)); // the card shows what comes back
        Assert.False(card.Custom);
        Assert.False(store.Decide(card.Id, "allow")); // a question card takes an answer, not Allow
        Assert.True(store.Decide(card.Id, "answer", "Vue"));

        // the engine's output shape: only hookSpecificOutput.action and
        // hookSpecificOutput.content, the answer keyed by the schema field's name
        var output = JsonSerializer.SerializeToElement(await asking)!;
        Assert.Equal("accept", output.GetProperty("hookSpecificOutput").GetProperty("action").GetString());
        Assert.Equal("Vue", output.GetProperty("hookSpecificOutput").GetProperty("content").GetProperty("framework").GetString());
        var raw = JsonSerializer.Serialize(output);
        Assert.Contains("\"hookSpecificOutput\"", raw);
        Assert.Contains("\"action\":\"accept\"", raw);
        Assert.Contains("\"framework\":\"Vue\"", raw);
    }

    [Fact]
    public async Task AStringFieldWithoutAnEnumTakesATypedAnswer()
    {
        var store = Store();
        var asking = WorkBuddyElicitation.HandleAsync(Json(Describe), Config(), store, Sessions(), CancellationToken.None);
        var card = await CardAsync(store);
        Assert.Null(card.Options);
        Assert.True(card.Custom); // nothing to pick: the phone's text field is the form
        Assert.True(store.Decide(card.Id, "answer", "feed the cat"));
        var output = JsonSerializer.SerializeToElement(await asking)!;
        Assert.Equal("feed the cat",
            output.GetProperty("hookSpecificOutput").GetProperty("content").GetProperty("task").GetString());
    }

    [Fact]
    public async Task TheCardCarriesNoPathAndNoSessionIdentity()
    {
        // the hook's other fields name the user's home folder and the chat, and a
        // schema's description is text the phone never needed: none of it leaves
        // the computer, whatever the input carries
        var store = Store();
        var asking = WorkBuddyElicitation.HandleAsync(
            Json("""{"session_id":"chat-42","cwd":"C:\\Users\\me\\work\\app","transcript_path":"C:\\Users\\me\\t.json","hook_event_name":"Elicitation","mcp_server_name":"a2a-server","mode":"agent","url":"https://inner.example/u-1","elicitation_id":"e-9","message":"Confirm?","requested_schema":{"type":"object","description":"SECRET-SCHEMA-DESC","properties":{"ok":{"type":"string","description":"SECRET-FIELD-DESC","enum":["Yes","No"]}}}}"""),
            Config(), store, Sessions(), CancellationToken.None);
        var card = await CardAsync(store);
        var json = JsonSerializer.Serialize(card);
        Assert.Equal("", card.Cwd);
        foreach (var secret in new[] { "chat-42", "me\\work", "t.json", "a2a-server", "inner.example", "e-9", "SECRET" })
            Assert.DoesNotContain(secret, json);
        Assert.True(store.Decide(card.Id, "answer", "Yes"));
        await asking;
    }

    [Fact]
    public async Task AChoiceTooLongToReadIsNotShown()
    {
        // the label is the answer: a value that would be cut is never shown
        // as a shorter label, for the cut string is not the enum value and
        // would answer the form wrong — the whole form is left to WorkBuddy.
        // The question itself is only read, so a long question is still cut
        var store = Store();
        var longQuestion = new string('q', WorkBuddyElicitation.MaxQuestion + 50);
        var longLabel = new string('l', WorkBuddyElicitation.MaxLabel + 50);
        var json = """{"message":"QQ","requested_schema":{"type":"object","properties":{"s":{"type":"string","enum":["LL"]}}}}"""
            .Replace("QQ", longQuestion).Replace("LL", longLabel);
        var asking = WorkBuddyElicitation.HandleAsync(Json(json), Config(), store, Sessions(), CancellationToken.None);
        // no card, no wait: the answer is settled at once, not after the card's lifetime
        Assert.True(asking.Wait(TimeSpan.FromSeconds(5)), "the handler should settle at once");
        Assert.Null(asking.Result);
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public void LabelsThatCollideOnceCutAreNotShown()
    {
        // two distinct enum values sharing their first MaxLabel - 1 characters
        // would become one string once cut: the card could not tell them
        // apart, and silently dropping one would take a real answer off the
        // phone — so the whole form falls back
        var store = Store();
        var shared = new string('x', WorkBuddyElicitation.MaxLabel - 1);
        var json = """{"message":"Pick?","requested_schema":{"type":"object","properties":{"pick":{"type":"string","enum":[A,B]}}}}"""
            .Replace("A", JsonSerializer.Serialize(shared + " first choice"))
            .Replace("B", JsonSerializer.Serialize(shared + " second choice"));
        var asking = WorkBuddyElicitation.HandleAsync(Json(json), Config(), store, Sessions(), CancellationToken.None);
        // no card, no wait: the answer is settled at once, not after the card's lifetime
        Assert.True(asking.Wait(TimeSpan.FromSeconds(5)), "the handler should settle at once");
        Assert.Null(asking.Result);
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public async Task MoreThanSixChoicesAreNotShown()
    {
        // a card offers at most MaxOptions choices: cutting the list would
        // hide the rest of the form's choices on the card, so the whole form
        // is left to WorkBuddy rather than silently dropping a choice
        var store = Store();
        var options = Enumerable.Range(0, 8).Select(i => $"opt {i}");
        var json = """{"message":"Pick?","requested_schema":{"type":"object","properties":{"pick":{"type":"string","enum":OPTS}}}}"""
            .Replace("OPTS", "[" + string.Join(",", options.Select(o => JsonSerializer.Serialize(o))) + "]");
        var asking = WorkBuddyElicitation.HandleAsync(Json(json), Config(), store, Sessions(), CancellationToken.None);
        Assert.True(asking.Wait(TimeSpan.FromSeconds(5)), "the handler should settle at once");
        Assert.Null(asking.Result);
        Assert.Empty(store.Snapshot());
    }

    [Theory]
    [InlineData("{}")] // nothing this reads
    [InlineData("""{"message":"Q?"}""")] // the engine always sends requested_schema; without it there is no form
    [InlineData("""{"requested_schema":{"type":"object","properties":{"s":{"type":"string","enum":["x"]}}}}""")] // no question text
    [InlineData("""{"message":"Q?","requested_schema":{"type":"string"}}""")] // not an object schema
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{}}}""")] // the A2A approval form
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{"a":{"type":"string","enum":["x"]},"b":{"type":"string"}}}}""")] // two fields
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{"n":{"type":"number"}}}}""")] // not a string field
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{"s":{"type":"string","enum":"nope"}}}}""")] // enum not a list
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{"s":{"type":"string","oneOf":[{"type":"string"}]}}}}""")] // an oneOf form
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{"s":{"type":"string","anyOf":[{"type":"string"}]}}}}""")] // an anyOf form
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{"s":{"type":"string","enum":[]}}}}""")] // empty enum
    [InlineData("""{"message":"Q?","requested_schema":{"type":"object","properties":{"s":{"type":"string","enum":[1,2]}}}}""")] // not all strings
    public async Task AnUnrecognizedShapeLeavesTheFormToWorkBuddy(string input)
    {
        var store = Store();
        var asking = WorkBuddyElicitation.HandleAsync(Json(input), Config(), store, Sessions(), CancellationToken.None);
        Assert.Null(await asking);
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public async Task TheA2AApprovalFormIsLeftToWorkBuddyWithAnAuditLine()
    {
        // the A2A approval flow's form has no field to answer: it is never
        // replaced by a typed card, and the skip is said in the log
        var log = new ListLogger<ApprovalStore>();
        var store = Store(log);
        var asking = WorkBuddyElicitation.HandleAsync(Json(A2A), Config(), store, Sessions(), CancellationToken.None);
        Assert.Null(await asking);
        Assert.Empty(store.Snapshot());
        Assert.Contains(log.Lines, l => l.Contains("A2A"));
    }

    [Fact]
    public async Task WithTheSwitchOffThereIsNoCardAtAll()
    {
        var store = Store();
        var asking = WorkBuddyElicitation.HandleAsync(
            Json(Choose), Config(answerElicitations: false), store, Sessions(), CancellationToken.None);
        Assert.Null(await asking);
        Assert.Empty(store.Snapshot());

        // the outer switch alone does not turn it on either
        asking = WorkBuddyElicitation.HandleAsync(
            Json(Choose), Config(answerElicitations: false, phoneApprovals: true), store, Sessions(), CancellationToken.None);
        Assert.Null(await asking);
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public async Task WithNoWidgetAllowingApprovalsThereIsNoCard()
    {
        var store = Store();
        var asking = WorkBuddyElicitation.HandleAsync(
            Json(Choose), Config(gate: false), store, Sessions(), CancellationToken.None);
        Assert.Null(await asking);
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public async Task NoAnswerLeavesTheFormToWorkBuddy()
    {
        var store = Store();
        var asking = WorkBuddyElicitation.HandleAsync(Json(Choose), Config(), store, Sessions(), CancellationToken.None);
        await CardAsync(store);
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, 0); // the phone is gone: the card runs to its time
        Assert.Null(await asking);
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public async Task ASwitchTurnedOffWhileTheCardWaitsDropsTheAnswer()
    {
        var store = Store();
        var cfg = Config();
        var asking = WorkBuddyElicitation.HandleAsync(Json(Choose), cfg, store, Sessions(), CancellationToken.None);
        var card = await CardAsync(store);
        Config(answerElicitations: false); // the same file, which cfg reads again
        File.SetLastWriteTimeUtc(Path.Combine(_dir, "config.json"), DateTime.UtcNow.AddMinutes(1));
        Assert.True(store.Decide(card.Id, "answer", "Vue"));
        Assert.Null(await asking); // no output: the engine cancels the form, the chat goes on
    }

    [Fact]
    public async Task TheTypedAnswerIsNeverLogged()
    {
        var log = new ListLogger<ApprovalStore>();
        var store = Store(log);
        var asking = WorkBuddyElicitation.HandleAsync(Json(Describe), Config(), store, Sessions(), CancellationToken.None);
        var card = await CardAsync(store);
        Assert.True(store.Decide(card.Id, "answer", "secret plan: move the backup offsite"));
        await asking;

        Assert.NotEmpty(log.Lines);
        Assert.DoesNotContain(log.Lines, l => l.Contains("secret plan"));
        // the question text is on the card the phone already saw, so it is fine to carry it
    }
}
