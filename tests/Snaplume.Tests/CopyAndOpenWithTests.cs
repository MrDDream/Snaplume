using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Export;
using Snaplume.Imaging;
using Snaplume.Preferences;
using Color = Avalonia.Media.Color;

namespace Snaplume.Tests;

/// <summary>"Copy as", "Open with" and the Markdown document.</summary>
[Collection(ApplicationState.Name)]
public class CopyAndOpenWithTests
{
    [Fact]
    public void File_uris_escape_every_part()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("file:///C:/My%20shots/a%23b.png", CopyFormats.FileUri(@"C:\My shots\a#b.png"));
            Assert.Equal("file://server/share/x%20y.png", CopyFormats.FileUri(@"\\server\share\x y.png"));
        }
        else
        {
            Assert.Equal("file:///home/me/My%20shots/a%23b%25.png", CopyFormats.FileUri("/home/me/My shots/a#b%.png"));
        }
    }

    [Fact]
    public void Markdown_html_and_data_uri_texts()
    {
        using var folder = new TempFolder();
        var png = folder.File("Shot [1]_a.png");
        ImageIO.Save(TestImages.Solid(30, 20, Color.FromRgb(10, 20, 30)), png);
        var uri = CopyFormats.FileUri(png);

        Assert.Equal($"![Shot \\[1\\]\\_a]({uri})", CopyFormats.Markdown(png));
        Assert.Equal($"<img src=\"{uri}\" alt=\"Shot [1]_a\" width=\"30\" height=\"20\">", CopyFormats.Html(png));
        Assert.Equal($"[clip]({CopyFormats.FileUri(folder.File("clip.mp4"))})", CopyFormats.Markdown(folder.File("clip.mp4")));
        Assert.StartsWith("<video src=", CopyFormats.Html(folder.File("clip.mp4")));

        var data = CopyFormats.Text(CopyFormat.DataUri, [png])!;
        Assert.StartsWith("data:image/png;base64,", data);
        Assert.Equal(File.ReadAllBytes(png), Convert.FromBase64String(data["data:image/png;base64,".Length..]));

        var two = folder.File("b.png");
        File.Copy(png, two);
        Assert.Equal(png + Environment.NewLine + two, CopyFormats.Text(CopyFormat.Path, [png, two]));
    }

    [Fact]
    public void Data_uris_are_for_small_images_only()
    {
        using var folder = new TempFolder();
        var big = folder.File("big.png");
        using (var stream = File.Create(big)) stream.SetLength(CopyFormats.MaxDataUriBytes + 1);
        var video = folder.File("clip.mp4");
        File.WriteAllBytes(video, new byte[10]);

        Assert.False(CopyFormats.CanCopy(CopyFormat.DataUri, big));
        Assert.False(CopyFormats.CanCopy(CopyFormat.DataUri, video));
        Assert.Null(CopyFormats.Text(CopyFormat.DataUri, [big]));
        Assert.True(CopyFormats.CanCopy(CopyFormat.Path, big));
        Assert.Null(CopyFormats.Text(CopyFormat.Path, []));
    }

    [Fact]
    public void The_external_editors_are_kept_clean()
    {
        var root = OperatingSystem.IsWindows() ? @"C:\Programs\" : "/usr/bin/";
        var cleaned = ExternalEditors.Clean(
        [
            new ExternalEditor { Name = "", Path = root + "gimp.exe" },
            new ExternalEditor { Name = "  Paint  ", Path = root + "paint" },
            new ExternalEditor { Name = "Again", Path = root + "gimp.exe" },
            new ExternalEditor { Name = "Relative", Path = "tools/x" },
            new ExternalEditor { Name = "Empty", Path = " " },
            null,
            new ExternalEditor { Name = new string('n', 100), Path = root + "long" },
        ]);
        Assert.Equal(new[] { ("gimp", root + "gimp.exe"), ("Paint", root + "paint"), (new string('n', ExternalEditors.MaxNameLength), root + "long") },
            cleaned.Select(e => (e.Name, e.Path)));
        Assert.Equal(ExternalEditors.MaxCount,
            ExternalEditors.Clean(Enumerable.Range(0, 20).Select(i => new ExternalEditor { Path = root + "p" + i })).Count);

        // The file is one argument, never read by a shell.
        var info = ExternalEditors.StartInfo(cleaned[1], "/tmp/a b; rm -rf ~.png");
        Assert.False(info.UseShellExecute);
        Assert.Equal(new[] { Path.GetFullPath("/tmp/a b; rm -rf ~.png") }, info.ArgumentList);

        var settings = new AppSettings { ExternalEditors = [new ExternalEditor { Path = "relative" }, new ExternalEditor { Path = root + "ok" }] };
        settings.Sanitize();
        Assert.Equal(new[] { "ok" }, settings.ExternalEditors.Select(e => e.Name));
        var copy = settings.Clone();
        copy.ExternalEditors[0].Name = "changed";
        Assert.Equal("ok", settings.ExternalEditors[0].Name);
    }

    [Fact]
    public void A_missing_program_is_told()
    {
        using var folder = new TempFolder();
        var editor = new ExternalEditor { Name = "Gone", Path = folder.File("gone") };
        var error = Assert.Throws<FileNotFoundException>(() => ExternalEditors.Open(editor, folder.File("a.png")));
        Assert.Equal(Loc.T("OpenWith.Missing", "Gone"), error.Message);
    }

    [Fact]
    public void A_markdown_document_with_its_images_and_captions()
    {
        using var folder = new TempFolder();
        var first = folder.File("first shot.png");
        var second = folder.File("second.png");
        ImageIO.Save(TestImages.Solid(40, 30, Color.FromRgb(200, 0, 0)), first);
        ImageIO.Save(TestImages.Solid(20, 50, Color.FromRgb(0, 0, 200)), second);
        var output = folder.File("My report.md");
        var options = new DocumentOptions { Kind = DocumentKind.Markdown, Title = "Report *1*", IncludeFileName = true, OnePerPage = true };

        var result = DocumentGenerator.Generate([first, second], options, output, cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(Path.GetFullPath(output), result.Path);
        Assert.Equal(".md", DocumentOptions.ExtensionOf(DocumentKind.Markdown));
        var images = folder.File("My report_images");
        Assert.Equal(new[] { "01-first shot.png", "02-second.png" }, Directory.GetFiles(images).Select(Path.GetFileName).Order());
        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(Path.Combine(images, "01-first shot.png")));
        var text = File.ReadAllText(output);
        Assert.StartsWith("# Report \\*1\\*\n", text);
        Assert.Contains("![first shot](My%20report_images/01-first%20shot.png)", text);
        Assert.Contains("*first shot.png*", text);
        Assert.Contains("![second](My%20report_images/02-second.png)", text);
        Assert.Contains("\n---\n", text);
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.tmp"));
    }

    [Fact]
    public void A_cancelled_markdown_document_leaves_nothing()
    {
        using var folder = new TempFolder();
        var image = folder.File("a.png");
        ImageIO.Save(TestImages.Solid(10, 10, Color.FromRgb(1, 2, 3)), image);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            DocumentGenerator.Generate([image, image], new DocumentOptions { Kind = DocumentKind.Markdown }, folder.File("doc.md"),
                cancellation: cancel.Token));
        Assert.False(File.Exists(folder.File("doc.md")));
        Assert.False(Directory.Exists(folder.File("doc_images")));
    }

    [AvaloniaFact]
    public void Settings_list_the_programs_to_open_with()
    {
        using var themes = new AppUiTests.Themes();
        var root = OperatingSystem.IsWindows() ? @"C:\Programs\" : "/usr/bin/";
        var original = new AppSettings { ExternalEditors = [new ExternalEditor { Name = "Gimp", Path = root + "gimp" }] };
        var window = new SettingsWindow(original.Clone());
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var list = window.FindControl<StackPanel>("EditorsList")!;
            Assert.Single(list.Children);

            window.AddEditor(root + "krita.exe");
            window.AddEditor(root + "gimp"); // already there
            Assert.Equal(new[] { "Gimp", "krita" }, window.EditorsShown.Select(e => e.Name));
            Assert.Equal(2, list.Children.Count);

            // Renamed in its box, the first one removed with its button.
            var boxes = list.GetLogicalDescendants().OfType<TextBox>().ToList();
            boxes[1].Text = "Krita";
            list.GetLogicalDescendants().OfType<Button>().First()
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(new[] { ("Krita", root + "krita.exe") }, window.EditorsShown.Select(e => (e.Name, e.Path)));

            window.Result.ExternalEditors = ExternalEditors.Clean(window.EditorsShown);
            var target = original.Clone();
            window.MergeInto(target);
            Assert.Equal(new[] { "Krita" }, target.ExternalEditors.Select(e => e.Name));
        }
        finally
        {
            window.Close();
        }
    }
}
