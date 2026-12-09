using System.Runtime.InteropServices;

namespace Snaplume.Core;

/// <summary>
/// Who made Snaplume and where the project lives (Settings › About). These pages are only opened when the user clicks
/// them: nothing is sent on its own.
/// </summary>
public static class ProjectLinks
{
    public const string AuthorName = "MrDDream";
    public const string Author = "https://github.com/MrDDream";
    public const string Repository = "https://github.com/MrDDream/Snaplume";
    public const string Issues = Repository + "/issues";
    public const string License = Repository + "/blob/main/LICENSE";
    public const string Website = "https://mrddream.github.io/Snaplume/";
    /// <summary>Year of the copyright notice, as in the LICENSE file.</summary>
    public const int CopyrightYear = 2026;

    /// <summary>
    /// What a bug report needs (see CONTRIBUTING.md), in English whatever the language of the interface, so that it
    /// can be pasted as is into an issue.
    /// </summary>
    /// <param name="version">Version of Snaplume, e.g. "1.2.2".</param>
    /// <param name="platformId">"windows", "x11" or "wayland" (see IPlatform.Id); empty when unknown.</param>
    /// <param name="language">Code of the interface language, e.g. "fr".</param>
    public static string SystemInfo(string version, string platformId, string language)
    {
        var lines = new List<string>
        {
            $"Snaplume {version}",
            $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})",
        };
        if (!string.IsNullOrEmpty(platformId)) lines.Add($"Session: {platformId}");
        lines.Add($".NET: {Environment.Version}");
        lines.Add($"Language: {language}");
        return string.Join(Environment.NewLine, lines);
    }
}
