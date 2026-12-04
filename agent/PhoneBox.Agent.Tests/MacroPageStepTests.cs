using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>A macro's page: step asks the phone for a page, like POST /api/goto/{page} (#1248).</summary>
[Collection("Macro recorders")]
public sealed class MacroPageStepTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("phonebox-macro-page-").FullName;
    private readonly List<string> _events = [];
    private readonly PushStore _push;

    public MacroPageStepTests()
    {
        _push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "push.json"));
        Shortcuts.TestKeys = k => _events.Add(k);
    }

    public void Dispose()
    {
        Shortcuts.TestKeys = null;
        _push.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private string? Macro(params string[] steps) =>
        Shortcuts.Execute(new Shortcut { Id = "m", Label = "m", Cmd = "builtin:macro", Steps = [.. steps] }, NullLogger.Instance,
            new AgentConfig(), push: _push, audio: new AudioControl(() => null));

    private PanelEvent[] Gotos() => [.. _push.Since(0).Where(e => e.Kind == "goto")];

    [Fact]
    public void APageStepAsksForThePageAtOnceAndTheMacroGoesOn()
    {
        Assert.Null(Macro("keys:a", "page:ai", "keys:b"));
        var e = Assert.Single(Gotos());
        Assert.Equal("ai", e.Data!.Value.GetProperty("page").GetString());
        Assert.Equal(0, e.Data.Value.GetProperty("countdown").GetInt32());
        Assert.True(e.Data.Value.GetProperty("now").GetBoolean());
        Assert.Equal(["a", "b"], _events);
    }

    [Fact]
    public void ANumberIsPassedOnForThePhoneToResolve()
    {
        Assert.Null(Macro("page:2"));
        Assert.Equal("2", Assert.Single(Gotos()).Data!.Value.GetProperty("page").GetString());
    }

    [Theory]
    [InlineData("page:next", "next")]
    [InlineData("page:Prev", "prev")]
    public void NextAndPrevStepLikeTheApi(string step, string dir)
    {
        Assert.Null(Macro(step));
        var data = Assert.Single(Gotos()).Data!.Value;
        Assert.Equal(dir, data.GetProperty("step").GetString());
        Assert.False(data.TryGetProperty("page", out _));
    }

    [Fact]
    public void AnEmptyPageStepFailsTheMacro()
    {
        Assert.Contains("page:", Macro("page:"));
        Assert.Empty(Gotos());
    }

    [Fact]
    public void APageStepInASkippedBlockAsksForNothing()
    {
        Assert.Null(Macro("if:muted", "page:ai", "endif"));
        Assert.Empty(Gotos());
    }
}
