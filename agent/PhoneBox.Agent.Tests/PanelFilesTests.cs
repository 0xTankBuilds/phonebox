using PhoneBox.Agent;
using Xunit;

/// <summary>The local /panel/ route serves the panel's files, its widget modules and, in fonts/, only font files.</summary>
public class PanelFilesTests
{
    [Theory]
    [InlineData("index.html", "text/html; charset=utf-8")]
    [InlineData("main.js", "text/javascript; charset=utf-8")]
    [InlineData("theme-terminal.css", "text/css; charset=utf-8")]
    [InlineData("widgets/basic.js", "text/javascript; charset=utf-8")]
    [InlineData("fonts/JetBrainsMono.ttf", "font/ttf")]
    [InlineData("fonts/VT323-Regular.ttf", "font/ttf")]
    [InlineData("fonts/Some.Font.woff2", "font/woff2")]
    public void ServesThePanelItsWidgetsAndFonts(string file, string type) =>
        Assert.Equal(type, PanelFiles.ContentType(file));

    [Theory]
    [InlineData("fonts/OFL-VT323.txt")]          // a licence sits next to the fonts but is not a font
    [InlineData("fonts/theme-terminal.css")]
    [InlineData("fonts/../main.js")]
    [InlineData("fonts/..ttf")]
    [InlineData("fonts/a/b.ttf")]
    [InlineData("fonts/.ttf")]
    [InlineData("fonts/font.ttf\n")]
    [InlineData("../config.json")]
    [InlineData("..")]
    [InlineData("widgets/../../config.json")]
    [InlineData("other/file.js")]
    [InlineData("fonts\\font.ttf")]
    public void RejectsEverythingElse(string file) =>
        Assert.Null(PanelFiles.ContentType(file));
}
