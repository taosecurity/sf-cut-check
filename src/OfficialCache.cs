// The saved result of a full scan of the official files, so `scan --plugin` doesn't have to read the whole game every
// time (user's test, 2026-11-11: "I asked to check one esm and it's doing the whole set again").
//
// What's saved: every official record the walk did NOT reach strongly, with its tier (Weak, Dev or None). Every other
// record an official plugin defines counts as Strong. That's about 520,000 lines instead of 7.6 million. Since 0.2.0
// (FormatVersion 2) it also lists the records Mutagen couldn't read, so they're CannotCheck there as in a full read.
// Since 0.3.1 (FormatVersion 3) it also keeps what rule ship-technician needs: the EditorIDs of the ship builder
// workbench and the VendorSM_ keywords, and the NPCs whose record carries one of those keywords.
// Since 0.3.3 (FormatVersion 5) it also says which official records exist, one line per plugin: a record that doesn't
// exist isn't Strong, it's nothing, as in a full read. A FormKey without a record that a reached official record names
// (the player reference 000014, or a leftover link) is in that list too, because a full read reaches it.
//
// When it's used: the key is each official plugin's name, size and modified time, plus the tool's rules version, the
// file format, (since 0.3.0) the Mutagen version that read the plugins and (since 0.3.2) the Data folder. A Starfield patch, adding or removing a
// Creation, or a tool update with a new Mutagen changes the key, and the scan runs again by itself.
//
// One known gap: a tier that a mod raises doesn't flow through official records the mod doesn't override, so a mod that
// revives an unused official chain can get a false Orphaned. Check such a mod with `--no-cache` (a full read).
//
// Why the answers match a full read: an official record can't link to a mod's records, so a mod's record is reached
// only through the mod itself (its own roots, or its versions of official records, which start from the official
// record's saved tier) or through its non-official masters, which are read in full. The one exception, a record a mod
// adds under a FormKey that official records name but no official plugin has, starts from that FormKey's saved tier.
// Tests compare both ways.
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mutagen.Bethesda.Plugins;

namespace SfCutCheck;

public sealed class OfficialCache
{
    /// <summary>Change this whenever Rules.cs or the walk changes what counts as reached, so old caches are rebuilt.</summary>
    public const string RulesVersion = "rules-2026-12-22b";

    /// <summary>The layout of the saved file. Change it whenever what's saved changes, so an older file isn't misread:
    /// it's part of the key, so an older file is simply not found and the scan runs again. Kept apart from RulesVersion
    /// (a format change doesn't change any official verdict). 2 (0.2.0): adds the records Mutagen couldn't read.
    /// 3 (0.3.1): adds the ship technician data. 4 (0.3.2): adds the Data folder it belongs to (a hash).
    /// 5 (0.3.3): adds the records that exist.</summary>
    public const int FormatVersion = 5;

    // Marks for the lines of records Mutagen couldn't read (0.2.0): "!links" = its own links (RefIndex.FailedIds),
    // "!cell-fields" = a cell's location or linked references (RefIndex.CellFieldFailedIds). A record can have both.
    const string FailedLinksMark = "!links";
    const string FailedCellFieldsMark = "!cell-fields";
    // Marks for the ship technician data (0.3.1): FormKey, mark, EditorID; and NPC, mark, keyword FormKey.
    const string EditorIdMark = "!editorid\t";
    const string CarriesMark = "!carries\t";
    // Mark for the known records (Exists, 0.3.3), one line per official plugin: 000000:plugin, mark, count, FormIDs (Pack).
    const string ExistMark = "!exist\t";

    public string Key { get; }
    readonly string folder;                                          // FolderId of the Data folder it belongs to
    public string MadeUtc { get; }
    readonly Dictionary<FormKey, Tier> notStrong;
    readonly HashSet<FormKey> failedLinks;
    readonly HashSet<FormKey> failedCellFields;
    readonly Dictionary<FormKey, string> editorIds;                  // the workbench, the VendorSM_ keywords, their carriers
    readonly HashSet<(FormKey Npc, FormKey Keyword)> carriers;       // NPCs whose record carries a VendorSM_ keyword
    readonly Dictionary<string, byte[]> exist;                       // per official plugin, one bit for each FormID that exists
    public HashSet<string> Plugins { get; }

    OfficialCache(string key, string folder, string madeUtc, Dictionary<FormKey, Tier> notStrong, HashSet<FormKey> failedLinks,
        HashSet<FormKey> failedCellFields, Dictionary<FormKey, string> editorIds,
        HashSet<(FormKey Npc, FormKey Keyword)> carriers, Dictionary<string, byte[]> exist, IEnumerable<string> plugins)
    {
        Key = key;
        this.folder = folder;
        MadeUtc = madeUtc;
        this.notStrong = notStrong;
        this.failedLinks = failedLinks;
        this.failedCellFields = failedCellFields;
        this.editorIds = editorIds;
        this.carriers = carriers;
        this.exist = exist;
        Plugins = new HashSet<string>(plugins, StringComparer.OrdinalIgnoreCase);
    }

    public int NotStrongCount => notStrong.Count;
    public int FailedLinksCount => failedLinks.Count;
    public int FailedCellFieldsCount => failedCellFields.Count;

    /// <summary>The tier the full official scan gave this record (Strong unless the cache lists it). Only for a record
    /// that exists (Exists).</summary>
    public Tier TierOf(FormKey k) => notStrong.TryGetValue(k, out var t) ? t : Tier.Strong;

    public bool IsOfficial(FormKey k) => Plugins.Contains(k.ModKey.FileName);

    /// <summary>Whether the full official scan read a record with this FormKey, or reached the FormKey from one that
    /// names it (0.3.3).</summary>
    public bool Exists(FormKey k) =>
        exist.TryGetValue(k.ModKey.FileName, out var bits) && k.ID / 8 < bits.Length && (bits[k.ID / 8] & 1 << (int)(k.ID % 8)) != 0;

    /// <summary>For each official plugin, one bit for each FormID in keys. A FormID has 24 bits, so a plugin's list is
    /// 2 MB at most.</summary>
    static Dictionary<string, byte[]> ExistBits(IEnumerable<FormKey> keys, IReadOnlyList<string> officialPlugins)
    {
        var exist = officialPlugins.ToDictionary(p => p, _ => Array.Empty<byte>(), StringComparer.OrdinalIgnoreCase);
        foreach (var g in keys.GroupBy(k => k.ModKey))
        {
            if (!exist.ContainsKey(g.Key.FileName)) continue;
            var ids = g.Select(k => k.ID).ToList();
            var bits = new byte[ids.Max() / 8 + 1];
            foreach (var id in ids) bits[id / 8] |= (byte)(1 << (int)(id % 8));
            exist[g.Key.FileName] = bits;
        }
        return exist;
    }

    static long CountBits(byte[] bits) => bits.Sum(b => (long)BitOperations.PopCount(b));

    // The bits as text for one line of the saved file: how many are set, then the bytes, deflated, in base64.
    static string Pack(byte[] bits)
    {
        using var packed = new MemoryStream();
        using (var z = new DeflateStream(packed, CompressionLevel.Optimal)) z.Write(bits);
        return $"{CountBits(bits)}\t{Convert.ToBase64String(packed.ToArray())}";
    }

    // Null when the text is damaged: it can't be unpacked, or the count is another one.
    static byte[]? Unpack(string text)
    {
        var tab = text.IndexOf('\t');
        if (tab < 0) return null;
        try
        {
            using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(text[(tab + 1)..])), CompressionMode.Decompress);
            using var bits = new MemoryStream();
            z.CopyTo(bits);
            return CountBits(bits.ToArray()).ToString() == text[..tab] ? bits.ToArray() : null;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException) { return null; }
    }

    // 0.1.9 rename: SF_CUT_CHECK_CACHE_DIR. The old SFCUTCHECK_CACHE_DIR is still read, second, though the 0.2.0
    // CHANGELOG entry expected 0.2.0 to be the last release that did; the docs prefer the new name.
    public static string DefaultDir =>
        Environment.GetEnvironmentVariable("SF_CUT_CHECK_CACHE_DIR") is { Length: > 0 } d ? d
        : Environment.GetEnvironmentVariable("SFCUTCHECK_CACHE_DIR") is { Length: > 0 } old ? old
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sf-cut-check");

    /// <summary>A note when 0.1.8's saved-scan folder is still there (0.1.9 review): its file is stale after the rename
    /// and the rules change, so the user may delete it. Null when there is nothing to say.</summary>
    public static string? OldDirNote()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(appData)) return null;   // never a relative "sfcutcheck" in the current folder
        var old = Path.Combine(appData, "sfcutcheck");
        if (!Directory.Exists(old)) return null;
        // No note when the folder in use is the old one or inside it (deleting it would delete the new scan).
        try
        {
            var oldFull = Path.GetFullPath(old).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var nowFull = Path.GetFullPath(DefaultDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            if (nowFull.StartsWith(oldFull, StringComparison.OrdinalIgnoreCase)) return null;
        }
        catch (Exception) { return null; }   // a cache path that can't be resolved: say nothing rather than stop
        return $"note: the saved scan of older versions in {old} isn't used any more; you can delete that folder.";
    }

    /// <summary>The plugin reader's version (Mutagen.Bethesda.Starfield), part of the key since 0.3.0: a newer Mutagen can
    /// read links an older one missed (0.55.0 reads script properties 0.54.4 left out, which changed 171,406 official
    /// verdicts), so a scan saved by another reader is scanned again, never reused. It is the package version (with any
    /// prerelease tag such as -fixes.31), not the assembly version, which is 0.55.0.0 for every 0.55.0 build.</summary>
    public static readonly string ReaderVersion = ReadReaderVersion();

    static string ReadReaderVersion()
    {
        var asm = typeof(Mutagen.Bethesda.Starfield.Weapon).Assembly;
        return asm.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? asm.GetName().Version?.ToString() ?? "unknown";
    }

    /// <summary>The key for the official plugins as they are on disk now.</summary>
    public static string KeyFor(string dataDir, IReadOnlyList<string> officialPlugins) => KeyFor(dataDir, officialPlugins, ReaderVersion);

    /// <summary>The key as a given plugin reader version would make it (tests compare readers).</summary>
    public static string KeyFor(string dataDir, IReadOnlyList<string> officialPlugins, string readerVersion)
    {
        var sb = new StringBuilder(RulesVersion).Append('\n').Append("format ").Append(FormatVersion).Append('\n')
            .Append("reader ").Append(readerVersion).Append('\n').Append("folder ").Append(FolderId(dataDir)).Append('\n');
        foreach (var p in officialPlugins)
        {
            var fi = new FileInfo(Path.Combine(dataDir, p));
            sb.Append(p.ToLowerInvariant()).Append('|').Append(fi.Exists ? fi.Length : -1).Append('|')
              .Append(fi.Exists ? fi.LastWriteTimeUtc.Ticks : 0).Append('\n');
        }
        return Hash(sb.ToString());
    }

    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16].ToLowerInvariant();

    /// <summary>Which Data folder a saved scan belongs to: a hash of its full path, never the path itself (0.3.2). It's
    /// part of the key, so two folders with the same files don't share a file that a scan of one of them removes.</summary>
    static string FolderId(string dataDir)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDir));
        return Hash(OperatingSystem.IsWindows() ? full.ToUpperInvariant() : full);
    }

    static string PathFor(string dir, string key) => Path.Combine(dir, $"official-{key}.txt");

    /// <summary>The saved scan for these plugins as they are now, or null (with the reason in the log).</summary>
    public static OfficialCache? TryLoad(string dir, string dataDir, IReadOnlyList<string> officialPlugins)
    {
        var key = KeyFor(dataDir, officialPlugins);
        var path = PathFor(dir, key);
        if (!File.Exists(path))
        {
            Log.Write($"no saved official scan for the current game files (looked for {path})");
            return null;
        }
        try
        {
            var notStrong = new Dictionary<FormKey, Tier>();
            var failedLinks = new HashSet<FormKey>();
            var failedCellFields = new HashSet<FormKey>();
            var editorIds = new Dictionary<FormKey, string>();
            var carriers = new HashSet<(FormKey Npc, FormKey Keyword)>();
            var exist = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            string made = "?";
            foreach (var line in File.ReadLines(path))
            {
                if (line.StartsWith("# made ")) { made = line[7..]; continue; }
                if (line.Length == 0 || line[0] == '#') continue;
                var tab = line.IndexOf('\t');
                if (tab < 0 || !FormKey.TryFactory(line.Substring(0, tab), out var fk)) throw new InvalidDataException($"bad line: {line}");
                switch (line.Substring(tab + 1))
                {
                    case FailedLinksMark: failedLinks.Add(fk); break;
                    case FailedCellFieldsMark: failedCellFields.Add(fk); break;
                    case "Weak": notStrong[fk] = Tier.Weak; break;
                    case "Dev": notStrong[fk] = Tier.Dev; break;
                    case "None": notStrong[fk] = Tier.None; break;
                    case var s when s.StartsWith(EditorIdMark, StringComparison.Ordinal): editorIds[fk] = s[EditorIdMark.Length..]; break;
                    case var s when s.StartsWith(CarriesMark, StringComparison.Ordinal) && FormKey.TryFactory(s.AsSpan(CarriesMark.Length), out var kw):
                        carriers.Add((fk, kw)); break;
                    case var s when s.StartsWith(ExistMark, StringComparison.Ordinal):
                        exist[fk.ModKey.FileName] = Unpack(s[ExistMark.Length..])
                            ?? throw new InvalidDataException($"the list of the records of {fk.ModKey.FileName} is damaged"); break;
                    default: throw new InvalidDataException($"bad line: {line}");
                }
            }
            if (officialPlugins.FirstOrDefault(p => !exist.ContainsKey(p)) is { } unlisted)
                throw new InvalidDataException($"the list of the records of {unlisted} is missing");
            Log.Write($"loaded the saved official scan {Log.Describe(path)}: {exist.Values.Sum(CountBits):N0} records, {notStrong.Count:N0} not strongly reached, " +
                      $"{failedLinks.Count:N0} with links Mutagen couldn't read, {failedCellFields.Count:N0} cells with unreadable fields, " +
                      $"{carriers.Select(c => c.Npc).Distinct().Count():N0} NPCs with a technician keyword");
            return new OfficialCache(key, FolderId(dataDir), made, notStrong, failedLinks, failedCellFields, editorIds, carriers, exist, officialPlugins);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Log.Write($"the saved official scan {path} can't be read ({e.Message}); scanning again");
            return null;
        }
    }

    /// <summary>Makes the cache from a walk over exactly the official plugins.</summary>
    public static OfficialCache FromWalk(Walk w, string dataDir, IReadOnlyList<string> officialPlugins)
    {
        var ix = w.Index;
        var known = Enumerable.Range(0, ix.NodeCount).Where(id => ix.Defined.Contains(id) || w.TierOf[id] != Tier.None).ToList();
        var notStrong = new Dictionary<FormKey, Tier>();
        foreach (var id in known)
            if (w.TierOf[id] != Tier.Strong) notStrong[ix.KeyOf(id)] = w.TierOf[id];
        var failedLinks = ix.FailedIds.Select(ix.KeyOf).ToHashSet();
        var failedCellFields = ix.CellFieldFailedIds.Select(ix.KeyOf).ToHashSet();
        var editorIds = new Dictionary<FormKey, string>();
        var carriers = new HashSet<(FormKey Npc, FormKey Keyword)>();
        foreach (var (id, edid) in ix.EditorIds)
        {
            if (ix.TypeOf(id) != "Keyword") continue;
            if (string.Equals(edid, Rules.ShipBuilderWorkbench, StringComparison.OrdinalIgnoreCase)) editorIds[ix.KeyOf(id)] = edid;
            if (!edid.StartsWith(Rules.TechnicianKeywordPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            editorIds[ix.KeyOf(id)] = edid;
            foreach (var npc in w.TechniciansWith(id))
            {
                carriers.Add((ix.KeyOf(npc), ix.KeyOf(id)));
                if (ix.EditorIdOf(npc) is { } name) editorIds[ix.KeyOf(npc)] = name;
            }
        }
        return new OfficialCache(KeyFor(dataDir, officialPlugins), FolderId(dataDir), DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") + " UTC", notStrong,
            failedLinks, failedCellFields, editorIds, carriers, ExistBits(known.Select(ix.KeyOf), officialPlugins), officialPlugins);
    }

    /// <summary>Writes the cache; a failure is logged, not fatal (the next run just scans again).</summary>
    public void Save(string dir, IReadOnlyList<string> officialPlugins)
    {
        var path = PathFor(dir, Key);
        try
        {
            Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            using (var wtr = new StreamWriter(tmp, false, new UTF8Encoding(false)))
            {
                wtr.WriteLine(FirstLine);
                wtr.WriteLine($"# made {MadeUtc}");
                wtr.WriteLine($"{BuildLine}{string.Join(", ", officialPlugins)}");
                wtr.WriteLine(FolderLine);
                wtr.WriteLine("# records not strongly reached (every other official record is): FormKey<TAB>tier");
                foreach (var (k, t) in notStrong.OrderBy(kv => kv.Key.ToString(), StringComparer.Ordinal))
                    wtr.WriteLine($"{k}\t{(t == Tier.None ? "None" : t.ToString())}");
                wtr.WriteLine($"# records Mutagen couldn't read: FormKey<TAB>{FailedLinksMark} (its links) or {FailedCellFieldsMark} (a cell's location or linked references)");
                foreach (var k in failedLinks.Select(k => k.ToString()).OrderBy(s => s, StringComparer.Ordinal))
                    wtr.WriteLine($"{k}\t{FailedLinksMark}");
                foreach (var k in failedCellFields.Select(k => k.ToString()).OrderBy(s => s, StringComparer.Ordinal))
                    wtr.WriteLine($"{k}\t{FailedCellFieldsMark}");
                wtr.WriteLine("# ship technicians: FormKey<TAB>!editorid<TAB>EditorID, and NPC<TAB>!carries<TAB>keyword");
                foreach (var (k, edid) in editorIds.OrderBy(kv => kv.Key.ToString(), StringComparer.Ordinal))
                    wtr.WriteLine($"{k}\t{EditorIdMark}{edid}");
                foreach (var line in carriers.Select(c => $"{c.Npc}\t{CarriesMark}{c.Keyword}").OrderBy(s => s, StringComparer.Ordinal))
                    wtr.WriteLine(line);
                wtr.WriteLine("# the records that exist or that a reached record names: 000000:plugin<TAB>!exist<TAB>how many<TAB>one bit for each FormID, deflated, in base64");
                foreach (var p in officialPlugins)
                    wtr.WriteLine($"000000:{p}\t{ExistMark}{Pack(exist[p])}");
            }
            File.Move(tmp, path, overwrite: true);
            Log.Write($"saved the official scan to {Log.Describe(path)}");
            RemoveOld(dir, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"couldn't save the official scan to {path}: {e.Message} (the next --plugin run scans the game again)");
        }
    }

    const string FirstLine = "# sf-cut-check: saved scan of the official files. Safe to delete; it's rebuilt when needed.";

    // The third line of a saved scan up to its plugin list: what made it.
    static string BuildLine => $"# {RulesVersion}; format {FormatVersion}; Mutagen {ReaderVersion}; plugins: ";

    // The fourth line: the Data folder it belongs to.
    string FolderLine => $"# data folder {folder}";

    /// <summary>After a save, removes the files in this folder that would otherwise stay for good: the saved scans this
    /// build can't use (another Mutagen, file format or rules version; 0.3.1), the earlier ones of the same Data folder,
    /// and what a save that was interrupted over an hour ago left (.tmp; a newer one may be another run saving) (0.3.2).
    /// Only files with the tool's own name and first line; a scan by this same build of another Data folder stays.</summary>
    void RemoveOld(string dir, string saved)
    {
        string[] files;
        try { files = Directory.GetFiles(dir, "official-*"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The new scan is saved by now, so this is no failed save (0.3.2).
            Log.Write($"couldn't look for old saved scans in {dir}: {e.Message} (you can delete them)");
            return;
        }
        foreach (var old in files)
        {
            var name = Regex.Match(Path.GetFileName(old), "^official-[0-9a-f]{16}\\.txt(\\.tmp)?$");
            if (!name.Success || Path.GetFileName(old) == Path.GetFileName(saved)) continue;
            try
            {
                var head = File.ReadLines(old).Take(4).ToList();
                string why;
                if (name.Groups[1].Success)
                {
                    // One stopped early can be empty or end inside the first line.
                    var ours = head.Count == 0 || head[0] == FirstLine || head.Count == 1 && FirstLine.StartsWith(head[0], StringComparison.Ordinal);
                    if (!ours || File.GetLastWriteTimeUtc(old) > DateTime.UtcNow.AddHours(-1)) continue;
                    why = "left by a save that was interrupted";
                }
                else if (head.Count < 3 || head[0] != FirstLine) continue;
                else if (!head[2].StartsWith(BuildLine, StringComparison.Ordinal)) why = "a saved scan this version can't use";
                else if (head.Count > 3 && head[3] == FolderLine) why = "an earlier saved scan of the same Data folder";
                else continue;
                File.Delete(old);
                Log.Write($"removed {old}: {why}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write($"couldn't remove the old saved scan {old}: {e.Message} (you can delete it)");
            }
        }
    }

    /// <summary>Adds the official records a small index refers to as roots at their saved tiers, and marks those Mutagen
    /// couldn't read in the full scan the same way a full read would (0.2.0), so their verdict is CannotCheck as there.
    /// First it adds the official technicians that carry a keyword the index refers to, so rule ship-technician works
    /// as in a full read (0.3.1). An official FormKey without a record that no reached official record names is left alone
    /// (0.3.3): nothing starts from it, and a record the plugin itself adds under one is judged like its other records.</summary>
    public int SeedRoots(RefIndex ix)
    {
        ix.AddSavedTechnicians(carriers, editorIds);
        var n = 0;
        var marked = 0;
        for (var id = 0; id < ix.NodeCount; id++)
        {
            var k = ix.KeyOf(id);
            if (!IsOfficial(k) || !Exists(k)) continue;
            // The plugin's own whole version of the record decides, as in a full read (0.3.2).
            if (failedLinks.Contains(k) && !ix.HasWholeVersion(id) && ix.FailedIds.Add(id)) { marked++; Unreadable(k, "links"); }
            if (failedCellFields.Contains(k) && ix.CellFieldFailedIds.Add(id)) { marked++; Unreadable(k, "cell location or linked references"); }
            var rule = TierOf(k) switch
            {
                Tier.Strong => Rules.OfficialStrong,
                Tier.Weak => Rules.OfficialWeak,
                Tier.Dev => Rules.OfficialDev,
                _ => null,
            };
            if (rule == null) { ix.UnreachedOfficial.Add(id); continue; }
            ix.Roots.Add((id, rule));
            n++;
        }
        if (marked > 0) Log.Write($"marked {marked:N0} official records the saved scan lists as unreadable by Mutagen");
        return n;

        // Listed one by one, as a full read lists them (0.3.1).
        void Unreadable(FormKey k, string what)
        {
            ix.Failed.Add((k, "official record", $"{what} unreadable (from the saved scan)"));
            Log.Write($"Mutagen failed on official record {k}: {what} unreadable (from the saved scan)");
        }
    }
}
