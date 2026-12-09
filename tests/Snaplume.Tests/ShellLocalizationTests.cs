using Snaplume.Core;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Snaplume.Tests;

/// <summary>
/// Texts of the application (src/Snaplume.App): every key used exists in French (Languages/fr.json or a
/// Languages/_pending/*.json file), and every translation has the placeholders of the French text.
/// </summary>
[Collection(ApplicationState.Name)]
public partial class ShellLocalizationTests
{
    private static readonly string[] Languages = { "fr", "en", "de", "es", "it", "ar" };

    private static string RepositoryRoot
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Snaplume.slnx"))) return dir.FullName;
            }
            throw new DirectoryNotFoundException("Snaplume.slnx not found above the test folder");
        }
    }

    private static string LanguagesFolder => Path.Combine(RepositoryRoot, "src", "Snaplume.Core", "Languages");

    [Fact]
    public void Arabic_counts_use_the_dual_and_the_forms_of_3_to_10_and_11_to_99()
    {
        Loc.Initialize("ar");
        try
        {
            string Captures(long n) => Loc.Plural(n, "Gallery.Summary.One", "Gallery.Summary.Many");
            Assert.Equal("1 لقطة", Captures(1));
            Assert.Equal("لقطتان", Captures(2));
            Assert.Equal("3 لقطات", Captures(3));
            Assert.Equal("10 لقطات", Captures(10));
            Assert.Equal("11 لقطة", Captures(11));
            Assert.Equal("100 لقطة", Captures(100));
            Assert.Equal("تم نقل 12 ملفًا إلى «A»", Loc.Plural(12, "Workspaces.MovedOne", "Workspaces.MovedMany", "A"));
        }
        finally
        {
            Loc.Initialize("fr");
        }
        // French and the others keep their two forms.
        Assert.Equal("0 capture", Loc.Plural(0, "Gallery.Summary.One", "Gallery.Summary.Many"));
        Assert.Equal("2 captures", Loc.Plural(2, "Gallery.Summary.One", "Gallery.Summary.Many"));
    }

    [Fact]
    public void TranslationsHaveTheSamePlaceholdersAsFrench()
    {
        var french = ReadLanguage(Path.Combine(LanguagesFolder, "fr.json"));
        foreach (var language in Languages)
        {
            var texts = ReadLanguage(Path.Combine(LanguagesFolder, language + ".json"));
            foreach (var (key, text) in texts)
            {
                Assert.False(string.IsNullOrWhiteSpace(text), $"{language}: {key} is empty");
                // An extra plural form ("<key>#two") is checked against its key.
                if (french.TryGetValue(key.Split('#')[0], out var reference))
                    // A translation may leave a value out (Arabic "one image" has no number), never use one French has not.
                    Assert.True(Placeholders(text).All(Placeholders(reference).Contains), $"{language}: {key} uses a placeholder French has not");
            }
        }
    }

    /// <summary>
    /// An exception's message may reach a dialog ("The download failed: {0}"): it goes through Loc, not French text.
    /// Only the exceptions that are logged and never shown keep a French message.
    /// </summary>
    [Fact]
    public void Exception_messages_shown_to_the_user_are_translated()
    {
        var logOnly = new[] { "UpdateVerificationException", "JsonException" };
        var french = new Regex(@"new (\w+)\(\$?""[^""]*[àâçéèêëîïôûùœÀÉÈ]");
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (Match match in french.Matches(lines[i]))
                {
                    var type = match.Groups[1].Value;
                    if (type.EndsWith("Exception", StringComparison.Ordinal) && !logOnly.Contains(type))
                        found.Add($"{Path.GetRelativePath(RepositoryRoot, file)}:{i + 1}: {type}");
                }
            }
        }
        Assert.Empty(found);
    }

    /// <summary>
    /// Every exception created with a literal message (rather than a text of Loc) is listed in
    /// ExceptionMessages.baseline.txt, as an error that is only logged: a new one is either translated or added there
    /// knowingly. The list may only shrink.
    /// </summary>
    [Fact]
    public void Literal_exception_messages_are_known()
    {
        var logOnly = new[] { "UpdateVerificationException", "JsonException" };
        var literal = new Regex("new (\\w+Exception)\\(\\$?\"([^\"]*)\"");
        var baselineFile = Path.Combine(RepositoryRoot, "tests", "Snaplume.Tests", "ExceptionMessages.baseline.txt");
        var baseline = File.ReadAllLines(baselineFile).Where(l => l.Length > 0 && !l.StartsWith('#')).ToHashSet(StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var relative = Path.GetRelativePath(RepositoryRoot, file).Replace('\\', '/');
            foreach (var line in File.ReadLines(file))
            {
                foreach (Match match in literal.Matches(line))
                {
                    if (!logOnly.Contains(match.Groups[1].Value)) found.Add($"{relative} | {match.Groups[1].Value} | {match.Groups[2].Value}");
                }
            }
        }
        Assert.Empty(found.Except(baseline).Order());
        // Translated since: its line goes away from the list too.
        Assert.Empty(baseline.Except(found).Order());
    }

    /// <summary>A button showing only an icon has a name for screen readers (the text of its tooltip).</summary>
    [Fact]
    public void Icon_buttons_have_a_name_for_screen_readers()
    {
        var button = new Regex("<(Button|RadioButton|ToggleButton|SplitButton)\\b([^>]*)>", RegexOptions.Singleline);
        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot, "src", "Snaplume.App"), "*.axaml", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var text = File.ReadAllText(file);
            foreach (Match match in button.Matches(text))
            {
                var attributes = match.Groups[2].Value;
                if (attributes.Contains("ToolTip.Tip=") && !attributes.Contains("AutomationProperties.Name=") && !attributes.Contains("Content="))
                    missing.Add($"{Path.GetFileName(file)}:{text[..match.Index].Count(c => c == '\n') + 1}");
            }
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void AppTextsExistInFrench()
    {
        var known = new HashSet<string>(ReadLanguage(Path.Combine(LanguagesFolder, "fr.json")).Keys);
        var pendingFolder = Path.Combine(LanguagesFolder, "_pending");
        if (Directory.Exists(pendingFolder))
        {
            foreach (var file in Directory.EnumerateFiles(pendingFolder, "*.json"))
            {
                if (ReadPending(file).TryGetValue("fr", out var french)) known.UnionWith(french.Keys);
            }
        }

        var app = Path.Combine(RepositoryRoot, "src", "Snaplume.App");
        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(app, file);
            var top = relative.Split(Path.DirectorySeparatorChar)[0];
            if (top is "bin" or "obj") continue;
            var extension = Path.GetExtension(file);
            if (extension is not (".cs" or ".axaml")) continue;
            foreach (var key in UsedKeys(File.ReadAllLines(file), extension == ".axaml"))
            {
                if (!known.Contains(key)) missing.Add($"{relative}: {key}");
            }
        }
        Assert.Empty(missing);
    }

    /// <summary>Keys of {l:T Key} in XAML, and literal keys on the lines calling Loc.T / Loc.Plural in C#.</summary>
    private static IEnumerable<string> UsedKeys(string[] lines, bool xaml)
    {
        foreach (var line in lines)
        {
            if (xaml)
            {
                foreach (Match match in XamlKey().Matches(line)) yield return match.Groups[1].Value;
            }
            else if (line.Contains("Loc.T(", StringComparison.Ordinal) || line.Contains("Loc.Plural(", StringComparison.Ordinal))
            {
                // Keys built at run time ("Settings.Video.Corner" + corner) are left out.
                foreach (Match match in CodeKey().Matches(line)) yield return match.Groups[1].Value;
            }
        }
    }

    private static string[] Placeholders(string text) =>
        Placeholder().Matches(text).Select(m => m.Value).Distinct().OrderBy(p => p).ToArray();

    private static Dictionary<string, string> ReadLanguage(string file) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? new();

    private static Dictionary<string, Dictionary<string, string>> ReadPending(string file) =>
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(file)) ?? new();

    [GeneratedRegex(@"\{l:T\s+([A-Za-z0-9.]+)\s*\}")]
    private static partial Regex XamlKey();

    [GeneratedRegex(@"""([A-Z][A-Za-z0-9]*(?:\.[A-Za-z0-9]+)+)""(?!\s*\+)")]
    private static partial Regex CodeKey();

    [GeneratedRegex(@"\{\d+(?:[,:][^}]*)?\}")]
    private static partial Regex Placeholder();
}
