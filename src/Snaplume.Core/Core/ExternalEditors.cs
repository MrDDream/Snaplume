using System.Diagnostics;

namespace Snaplume.Core;

/// <summary>A program the user chose to open captures with ("Open with", Settings › General).</summary>
public sealed class ExternalEditor
{
    /// <summary>Shown in the menus.</summary>
    public string Name { get; set; } = "";
    /// <summary>Full path of the program.</summary>
    public string Path { get; set; } = "";
}

public static class ExternalEditors
{
    /// <summary>Most programs kept: the menu stays short.</summary>
    public const int MaxCount = 10;
    public const int MaxNameLength = 60;

    /// <summary>
    /// The list as it is kept: programs with a full path only, once each, a name for each (the program's when empty),
    /// at most <see cref="MaxCount"/>.
    /// </summary>
    public static List<ExternalEditor> Clean(IEnumerable<ExternalEditor?>? editors)
    {
        var kept = new List<ExternalEditor>();
        foreach (var editor in editors ?? [])
        {
            var path = editor?.Path?.Trim() ?? "";
            if (path.Length == 0 || !System.IO.Path.IsPathFullyQualified(path)) continue;
            if (kept.Any(k => PathRules.SamePath(k.Path, path))) continue;
            var name = (editor!.Name ?? "").Trim();
            if (name.Length == 0) name = NameOf(path);
            if (name.Length > MaxNameLength) name = name[..MaxNameLength];
            kept.Add(new ExternalEditor { Name = name, Path = path });
            if (kept.Count == MaxCount) break;
        }
        return kept;
    }

    /// <summary>The name shown for a program chosen: its file name without ".exe" ("gimp", "Paint.NET").</summary>
    public static string NameOf(string program)
    {
        var name = System.IO.Path.GetFileName(program.TrimEnd('/', '\\'));
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    /// <summary>
    /// How the program is started: the file is its only argument, passed as it is (no shell, so no character of the
    /// name is ever interpreted).
    /// </summary>
    public static ProcessStartInfo StartInfo(ExternalEditor editor, string file)
    {
        var info = new ProcessStartInfo(editor.Path)
        {
            UseShellExecute = false,
            WorkingDirectory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file)) ?? "",
        };
        info.ArgumentList.Add(System.IO.Path.GetFullPath(file));
        return info;
    }

    /// <summary>Starts the program on the file.</summary>
    /// <exception cref="FileNotFoundException">The program is no longer there.</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">The system could not start it.</exception>
    public static void Open(ExternalEditor editor, string file)
    {
        if (!File.Exists(editor.Path)) throw new FileNotFoundException(Loc.T("OpenWith.Missing", editor.Name), editor.Path);
        using var process = Process.Start(StartInfo(editor, file));
    }
}
