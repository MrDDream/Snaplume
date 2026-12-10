using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Snaplume.Platform;

namespace Snaplume.Editor;

public enum SensitiveKind
{
    Email,
    Card,
    Iban,
    Phone,
}

/// <summary>Something worth hiding, and the area of the image it covers (the whole words, in pixels).</summary>
public sealed record SensitiveMatch(SensitiveKind Kind, string Text, Rect Area);

/// <summary>
/// Finds e-mail addresses, payment card numbers, IBANs and phone numbers in the words read by the OCR, to suggest
/// areas to hide. Careful rather than thorough: card numbers must pass the Luhn check and start like a known card,
/// IBANs must have their country's length and pass the mod-97 check, phone numbers must look like one (an
/// international prefix, a national number in groups, or an area code in brackets), so that dates, amounts and
/// order numbers are left alone. The user checks the suggestions anyway.
/// </summary>
public static class SensitiveDataDetector
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly Regex Email = new(
        @"(?<![\w.%+-])[\p{L}\p{N}._%+-]+@[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)*\.\p{L}{2,}",
        RegexOptions.CultureInvariant, Timeout);

    /// <summary>
    /// 13 to 19 digits, maybe in groups separated by one space or hyphen: the whole run of digits, never a part of a
    /// longer one (a wrong IBAN or a long reference would otherwise give a card number by chance).
    /// </summary>
    private static readonly Regex Card = new(@"(?<![\d.,/-])(?<!\d[ -])\d(?:[ -]?\d){12,18}(?![\d,/]|[ .-]\d)",
        RegexOptions.CultureInvariant, Timeout);

    /// <summary>Country, check digits, then letters and digits in groups of up to 4.</summary>
    private static readonly Regex Iban = new(@"(?<![A-Za-z0-9])[A-Z]{2}\d{2}(?: ?[A-Z0-9]){10,30}", RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex Phone = new(
        // International: +33 6 12 34 56 78, +1 (555) 123-4567, +44 20 7946 0958, +33 (0)6 12 34 56 78.
        @"(?<![\w+])\+[1-9]\d{0,2}(?:[ .-]?\(0\))?(?:[ .-]?\(?\d{1,4}\)?){2,6}(?![\w/])"
        // National in pairs with one separator: 06 12 34 56 78, 06.12.34.56.78.
        + @"|(?<![\w./-])0[1-9]([ .-])\d{2}(?:\1\d{2}){3}(?![\w/]|[.-]\d)"
        // Area code in brackets: (555) 123-4567.
        + @"|(?<![\w)])\(\d{2,4}\) ?\d{3,4}[ .-]\d{4}(?![\w/]|[.-]\d)",
        RegexOptions.CultureInvariant, Timeout);

    /// <summary>Length of the IBANs of each country (ISO 13616 registry).</summary>
    private static readonly Dictionary<string, int> IbanLengths = new()
    {
        ["AD"] = 24, ["AE"] = 23, ["AL"] = 28, ["AT"] = 20, ["AZ"] = 28, ["BA"] = 20, ["BE"] = 16, ["BG"] = 22,
        ["BH"] = 22, ["BR"] = 29, ["BY"] = 28, ["CH"] = 21, ["CR"] = 22, ["CY"] = 28, ["CZ"] = 24, ["DE"] = 22,
        ["DK"] = 18, ["DO"] = 28, ["EE"] = 20, ["EG"] = 29, ["ES"] = 24, ["FI"] = 18, ["FO"] = 18, ["FR"] = 27,
        ["GB"] = 22, ["GE"] = 22, ["GI"] = 23, ["GL"] = 18, ["GR"] = 27, ["GT"] = 28, ["HR"] = 21, ["HU"] = 28,
        ["IE"] = 22, ["IL"] = 23, ["IQ"] = 23, ["IS"] = 26, ["IT"] = 27, ["JO"] = 30, ["KW"] = 30, ["KZ"] = 20,
        ["LB"] = 28, ["LC"] = 32, ["LI"] = 21, ["LT"] = 20, ["LU"] = 20, ["LV"] = 21, ["MC"] = 27, ["MD"] = 24,
        ["ME"] = 22, ["MK"] = 19, ["MR"] = 27, ["MT"] = 31, ["MU"] = 30, ["NL"] = 18, ["NO"] = 15, ["PK"] = 24,
        ["PL"] = 28, ["PS"] = 29, ["PT"] = 25, ["QA"] = 29, ["RO"] = 24, ["RS"] = 22, ["SA"] = 24, ["SC"] = 31,
        ["SE"] = 24, ["SI"] = 19, ["SK"] = 24, ["SM"] = 27, ["ST"] = 25, ["SV"] = 28, ["TL"] = 23, ["TN"] = 24,
        ["TR"] = 26, ["UA"] = 29, ["VA"] = 22, ["VG"] = 24, ["XK"] = 20,
    };

    /// <summary>The sensitive data in these words, one match per occurrence, in reading order.</summary>
    public static IReadOnlyList<SensitiveMatch> Find(IReadOnlyList<OcrWord> words)
    {
        var result = new List<SensitiveMatch>();
        foreach (var line in words.Where(w => !string.IsNullOrWhiteSpace(w.Text)).GroupBy(w => w.Line))
            FindInLine(line.ToList(), result);
        return result.OrderBy(m => m.Area.Y).ThenBy(m => m.Area.X).ToList();
    }

    /// <summary>Room left around the words, in pixels: the OCR boxes hug the letters.</summary>
    internal const double Margin = 3;

    /// <summary>
    /// Areas to hide the matches with, in the given style (pixelated, blurred or a solid box): a little wider than
    /// the words, inside the image, blocks big enough for the height of the text. Matches already under a hidden area
    /// are skipped.
    /// </summary>
    public static IReadOnlyList<PixelateAnnotation> Suggest(IReadOnlyList<SensitiveMatch> matches, int width, int height,
        IEnumerable<Annotation> existing, DrawingStyle style)
    {
        var image = new Rect(0, 0, width, height);
        var hidden = existing.OfType<PixelateAnnotation>().Select(a => a.GetRect()).ToList();
        var result = new List<PixelateAnnotation>();
        foreach (var match in matches)
        {
            var area = match.Area.Inflate(Margin).Intersect(image);
            if (area.Width < 1 || area.Height < 1) continue;
            if (hidden.Any(h => h.Contains(area))) continue;
            var annotation = new PixelateAnnotation();
            style.ApplyTo(annotation);
            // Blocks of half the height of the text at least (BlockSize = 2.5 x Thickness).
            annotation.Thickness = Math.Clamp(Math.Max(style.Thickness, area.Height / 5), Annotation.MinThickness, 40);
            annotation.Start = area.TopLeft;
            annotation.End = area.BottomRight;
            hidden.Add(area);
            result.Add(annotation);
        }
        return result;
    }

    /// <summary>The kinds of data found in a text, for the tests and the text-only callers.</summary>
    public static IReadOnlyList<(SensitiveKind Kind, string Text)> FindInText(string text)
    {
        var words = new List<OcrWord>();
        int line = 0;
        foreach (var row in text.Split('\n'))
        {
            foreach (var word in row.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                words.Add(new OcrWord(word, 0, line * 20, 10, 16, line));
            line++;
        }
        return Find(words).Select(m => (m.Kind, m.Text)).ToList();
    }

    private static void FindInLine(List<OcrWord> words, List<SensitiveMatch> result)
    {
        // The line as one text, words separated by one space, remembering where each word starts.
        var text = new StringBuilder();
        var starts = new int[words.Count];
        for (int i = 0; i < words.Count; i++)
        {
            if (i > 0) text.Append(' ');
            starts[i] = text.Length;
            text.Append(words[i].Text.Trim());
        }
        var line = text.ToString();
        var taken = new List<(int Start, int End)>();

        void Add(SensitiveKind kind, int start, int length)
        {
            int end = start + length;
            if (length <= 0 || taken.Any(t => start < t.End && t.Start < end)) return;
            taken.Add((start, end));
            Rect? area = null;
            for (int i = 0; i < words.Count; i++)
            {
                int wordEnd = starts[i] + words[i].Text.Trim().Length;
                if (starts[i] >= end || wordEnd <= start) continue;
                var w = words[i];
                var box = new Rect(w.X, w.Y, Math.Max(0, w.Width), Math.Max(0, w.Height));
                area = area is { } a ? a.Union(box) : box;
            }
            if (area is { } covered) result.Add(new SensitiveMatch(kind, line.Substring(start, length), covered));
        }

        try
        {
            // The most specific first: an IBAN holds digits a card or phone pattern could take.
            // The pattern takes up to 30 characters, often the start of what follows: the search goes on right after
            // the IBAN found (its real length), or one character further when it was not one.
            for (var m = Iban.Match(line); m.Success; )
            {
                int next = m.Index + 1;
                if (IbanLength(m.Value) is int n)
                {
                    Add(SensitiveKind.Iban, m.Index, n);
                    next = m.Index + n;
                }
                m = next < line.Length ? Iban.Match(line, next) : Match.Empty;
            }
            foreach (Match m in Email.Matches(line)) Add(SensitiveKind.Email, m.Index, m.Length);
            foreach (Match m in Card.Matches(line))
                if (IsCardNumber(Digits(m.Value))) Add(SensitiveKind.Card, m.Index, m.Length);
            foreach (Match m in Phone.Matches(line))
                if (Digits(m.Value).Length is >= 8 and <= 15) Add(SensitiveKind.Phone, m.Index, m.Length);
        }
        catch (RegexMatchTimeoutException)
        {
            // A strange line (thousands of digits...): what was found so far is kept.
        }
    }

    private static string Digits(string text) => new(text.Where(char.IsAsciiDigit).ToArray());

    /// <summary>
    /// Length in characters (spaces included) of the valid IBAN at the start of the text: as long as its country
    /// says, passing the mod-97 check. Null when it is not one.
    /// </summary>
    internal static int? IbanLength(string text)
    {
        if (text.Length < 4 || !IbanLengths.TryGetValue(text[..2], out int expected)) return null;
        var compact = new StringBuilder();
        int i = 0;
        for (; i < text.Length && compact.Length < expected; i++)
            if (text[i] != ' ') compact.Append(text[i]);
        if (compact.Length != expected || !IsIban(compact.ToString())) return null;
        // An IBAN followed by more letters or digits is part of something else.
        if (i < text.Length && text[i] != ' ') return null;
        return i;
    }

    /// <summary>Mod-97 check of an IBAN without spaces (ISO 7064).</summary>
    internal static bool IsIban(string iban)
    {
        if (iban.Length < 15 || iban.Length > 34) return false;
        int remainder = 0;
        foreach (char c in iban[4..] + iban[..4])
        {
            if (char.IsAsciiDigit(c)) remainder = (remainder * 10 + (c - '0')) % 97;
            else if (char.IsAsciiLetterUpper(c)) remainder = (remainder * 100 + (c - 'A' + 10)) % 97;
            else return false;
        }
        return remainder == 1;
    }

    /// <summary>A card number: 13 to 19 digits, the first ones of a card network, a valid Luhn check digit.</summary>
    internal static bool IsCardNumber(string digits)
    {
        if (digits.Length is < 13 or > 19 || digits.Distinct().Count() == 1) return false;
        if (!StartsLikeCard(digits)) return false;
        int sum = 0;
        bool doubled = false;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            int d = digits[i] - '0';
            if (doubled && (d *= 2) > 9) d -= 9;
            sum += d;
            doubled = !doubled;
        }
        return sum % 10 == 0;
    }

    /// <summary>Visa, Mastercard, American Express, Discover, JCB, Diners, UnionPay, Maestro.</summary>
    private static bool StartsLikeCard(string d)
    {
        int two = int.Parse(d[..2]), four = int.Parse(d[..4]);
        return d[0] == '4'
               || two is >= 51 and <= 55 || four is >= 2221 and <= 2720
               || two is 34 or 37
               || four == 6011 || two == 65 || four / 10 is >= 644 and <= 649
               || two == 35
               || two is 36 or 38 or 39 || four / 10 is >= 300 and <= 305
               || two == 62
               || two is 50 or 56 or 57 or 58 or 67;
    }
}
