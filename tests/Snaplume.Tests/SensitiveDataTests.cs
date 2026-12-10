using Avalonia;
using SkiaSharp;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Platform;
using Snaplume.Platform.Linux.Ocr;

namespace Snaplume.Tests;

/// <summary>Finding the data to hide in the words read by the OCR (all numbers below are made up or test numbers).</summary>
public class SensitiveDataTests
{
    [Theory]
    [InlineData("Contact: jean.dupont+news@exemple.fr", SensitiveKind.Email, "jean.dupont+news@exemple.fr")]
    [InlineData("Carte 4111 1111 1111 1111 exp 12/28", SensitiveKind.Card, "4111 1111 1111 1111")]
    [InlineData("Card 5555-5555-5555-4444", SensitiveKind.Card, "5555-5555-5555-4444")]
    [InlineData("Amex 378282246310005", SensitiveKind.Card, "378282246310005")]
    [InlineData("IBAN FR76 3000 6000 0112 3456 7890 189 BIC AGRIFRPP", SensitiveKind.Iban, "FR76 3000 6000 0112 3456 7890 189")]
    [InlineData("DE89370400440532013000", SensitiveKind.Iban, "DE89370400440532013000")]
    [InlineData("GB82 WEST 1234 5698 7654 32", SensitiveKind.Iban, "GB82 WEST 1234 5698 7654 32")]
    [InlineData("Tél. : 06 12 34 56 78", SensitiveKind.Phone, "06 12 34 56 78")]
    [InlineData("Tel 06.12.34.56.78.", SensitiveKind.Phone, "06.12.34.56.78")]
    [InlineData("Call +33 6 12 34 56 78 now", SensitiveKind.Phone, "+33 6 12 34 56 78")]
    [InlineData("Phone: +1 (555) 123-4567", SensitiveKind.Phone, "+1 (555) 123-4567")]
    [InlineData("Office (555) 123-4567", SensitiveKind.Phone, "(555) 123-4567")]
    public void Finds_the_data(string text, SensitiveKind kind, string found)
    {
        var match = Assert.Single(SensitiveDataDetector.FindInText(text));
        Assert.Equal(kind, match.Kind);
        Assert.Equal(found, match.Text);
    }

    [Theory]
    [InlineData("Date : 12/05/2024 à 10:30")]
    [InlineData("Le 01.02.2024, échéance 2024-05-12")]
    [InlineData("Commande n° 123456789 du 03/04/2025")]
    [InlineData("Order #1234567890123456")]
    [InlineData("Facture 2024-000123, total 1 234,56 €")]
    [InlineData("Carte 4111 1111 1111 1112")]
    [InlineData("IBAN FR76 3000 6000 0112 3456 7890 188")]
    [InlineData("Ref 0000000000000000")]
    [InlineData("Version 1.2.3, build 20240512.1")]
    [InlineData("ISBN 978-2-07-036822-8")]
    [InlineData("Appel 0612345678")]
    [InlineData("user@localhost")]
    [InlineData("12 345 678 901 234")]
    public void Leaves_dates_amounts_and_order_numbers(string text) =>
        Assert.Empty(SensitiveDataDetector.FindInText(text));

    [Fact]
    public void Several_ibans_on_one_line_are_all_found()
    {
        var found = SensitiveDataDetector.FindInText("FR76 3000 6000 0112 3456 7890 189 DE89 3704 0044 0532 0130 00");
        Assert.Equal(["FR76 3000 6000 0112 3456 7890 189", "DE89 3704 0044 0532 0130 00"],
            found.Where(m => m.Kind == SensitiveKind.Iban).Select(m => m.Text));
        // A token shaped like an IBAN but invalid does not hide the real one after it.
        found = SensitiveDataDetector.FindInText("XY12 ABCD EFGH IJKL GB82 WEST 1234 5698 7654 32");
        Assert.Equal("GB82 WEST 1234 5698 7654 32", Assert.Single(found, m => m.Kind == SensitiveKind.Iban).Text);
    }

    [Fact]
    public void Finds_several_on_several_lines()
    {
        var found = SensitiveDataDetector.FindInText("Nom: Jean\nMail a@b.io tel 06 12 34 56 78\nPayé le 12/05/2024");
        Assert.Equal(new[] { SensitiveKind.Email, SensitiveKind.Phone }, found.Select(f => f.Kind));
    }

    [Fact]
    public void Checks_iban_and_card_numbers()
    {
        Assert.True(SensitiveDataDetector.IsIban("FR7630006000011234567890189"));
        Assert.False(SensitiveDataDetector.IsIban("FR7630006000011234567890188"));
        Assert.False(SensitiveDataDetector.IsIban("fr7630006000011234567890189"));
        // Followed by more characters: part of something else.
        Assert.Null(SensitiveDataDetector.IbanLength("FR76300060000112345678901899"));
        Assert.Equal(33, SensitiveDataDetector.IbanLength("FR76 3000 6000 0112 3456 7890 189 BIC"));
        Assert.True(SensitiveDataDetector.IsCardNumber("4111111111111111"));
        Assert.False(SensitiveDataDetector.IsCardNumber("1111111111111117"));
        Assert.False(SensitiveDataDetector.IsCardNumber("411111111111"));
    }

    [Fact]
    public void Covers_the_words_of_the_match()
    {
        // "Mail: a@b.io et" on one line, "06 12 34 56 78" split in five words on the next.
        var words = new List<OcrWord>
        {
            new("Mail:", 10, 10, 40, 14, 0),
            new("a@b.io", 56, 10, 50, 14, 0),
            new("et", 110, 10, 14, 14, 0),
        };
        for (int i = 0; i < 5; i++) words.Add(new OcrWord(new[] { "06", "12", "34", "56", "78" }[i], 10 + i * 22, 40, 18, 16, 1));
        var found = SensitiveDataDetector.Find(words);
        Assert.Equal(2, found.Count);
        Assert.Equal(new Rect(56, 10, 50, 14), found[0].Area);
        Assert.Equal(new Rect(10, 40, 4 * 22 + 18, 16), found[1].Area);
    }

    [Fact]
    public void Suggests_areas_inside_the_image()
    {
        var matches = new List<SensitiveMatch>
        {
            new(SensitiveKind.Email, "a@b.io", new Rect(1, 10, 50, 20)),
            new(SensitiveKind.Phone, "06 12 34 56 78", new Rect(100, 100, 120, 20)),
            new(SensitiveKind.Card, "4111 1111 1111 1111", new Rect(150, 150, 100, 20)),
        };
        // The phone number is already hidden; the card is cut by the edge of the image.
        var existing = new Annotation[] { new PixelateAnnotation { Start = new Point(90, 90), End = new Point(240, 130) } };
        var style = DrawingStyle.Default with { Redact = RedactMode.Blur };

        var areas = SensitiveDataDetector.Suggest(matches, 200, 160, existing, style);

        Assert.Equal(2, areas.Count);
        Assert.Equal(new Rect(0, 7, 54, 26), areas[0].GetRect());
        Assert.Equal(new Rect(147, 147, 53, 13), areas[1].GetRect());
        Assert.All(areas, a => Assert.Equal(RedactMode.Blur, a.Mode));
        // Blocks of half the text height at least: 26 / 5 = 5.2 > the thickness of the style (4).
        Assert.Equal(5.2, areas[0].Thickness, 3);
        Assert.Equal(4, areas[1].Thickness);
        Assert.All(areas, a => Assert.True(a.IsValid()));
    }

    [Fact]
    public void Reads_the_words_of_tesseract()
    {
        const string tsv = "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext\n"
                           + "1\t1\t0\t0\t0\t0\t0\t0\t400\t100\t-1\t\n"
                           + "4\t1\t1\t1\t1\t0\t10\t10\t200\t20\t-1\t\n"
                           + "5\t1\t1\t1\t1\t1\t10\t10\t40\t20\t96.5\tMail:\n"
                           + "5\t1\t1\t1\t1\t2\t56\t10\t80\t20\t91\ta@b.io\n"
                           + "5\t1\t1\t1\t1\t3\t140\t10\t10\t20\t95\t \n"
                           + "5\t1\t1\t1\t2\t1\t10\t40\t30\t20\t90\tTel\r\n"
                           + "5\t1\t2\t1\t1\t1\t10\t70\t30\t20\t90\tFin\n"
                           + "5\t1\t2\t1\t1\t2\tx\t70\t30\t20\t90\tbad\n";
        var words = TesseractOcr.ParseWords(tsv);
        Assert.Equal(new[] { "Mail:", "a@b.io", "Tel", "Fin" }, words.Select(w => w.Text));
        Assert.Equal(new[] { 0, 0, 1, 2 }, words.Select(w => w.Line));
        Assert.Equal(new OcrWord("a@b.io", 56, 10, 80, 20, 0), words[1]);
    }

    [Fact]
    public async Task Hides_what_tesseract_reads()
    {
        var ocr = new TesseractOcr();
        Assert.SkipUnless(ocr.Languages.Any(l => l.Tag == "en-US"), "Tesseract with English is not installed");

        string[] lines = ["Invoice 2024-000123 dated 12/05/2024", "Contact: jane.doe@example.com", "Phone: +33 6 12 34 56 78", "Total: 1 234,56 EUR"];
        using var surface = SKSurface.Create(new SKImageInfo(900, 60 * lines.Length + 20));
        surface.Canvas.Clear(SKColors.White);
        using var font = new SKFont(SKTypeface.Default, 30);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        for (int i = 0; i < lines.Length; i++) surface.Canvas.DrawText(lines[i], 20, 50 + i * 60, font, paint);
        using var png = surface.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
        var image = ImageIO.Decode(png.ToArray());

        var words = await ocr.RecognizeWordsAsync(image, "en-US", TestContext.Current.CancellationToken);
        var found = SensitiveDataDetector.Find(words);

        Assert.Equal(new[] { SensitiveKind.Email, SensitiveKind.Phone }, found.Select(f => f.Kind));
        // On the right lines, starting after the label.
        Assert.InRange(found[0].Area.Center.Y, 60, 120);
        Assert.InRange(found[1].Area.Center.Y, 120, 180);
        Assert.True(found[0].Area.X > 100);
    }
}
