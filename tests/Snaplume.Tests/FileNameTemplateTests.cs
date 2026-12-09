using System.Text.Json;
using Snaplume.Core;
using Xunit;

namespace Snaplume.Tests;

public class FileNameTemplateTests : IDisposable
{
    private static readonly DateTime Moment = new(2026, 12, 9, 14, 5, 32);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snaplume-names-" + Guid.NewGuid().ToString("N"));

    public FileNameTemplateTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_default_template_gives_the_names_of_earlier_versions()
    {
        Assert.Equal("Capture_2026-12-09_14-05-32", FileNameTemplate.Format(FileNameTemplate.Default, Moment));
        Assert.Equal("Capture_2026-12-09_14-05-32", FileNameTemplate.Format("", Moment));
        Assert.Equal("Capture_2026-12-09_14-05-32", FileNameTemplate.Format(null, Moment));
    }

    [Theory]
    [InlineData("{year}/{month}/{day}", "2026_12_09")]
    [InlineData("{WORKSPACE} {Date}", "Docs 2026-12-09")]
    [InlineData("shot {unknown} {time}", "shot {unknown} 14-05-32")]
    [InlineData("a:b*c?", "a_b_c_")]
    [InlineData("  ...  ", "Capture")]
    [InlineData("name. ", "name")]
    public void Tokens_are_replaced_and_the_result_is_a_valid_file_name(string template, string expected) =>
        Assert.Equal(expected, FileNameTemplate.Format(template, Moment, "Docs"));

    [Fact]
    public void Long_names_are_cut()
    {
        var name = FileNameTemplate.Format(new string('x', 500), Moment);
        Assert.Equal(FileNameTemplate.MaxLength, name.Length);
    }

    [Fact]
    public void The_counter_follows_the_files_already_in_the_folder()
    {
        Assert.Equal("Shot_001", FileNameTemplate.Format("Shot_{counter}", Moment, folder: _folder));
        Assert.Equal("Shot_001", FileNameTemplate.Format("Shot_{counter}", Moment));
        File.WriteAllText(Path.Combine(_folder, "Shot_001.png"), "");
        File.WriteAllText(Path.Combine(_folder, "shot_007_2.jpg"), "");
        File.WriteAllText(Path.Combine(_folder, "Shot_900.txt.bak"), "");
        File.WriteAllText(Path.Combine(_folder, "Other_050.png"), "");
        Assert.Equal("Shot_008", FileNameTemplate.Format("Shot_{counter}", Moment, folder: _folder));
        // The other tokens around the counter count: another day starts again at 1.
        File.WriteAllText(Path.Combine(_folder, "2026-12-08 012.png"), "");
        Assert.Equal("2026-12-09 001", FileNameTemplate.Format("{date} {counter}", Moment, folder: _folder));
        Assert.Equal("2026-12-08 013", FileNameTemplate.Format("{date} {counter}", Moment.AddDays(-1), folder: _folder));
    }

    [Fact]
    public void A_prefix_of_older_settings_becomes_a_template()
    {
        var old = JsonSerializer.Deserialize<AppSettings>("""{"FileNamePrefix": "Shot-"}""")!;
        old.Sanitize();
        Assert.Equal("Shot-{date}_{time}", old.FileNameTemplate);
        Assert.Null(old.FileNamePrefix);
        Assert.DoesNotContain("FileNamePrefix", JsonSerializer.Serialize(old));

        var fresh = JsonSerializer.Deserialize<AppSettings>("""{"FileNameTemplate": "  "}""")!;
        fresh.Sanitize();
        Assert.Equal(FileNameTemplate.Default, fresh.FileNameTemplate);
    }
}

public class TimerChoicesTests
{
    [Theory]
    [InlineData(3, new[] { 1, 2, 3, 5, 10, 15 })]
    [InlineData(7, new[] { 1, 2, 3, 5, 7, 10, 15 })]
    [InlineData(0, new[] { 1, 2, 3, 5, 10, 15 })]
    [InlineData(60, new[] { 1, 2, 3, 5, 10, 15, 60 })]
    public void The_tray_timer_offers_the_settings_delays_and_the_chosen_one(int chosen, int[] expected) =>
        Assert.Equal(expected, AppSettings.TimerChoices(chosen));
}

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
            foreach (var option in new[] { "--capture", "scrolling|text|qr", "--delay", "--record", "--duration", "--workspace", "--tray",
                         "--window", "--settings", "--exit", "FILE", "--help", "--version" })
                Assert.Contains(option, help);
            // Every description is translated: no key name shows.
            Assert.DoesNotContain("Cli.", help);
            // Title, usage, blank line, 13 options, blank line, how a running Snaplume answers.
            Assert.Equal(18, help.Split('\n').Length);
        }
        finally
        {
            Loc.Initialize("fr");
        }
    }
}
