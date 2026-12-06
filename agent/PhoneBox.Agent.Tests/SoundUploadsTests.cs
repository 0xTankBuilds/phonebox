using System.Text;
using PhoneBox.Agent;
using Xunit;

public sealed class SoundUploadsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("phonebox-sound-uploads-").FullName;
    private readonly SoundUploads _uploads;

    public SoundUploadsTests() => _uploads = new SoundUploads(_dir);

    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch { } }

    private static byte[] Wav => [
        (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0x24, 0, 0, 0,
        (byte)'W', (byte)'A', (byte)'V', (byte)'E', 0, 0, 0, 0,
    ];

    private static byte[] Mp3 => [(byte)'I', (byte)'D', (byte)'3', 0x04, 0, 0, 0, 0, 0, 0];

    private static byte[] Ogg => [(byte)'O', (byte)'g', (byte)'g', (byte)'S', 0, 2, 0, 0];

    [Theory]
    [InlineData("finish", true)]
    [InlineData("approval", true)]
    [InlineData("notify", true)]
    [InlineData("other", false)]
    [InlineData("../finish", false)]
    [InlineData("", false)]
    public void OnlyTheThreeNotificationKindsAreAllowed(string kind, bool allowed)
    {
        Assert.Equal(allowed, SoundUploads.IsValidKind(kind));
    }

    [Fact]
    public void SavesAndReadsMp3WavAndOggAndReplacesOlderFormats()
    {
        Assert.Null(_uploads.Save("finish", "audio/wav", Wav));
        var wavRev = _uploads.Revision("finish");
        Assert.NotNull(wavRev);
        var readWav = _uploads.Read("finish");
        Assert.NotNull(readWav);
        Assert.Equal("audio/wav", readWav!.Value.ContentType);
        Assert.Equal(Wav, readWav.Value.Bytes);

        Assert.Null(_uploads.Save("finish", "audio/mpeg", Mp3));
        var mp3Rev = _uploads.Revision("finish");
        Assert.NotNull(mp3Rev);
        Assert.NotEqual(wavRev, mp3Rev);
        var readMp3 = _uploads.Read("finish");
        Assert.Equal("audio/mpeg", readMp3!.Value.ContentType);
        Assert.False(File.Exists(Path.Combine(_dir, "finish.wav")));

        Assert.Null(_uploads.Save("finish", "audio/ogg", Ogg));
        Assert.Equal("audio/ogg", _uploads.Read("finish")!.Value.ContentType);
        Assert.False(File.Exists(Path.Combine(_dir, "finish.mp3")));

        Assert.True(_uploads.Remove("finish"));
        Assert.Null(_uploads.Revision("finish"));
        Assert.Null(_uploads.Read("finish"));
    }

    [Fact]
    public void RejectsBadContentTypeBadMagicBytesEmptyAndOversizedFiles()
    {
        Assert.NotNull(_uploads.Save("notify", "text/plain", Encoding.UTF8.GetBytes("hello")));
        Assert.NotNull(_uploads.Save("notify", "audio/wav", Encoding.UTF8.GetBytes("not a wav file")));
        Assert.NotNull(_uploads.Save("notify", "audio/mpeg", []));
        Assert.NotNull(_uploads.Save("notify", "audio/ogg", null));
        Assert.NotNull(_uploads.Save("invalid", "audio/wav", Wav));
        Assert.Null(_uploads.Read("notify"));
    }

    [Fact]
    public async Task ReadBoundedAcceptsExactLimitAndRejectsOneByteOver()
    {
        var exact = new byte[SoundUploads.MaxBytes];
        Assert.Equal(SoundUploads.MaxBytes, (await SoundUploads.ReadBounded(new MemoryStream(exact)))!.Length);

        var over = new byte[SoundUploads.MaxBytes + 1];
        Assert.Null(await SoundUploads.ReadBounded(new MemoryStream(over)));
    }

    [Fact]
    public void LanAllowsPhoneSoundReadButKeepsSettingsSoundLocal()
    {
        Assert.True(Lan.AllowedOverLan("/api/sound/finish"));
        Assert.True(Lan.AllowedOverLan("/api/sound/approval"));
        Assert.True(Lan.AllowedOverLan("/api/sound/notify"));
        Assert.False(Lan.AllowedOverLan("/api/settings/sound"));
    }
}
