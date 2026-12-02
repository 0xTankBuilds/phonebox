using PhoneBox.Agent;
using Xunit;

/// <summary>Which MPRIS player Now Playing shows and controls on Linux, from <c>playerctl --all-players metadata</c>.</summary>
public sealed class LinuxMediaPlayerTests
{
    private static string Line(string instance, string status, string title, string name) =>
        $"{instance}\t{status}\t{title}\tArtist\tAlbum\t1000000\t200000000\thttps://example.com/a.jpg\t{name}";

    [Fact]
    public void APlayingPlayerWinsOverAPausedOneListedFirst()
    {
        // without playerctld, playerctl's default player is the first one: a paused tab hid the music
        var lines = Line("chromium.instance42", "Paused", "Old tab", "chromium") + "\n" + Line("spotify", "Playing", "Song", "spotify") + "\n";
        var f = MediaMonitor.PickPlayer(lines, null)!;
        Assert.Equal("spotify", f[0]);
        Assert.Equal("Song", f[2]);
    }

    [Fact]
    public void TheShownPlayerStaysWhilePlayingAndAfterItPauses()
    {
        var both = Line("firefox.instance_1_9", "Playing", "Video", "firefox") + "\n" + Line("vlc", "Playing", "Film", "vlc");
        Assert.Equal("vlc", MediaMonitor.PickPlayer(both, "vlc")![0]);  // two playing: no flipping between them
        var paused = Line("firefox.instance_1_9", "Stopped", "Video", "firefox") + "\n" + Line("vlc", "Paused", "Film", "vlc");
        Assert.Equal("vlc", MediaMonitor.PickPlayer(paused, "vlc")![0]); // paused: still the one to resume
        Assert.Equal("firefox.instance_1_9", MediaMonitor.PickPlayer(paused, "gone")![0]); // gone: the first
    }

    private static string NoLength(string instance, string status, string title, string name) =>
        $"{instance}\t{status}\t{title}\tArtist\t\t0\t\tfile:///tmp/a.png\t{name}";

    [Fact]
    public void APlayingPlayerWithALengthWinsOverOneWithout()
    {
        // Firefox's own MPRIS player has no length; KDE's Plasma Integration add-on publishes the same tab with one (#932)
        var lines = NoLength("firefox.instance_1_9", "Playing", "Video", "firefox") + "\n"
            + Line("plasma-browser-integration", "Playing", "(3) Video - YouTube", "plasma-browser-integration");
        Assert.Equal("plasma-browser-integration", MediaMonitor.PickPlayer(lines, null)![0]);
        Assert.Equal("plasma-browser-integration", MediaMonitor.PickPlayer(lines, "gone")![0]);
        // only playing ones count: a paused player with a length does not beat one that plays
        var paused = NoLength("firefox.instance_1_9", "Playing", "Video", "firefox") + "\n" + Line("vlc", "Paused", "Film", "vlc");
        Assert.Equal("firefox.instance_1_9", MediaMonitor.PickPlayer(paused, null)![0]);
    }

    [Fact]
    public void AShownPlayerWithoutALengthIsKeptWhileItPlays()
    {
        // another playing player with a length, but something else: no switching
        var lines = NoLength("firefox.instance_1_9", "Playing", "Video", "firefox") + "\n" + Line("vlc", "Playing", "Film", "vlc");
        Assert.Equal("firefox.instance_1_9", MediaMonitor.PickPlayer(lines, "firefox.instance_1_9")![0]);
        // the shown one with a length stays too, whoever else plays
        var both = NoLength("firefox.instance_1_9", "Playing", "Video", "firefox") + "\n" + Line("vlc", "Playing", "Video", "vlc");
        Assert.Equal("vlc", MediaMonitor.PickPlayer(both, "vlc")![0]);
        // an empty title is not the same thing as any other
        var untitled = NoLength("firefox.instance_1_9", "Playing", "", "firefox") + "\n" + Line("vlc", "Playing", "Film", "vlc");
        Assert.Equal("firefox.instance_1_9", MediaMonitor.PickPlayer(untitled, "firefox.instance_1_9")![0]);
    }

    [Theory]
    [InlineData("200000000", 200_000)]
    [InlineData("0", 0)]
    [InlineData("", 0)]
    [InlineData("nope", 0)]
    [InlineData("-1", 0)]
    [InlineData("9223372036854775807", 0)] // Chromium's live-stream sentinel (long.MaxValue microseconds)
    public void AnUnusableMprisLengthIsNoLength(string raw, long ms) =>
        Assert.Equal(ms, MediaMonitor.MprisLengthMs(raw));

    [Fact]
    public void AChromiumLiveSentinelDoesNotCountAsALength()
    {
        // both playing and nothing shown yet: the song with a real length wins over a live stream whose length is a sentinel
        var live = "chromium.instance1\tPlaying\tStream\tChannel\t\t1000\t9223372036854775807\thttps://example.com/a.jpg\tchromium";
        var song = Line("spotify", "Playing", "Song", "spotify");
        Assert.Equal("spotify", MediaMonitor.PickPlayer(live + "\n" + song, null)![0]);
        // on its own the live stream is still the player to show; the snapshot length is what drops the timeline
        Assert.Equal("chromium.instance1", MediaMonitor.PickPlayer(live, null)![0]);
        Assert.Equal(0, MediaMonitor.MprisLengthMs("9223372036854775807"));
    }

    [Fact]
    public void AShownPlayerWithoutALengthStaysEvenForASimilarTitle()
    {
        // the shown player stays while it plays: a title that holds the shown one's ("Live" in "Live at …") may be
        // something else entirely, so it is no reason to switch
        var lines = NoLength("firefox.instance_1_9", "Playing", "Live", "firefox") + "\n"
            + Line("spotify", "Playing", "Live at Wembley", "spotify");
        Assert.Equal("firefox.instance_1_9", MediaMonitor.PickPlayer(lines, "firefox.instance_1_9")![0]);
        // once it stops playing, the playing one with a length is taken
        var stopped = NoLength("firefox.instance_1_9", "Paused", "Live", "firefox") + "\n"
            + Line("spotify", "Playing", "Live at Wembley", "spotify");
        Assert.Equal("spotify", MediaMonitor.PickPlayer(stopped, "firefox.instance_1_9")![0]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("No players found\n")]
    [InlineData("vlc\tPlaying\tonly three")]
    public void NoCompleteLineIsNothingPlaying(string? lines) => Assert.Null(MediaMonitor.PickPlayer(lines, null));

    [Fact]
    public void ATitleWithATabLeftAsIsStillParsesTheOtherPlayers()
    {
        var lines = "broken\n" + Line("mpv", "Playing", "Track", "mpv");
        Assert.Equal("mpv", MediaMonitor.PickPlayer(lines, null)![0]);
    }

    [Theory]
    [InlineData("firefox", "Firefox")]
    [InlineData("chromium", "Chromium")]
    [InlineData("vlc", "VLC")]
    [InlineData("plasma-browser-integration", "Browser")]
    [InlineData("kdeconnect", "KDE Connect")]
    [InlineData("spotify", "Spotify")]
    [InlineData("elisa", "Elisa")]
    [InlineData("", "Player")]
    public void ThePlayerNameReadsAsTheApp(string name, string app) => Assert.Equal(app, MediaMonitor.PlayerApp(name));

    [Fact]
    public void ControlsGoToTheShownPlayer()
    {
        Assert.Equal(["--player", "firefox.instance_1_9", "play-pause"], MediaMonitor.PlayerctlArgs("firefox.instance_1_9", "play-pause"));
        Assert.Equal(["next"], MediaMonitor.PlayerctlArgs(null, "next"));
    }

    [Fact]
    public void AFailingPlayerAfterACompleteLineKeepsTheOneThatAnswered()
    {
        if (OperatingSystem.IsWindows()) return;
        // playerctl --all-players prints the players it read, then exits 1 when another one fails (a player leaving the
        // bus): Now Playing keeps the one that answered, and a half-written line does not count
        var printed = Line("spotify", "Playing", "Song", "spotify") + "\nvlc\tPlay";
        string[] script = ["-c", "printf '%s' \"$1\"; echo 'Could not execute command: player vanished' >&2; exit 1", "sh", printed];
        Assert.Null(Sh.Run("/bin/sh", script)); // a control command still fails on a nonzero exit
        var kept = Sh.RunKeepingOutput("/bin/sh", script);
        Assert.Equal(printed, kept);
        var f = MediaMonitor.PickPlayer(kept, null)!;
        Assert.Equal("spotify", f[0]);
        Assert.Equal("Song", f[2]);
    }

    [Fact]
    public void AMissingToolKeepsNoOutput() => Assert.Null(Sh.RunKeepingOutput("/nonexistent/playerctl", "metadata"));
}
