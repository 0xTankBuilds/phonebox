using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

/// <summary>A page's own picture for its photo background (#1328): settings, storage, upload, removal and what the phone gets.</summary>
public sealed class PagePictureTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("phonebox-page-picture-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];

    private string Pictures => Path.Combine(_dir, "page-pictures");

    private ConfigStore Config(string json)
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, json);
        return new ConfigStore(path);
    }

    private const string TwoPages = """
        {"pages":[
          {"id":"music","title":"Music","widgets":[],"photoBg":{"enabled":true,"dim":30,"blur":4,"source":"image"}},
          {"id":"home","title":"Home","widgets":[],"photoBg":{"enabled":true,"source":"photos"}}
        ]}
        """;

    [Fact]
    public void TheCropStaysInsideThePictureAndReachesThePhone()
    {
        var cfg = Config("""
            {"pages":[
              {"id":"a","title":"A","widgets":[],"photoBg":{"enabled":true,"source":"image","cropX":-3,"cropY":250,"cropZoom":9000}},
              {"id":"b","title":"B","widgets":[],"photoBg":{"enabled":true,"source":"image","cropX":12.5,"cropY":80,"cropZoom":20}},
              {"id":"c","title":"C","widgets":[],"photoBg":{"enabled":true,"source":"image"}}
            ]}
            """).Get();
        (double, double, double) Crop(string id) { var p = cfg.Pages.Single(p => p.Id == id).PhotoBg!; return (p.CropX, p.CropY, p.CropZoom); }
        Assert.Equal((0, 100, 400), Crop("a"));
        Assert.Equal((12.5, 80, 100), Crop("b"));
        Assert.Equal((50, 50, 100), Crop("c")); // unset: the middle, as before this option
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(cfg.ToPublic(pagePicture: _ => 1), ConfigStore.WriteOpts));
        var bg = doc.RootElement.GetProperty("pages").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "b").GetProperty("photoBg");
        Assert.Equal(12.5, bg.GetProperty("cropX").GetDouble());
    }

    [Fact]
    public void ThePhotoBackgroundIsNormalized()
    {
        var cfg = Config("""
            {"pages":[
              {"id":"a","title":"A","widgets":[],"photoBg":{"enabled":true,"dim":200,"blur":50,"source":"video"}},
              {"id":"b","title":"B","widgets":[],"photoBg":{"enabled":true,"dim":-5,"blur":-1,"source":"image"}},
              {"id":"c","title":"C","widgets":[],"photoBg":{"enabled":true}},
              {"id":"d","title":"D","widgets":[],"photoBg":{"enabled":false,"source":"image","blur":5}},
              {"id":"e","title":"E","widgets":[],"photoBg":{"enabled":false,"source":"photos"}}
            ]}
            """).Get();
        var a = cfg.Pages.Single(p => p.Id == "a").PhotoBg!;
        Assert.Equal((90, 20, "photos"), (a.Dim, a.Blur, a.Source)); // an unknown source reads as the Photo frame's pictures
        var b = cfg.Pages.Single(p => p.Id == "b").PhotoBg!;
        Assert.Equal((0, 0, "image"), (b.Dim, b.Blur, b.Source));
        var c = cfg.Pages.Single(p => p.Id == "c").PhotoBg!;
        Assert.Equal((45, 0, "photos"), (c.Dim, c.Blur, c.Source)); // the defaults, as before this option
        // off, a page's own picture keeps its options (turned on again, it comes back); the Photo frame's is dropped as before
        var d = cfg.Pages.Single(p => p.Id == "d").PhotoBg!;
        Assert.Equal((false, 5, "image"), (d.Enabled, d.Blur, d.Source));
        Assert.Null(cfg.Pages.Single(p => p.Id == "e").PhotoBg);
        // and it is off for the phone: no picture to load, and no folder scan
        var json = JsonSerializer.Serialize(cfg.ToPublic(pagePicture: _ => 1), ConfigStore.WriteOpts);
        using var doc = JsonDocument.Parse(json);
        var pd = doc.RootElement.GetProperty("pages").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "d");
        Assert.False(pd.TryGetProperty("pictureRev", out _));
        Assert.False(pd.GetProperty("photoBg").GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public void APicturePageNeedsNoPhotoFolderScan()
    {
        var cfg = Config("""{"pages":[{"id":"a","title":"A","widgets":[],"photoBg":{"enabled":true,"source":"image"}}]}""");
        Assert.False(new PhotoFrame(cfg, Microsoft.Extensions.Logging.Abstractions.NullLogger<PhotoFrame>.Instance).Shown());
        var photos = Config("""{"pages":[{"id":"a","title":"A","widgets":[],"photoBg":{"enabled":true}}]}""");
        Assert.True(new PhotoFrame(photos, Microsoft.Extensions.Logging.Abstractions.NullLogger<PhotoFrame>.Instance).Shown());
    }

    [Fact]
    public void ThePhoneGetsTheRevisionOnlyForAPageThatUsesItsPicture()
    {
        var cfg = Config(TwoPages).Get();
        // both pages have an upload; only the one whose source is "image" is told about it
        var json = JsonSerializer.Serialize(cfg.ToPublic(pagePicture: _ => 9019088123725100162), ConfigStore.WriteOpts);
        using var doc = JsonDocument.Parse(json);
        var pages = doc.RootElement.GetProperty("pages").EnumerateArray().ToDictionary(p => p.GetProperty("id").GetString()!);
        // as text: as a JavaScript number its last digits would be lost
        Assert.Equal("9019088123725100162", pages["music"].GetProperty("pictureRev").GetString());
        Assert.False(pages["home"].TryGetProperty("pictureRev", out _));
        var bg = pages["music"].GetProperty("photoBg");
        Assert.Equal("image", bg.GetProperty("source").GetString());
        Assert.Equal(4, bg.GetProperty("blur").GetInt32());

        // without an upload nothing is sent, so the panel keeps the wallpaper behind that page
        json = JsonSerializer.Serialize(cfg.ToPublic(pagePicture: _ => null), ConfigStore.WriteOpts);
        Assert.DoesNotContain("pictureRev", json);
    }

    [Fact]
    public void APictureIsSavedPerPageAndReplaced()
    {
        var store = new PagePictures(Pictures);
        Assert.Null(store.Revision("music"));
        Assert.Null(store.Save("music", Jpeg));
        var (bytes, type) = store.Read("music")!.Value;
        Assert.Equal(Jpeg, bytes);
        Assert.Equal("image/jpeg", type);
        Assert.True(File.Exists(Path.Combine(Pictures, "music.jpg")));
        Assert.Null(store.Read("home")); // one page's picture is not another's
        var first = store.Revision("music");
        Assert.Equal(first, new PagePictures(Pictures).Revision("music")); // the same after a restart

        Assert.Null(store.Save("music", Png));
        Assert.Equal("image/png", store.Read("music")!.Value.ContentType);
        Assert.NotEqual(first, store.Revision("music"));
        Assert.False(File.Exists(Path.Combine(Pictures, "music.jpg"))); // the other format went
    }

    [Theory]
    [InlineData(new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' })]           // GIF
    [InlineData(new byte[] { (byte)'<', (byte)'s', (byte)'v', (byte)'g', (byte)' ', (byte)'/', (byte)'>' })] // SVG: nothing scriptable
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 })]
    public void OtherFilesAreRefused(byte[] bytes)
    {
        var store = new PagePictures(Pictures);
        Assert.Contains("Only JPEG, PNG or WEBP", store.Save("music", bytes));
        Assert.Contains("empty", store.Save("music", []));
        Assert.Contains("larger than 4 MB", store.Save("music", null));
        Assert.Null(store.Read("music"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../config")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("Music")]
    [InlineData("music.jpg")]
    public void AnythingButAPageIdIsNeverAPath(string id)
    {
        var store = new PagePictures(Pictures);
        Assert.Equal("Unknown page", store.Save(id, Png));
        Assert.Null(store.Read(id));
        Assert.Null(store.Revision(id));
        Assert.False(Directory.Exists(Pictures) && Directory.EnumerateFileSystemEntries(Pictures).Any());
    }

    [Fact]
    public void RemovingAndCleaningUp()
    {
        var store = new PagePictures(Pictures);
        Assert.Null(store.Save("music", Png));
        Assert.Null(store.Save("home", Jpeg));
        Assert.Null(store.Remove("music"));
        Assert.Null(store.Read("music"));
        Assert.Null(store.Remove("music")); // nothing left to remove is not an error

        Assert.Null(store.Save("music", Png));
        File.WriteAllText(Path.Combine(Pictures, "music.jpg.tmp"), "upload in progress");
        store.Cleanup(() => ["music"]); // "home" was removed from the settings
        Assert.Null(store.Read("home"));
        Assert.False(File.Exists(Path.Combine(Pictures, "home.jpg")));
        Assert.NotNull(store.Read("music"));
        Assert.True(File.Exists(Path.Combine(Pictures, "music.jpg.tmp"))); // never an orphan: left alone
    }

    [Fact]
    public async Task UploadNeedsASavedPageAndBumpsTheVersion()
    {
        var cfg = Config(TwoPages);
        var store = new PagePictures(Pictures);
        var wallpaper = new WallpaperStore(_dir);

        var unknown = await Program.UploadWallpaperAsync(Request(Png, cfg.VersionText), cfg, wallpaper, store, "new-page");
        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsAssignableFrom<IStatusCodeHttpResult>(unknown).StatusCode);

        var bad = await Program.UploadWallpaperAsync(Request([1, 2, 3], cfg.VersionText), cfg, wallpaper, store, "music");
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(bad).StatusCode);

        var before = cfg.Version;
        var ok = await Program.UploadWallpaperAsync(Request(Png, cfg.VersionText), cfg, wallpaper, store, "music");
        Assert.Equal(StatusCodes.Status200OK, Assert.IsAssignableFrom<IStatusCodeHttpResult>(ok).StatusCode);
        Assert.True(cfg.Version > before); // the phones load the config, and with it the new revision
        Assert.NotNull(store.Read("music"));
        Assert.Null(wallpaper.Read()); // the wallpaper behind every page is untouched

        var stale = await Program.UploadWallpaperAsync(Request(Jpeg, before.ToString()), cfg, wallpaper, store, "music");
        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsAssignableFrom<IStatusCodeHttpResult>(stale).StatusCode);
        Assert.Equal("image/png", store.Read("music")!.Value.ContentType);
    }

    [Fact]
    public void AnUploadForAPageThatGoesAwayIsDeletedOnSave()
    {
        var cfg = Config(TwoPages);
        var store = new PagePictures(Pictures);
        Assert.Null(store.Save("music", Png));
        Assert.Null(cfg.Save("""{"pages":[{"id":"home","title":"Home","widgets":[]}]}""", cfg.Version, out _));
        store.Cleanup(() => cfg.Get().Pages.Select(p => p.Id)); // as PUT /api/settings does after a save
        Assert.Null(store.Read("music"));
    }

    [Fact]
    public void ARemovedPageLosesItsPictureEvenWhenANewPageGetsItsId()
    {
        var cfg = Config(TwoPages);
        var store = new PagePictures(Pictures);
        Assert.Null(store.Save("music", Png));
        Assert.Null(store.Save("home", Jpeg));
        var before = cfg.Get().Pages.Select(p => p.Id).ToList();
        // the settings page removed Music and added a new page titled Music (no id yet): the save gives it "music"
        const string body = """{"pages":[{"id":"home","title":"Home","widgets":[]},{"id":"","title":"Music","widgets":[]}]}""";
        Assert.Null(cfg.Save(body, cfg.Version, out _));
        Assert.Contains("music", cfg.Get().Pages.Select(p => p.Id));
        store.SettingsSaved(before, Kept(body), () => cfg.Get().Pages.Select(p => p.Id));
        Assert.Null(store.Read("music")); // the new page starts without the old one's picture
        Assert.NotNull(store.Read("home"));
    }

    // as PUT /api/settings works out the ids a save kept: the explicit ids it was sent, as the settings store them
    private static IEnumerable<string> Kept(string body) =>
        (JsonSerializer.Deserialize<AgentConfig>(body, ConfigStore.ReadOpts)!.Pages ?? []).Where(p => p is not null)
            .Select(p => ConfigStore.ExplicitPageId(p.Id)).Where(id => id != "");

    [Fact]
    public void AnIdSentInAnotherSpellingKeepsItsPicture()
    {
        var cfg = Config(TwoPages);
        var store = new PagePictures(Pictures);
        Assert.Null(store.Save("music", Png));
        var before = cfg.Get().Pages.Select(p => p.Id).ToList();
        // a script that sends " Music " (and a null entry): the settings store it as "music", so its picture stays
        const string body = """{"pages":[null,{"id":" Music ","title":"Music","widgets":[]},{"id":"home","title":"Home","widgets":[]}]}""";
        Assert.Null(cfg.Save(body, cfg.Version, out _));
        Assert.Contains("music", cfg.Get().Pages.Select(p => p.Id));
        store.SettingsSaved(before, Kept(body), () => cfg.Get().Pages.Select(p => p.Id));
        Assert.NotNull(store.Read("music"));
    }

    [Fact]
    public void AVeryLongPageIdGetsAShortFileOfItsOwn()
    {
        var store = new PagePictures(Pictures);
        var a = new string('a', 150);
        var b = new string('a', 149) + "b"; // the same start
        Assert.Null(store.Save(a, Png));
        Assert.Null(store.Save(b, Jpeg));
        Assert.Equal("image/png", store.Read(a)!.Value.ContentType);
        Assert.Equal("image/jpeg", store.Read(b)!.Value.ContentType);
        Assert.All(Directory.EnumerateFiles(Pictures), f => Assert.True(Path.GetFileNameWithoutExtension(f).Length <= PagePictures.MaxNameLength));
        store.Cleanup(() => [a]); // b's page is gone: its picture goes, a's stays
        Assert.NotNull(store.Read(a));
        Assert.Null(store.Read(b));
        Assert.Single(Directory.EnumerateFiles(Pictures));
    }

    [Fact]
    public void ALongPageIdNeverSharesAFileWithTheIdItIsShortenedTo()
    {
        var store = new PagePictures(Pictures);
        var longId = new string('a', 101);
        var shortId = PagePictures.Name(longId).Replace('_', '-'); // a page id that looks just like the shortened name
        Assert.True(PagePictures.ValidId(shortId));
        Assert.Equal(PagePictures.MaxNameLength, shortId.Length);
        Assert.Null(store.Save(longId, Png));
        Assert.Null(store.Save(shortId, Jpeg));
        Assert.Equal("image/png", store.Read(longId)!.Value.ContentType);
        Assert.Equal("image/jpeg", store.Read(shortId)!.Value.ContentType);
        Assert.Null(store.Remove(shortId));
        Assert.NotNull(store.Read(longId));
        store.Cleanup(() => [longId]); // the shortened name is recognized as the long page's own
        Assert.NotNull(store.Read(longId));
    }

    [Fact]
    public void APictureThatCouldNotBeDeletedIsNeverServedAgain()
    {
        if (!OperatingSystem.IsWindows()) return; // other systems delete an open file
        var cfg = Config(TwoPages);
        var store = new PagePictures(Pictures);
        Assert.Null(store.Save("music", Png));
        var file = Path.Combine(Pictures, "music.png");
        var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            // Music removed and a new page given its id in the same save, while the old file is held open
            var before = cfg.Get().Pages.Select(p => p.Id).ToList();
            const string body = """{"pages":[{"id":"home","title":"Home","widgets":[]},{"id":"","title":"Music","widgets":[]}]}""";
            Assert.Null(cfg.Save(body, cfg.Version, out _));
            store.SettingsSaved(before, Kept(body), () => cfg.Get().Pages.Select(p => p.Id));
            Assert.True(File.Exists(file));
            Assert.Null(store.Read("music"));                       // not served to the new page
            Assert.Null(new PagePictures(Pictures).Read("music"));  // nor after a restart
            Assert.Null(store.Revision("music"));
        }
        finally { held.Dispose(); }
        Assert.Null(store.Read("music"));  // deleted now that it can be, and still not served
        Assert.False(File.Exists(file));
        Assert.Null(store.Save("music", Jpeg)); // the new page can have a picture of its own
        Assert.Equal("image/jpeg", store.Read("music")!.Value.ContentType);
    }

    [Fact]
    public void AStaleMarkerThatCannotBeWrittenStillHidesTheOldPicture()
    {
        if (!OperatingSystem.IsWindows()) return; // other systems delete an open file
        var store = new PagePictures(Pictures);
        Assert.Null(store.Save("music", Png));
        var file = Path.Combine(Pictures, "music.png");
        // A directory where the marker goes makes writing it fail, as a read-only folder would.
        Directory.CreateDirectory(Path.Combine(Pictures, "music.png.stale"));
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.NotNull(store.Remove("music")); // the picture is held open, and so is its marker path
        Assert.Null(store.Read("music"));      // the in-memory guard still hides it
        Assert.Null(store.Revision("music"));
    }

    [Fact]
    public void ErrorsNameThePagePicture()
    {
        var store = new PagePictures(Pictures);
        Assert.Null(store.Save("music", Png));
        var file = Path.Combine(Pictures, "music.png");
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None); // open elsewhere (Windows)
        if (!OperatingSystem.IsWindows()) return; // other systems delete an open file
        Assert.Equal("The page picture is in use and could not be removed. Try again in a moment.", store.Remove("music"));
    }

    [Fact]
    public void ThePhoneResponse()
    {
        var cfg = Config(TwoPages);
        var store = new PagePictures(Pictures);
        var wallpaper = new WallpaperStore(_dir);
        Assert.Null(store.Save("music", Png));
        var rev = store.Revision("music")!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var res = new DefaultHttpContext().Response;
        var file = Assert.IsType<FileContentHttpResult>(Program.WallpaperFile(wallpaper, store, cfg, res, rev, "music"));
        Assert.Equal("image/png", file.ContentType);
        Assert.Equal(Png, file.FileContents.ToArray());
        Assert.Equal("private, max-age=31536000, immutable", res.Headers.CacheControl.ToString()); // cached like the wallpaper
        Assert.Equal("nosniff", res.Headers.XContentTypeOptions.ToString());

        // another revision (an upload since the config was read) is never kept under this address
        res = new DefaultHttpContext().Response;
        Assert.IsType<FileContentHttpResult>(Program.WallpaperFile(wallpaper, store, cfg, res, "42", "music"));
        Assert.Equal("no-store", res.Headers.CacheControl.ToString());

        // a page without its own picture, a page that is not in the settings, and anything that is not a page id
        foreach (var page in new[] { "home", "gone", "../config" })
            Assert.IsType<NotFound>(Program.WallpaperFile(wallpaper, store, cfg, new DefaultHttpContext().Response, null, page));
        // without ?page= it is still the wallpaper, which this test never uploaded
        Assert.IsType<NotFound>(Program.WallpaperFile(wallpaper, store, cfg, new DefaultHttpContext().Response, null, null));

        // read by the phone over Wi-Fi; uploading and removing stay on this computer
        Assert.True(Lan.AllowedOverLan(new PathString("/api/wallpaper")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/settings/wallpaper")));
    }

    private static HttpRequest Request(byte[] body, string version)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Body = new MemoryStream(body);
        ctx.Request.Headers["X-Config-Version"] = version;
        return ctx.Request;
    }
}
