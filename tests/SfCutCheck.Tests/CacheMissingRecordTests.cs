// 0.3.3: the saved official scan knows which official records exist, so what a mod's record gets from an official record
// that doesn't exist is the same as in a full read (--no-cache). Before, every official FormKey the saved scan didn't
// list as unreached counted as a used record, one that doesn't exist too. One that a used official record names is
// reached both ways, record or not.
//
// Made-up plugins in a temp folder:
//   SctOfficial.esm  stands in for the official files: a quest that starts with the game, and one nothing starts. Each
//                    names FormKeys no official file has a record for, as the real files do.
//   SctUpdate.esm    a second official file: it adds a form list under SctOfficial.esm's FormKeys.
//   SctMod.esm       a "mod": records that belong to official records that exist and to some that don't, and a form list
//                    of its own under one of SctOfficial.esm's FormKeys.
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace SfCutCheck.Tests;

public sealed class CacheMissingRecordTests : IDisposable
{
    const string OfficialName = "SctOfficial.esm";
    const string UpdateName = "SctUpdate.esm";
    const string ModName = "SctMod.esm";
    static readonly string[] Officials = [OfficialName, UpdateName];
    readonly string dir = Directory.CreateTempSubdirectory("sfcutcheck-missing-").FullName;
    readonly string cacheDir;
    readonly Dictionary<string, FormKey> keys = new();

    public CacheMissingRecordTests()
    {
        cacheDir = Path.Combine(dir, "cache");
        var off = Plugin.New(OfficialName, PluginStyle.Full, "test", "made-up stand-in for the official files");
        var started = off.Quests.AddNew("SCT_OfficialStarted");
        started.Data = new QuestData { Flags = Quest.Flag.StartGameEnabled };
        var unused = off.Quests.AddNew("SCT_OfficialUnused");
        unused.Data = new QuestData();
        Names(started, 0xFFC, 0xFFB);
        Names(unused, 0xFFA);
        var check = new GetIsIDConditionData();
        check.FirstParameter.Link.SetTo(Official(0xFF9));   // only checked, by a quest that starts
        started.DialogConditions.Add(new ConditionFloat { Data = check });
        off.WriteToBinary(Path.Combine(dir, OfficialName), new BinaryWriteParameters());
        FormKey Official(uint id) => new(off.ModKey, id);
        void Names(Quest q, params uint[] ids)
        {
            var script = new ScriptEntry { Name = q.EditorID + "Script", Properties = new ExtendedList<ScriptProperty>() };
            foreach (var id in ids)
                script.Properties.Add(new ScriptObjectProperty { Name = $"P{id:X}", Object = new FormLink<IStarfieldMajorRecordGetter>(Official(id)) });
            q.VirtualMachineAdapter = new QuestAdapter { Scripts = new ExtendedList<ScriptEntry> { script } };
        }
        var missing = Official(0xFFE);

        using var g = new GameData(dir);
        g.Open(OfficialName);   // the masters must be in the load order to write the FormIDs
        var update = Plugin.New(UpdateName, PluginStyle.Full, "test", "made-up second official file");
        var addedList = new FormList(Official(0xF00), StarfieldRelease.Starfield) { EditorID = "SCT_AddedByTheUpdate" };
        update.FormLists.Add(addedList);
        PluginWriter.Write(update, dir, g, new WriteOptions { GapCheck = false, FixEffects = false });
        g.Open(UpdateName);

        var mod = Plugin.New(ModName, PluginStyle.Full, "test", "made-up mod");
        Weapon NewWeapon(string edid)
        {
            var w = mod.Weapons.AddNew(edid);
            keys[edid] = w.FormKey;
            return w;
        }
        void Joins(string edid, FormKey list, string weapon)
        {
            var l = mod.FormLists.AddNew(edid);
            keys[edid] = l.FormKey;
            l.AddToList.SetTo(list);
            l.Items.Add(NewWeapon(weapon).ToLink<IStarfieldMajorRecordGetter>());
        }
        void MessageOf(string edid, FormKey quest)
        {
            var m = mod.Messages.AddNew(edid);
            keys[edid] = m.FormKey;
            m.OwnerQuest.SetTo(quest);
        }
        Joins("SCT_ListJoinsMissing", missing, "SCT_WeaponInMissing");
        Joins("SCT_ListJoinsAdded", addedList.FormKey, "SCT_WeaponInAdded");
        Joins("SCT_ListJoinsNamed", Official(0xFFC), "SCT_WeaponInNamed");
        Joins("SCT_ListJoinsNamedByUnused", Official(0xFFA), "SCT_WeaponInNamedByUnused");
        MessageOf("SCT_MessageOfMissing", missing);
        MessageOf("SCT_MessageOfStarted", started.FormKey);
        MessageOf("SCT_MessageOfUnused", unused.FormKey);
        var package = mod.Packages.AddNew("SCT_PackageOfMissing");
        keys["SCT_PackageOfMissing"] = package.FormKey;
        package.OwnerQuest.SetTo(missing);
        void Injects(string edid, uint id, string weapon)
        {
            var injected = new FormList(Official(id), StarfieldRelease.Starfield) { EditorID = edid };
            keys[edid] = injected.FormKey;
            injected.Items.Add(NewWeapon(weapon).ToLink<IStarfieldMajorRecordGetter>());
            mod.FormLists.Add(injected);
        }
        Injects("SCT_Injected", 0xFFD, "SCT_WeaponInInjected");
        Injects("SCT_InjectedNamed", 0xFFB, "SCT_WeaponInInjectedNamed");
        var kw = mod.Keywords.AddNew("SCT_KeywordOfInjectedChecked");
        keys["SCT_KeywordOfInjectedChecked"] = kw.FormKey;
        var weapon = new Weapon(Official(0xFF9), StarfieldRelease.Starfield) { EditorID = "SCT_InjectedChecked" };
        keys["SCT_InjectedChecked"] = weapon.FormKey;
        weapon.Keywords = new ExtendedList<IFormLinkGetter<IKeywordGetter>> { kw.ToLink<IKeywordGetter>() };
        mod.Weapons.Add(weapon);
        PluginWriter.Write(mod, dir, g, new WriteOptions { GapCheck = false, FixEffects = false });
    }

    RefIndex Read(params string[] plugins) => RefIndex.Build(dir, plugins, new HashSet<string>(), _ => { });

    string SaveScan()
    {
        OfficialCache.FromWalk(new Walk(Read(Officials)), dir, Officials).Save(cacheDir, Officials);
        return Directory.GetFiles(cacheDir, "official-*.txt").Single();
    }

    [Theory]
    [InlineData("SCT_ListJoinsMissing", Verdict.Unreferenced)]
    [InlineData("SCT_WeaponInMissing", Verdict.Orphaned)]
    [InlineData("SCT_MessageOfMissing", Verdict.Unreferenced)]
    [InlineData("SCT_PackageOfMissing", Verdict.Unreferenced)]
    [InlineData("SCT_ListJoinsAdded", Verdict.Orphaned)]      // the list exists, and nothing uses it
    [InlineData("SCT_WeaponInAdded", Verdict.Orphaned)]
    [InlineData("SCT_MessageOfStarted", Verdict.Reached)]
    [InlineData("SCT_MessageOfUnused", Verdict.Orphaned)]
    [InlineData("SCT_Injected", Verdict.Unreferenced)]        // the mod's own record under an official FormKey
    [InlineData("SCT_WeaponInInjected", Verdict.Orphaned)]
    [InlineData("SCT_ListJoinsNamed", Verdict.Reached)]       // no record, but a used official record names it
    [InlineData("SCT_WeaponInNamed", Verdict.Reached)]
    [InlineData("SCT_ListJoinsNamedByUnused", Verdict.Unreferenced)]
    [InlineData("SCT_WeaponInNamedByUnused", Verdict.Orphaned)]
    [InlineData("SCT_InjectedNamed", Verdict.Reached)]
    [InlineData("SCT_WeaponInInjectedNamed", Verdict.Reached)]
    public void SameVerdictFromTheSavedScanAsFromAFullRead(string edid, Verdict expected)
    {
        var full = new Walk(Read([.. Officials, ModName]));
        SaveScan();
        var small = Read(ModName);
        OfficialCache.TryLoad(cacheDir, dir, Officials)!.SeedRoots(small);
        var saved = new Walk(small);

        foreach (var w in new[] { full, saved })
        {
            Assert.True(w.Index.TryGetId(keys[edid], out var id));
            Assert.Equal(expected, w.VerdictOf(id));
        }
    }

    // A known limit (README, "Some rare cases aren't handled"): the official files don't say what type a FormKey without a
    // record has, so the saved scan can't know that a condition check alone doesn't reach the weapon a mod adds there.
    [Theory]
    [InlineData("SCT_InjectedChecked")]
    [InlineData("SCT_KeywordOfInjectedChecked")]
    public void AWeaponAddedUnderAFormKeyThatIsOnlyCheckedIsMaybeInAFullReadAndReachedFromTheSavedScan(string edid)
    {
        var full = new Walk(Read([.. Officials, ModName]));
        SaveScan();
        var small = Read(ModName);
        OfficialCache.TryLoad(cacheDir, dir, Officials)!.SeedRoots(small);
        var saved = new Walk(small);

        Assert.True(full.Index.TryGetId(keys[edid], out var id));
        Assert.Equal(Verdict.Maybe, full.VerdictOf(id));
        Assert.True(saved.Index.TryGetId(keys[edid], out id));
        Assert.Equal(Verdict.Reached, saved.VerdictOf(id));
    }

    [Fact]
    public void ASavedScanWithoutItsWholeListOfRecordsIsScannedAgain()
    {
        var path = SaveScan();
        var lines = File.ReadAllLines(path);
        var lists = lines.Where(l => l.Contains("\t!exist\t", StringComparison.Ordinal)).ToList();
        Assert.Equal(Officials.Length, lists.Count);
        Assert.NotNull(OfficialCache.TryLoad(cacheDir, dir, Officials));

        void Refused(IEnumerable<string> changed)
        {
            File.WriteAllLines(path, changed);
            Assert.Null(OfficialCache.TryLoad(cacheDir, dir, Officials));
        }
        foreach (var list in lists)
        {
            Refused(lines.Where(l => l != list));                             // one plugin's list is gone
            Refused(lines.Select(l => l == list ? l[..^1] : l));              // cut at the end
        }
        // SctUpdate.esm has no FormKey of its own, so only the other list has packed text to cut.
        var packed = lists.Single(l => l.StartsWith($"000000:{OfficialName}\t", StringComparison.Ordinal));
        var text = packed.LastIndexOf('\t') + 1;
        Refused(lines.Select(l => l == packed ? l[..(text + 4)] : l));        // cut where the text is still base64
        Refused(lines.Select(l => l == packed ? l[..text] : l));              // no text, though the count isn't 0
        File.WriteAllLines(path, lines);
        Assert.NotNull(OfficialCache.TryLoad(cacheDir, dir, Officials));
    }

    public void Dispose()
    {
        try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
