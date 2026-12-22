// Console output with control characters shown as \xNN (2026-11-16 security review). EditorIDs, names and master
// names come from plugin files, so a mod could hide terminal escape codes in them that fake output lines or change the
// window title. Tab and line breaks pass through; everything else below 0x20, 0x7F and 0x80-0x9F is escaped.
using System.Globalization;
using System.Text;

namespace SfCutCheck;

public sealed class SafeConsoleWriter(TextWriter inner) : TextWriter
{
    public override Encoding Encoding => inner.Encoding;

    public static void Install()
    {
        Console.SetOut(new SafeConsoleWriter(Console.Out));
        Console.SetError(new SafeConsoleWriter(Console.Error));
    }

    static bool Control(char c) => (c < 0x20 && c is not ('\n' or '\r' or '\t')) || (c >= 0x7F && c <= 0x9F);

    // Cf (bidi marks and overrides such as U+202E, zero-width characters, U+FEFF), Zl and Zp (U+2028, U+2029).
    static bool Invisible(char c) => c >= 0xA0 && CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    // The same beyond the Basic Multilingual Plane (0.3.1), where a character is a surrogate pair: Cf, and the whole tag
    // block U+E0000 to U+E007F, unassigned code points included, and the variation selectors U+E0100 to U+E01EF (0.3.2).
    static bool Invisible(Rune r) => r.Value is (>= 0xE0000 and <= 0xE007F) or (>= 0xE0100 and <= 0xE01EF) || Rune.GetUnicodeCategory(r) == UnicodeCategory.Format;

    static bool Unsafe(char c) => Control(c) || Invisible(c);

    static string Escaped(char c) => Control(c) ? $"\\x{(int)c:X2}" : $"\\u{(int)c:X4}";

    public override void Write(char value)
    {
        if (Unsafe(value)) inner.Write(Escaped(value));
        else inner.Write(value);
    }

    public override void Write(string? value)
    {
        if (value == null) return;
        if (!value.Any(c => Unsafe(c) || char.IsSurrogate(c))) { inner.Write(value); return; }
        var sb = new StringBuilder(value.Length + 8);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (i + 1 < value.Length && Rune.TryCreate(c, value[i + 1], out var rune))
            {
                if (Invisible(rune)) sb.Append($"\\U{rune.Value:X8}");
                else sb.Append(c).Append(value[i + 1]);
                i++;
            }
            else if (Unsafe(c)) sb.Append(Escaped(c));
            else sb.Append(c);
        }
        inner.Write(sb.ToString());
    }

    public override void WriteLine(string? value) { Write(value); inner.WriteLine(); }
    public override void Flush() => inner.Flush();
}
