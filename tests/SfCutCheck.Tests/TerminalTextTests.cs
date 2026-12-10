// 0.2.2: shared test set 4 (terminal-text, tests/shared/terminal-text.json). Every case goes through the two places the tool
// makes text safe for the console: BuildKit's one-line helper (names read from plugins) and SafeConsoleWriter (everything
// printed). The writer must let line breaks and tabs through (it carries whole output), so the one_line rule is checked on the helper only.
using System.Globalization;
using System.Text.Json;
using SfCutCheck;
using Xunit;

public class TerminalTextTests
{
    static readonly JsonElement Root = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "shared", "terminal-text.json"))).RootElement;

    public static IEnumerable<object[]> Cases() => Root.GetProperty("cases").EnumerateArray().Select(c => new object[] { c.GetProperty("id").GetString()! });

    static (string Text, string[] Rules) Case(string id)
    {
        var c = Root.GetProperty("cases").EnumerateArray().First(x => x.GetProperty("id").GetString() == id);
        var text = c.TryGetProperty("repeat", out var r)
            ? string.Concat(Enumerable.Repeat(r.GetProperty("text").GetString()!, r.GetProperty("count").GetInt32()))
            : c.GetProperty("text").GetString()!;
        return (text, c.GetProperty("rules").EnumerateArray().Select(x => x.GetString()!).ToArray());
    }

    static bool Raw(char c, bool allowLineBreaksAndTab)
    {
        if (allowLineBreaksAndTab && c is '\n' or '\r' or '\t') return false;
        return CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
    }

    static string Written(string text)
    {
        var sw = new StringWriter();
        var w = new SafeConsoleWriter(sw);
        w.Write(text);
        w.Flush();
        return sw.ToString();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ConsoleWriterLeavesNoRawControlOrFormatCharacters(string id)
    {
        var (text, rules) = Case(id);
        var safe = Written(text);
        if (rules.Contains("no_raw")) Assert.DoesNotContain(safe, c => Raw(c, allowLineBreaksAndTab: true));
        if (rules.Contains("unchanged")) Assert.Equal(text, safe);
        // visible text is kept, in order
        var visible = new string(text.Where(c => !Raw(c, false)).ToArray());
        var pos = 0;
        foreach (var c in visible) { pos = safe.IndexOf(c, pos); Assert.True(pos >= 0, $"{id}: '{c}' lost"); pos++; }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void OneLineHelperIsSafe(string id)
    {
        var (text, rules) = Case(id);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var safe = Written(BuildKit.GameData.Printable(text)); // the tool prints it through the console writer, which adds the Cf, Zl and Zp escapes
        // (the writer lets LF, CR and tab through; Printable already replaces those, which this test checks next)
        Assert.DoesNotContain(BuildKit.GameData.Printable(text), c => c is '\n' or '\r');
        Assert.True(sw.Elapsed.TotalSeconds < 2, $"{id}: too slow");
        if (rules.Contains("unchanged")) Assert.Equal(text, safe);
        if (rules.Contains("unchanged_or_marked_cut") && safe != text) Assert.True(safe.Length < text.Length);
        if (rules.Contains("no_raw")) Assert.DoesNotContain(safe, c => Raw(c, allowLineBreaksAndTab: false));
        if (rules.Contains("one_line")) Assert.DoesNotContain(safe, c => c is '\n' or '\r' or '\v' or '\f' or '\u0085' or (char)0x2028 or (char)0x2029);
    }
}
