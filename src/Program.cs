// sf-cut-check: read-only finder of Starfield records the game can never reach.
//   sf-cut-check scan  [common options] [--plugin <file.esm>] [--types Weapon,Armor] [--all-types] [--out <folder>]
//   sf-cut-check why   <FormID:Plugin.esm | EditorID> [more...] [common options]
//   sf-cut-check find  <text> [more...] [--word] [--types ...] [--max N] [common options]
//   sf-cut-check spike [common options] [--skip Type,Type]     (index size, time and memory)
//   common options: --data <Data folder>  --plugins a.esm,b.esm  --language <code>  --verbose  --log <file>
// Exit codes: 0 done; 1 why found nothing for a record, or --plugin found records nothing reaches; 3 --plugin found none but some records could not be checked; 2 can't run (bad option, unknown --types name, no Data folder, can't write).
using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
using SfCutCheck;

const string Version = "0.3.3";
const string DefaultData = @"C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data";
const string Usage =
    "usage:\n" +
    "  sf-cut-check scan [--data <Data folder>] [--plugins a.esm,b.esm | --plugin <file.esm> [--masters-dir <folder>]... [--no-cache]] [--types Weapon,Armor] [--all-types] [--out <folder>] [--language <code>] [--verbose] [--log <file>]\n" +
    "  sf-cut-check why <FormID:Plugin.esm | EditorID> [more records...] [--data <Data folder>] [--plugins a.esm,b.esm] [--language <code>] [--verbose] [--log <file>]\n" +
    "  sf-cut-check find <text> [more...] [--word] [--types Weapon,Armor] [--max N] [--data ...] [--plugins ...] [--language <code>] [--verbose] [--log <file>]\n" +
    "  sf-cut-check spike [--data <Data folder>] [--plugins a.esm,b.esm] [--skip Type,Type]\n" +
    "  sf-cut-check --version";

// Attribution (user, 2026-11-11): one line on stderr at the start of every run, so stdout (the summary and RESULT)
// stays the same for scripts; --version prints it with the credits.
// Plain ASCII separators: older consoles (Windows PowerShell 5, cmd) can garble "·".
SafeConsoleWriter.Install();   // plugin text never reaches the terminal raw (2026-11-16)
var byline = $"sf-cut-check {Version} by {About.Author} - {About.License} - {About.Url}";
if (args.Length == 1 && args[0] is "--version" or "-v")
{
    Console.WriteLine(byline);
    Console.WriteLine($"Reads plugins with {About.MutagenCredit}.");
    Console.WriteLine("Free software: you can share and change it under the GNU GPL version 3. It comes with no warranty.");
    return 0;
}
if (args.Length == 0 || args[0] is not ("scan" or "why" or "find" or "spike")) Console.Error.WriteLine(byline);
if (args.Length == 0 || args[0] is not ("scan" or "why" or "find" or "spike")) { Console.Error.WriteLine(Usage); return 2; }
var command = args[0];
var data = DefaultData;
List<string>? plugins = null;
var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
HashSet<string>? onlyTypes = null;
var allTypes = false;
var word = false;
var max = 40;
var outDir = Path.Combine("out", "scan");
var targets = new List<string>();
var sw = Stopwatch.StartNew();
var total = Stopwatch.StartNew();    // the whole run, for "time:" and the report
string? pluginPath = null;          // --plugin: report only the records this plugin adds
string? pluginName = null;
var extraDirs = new List<string>();   // --masters-dir folders, then --plugin's own folder
var dataGiven = false;
var noCache = false;                 // --no-cache: --plugin reads the official files again instead of the saved scan
OfficialCache? officialCache = null;
string? languageArg = null;          // --language <code>: in-game names in this language (en when not given)
var language = Mutagen.Bethesda.Strings.Language.English;
try { return Run(); }
catch (UsageException e)
{
    // An option given without its value (0.2.1, C7): a usage mistake, not a crash.
    Log.Write($"usage error: {e.Message}");
    Console.Error.WriteLine($"{e.Message}\n{Usage}");
    return 2;
}
catch (Exception e)
{
    Log.Write($"stopped: {e}");
    Console.Error.WriteLine(e is Mutagen.Bethesda.Plugins.Exceptions.RecordException { FormKey: { } key } re
        ? ResultText.StoppedAtRecordText($"{key}{(string.IsNullOrEmpty(re.EditorID) ? "" : " " + re.EditorID)}", RefIndex.Reading ?? re.ModKey?.ToString() ?? "a plugin", e.Message)
        : $"sf-cut-check stopped{(RefIndex.Reading is { } reading ? $" while reading {reading}" : "")}: {e.GetType().Name}: {e.Message}");
    Console.Error.WriteLine("Run again with --log <file> and send that file with a bug report; it has the full error.");
    return 2;
}
finally { Log.Close(); }

int Run()
{
for (var i = 1; i < args.Length; i++)
{
    string Next() => Options.Value(args, ref i);
    switch (args[i])
    {
        case "--verbose": Log.ToStderr(); break;
        case "--log":
            if (Log.ToFile(Next()) is { } logError) { Console.Error.WriteLine(logError); return 2; }
            break;
        case "--data": data = Next(); dataGiven = true; break;
        case "--masters-dir":
            var md = Next();
            if (!Directory.Exists(md)) { Console.Error.WriteLine($"no folder {Path.GetFullPath(md)} for --masters-dir. Give it a folder that holds the plugin's masters (for example an MO2 mod folder)."); return 2; }
            extraDirs.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(md)));   // "dir\\" and "dir" are one folder (0.2.2)
            break;
        case "--plugins": plugins = Next().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); break;
        case "--skip": foreach (var s in Next().Split(',')) skip.Add(s.Trim()); break;
        case "--types": onlyTypes = new(Next().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase); break;
        case "--all-types": allTypes = true; break;
        case "--plugin": pluginPath = Next(); break;
        case "--no-cache": noCache = true; break;
        case "--word": word = true; break;
        case "--max":
            if (!int.TryParse(Next(), out max) || max < 1) { Console.Error.WriteLine("--max needs a whole number, 1 or more (for example --max 40)"); return 2; }
            break;
        case "--out": outDir = Next(); break;
        case "--language": languageArg = Next(); break;
        default:
            if (command is "why" or "find" && !args[i].StartsWith("--")) { targets.Add(args[i]); break; }
            Console.Error.WriteLine($"unknown option {args[i]}\n{Usage}");
            return 2;
    }
}
if (command == "why" && targets.Count == 0) { Console.Error.WriteLine($"why needs a record: a FormID:Plugin.esm or an EditorID\n{Usage}"); return 2; }
if (command == "find" && targets.Count == 0) { Console.Error.WriteLine($"find needs some text to look for in EditorIDs\n{Usage}"); return 2; }

// The version and arguments go to the --log file first, so a --types refusal's log says which run stopped (0.3.0).
Log.Write($"sf-cut-check {Version}, command {command}, arguments: {string.Join(" ", args)}");
// A --types name that is no record type says so (0.2.3), before any plugin is read, instead of "nothing to report".
if (onlyTypes is { Count: 0 } && command is "scan" or "find")
{
    // "--types ," names no type at all; it used to scan nothing and print "nothing to report" (0.3.0).
    Console.Error.WriteLine(TypeNames.EmptyMessage);
    Log.Write($"stopped: {TypeNames.EmptyMessage}");
    return 2;
}
if (onlyTypes != null && command is "scan" or "find" && TypeNames.Known() is { } knownTypes
    && TypeNames.Unknown(onlyTypes, knownTypes) is { Count: > 0 } badTypes)
{
    Console.Error.WriteLine(TypeNames.Message(badTypes));
    Log.Write($"stopped: {TypeNames.Message(badTypes)}");   // so a --log file says why the run stopped (0.3.0)
    return 2;
}

Console.Error.WriteLine(byline);
var dataWhy = dataGiven ? "from --data" : "Steam's usual folder, no --data given";
if (!dataGiven && !File.Exists(Path.Combine(data, "Starfield.esm")))
{
    // No --data and no Steam install in the usual place. First ask Mutagen's install finder (Steam's library list,
    // the Xbox app's records), then try Game Pass's usual folder on each drive (code review finding 9, 2026-11-11).
    string? found = null;
    try
    {
        if (Mutagen.Bethesda.Installs.GameLocations.TryGetDataFolder(Mutagen.Bethesda.GameRelease.Starfield, out var dp)
            && File.Exists(Path.Combine(dp.Path, "Starfield.esm")))
        { found = dp.Path; dataWhy = "found by Mutagen's install finder (no --data given, not in Steam's usual folder)"; }
    }
    catch (Exception e) { Log.Write($"Mutagen's install finder failed: {e.GetType().Name}: {e.Message}"); }
    found ??= DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)
        .Select(d => Path.Combine(d.RootDirectory.FullName, "XboxGames", "Starfield", "Content", "Data"))
        .FirstOrDefault(p => File.Exists(Path.Combine(p, "Starfield.esm")));
    if (found != null)
    {
        if (!dataWhy.StartsWith("found")) dataWhy = "Game Pass's usual folder (no --data given, no Steam install found)";
        data = found;
    }
}
Log.Write($"Data folder: {Path.GetFullPath(data)} ({dataWhy})");
if (extraDirs.Count > 0) Log.Write($"--masters-dir folders, searched before the Data folder: {string.Join(", ", extraDirs)}");
if (!File.Exists(Path.Combine(data, "Starfield.esm")))
{
    Console.Error.WriteLine($"no Starfield.esm in {Path.GetFullPath(data)}. Give --data the game's Data folder: for Steam usually " +
        @"""C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data"", for Game Pass ""<drive>:\XboxGames\Starfield\Content\Data"".");
    Log.Write("stopped: no Starfield.esm in the Data folder");
    return 2;
}
Log.Write($"Starfield.esm: {Log.Describe(Path.Combine(data, "Starfield.esm"))}");
if (Languages.Check(languageArg, [data], "Starfield.esm", out language) is { } languageError)
{
    Console.Error.WriteLine(languageError);
    Log.Write($"stopped: {languageError}");
    return 2;
}
Log.Write($"in-game names in {language} ({Languages.CodeOf(language)}){(languageArg == null ? ", the default (no --language given)" : ", from --language")}");

if (command == "scan")
{
    // Fail early, before the 2-minute read, if the reports can't be written.
    try { Directory.CreateDirectory(outDir); var probe = Path.Combine(outDir, ".sf-cut-check-write-test"); File.WriteAllText(probe, ""); File.Delete(probe); }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
    {
        Console.Error.WriteLine($"can't write the reports to {Path.GetFullPath(outDir)}: {e.Message} Give --out a folder you can write to, such as one in your Documents folder.");
        Log.Write($"stopped: --out {outDir} isn't writable: {e.Message}");
        return 2;
    }
}

if (pluginPath != null)
{
    // A plugin name looks in the Data folder; a path can be anywhere (a build folder), and its folder is searched
    // for masters first.
    var full = Path.IsPathRooted(pluginPath) || pluginPath.Contains(Path.DirectorySeparatorChar) || pluginPath.Contains('/')
        ? Path.GetFullPath(pluginPath) : Path.Combine(data, pluginPath);
    if (!File.Exists(full))
    {
        Console.Error.WriteLine($"no plugin {full}. Give --plugin the plugin's file name (if it's in the Data folder) or its full path.");
        return 2;
    }
    pluginName = Path.GetFileName(full);
    // The plugin's own folder is searched first, so the file the user named is the one read, even when a
    // --masters-dir folder holds another copy (code review finding 2, 2026-11-11).
    var ownDir = Path.GetDirectoryName(full)!;
    foreach (var other in extraDirs.Where(d => !string.Equals(d, ownDir, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(d, pluginName))))
        Log.Write($"note: {other} also has a {pluginName}; reading {full}, the one --plugin names");
    extraDirs.RemoveAll(d => string.Equals(d, ownDir, StringComparison.OrdinalIgnoreCase));
    extraDirs.Insert(0, ownDir);
    // Context: the official files, then the plugin's own masters (and theirs) in load order, then the plugin.
    plugins ??= Official.Find(data);
    var order = new List<string>();
    var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string? loop = null;
    string? badMaster = null;
    string? damaged = null;
    void AddWithMasters(string name)
    {
        if (order.Contains(name, StringComparer.OrdinalIgnoreCase) || plugins.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        // A plugin that lists itself, or a circle of masters, would otherwise recurse forever (code review finding 3).
        if (!visiting.Add(name)) { loop ??= name; return; }
        // A master name comes from the plugin file: anything but a plain file name (a network path such as
        // \\server\share\x.esm, a drive or "..") is never looked up, or Windows would contact that server (0.1.7).
        if (!BuildKit.GameData.IsPlainPluginName(name)) { badMaster ??= name; return; }
        var at = extraDirs.Append(data).Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
        if (at != null)
        {
            try { foreach (var m in BuildKit.GameData.HeaderMasters(at)) AddWithMasters(m); }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException or IOException)
            { damaged ??= name; Log.Write($"stopped: {name} can't be read: {e.GetType().Name}: {e.Message}"); return; }
        }
        order.Add(name);
    }
    AddWithMasters(pluginName);
    if (damaged != null)
    {
        Console.Error.WriteLine(ResultText.DamagedText(BuildKit.GameData.Printable(damaged), BuildKit.GameData.Printable(pluginName), string.Equals(damaged, pluginName, StringComparison.OrdinalIgnoreCase)));
        return 2;
    }
    if (badMaster != null)
    {
        Console.Error.WriteLine($"{pluginName} (or one of its masters) lists a master \"{BuildKit.GameData.Printable(badMaster)}\" that is not a plain plugin " +
                                "file name (Name.esm, .esp or .esl with no folder, drive or network path). The file is damaged or unsafe, so it was not read.");
        Log.Write($"stopped: bad master name {BuildKit.GameData.Printable(badMaster)}");
        return 2;
    }
    if (loop != null)
    {
        Console.Error.WriteLine($"{loop} is its own master (directly or through its masters), so it can't be loaded. Fix its master list in the Creation Kit or xEdit.");
        Log.Write($"stopped: master loop at {loop}");
        return 2;
    }
    Log.Write($"--plugin {full}: reporting only records it adds; its own non-official masters: {(order.Count > 1 ? string.Join(", ", order.Take(order.Count - 1)) : "none")}");
    // A mod's records count as used only if the game can reach them, often through Bethesda's own records (a leveled
    // list, a quest, a cell the mod adds to). So the official files must be scanned too. The saved result of that
    // scan (OfficialCache) is used when the game files haven't changed; otherwise they're read and the result saved.
    var officialList = plugins;
    if (command == "scan" && !noCache && !args.Contains("--plugins") && skip.Count == 0
        && !officialList.Contains(pluginName, StringComparer.OrdinalIgnoreCase))
    {
        var cacheDir = OfficialCache.DefaultDir;
        officialCache = OfficialCache.TryLoad(cacheDir, data, officialList);
        if (officialCache == null)
        {
            Console.Error.WriteLine($"Checking {pluginName}. A mod's records count as used only if the game can reach them, often through");
            Console.Error.WriteLine($"Bethesda's own records, so the {officialList.Count} official files are scanned first (about 2-3 minutes).");
            Console.Error.WriteLine("The result is saved, so later checks of any mod take seconds until the game files change.");
            sw.Restart();
            var officialIndex = RefIndex.Build(data, officialList, skip, msg => Console.Error.WriteLine($"  {sw.Elapsed.TotalSeconds,6:F1}s {msg}"));
            if (officialIndex.Skipped.Count > 0)
            {
                Console.Error.WriteLine($"couldn't read all the official files ({string.Join(", ", officialIndex.Skipped.Select(BuildKit.GameData.Printable))}: missing, locked or damaged). Nothing was saved. Check the game files (Steam: verify integrity), then run again.");
                return 2;
            }
            officialCache = OfficialCache.FromWalk(new Walk(officialIndex), data, officialList);
            officialCache.Save(cacheDir, officialList);
            Console.Error.WriteLine($"  {sw.Elapsed.TotalSeconds,6:F1}s official scan done and saved; now reading {pluginName}");
            if (OfficialCache.OldDirNote() is { } oldNote) { Console.Error.WriteLine(oldNote); Log.Write(oldNote); }
        }
        else
        {
            Console.Error.WriteLine($"Checking {pluginName} against the saved scan of the {officialList.Count} official files (made {officialCache.MadeUtc};");
            Console.Error.WriteLine("your game files haven't changed since). Reading only the mod. Add --no-cache to scan the official files again.");
        }
        plugins = order;
    }
    else
    {
        Console.Error.WriteLine($"Checking {pluginName}. The official files are read too, because a mod's records count as used only if the");
        Console.Error.WriteLine($"game can reach them{(noCache ? " (--no-cache: the saved scan isn't used)" : "")}.");
        plugins = plugins.Concat(order).ToList();
    }
}
plugins ??= Official.Find(data);
Log.Write($"plugins to read ({(args.Contains("--plugins") ? "from --plugins" : officialCache != null ? "the plugin and its non-official masters; the official files come from the saved scan" : "the official files found in the Data folder")}{(pluginName != null && officialCache == null ? ", then --plugin and its masters" : "")}): {string.Join(", ", plugins)}");
sw.Restart();
if (officialCache == null)
    Console.Error.WriteLine($"reading {plugins.Count} plugins from {data} (about 2 minutes for the whole official set)...");
var index = RefIndex.Build(data, plugins, skip, msg => Console.Error.WriteLine($"  {sw.Elapsed.TotalSeconds,6:F1}s {msg}"), extraDirs, language);
if (index.EnglishNameFallbacks.Count > 0)
    Console.Error.WriteLine($"  note: some in-game names stay in English, because these plugins have no {language} text for them: " +
                            string.Join(", ", index.EnglishNameFallbacks.Select(kv => $"{kv.Key} ({kv.Value:N0})")));
if (officialCache != null)
    Log.Write($"seeded {officialCache.SeedRoots(index):N0} official records from the saved scan");
if (ResultText.UnreadableText(index.UnreadableCount) is { } unreadable)
{
    Log.Write(unreadable);
    if (command != "scan") Console.Error.WriteLine($"  note: {unreadable}");   // scan prints it with its result
}
if (pluginName != null && !index.PluginsRead.Contains(pluginName, StringComparer.OrdinalIgnoreCase))
{
    Console.Error.WriteLine($"couldn't read {pluginName}: it or one of its masters is missing or damaged ({string.Join(", ", index.Skipped.Select(BuildKit.GameData.Printable))}). Put the masters in the Data folder or next to the plugin.");
    return 2;
}
Log.Write($"index built in {sw.Elapsed.TotalSeconds:F1} s: {ResultText.P(index.Defined.Count, "record")}, {index.EdgeCount:N0} links");
if (index.PluginsRead.Count == 0)
{
    Console.Error.WriteLine($"none of the plugins could be read from {Path.GetFullPath(data)}: {string.Join(", ", index.Skipped.Select(BuildKit.GameData.Printable))}. Check the names in --plugins, that each one's masters are in the Data folder, and that the files aren't damaged.");
    return 2;
}

if (command == "spike") return Spike(index, sw);


var walk = new Walk(index);
walk.LogRoots();
Console.Error.WriteLine($"  {sw.Elapsed.TotalSeconds,6:F1}s walk done");
Log.Write($"walk done at {sw.Elapsed.TotalSeconds:F1} s");
// A plain scan of exactly the official files also saves the result for later --plugin runs.
if (command == "scan" && pluginName == null && !noCache && !args.Contains("--plugins") && skip.Count == 0 && index.Skipped.Count == 0)
{
    OfficialCache.FromWalk(walk, data, plugins).Save(OfficialCache.DefaultDir, plugins);
    if (OfficialCache.OldDirNote() is { } oldNote) { Console.Error.WriteLine(oldNote); Log.Write(oldNote); }
}
if (command == "scan") return Scan(walk);
if (command == "find") return Find(walk);
var worst = 0;
foreach (var t in targets) { worst = Math.Max(worst, Why(walk, t)); Console.WriteLine(); }
return worst;
}

int Scan(Walk w)
{
    var ix = w.Index;
    if (pluginName == null)
    {
        Console.WriteLine($"plugins: {string.Join(", ", ix.PluginsRead)}");
        Console.WriteLine($"records: {ix.Defined.Count:N0}; links: {w.LinkCount:N0}; roots: {ix.Roots.Count:N0}");
        foreach (var g in ix.Roots.GroupBy(r => r.Rule).OrderBy(g => g.Key.Tier))
            Console.WriteLine($"    root rule {g.Key.Name,-18} ({g.Key.Tier,-6}) {w.RootCount(g.Key),8:N0}  {g.Key.Means}");
        // Rule ship-technician's roots are found during the walk, so they aren't in ix.Roots (0.2.0).
        if (w.TechnicianRoots > 0)
            Console.WriteLine($"    root rule {Rules.ShipTechnician.Name,-18} ({Rules.ShipTechnician.Tier,-6}) {w.TechnicianRoots,8:N0}  {Rules.ShipTechnician.Means}");
    }
    else
        Console.WriteLine($"plugins read: {string.Join(", ", ix.PluginsRead)}{(officialCache != null ? $" (the official files from the saved scan, {officialCache.MadeUtc})" : "")}");

    bool Mine(int id) => pluginName == null || string.Equals(ix.KeyOf(id).ModKey.FileName, pluginName, StringComparison.OrdinalIgnoreCase);
    var rows = new List<(Verdict V, string Type, int Id)>();
    var verdictCounts = new Dictionary<Verdict, int>();
    foreach (var id in ix.Defined)
    {
        // --plugin: only the records the plugin adds (its overrides of other plugins' records aren't its to remove).
        if (!Mine(id)) continue;
        var type = ix.TypeOf(id);
        var v = w.VerdictOf(id);
        verdictCounts[v] = verdictCounts.GetValueOrDefault(v) + 1;
        if (v == Verdict.Reached) continue;
        if (onlyTypes != null ? !onlyTypes.Contains(type) : !allTypes && Rules.Structural.Contains(type)) continue;
        rows.Add((v, type, id));
    }
    Console.WriteLine();
    Console.WriteLine(pluginName == null ? "all records by verdict:" : $"records {pluginName} adds, by verdict:");
    foreach (var (v, n) in verdictCounts.OrderBy(kv => kv.Key)) Console.WriteLine($"    {v,-13} {n,10:N0}");

    Console.WriteLine();
    Console.WriteLine($"reported (not Reached{(onlyTypes != null ? ", --types" : allTypes ? "" : ", content types only")}): {rows.Count:N0}");
    if (rows.Count == 0) Console.WriteLine("    nothing to report");
    else
    {
        // The 20 types with the most rows; the full table is in the reports (user's test 2026-11-11: 130 rows was too long).
        var byType = rows.GroupBy(r => r.Type).OrderByDescending(g => g.Count()).ToList();
        Console.WriteLine($"    {"type",-28} {"Maybe",8} {"DevOnly",8} {"Orphaned",9} {"Unref",8} {"Cannot",7}");
        foreach (var g in byType.Take(20))
        {
            int C(Verdict v) => g.Count(r => r.V == v);
            Console.WriteLine($"    {g.Key,-28} {C(Verdict.Maybe),8:N0} {C(Verdict.DevOnly),8:N0} {C(Verdict.Orphaned),9:N0} {C(Verdict.Unreferenced),8:N0} {C(Verdict.CannotCheck),7:N0}");
        }
        if (byType.Count > 20)
            Console.WriteLine($"    ... and {ResultText.P(byType.Count - 20, "more type")} ({ResultText.P(byType.Skip(20).Sum(g => g.Count()), "record")}): see report.html");
    }

    var reportRows = new List<ReportRow>();
    foreach (var (v, type, id) in rows.OrderBy(r => r.V).ThenBy(r => r.Type).ThenBy(r => ix.KeyOf(r.Id).ToString()))
    {
        // One entry per linking record (a quest that both contains and owns a topic is one record, not two).
        // A cell's own placed references ("in" links) and the records inside it aren't listed as linking records.
        var inbound = w.InboundFromOutside(id).GroupBy(x => x.From).Select(g => g.First()).ToList();
        var reason = w.ReasonText(id);
        var key = ix.KeyOf(id);
        reportRows.Add(new ReportRow(v.ToString(), type, key.ToString(), key.ModKey.FileName, ix.EditorIdOf(id), ix.NameOf(id),
            Rules.Hint(ix.EditorIdOf(id)), reason, inbound.Count, inbound.Take(3).Select(x => ix.Describe(x.From)).ToArray()));
    }
    // The RESULT line (plugin mode) is worked out first, so the reports can show it too.
    static string P(int n, string one) => $"{n:N0} {one}{(n == 1 ? "" : "s")}";
    // "2026-11-11 22:17 UTC" -> "2026-11-11 at 22:17 UTC", for a sentence.
    static string Utc(string made) => made.Split(' ') is [var d, var t, ..] ? $"{d} at {t} UTC" : made;
    string? result = null;
    var dead = 0;
    var cannotCheck = 0;
    if (pluginName != null)
    {
        // Full sentences (user, 2026-11-11). The console line keeps "RESULT:" in front so scripts can find it.
        // Dead records the run leaves out by type (structure, or not in --types) are named in the line (0.2.1, C2).
        var res = ResultText.ForPlugin(pluginName, verdictCounts, rows.Select(x => x.V).ToList(), onlyTypes != null);
        result = res.Text;
        dead = res.Dead;
        cannotCheck = res.CannotCheck;
        Log.Write($"--plugin result: {verdictCounts.Values.Sum()} added, {res.Dead} dead, {res.LeftOutDead} dead left out by type, {res.LeftOut} not Reached left out by type, {res.CannotCheck} could not be checked");
    }
    var filter = onlyTypes != null ? $"the types {string.Join(", ", onlyTypes)}" : allTypes ? "every record type" : "content record types (structure such as placed references, navmeshes and keywords is left out)";
    // "What was checked" at the top of the report, in full sentences (user's tests 2026-11-11: the reports didn't
    // say what was checked, and then the first version used fragments).
    var single = ix.PluginsRead.Count == 1;
    var checkedLines = new List<string>
    {
        pluginName != null
            ? $"This report checks the {P(verdictCounts.Values.Sum(), "record")} that {pluginName} adds, to find any that nothing in the game reaches."
            : $"This report checks every record in Starfield's official files ({P(ix.Defined.Count, "record")} in {P(ix.PluginsRead.Count, "plugin")}), to find what the game can never reach.",
        $"The game files are in {Path.GetFullPath(data)}.",
    };
    if (pluginName != null)
        checkedLines.Add(officialCache != null
            ? $"The official files come from the saved scan made on {Utc(officialCache.MadeUtc)}, and they haven't changed since."
            : "The official files were read in full for this run.");
    checkedLines.Add(single
        ? $"The plugin read was {ix.PluginsRead[0]}."
        : $"The plugins read were {string.Join(", ", ix.PluginsRead)}.");
    if (ix.Skipped.Count > 0)
        checkedLines.Add($"These plugins were skipped, because they, or one of their masters, weren't found or are damaged: {string.Join(", ", ix.Skipped.Select(BuildKit.GameData.Printable))}.");
    if (ResultText.UnreadableText(ix.UnreadableCount) is { } unread) checkedLines.Add(unread);
    checkedLines.Add(onlyTypes != null || allTypes
        ? $"The table lists the records the game doesn't reach strongly, limited to {filter}."
        : "The table lists the records the game doesn't reach strongly, limited to content record types. Structure such as placed references, navmeshes and keywords is left out.");
    checkedLines.Add(ix.EnglishNameFallbacks.Count == 0
        ? $"In-game names are in {language} (--language {Languages.CodeOf(language)})."
        : $"In-game names are in {language} (--language {Languages.CodeOf(language)}), except where a plugin has no {language} text: {string.Join(", ", ix.EnglishNameFallbacks.Select(kv => $"{kv.Key} ({kv.Value:N0} names in English)"))}.");
    var secs = (int)Math.Round(total.Elapsed.TotalSeconds);
    checkedLines.Add($"sf-cut-check {Version} made this report on {DateTime.UtcNow:yyyy-MM-dd} at {DateTime.UtcNow:HH:mm} UTC in {secs} second{(secs == 1 ? "" : "s")}.");

    var run = new ReportRun("sf-cut-check", Version, DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm"), Path.GetFullPath(data),
        ix.PluginsRead.ToArray(), ix.Skipped.ToArray(), ix.Defined.Count, w.LinkCount,
        verdictCounts.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value), filter,
        Rules.All.Concat(ix.Roots.Select(x => x.Rule).Distinct().Except(Rules.All))
            .Select(r => (r.Name, r.Tier.ToString(), w.RootCount(r), r.Means)).ToArray(),
        pluginName ?? "Starfield's official files", checkedLines.ToArray(), result, Languages.CodeOf(language));
    var files = Report.WriteAll(outDir, run, reportRows);
    Console.WriteLine();
    Console.WriteLine("reports:");
    foreach (var f in files) Console.WriteLine($"    {Path.GetFullPath(f)}");
    if (ix.Skipped.Count > 0) Console.WriteLine($"skipped (not found, a master missing, or damaged): {string.Join(", ", ix.Skipped.Select(BuildKit.GameData.Printable))}");
    if (ResultText.UnreadableText(ix.UnreadableCount) is { } unreadNote) Console.WriteLine($"note: {unreadNote}");
    // The whole run, including the official scan in a first --plugin run (user's test 2026-11-11 showed "time: 0 s").
    Console.WriteLine($"time: {total.Elapsed.TotalSeconds:F0} s");
    if (result != null)
    {
        Console.WriteLine();
        Console.WriteLine(result);
        return ResultText.ExitCode(dead, cannotCheck);
    }
    return 0;
}

// find <text>...: records whose EditorID contains the text (or, with --word, has it as a whole word), with their
// verdicts. Lists up to --max per text (default 40) and counts every match by verdict.
int Find(Walk w)
{
    var ix = w.Index;
    foreach (var text in targets)
    {
        var key = word ? Rules.WordKey(text) : null;   // split once per text, not once per EditorID
        if (word && key == null)
        {
            Log.Write($"find --word: \"{text}\" has no letters or digits");
            Console.Error.WriteLine($"\"{text}\" has no letters or digits, so --word can't match it.");
        }
        var hits = ix.EditorIds
            .Where(kv => word ? key != null && Rules.HasWordKey(kv.Value, key) : kv.Value.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Where(kv => onlyTypes == null || onlyTypes.Contains(ix.TypeOf(kv.Key)))
            .Select(kv => (Id: kv.Key, Edid: kv.Value, V: w.VerdictOf(kv.Key)))
            .OrderBy(h => h.V).ThenBy(h => h.Edid, StringComparer.OrdinalIgnoreCase).ToList();
        Console.WriteLine(ResultText.FindHeader(text, word, hits.Count,
            hits.GroupBy(h => h.V).OrderBy(g => g.Key).Select(g => (g.Key, g.Count()))));
        // At most --max rows in all, shared between the verdicts present (code review finding 8, 2026-11-11).
        var groups = hits.GroupBy(h => h.V).OrderBy(g => g.Key).ToList();
        var shown = 0;
        for (var gi = 0; gi < groups.Count && shown < max; gi++)
        {
            var quota = Math.Max(1, (max - shown) / (groups.Count - gi));
            foreach (var h in groups[gi].Take(Math.Min(quota, max - shown)))
            {
                // Maybe and DevOnly rows name their rule and its record, as in the reports (0.1.9,
                // 2026-11-20: find showed only "Maybe", not that the record is only checked, or by what).
                // The in-game name in quotes, in the --language language (0.1.9, 2026-11-20).
                Console.WriteLine($"    {h.V,-12} {ix.TypeOf(h.Id),-22} {ix.KeyOf(h.Id),-28} {h.Edid}" +
                    (ix.NameOf(h.Id) is { } nm ? $" \"{nm}\"" : "") +
                    (h.V is Verdict.Maybe or Verdict.DevOnly ? $"  ({w.ReasonText(h.Id)})" : ""));
                shown++;
            }
        }
        if (shown < hits.Count) Console.WriteLine($"    ... {hits.Count - shown:N0} more (raise --max, or narrow with --types)");
        Console.WriteLine();
    }
    return 0;
}

int Why(Walk w, string what)
{
    var ix = w.Index;
    int id;
    if (what.Contains(':') && TryKey(what, out var key))
    {
        if (!ix.TryGetId(key, out id) || !ix.Defined.Contains(id)) { Console.WriteLine($"{key}: no such record in the plugins read"); return 1; }
    }
    else
    {
        var hits = ix.EditorIds.Where(kv => string.Equals(kv.Value, what, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList();
        if (hits.Count == 0) { Console.WriteLine($"no record has the EditorID {what} (placed references aren't searched by EditorID; give FormID:Plugin.esm)"); return 1; }
        id = hits[0];
        if (hits.Count > 1) Console.WriteLine($"({hits.Count} records have that EditorID; showing the first)");
    }

    var v = w.VerdictOf(id);
    Console.WriteLine($"{ix.Describe(id)}");
    if (ix.NameOf(id) is { } inGame) Console.WriteLine($"name: {inGame}");   // in the --language language (0.1.9)
    Console.WriteLine($"verdict: {v}");
    // The same short reason as the reports (0.1.9, 2026-11-20: `why` showed the checked-only rule but not
    // which record checks it, except by reading the path).
    if (v != Verdict.Reached) Console.WriteLine($"reason: {w.ReasonText(id)}");
    if (Rules.Hint(ix.EditorIdOf(id)) is { } hint) Console.WriteLine($"hint: EditorID contains \"{hint}\"");
    var path = w.PathTo(id);
    if (path.Count > 0)
    {
        var root = path[0];
        var rule = w.ReasonOf(id)!;
        if (rule != w.RootOf[root]) Console.WriteLine($"verdict rule {rule.Name}: {rule.Means}");
        Console.WriteLine($"reached from root rule {w.RootOf[root]!.Name} ({w.RootOf[root]!.Means}):");
        Console.WriteLine($"    {ix.Describe(root)}");
        for (var i = 1; i < path.Count; i++)
            Console.WriteLine($"    {new string(' ', Math.Min(i, 12) * 2)}-{(w.Offers(path[i - 1], path[i]) ? "offers" : KindWord(w.KindBetween(path[i - 1], path[i])))}-> {ix.Describe(path[i])}");
    }
    // Links from outside first: an interior cell's own references ("in") would otherwise fill the list (0.1.9).
    // The count matches the reports: records inside a cell (its references, its navmeshes) are counted apart, and the
    // outside links are listed first (0.1.9 review).
    var outside = w.InboundFromOutside(id).ToHashSet();
    var inbound = w.Inbound(id).OrderBy(x => outside.Contains(x) ? 0 : 1).ToList();
    var outsideFrom = outside.Select(x => x.From).ToHashSet();
    var inboundRecords = outsideFrom.Count;   // the reports' "linked from" count
    var insideRecords = inbound.Select(x => x.From).Where(f => !outsideFrom.Contains(f)).Distinct().Count();
    Console.WriteLine($"linked from {inboundRecords:N0} record(s)" +
                      (insideRecords > 0 ? $", plus {insideRecords:N0} inside it" : "") +
                      $"{(inbound.Count > 20 ? " (first 20 links)" : "")}:");
    foreach (var (from, kind) in inbound.Take(20))
        Console.WriteLine($"    {KindWord(kind),-8} {ix.Describe(from)}  [{w.VerdictOf(from)}]");
    if (ix.TypeOf(id) == "Cell")
    {
        // A cell is reached through the references inside it too (a door's teleport target, a quest alias): list the
        // records outside the cell that link to them.
        var inside = w.Outbound(id).Where(x => x.Kind == LinkKind.Contains).Select(x => x.To).ToHashSet();
        var into = inside.SelectMany(c => w.Inbound(c).Where(x => x.Kind != LinkKind.Contains && !inside.Contains(x.From) && x.From != id)
            .Select(x => (Ref: c, x.From, x.Kind))).ToList();
        Console.WriteLine($"links into the {inside.Count:N0} record(s) inside it from outside: {into.Count:N0}{(into.Count > 20 ? " (first 20)" : "")}");
        foreach (var (r, from, kind) in into.OrderBy(x => w.VerdictOf(x.From)).Take(20))
            Console.WriteLine($"    {KindWord(kind),-8} {ix.Describe(from)}  [{w.VerdictOf(from)}] -> {ix.Describe(r)}");
    }
    var outbound = w.Outbound(id).ToList();
    Console.WriteLine($"links to {outbound.Select(x => x.To).Distinct().Count():N0} record(s){(outbound.Count > 20 ? " (first 20 links)" : "")}:");
    foreach (var (to, kind) in outbound.Take(20))
        Console.WriteLine($"    {KindWord(kind),-8} {(ix.Defined.Contains(to) ? ix.Describe(to) + "  [" + w.VerdictOf(to) + "]" : ix.KeyOf(to) + "  [no plugin read defines it]")}");
    return 0;
}

static string KindWord(LinkKind k) => k switch { LinkKind.Contains => "contains", LinkKind.Owns => "owns", LinkKind.Checks => "checks", LinkKind.In => "in", _ => "links" };

static bool TryKey(string s, out FormKey key) => FormIds.TryParse(s, out key);

static int Spike(RefIndex ix, Stopwatch sw)
{
    using var proc = Process.GetCurrentProcess();
    proc.Refresh();
    Console.WriteLine($"records: {ix.NodeCount:N0}; versions read: {ix.VersionsRead:N0}");
    Console.WriteLine($"links: {ix.EdgeCount:N0} (contains {ix.ContainsCount:N0}, owns {ix.OwnsCount:N0}); to undefined records: {ix.DanglingCount:N0}");
    Console.WriteLine($"failed to enumerate: {ix.Failed.Count}");
    foreach (var f in ix.Failed) Console.WriteLine($"    {f.Type} {f.Key}: {f.Error}");
    Console.WriteLine($"cells with an unreadable location or linked references: {ix.CellFieldFailedIds.Count} ({ix.CellFieldFailures} field reads)");
    foreach (var c in ix.CellFieldFailedIds.OrderBy(c => ix.KeyOf(c).ToString(), StringComparer.Ordinal).Take(20)) Console.WriteLine($"    {ix.Describe(c)}");
    if (ix.CellFieldFailedIds.Count > 20) Console.WriteLine($"    ... and {ix.CellFieldFailedIds.Count - 20} more");
    Console.WriteLine($"time: {sw.Elapsed.TotalSeconds:F1} s; managed heap: {GC.GetTotalMemory(true) / 1e9:F2} GB; peak working set: {proc.PeakWorkingSet64 / 1e9:F2} GB");
    Console.WriteLine("links to records no plugin defines, by source type (top 10), with 3 examples each:");
    // FormIDs below 0x800 in Starfield.esm are the engine's own hard-coded forms (PlayerRef, built-in actor values):
    // no plugin defines them, so links to them are expected. The rest may be leftovers or Mutagen misreading a field.
    var allDangling = Enumerable.Range(0, ix.EdgeCount).Where(e => !ix.Defined.Contains(ix.To[e])).ToList();
    bool Engine(int e) => ix.KeyOf(ix.To[e]) is var k && k.ID < 0x800 && string.Equals(k.ModKey.FileName, "Starfield.esm", StringComparison.OrdinalIgnoreCase);
    var dangling = allDangling.Where(e => !Engine(e)).ToList();
    Console.WriteLine($"    {allDangling.Count - dangling.Count:N0} go to hard-coded engine forms (below 0x800 in Starfield.esm); {dangling.Count:N0} go elsewhere:");
    foreach (var g in dangling.GroupBy(e => ix.TypeOf(ix.From[e])).OrderByDescending(g => g.Count()).Take(10))
    {
        Console.WriteLine($"    {g.Key,-28} {g.Count(),8:N0}");
        foreach (var e in g.Take(3)) Console.WriteLine($"        {ix.Describe(ix.From[e])} -> {ix.KeyOf(ix.To[e])}");
    }
    Console.WriteLine("links by source type (top 15):");
    foreach (var (type, n) in ix.LinksByType.OrderByDescending(kv => kv.Value).Take(15)) Console.WriteLine($"    {type,-28} {n,12:N0}");
    return 0;
}
