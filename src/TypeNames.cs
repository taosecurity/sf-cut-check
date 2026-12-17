// The record type names --types accepts (0.2.3). A name that matches no type used to give "nothing to report", which
// reads like a clean result; now the run says the type is unknown.
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace SfCutCheck;

public static class TypeNames
{
    /// <summary>Every Starfield record type Mutagen knows (the names RefIndex.TypeName gives). Null when the list can't be built, so the check is skipped rather than refusing a good name.</summary>
    public static HashSet<string>? Known()
    {
        try
        {
            var all = typeof(Weapon).Assembly.GetTypes()
                .Where(t => t.IsPublic && t.IsClass && !t.IsAbstract && typeof(IMajorRecordGetter).IsAssignableFrom(t))
                .Select(t => t.Name);
            return new HashSet<string>(all, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The asked-for names that are not record types, in the order given.</summary>
    public static List<string> Unknown(IEnumerable<string> asked, ISet<string> known) =>
        asked.Where(a => !known.Contains(a)).ToList();

    /// <summary>The message when --types holds no names at all (for example --types ",").</summary>
    public const string EmptyMessage =
        "--types needs at least one record type name, such as Weapon, Armor or Quest, separated by commas.";

    /// <summary>The message for --types names that match no record type.</summary>
    public static string Message(IReadOnlyList<string> unknown) =>
        $"unknown record type{(unknown.Count == 1 ? "" : "s")} for --types: {string.Join(", ", unknown)}. " +
        "Use record type names such as Weapon, Armor or Quest, separated by commas (the Type column of report.csv shows the names).";
}
