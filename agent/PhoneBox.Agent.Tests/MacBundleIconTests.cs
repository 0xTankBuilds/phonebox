using PhoneBox.Agent;
using Xunit;

// #1218: a shortcut to an .app showed another icon from the bundle (Resolume Arena's Wire.icns) instead of its own
public sealed class MacBundleIconTests
{
    private static readonly string Res = Path.Combine("Apps", "Arena.app", "Contents", "Resources");
    private static readonly string[] Files = [Path.Combine(Res, "Wire.icns"), Path.Combine(Res, "Arena.icns")];

    private static string? Pick(string? named) =>
        UnixProc.BundleIcns(Res, named, f => Files.Contains(f), () => Files);

    [Theory]
    [InlineData("Arena")]
    [InlineData("Arena.icns")]
    [InlineData(" Arena.icns ")]
    public void TheIconInfoPlistNamesWins(string named) => Assert.Equal(Path.Combine(Res, "Arena.icns"), Pick(named));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Missing")]
    [InlineData(".icns")]
    public void WithoutAUsableNameTheShortestFileIsUsed(string? named) => Assert.Equal(Path.Combine(Res, "Wire.icns"), Pick(named));

    [Fact]
    public void ANamedPathCannotLeaveResources() =>
        Assert.Equal(Path.Combine(Res, "Arena.icns"), Pick(Path.Combine("..", "..", "..", "Other.app", "Arena")));

    [Fact]
    public void ABundleWithoutIconsHasNone() => Assert.Null(UnixProc.BundleIcns(Res, "Arena", _ => false, () => []));
}
