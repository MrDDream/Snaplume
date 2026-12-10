using Snaplume.Core;
using Xunit;

namespace Snaplume.Tests;

[Collection(ApplicationState.Name)]
public class CommandLineHelpTests
{
    [Fact]
    public void Help_and_version_are_recognized_and_never_logged()
    {
        Assert.True(CommandLine.WantsHelp(["--HELP"]));
        Assert.True(CommandLine.WantsHelp(["--capture", "screen", "/?"]));
        Assert.True(CommandLine.WantsHelp(["-h"]));
        Assert.False(CommandLine.WantsHelp(["--capture", "screen"]));
        Assert.True(CommandLine.WantsVersion(["-v"]));
        Assert.True(CommandLine.WantsVersion(["--Version"]));
        Assert.False(CommandLine.WantsVersion(["--help"]));

        var before = File.Exists(ErrorLog.FilePath) ? File.ReadAllText(ErrorLog.FilePath) : "";
        var parsed = CommandLine.Parse(["--help", "-v", "--version", "-h", "/?", "-?"]);
        Assert.Equal(CommandLine.Parse([]), parsed);
        Assert.Equal(before, File.Exists(ErrorLog.FilePath) ? File.ReadAllText(ErrorLog.FilePath) : "");
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("it")]
    [InlineData("ar")]
    public void Help_lists_every_option_in_every_language(string language)
    {
        try
        {
            Loc.Initialize(language);
            var help = CommandLine.HelpText("1.2.3");
            Assert.StartsWith("Snaplume 1.2.3", help);
            foreach (var option in new[] { "--capture", "scrolling|text|qr", "--delay", "--interval", "--count", "--record", "--duration", "--workspace", "--tray",
                         "--window", "--settings", "--exit", "FILE", "--help", "--version", "--region", "--output", "--format", "--clipboard" })
                Assert.Contains(option, help);
            // Every description is translated: no key name shows.
            Assert.DoesNotContain("Cli.", help);
            // Title, usage, blank line, 19 options, blank line, how a running Snaplume answers.
            Assert.Equal(24, help.Split('\n').Length);
        }
        finally
        {
            Loc.Initialize("fr");
        }
    }
}
