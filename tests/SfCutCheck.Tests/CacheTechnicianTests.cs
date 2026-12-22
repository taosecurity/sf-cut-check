// 0.3.1: rule ship-technician with the saved official scan. The saved scan keeps the EditorIDs of the ship builder
// workbench and the VendorSM_ keywords, and the NPCs that carry those keywords, so a mod's own ship builder recipe
// gets the same verdict from the saved scan as from a full read (--no-cache).
//
// Two made-up plugins in a temp folder:
//   SctOfficial.esm  stands in for the official files: the workbench keyword, VendorSM_ keywords, a technician a
//                    start-game quest names, and two technicians nothing names.
//   SctMod.esm       a "mod" with one recipe per case, a start-game quest that names one of the unused technicians,
//                    and a technician of its own.
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Starfield;
using Noggog;
using SfCutCheck;
using Xunit;

namespace SfCutCheck.Tests;

public sealed class CacheTechnicianTests : IDisposable
{
    const string OfficialName = "SctOfficial.esm";
    const string ModName = "SctMod.esm";
    readonly string dir = Directory.CreateTempSubdirectory("sfcutcheck-tech-").FullName;
    readonly string cacheDir;
    readonly Dictionary<string, FormKey> keys = new();
    readonly FormKey official;

    static Npc Tech(StarfieldMod mod, string edid, Keyword kw)
    {
        var n = mod.Npcs.AddNew(edid);
        n.Keywords = new ExtendedList<IFormLinkGetter<IKeywordGetter>> { kw.ToLink<IKeywordGetter>() };
        return n;
    }

    /// <summary>A quest that starts with the game and names the NPCs in a script property each.</summary>
    static void StartQuest(StarfieldMod mod, string edid, params Npc[] named)
    {
        var q = mod.Quests.AddNew(edid);
        q.Data = new QuestData { Flags = Quest.Flag.StartGameEnabled };
        var script = new ScriptEntry { Name = edid + "Script", Properties = new ExtendedList<ScriptProperty>() };
        foreach (var n in named)
            script.Properties.Add(new ScriptObjectProperty { Name = n.EditorID!, Object = n.ToLink<IStarfieldMajorRecordGetter>() });
        q.VirtualMachineAdapter = new QuestAdapter { Scripts = new ExtendedList<ScriptEntry> { script } };
    }

    public CacheTechnicianTests()
    {
        cacheDir = Path.Combine(dir, "cache");
        var off = Plugin.New(OfficialName, PluginStyle.Full, "test", "made-up stand-in for the official files");
        var bench = off.Keywords.AddNew(Rules.ShipBuilderWorkbench);
        var otherBench = off.Keywords.AddNew("SCT_OtherWorkbench");
        var kwParts = off.Keywords.AddNew("VendorSM_SctParts");
        var kwLost = off.Keywords.AddNew("VendorSM_SctLost");
        var kwRevived = off.Keywords.AddNew("VendorSM_SctRevived");
        var kwFree = off.Keywords.AddNew("VendorSM_SctFree");
        var kwPlain = off.Keywords.AddNew("SCT_NotAVendorKeyword");
        var tech = Tech(off, "SCT_Technician", kwParts);
        tech.Keywords!.Add(kwPlain.ToLink<IKeywordGetter>());
        official = tech.FormKey;
        Tech(off, "SCT_TechnicianLost", kwLost);
        var revived = Tech(off, "SCT_TechnicianRevived", kwRevived);
        StartQuest(off, "SCT_Quest", tech);
        off.WriteToBinary(Path.Combine(dir, OfficialName), new BinaryWriteParameters());

        var mod = Plugin.New(ModName, PluginStyle.Full, "test", "made-up mod with ship builder recipes");
        var kwOwn = mod.Keywords.AddNew("VendorSM_SctModOwn");
        StartQuest(mod, "SCT_ModQuest", revived, Tech(mod, "SCT_ModTechnician", kwOwn), Tech(mod, "SCT_ModTechnicianFree", kwFree));
        void Recipe(string edid, Keyword workbench, Keyword gate)
        {
            var module = mod.Weapons.AddNew(edid + "_Module");
            var r = mod.ConstructibleObjects.AddNew(edid);
            r.WorkbenchKeyword.SetTo(workbench.FormKey);
            r.CreatedObject.SetTo(module.FormKey);
            var d = new HasKeywordConditionData { RunOnType = Condition.RunOnType.Subject };
            d.FirstParameter.Link.SetTo(gate.FormKey);
            r.Conditions.Add(new ConditionFloat { Data = d, CompareOperator = CompareOperator.EqualTo, ComparisonValue = 1 });
            keys[edid] = r.FormKey;
            keys[edid + "_Module"] = module.FormKey;
        }
        Recipe("SCT_RecipeParts", bench, kwParts);
        Recipe("SCT_RecipeLost", bench, kwLost);
        Recipe("SCT_RecipeRevived", bench, kwRevived);
        Recipe("SCT_RecipeFree", bench, kwFree);
        Recipe("SCT_RecipeOwn", bench, kwOwn);
        Recipe("SCT_RecipePlain", bench, kwPlain);
        Recipe("SCT_RecipeOtherBench", otherBench, kwParts);
        using var g = new GameData(dir);
        g.Open(OfficialName);   // the master must be in the load order to write the mod's FormIDs
        PluginWriter.Write(mod, dir, g, new WriteOptions { GapCheck = false, FixEffects = false });
    }

    static RefIndex Read(string dir, params string[] plugins) => RefIndex.Build(dir, plugins, new HashSet<string>(), _ => { });

    /// <summary>The mod alone, with the official records from the saved scan, written and read back.</summary>
    Walk FromSavedScan()
    {
        OfficialCache.FromWalk(new Walk(Read(dir, OfficialName)), dir, [OfficialName]).Save(cacheDir, [OfficialName]);
        var cache = OfficialCache.TryLoad(cacheDir, dir, [OfficialName]);
        Assert.NotNull(cache);
        var ix = Read(dir, ModName);
        cache!.SeedRoots(ix);
        return new Walk(ix);
    }

    int Id(Walk w, string edid)
    {
        Assert.True(w.Index.TryGetId(keys[edid], out var id));
        return id;
    }

    [Theory]
    [InlineData("SCT_RecipeParts", Verdict.Reached)]        // an official technician the game reaches
    [InlineData("SCT_RecipeLost", Verdict.Maybe)]           // an official technician nothing reaches
    [InlineData("SCT_RecipeRevived", Verdict.Reached)]      // an official technician only the mod reaches
    [InlineData("SCT_RecipeFree", Verdict.Reached)]         // an official keyword only the mod's technician carries
    [InlineData("SCT_RecipeOwn", Verdict.Reached)]          // the mod's own keyword and technician
    [InlineData("SCT_RecipePlain", Verdict.Maybe)]          // not a VendorSM_ keyword
    [InlineData("SCT_RecipeOtherBench", Verdict.Maybe)]     // not the ship builder
    public void SameVerdictFromTheSavedScanAsFromAFullRead(string edid, Verdict expected)
    {
        var full = new Walk(Read(dir, OfficialName, ModName));
        var saved = FromSavedScan();
        foreach (var name in new[] { edid, edid + "_Module" })
        {
            Assert.Equal(expected, full.VerdictOf(Id(full, name)));
            Assert.Equal(expected, saved.VerdictOf(Id(saved, name)));
        }
        Assert.Equal(4, full.TechnicianRoots);
        Assert.Equal(4, saved.TechnicianRoots);
    }

    [Fact]
    public void SavedScanNamesTheTechnician()
    {
        var saved = FromSavedScan();
        var recipe = Id(saved, "SCT_RecipeParts");
        Assert.Equal(Rules.ShipTechnician, saved.RootOf[recipe]);
        Assert.Equal($"Npc {official} SCT_Technician", saved.Index.Describe(saved.Pred[recipe]));
    }

    [Fact]
    public void RootCountsCountARecipeOnce()
    {
        // Seven recipes: the four a technician offers count under ship-technician, not under recipe as well.
        foreach (var w in new[] { new Walk(Read(dir, OfficialName, ModName)), FromSavedScan() })
        {
            Assert.Equal(4, w.RootCount(Rules.ShipTechnician));
            Assert.Equal(3, w.RootCount(Rules.Recipe));
        }
    }

    /// <summary>The real program on the two plugins. Returns the screen and the log.</summary>
    (string Screen, string[] Log) Scan(params string[] args)
    {
        var log = Path.Combine(dir, "scan.log");
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["SF_CUT_CHECK_CACHE_DIR"] = cacheDir;
        foreach (var a in (string[])[Path.Combine(AppContext.BaseDirectory, "sf-cut-check.dll"), "scan", "--data", dir, "--out", Path.Combine(dir, "out"), "--log", log, .. args])
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000)) { p.Kill(true); Assert.Fail("sf-cut-check ran past 120 seconds"); }
        Assert.True(p.ExitCode is 0 or 1, stdout.Result + stderr.Result);
        return (stdout.Result, File.ReadAllLines(log));
    }

    /// <summary>The number after each "root rule X" in the log, in file order.</summary>
    static (string Rule, int Count)[] LogCounts(string[] log) =>
        [.. log.Select(l => Regex.Match(l, @"  root rule (\S+): ([\d,]+) root")).Where(m => m.Success)
               .Select(m => (m.Groups[1].Value, int.Parse(m.Groups[2].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture)))
               .OrderBy(x => x.Item1, StringComparer.Ordinal)];

    [Fact]
    public void TheLogHasTheSameRootCountsAsTheScreen()
    {
        // 0.3.2: the log counted the four technician recipes under "recipe" as well.
        File.Copy(Path.Combine(AppContext.BaseDirectory, "shared", "damaged-plugins", "SharedTest-Plain.esm"), Path.Combine(dir, "Starfield.esm"));
        var (screen, log) = Scan("--plugins", $"{OfficialName},{ModName}");
        var shown = Regex.Matches(screen, @"root rule (\S+) +\(\w+ *\) +([\d,]+)")
            .Select(m => (m.Groups[1].Value, int.Parse(m.Groups[2].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture)))
            .OrderBy(x => x.Item1, StringComparer.Ordinal).ToArray();
        Assert.Contains(("recipe", 3), shown);
        Assert.Contains(("ship-technician", 4), shown);
        Assert.Equal(shown, LogCounts(log));
    }

    [Fact]
    public void TheLogCountsTheTechnicianRecipesOnceWithTheSavedScan()
    {
        // The gated recipes are looked for again once the saved scan's technicians are added; the log told both counts.
        File.Copy(Path.Combine(AppContext.BaseDirectory, "shared", "damaged-plugins", "SharedTest-Plain.esm"), Path.Combine(dir, "Starfield.esm"));
        Scan();   // saves the scan of the official files
        var (_, log) = Scan("--plugin", Path.Combine(dir, ModName));
        Assert.Contains(log, l => l.Contains("loaded the saved official scan"));
        Assert.Contains("ship-technician", Assert.Single(log, l => l.Contains("gated only by a technician keyword")));
        var counts = LogCounts(log);
        Assert.Contains(("recipe", 3), counts);
        Assert.Contains(("ship-technician", 4), counts);
        Assert.Equal(counts.Length, counts.Select(c => c.Rule).Distinct().Count());
    }

    [Fact]
    public void TheFirstRunLogsOnlyTheCountsOfTheMod()
    {
        // 0.3.2, code review round 3: a run that also scans the official files logged their counts too, without saying so.
        var official = new StarfieldMod(ModKey.FromFileName("Starfield.esm"), StarfieldRelease.Starfield);
        official.ConstructibleObjects.AddNew("SCT_RecipeOfTheGame");
        official.WriteToBinary(Path.Combine(dir, "Starfield.esm"), new BinaryWriteParameters());
        var (_, log) = Scan("--plugin", Path.Combine(dir, ModName));
        Assert.Contains(log, l => l.Contains("saved the official scan to"));
        var counts = LogCounts(log);
        Assert.Contains(("recipe", 3), counts);
        Assert.Equal(counts.Length, counts.Select(c => c.Rule).Distinct().Count());
    }

    public void Dispose()
    {
        try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
