// The RESULT line of scan --plugin (0.2.1, Round 3 C2): it says which records it counts. The exit code follows the
// counted records (dead); records the run leaves out (structure types, or types not in --types) are named, not hidden.
namespace SfCutCheck;

public static class ResultText
{
    public static string P(long n, string one) => $"{n:N0} {one}{(n == 1 ? "" : "s")}";
    static string Count(int n) => n == 0 ? "None is" : n == 1 ? "1 is" : $"{n:N0} are";

    /// <summary>The RESULT line and its counts, from the verdict of every record the plugin adds and the verdicts of
    /// the rows the run reports (code review round 2, 2026-11-27: this arithmetic was in Program.cs, untested).</summary>
    /// <param name="counts">Every record the plugin adds, by verdict (Reached included).</param>
    /// <param name="reported">The verdict of each reported row: the records that aren't Reached and whose type the run checks.</param>
    public static (string Text, int Dead, int LeftOutDead, int LeftOut, int CannotCheck) ForPlugin(
        string pluginName, IReadOnlyDictionary<Verdict, int> counts, IReadOnlyCollection<Verdict> reported, bool typesGiven)
    {
        var added = counts.Values.Sum();
        var dead = reported.Count(v => v is Verdict.Orphaned or Verdict.Unreferenced);
        var maybe = reported.Count(v => v == Verdict.Maybe);
        var devOnly = reported.Count(v => v == Verdict.DevOnly);
        var leftOutDead = counts.GetValueOrDefault(Verdict.Orphaned) + counts.GetValueOrDefault(Verdict.Unreferenced) - dead;
        var leftOut = added - counts.GetValueOrDefault(Verdict.Reached) - reported.Count;
        // Every CannotCheck record the plugin adds counts, listed or not (0.3.0): a record of a type the run leaves out
        // could not be checked either, so the result is not a clean "nothing cut" and the exit code is 3.
        var cannot = counts.GetValueOrDefault(Verdict.CannotCheck);
        var cannotListed = reported.Count(v => v == Verdict.CannotCheck);
        var text = Build(pluginName, added, dead, leftOutDead, leftOut, maybe, devOnly, typesGiven, cannot, cannotListed);
        return (text, dead, leftOutDead, leftOut, cannot);
    }

    /// <summary>The exit code of scan --plugin: 1 when records are dead, else 3 when some could not be checked (the result
    /// is not a clean "nothing cut"), else 0 (0.2.3).</summary>
    public static int ExitCode(int dead, int cannotCheck) => dead != 0 ? 1 : cannotCheck != 0 ? 3 : 0;

    /// <summary>The error for a plugin whose header can't be read: says whether it is the plugin you named or one of its
    /// masters (0.3.0; the old text said "it is X or one of its masters" and left the reader to guess). A master of a
    /// master is read too, so the text doesn't claim a direct master (code review round 2).</summary>
    public static string DamagedText(string damaged, string pluginName, bool isThePlugin) =>
        $"{damaged} can't be read: its header is empty, cut short or damaged" +
        (isThePlugin ? "" : $" (it is one of {pluginName}'s masters, or a master of one of them)") + ". The file was not read.";

    /// <summary>The note on records Mutagen couldn't read, for the screen, the report and the log (0.3.2). Null when there
    /// are none.</summary>
    public static string? UnreadableText(int n) => n == 0 ? null
        : $"{P(n, "record")} couldn't be read, in whole or in part; one the game doesn't reach is CannotCheck. A record that only {(n == 1 ? "it uses" : "they use")} can look unused, " +
          "so check such a record in the Creation Kit or xEdit before you call it cut. --log <file> lists each record that couldn't be read.";

    /// <summary>The error when a record that can't be read stops the run (0.3.2): names the record and the plugin.</summary>
    public static string StoppedAtRecordText(string record, string plugin, string error) =>
        $"sf-cut-check stopped: record {record} in {plugin} couldn't be read: {error}\n" +
        "An interior cell, a worldspace, a quest, or a record stored inside one of them can't be skipped, so nothing was checked.";

    /// <summary>The header line of one find text: the match count, then the count per verdict (none when 0 match).</summary>
    public static string FindHeader(string text, bool word, int hits, IEnumerable<(Verdict V, int N)> byVerdict)
    {
        var head = $"=== \"{text}\"{(word ? " (whole word)" : "")}: {P(hits, "record")}";
        var parts = string.Join(", ", byVerdict.Select(g => $"{g.V} {g.N:N0}"));
        return parts.Length == 0 ? head : head + "; " + parts;
    }

    /// <param name="added">Records the plugin adds.</param>
    /// <param name="dead">Orphaned or Unreferenced records among the ones this run reports.</param>
    /// <param name="leftOutDead">Orphaned or Unreferenced records the run leaves out because of their type.</param>
    /// <param name="leftOut">Records that aren't Reached (any verdict) the run leaves out because of their type. When
    /// it isn't 0, the line says "all of its content records" (or "of the types you chose"), not "all of them", since
    /// the Maybe and test-cell counts that follow cover only the reported records (code review round 2).</param>
    /// <param name="typesGiven">True when --types chose the record types.</param>
    /// <param name="cannotCheck">Every CannotCheck record the plugin adds, listed or not.</param>
    /// <param name="cannotListed">The CannotCheck records the reports list (the rest are of types the run leaves out);
    /// null means all of them. The sentence says which are listed (0.3.0, code review round 1).</param>
    public static string Build(string pluginName, int added, int dead, int leftOutDead, int leftOut, int maybe, int devOnly, bool typesGiven, int cannotCheck = 0, int? cannotListed = null)
    {
        // A plugin with only overrides adds nothing of its own, so there is nothing to check (0.2.2).
        if (added == 0)
            return $"RESULT: {pluginName} adds no records of its own (it only changes records that other plugins add), so there is nothing to check.";
        var listed = Math.Min(cannotListed ?? cannotCheck, cannotCheck);
        var unlisted = cannotCheck - listed;
        var one = cannotCheck == 1;
        // The unlisted ones name the option that lists them (0.3.0, code review round 3).
        var hint = typesGiven
            ? $"add {(unlisted == 1 ? "its type" : "their types")} to --types to list {(unlisted == 1 ? "it" : "them")}"
            : $"add --all-types to list {(unlisted == 1 ? "it" : "them")}";
        var listing = unlisted == 0
            ? $"the reports list {(one ? "it" : "them")} as CannotCheck"
            : listed == 0
                ? $"the reports don't list {(one ? "it" : "them")}, because the run leaves out {(one ? "its type" : "their types")} ({hint})"
                : $"the reports list {listed:N0} of them as CannotCheck (the run leaves out the other {unlisted:N0} by type; {hint})";
        var cannotText = cannotCheck == 0 ? ""
            : $" {P(cannotCheck, "record")} could not be checked, because the plugin reader couldn't read {(one ? "it or its links" : "them or their links")}; " +
              $"{listing}, and {(one ? "it" : "they")} must not be treated as cut.";
        var leftOutText = leftOutDead == 0 ? ""
            : typesGiven
                ? $" The run leaves out {P(leftOutDead, "record")} that nothing in the game reaches, because {(leftOutDead == 1 ? "its type isn't" : "their types aren't")} in --types."
                : $" The run leaves out {P(leftOutDead, "structure record")} that nothing in the game reaches (placed references, cells, keywords and the like). Add --all-types to check {(leftOutDead == 1 ? "it" : "them")}.";
        if (dead != 0)
            return $"RESULT: {pluginName} adds {P(added, "record")}, and nothing in the game reaches {(dead == 1 ? "1 of them" : $"{dead:N0} of them")}. " +
                   $"The reports list {(dead == 1 ? "it" : "them")} as Orphaned or Unreferenced." + leftOutText + cannotText;
        var all = leftOut == 0 && leftOutDead == 0
            ? "and the game reaches all of them"
            : typesGiven
                ? "and the game reaches all of the records of the types you chose"
                : "and the game reaches all of its content records";
        // "except" only when some unchecked records are listed: unlisted ones are of types the run leaves out, so they
        // are not among the records the sentence says the game reaches (0.3.0, code review round 2).
        all += listed > 0 ? ", except the ones that could not be checked. " : ". ";
        return $"RESULT: {pluginName} adds {P(added, "record")}, {all}" +
               (cannotCheck > 0 ? cannotText.TrimStart() + " " : "") +
               $"{Count(maybe)} reached only through a recipe, research project or condition check" +
               (maybe == 0 ? ". " : maybe == 1 ? ", so it's marked Maybe. " : ", so they're marked Maybe. ") +
               $"{Count(devOnly)} reached only from test cells." + leftOutText;
    }
}
