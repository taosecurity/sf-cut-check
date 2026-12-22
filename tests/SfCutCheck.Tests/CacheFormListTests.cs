// 0.3.2: a mod's form list that joins an official form list (AddToList) nothing reaches is Orphaned with the saved
// official scan too, as in a full read (--no-cache). Before, it was Unreferenced there, because the official list isn't
// among the records read.
//
// Two made-up plugins in a temp folder:
//   SctOfficial.esm  stands in for the official files: a form list nothing links to.
//   SctMod.esm       a "mod": a form list that joins that list and holds a weapon, one that joins a list no plugin
//                    defines, and one that joins nothing.
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Starfield;
using Xunit;

namespace SfCutCheck.Tests;

public sealed class CacheFormListTests : IDisposable
{
    const string OfficialName = "SctOfficial.esm";
    const string ModName = "SctMod.esm";
    readonly string dir = Directory.CreateTempSubdirectory("sfcutcheck-lists-").FullName;
    readonly Dictionary<string, FormKey> keys = new();

    public CacheFormListTests()
    {
        var off = Plugin.New(OfficialName, PluginStyle.Full, "test", "made-up stand-in for the official files");
        var target = off.FormLists.AddNew("SCT_OfficialList");
        off.WriteToBinary(Path.Combine(dir, OfficialName), new BinaryWriteParameters());

        var mod = Plugin.New(ModName, PluginStyle.Full, "test", "made-up mod with form lists");
        var weapon = mod.Weapons.AddNew("SCT_WeaponInList");
        keys["SCT_WeaponInList"] = weapon.FormKey;
        FormList List(string edid)
        {
            var l = mod.FormLists.AddNew(edid);
            keys[edid] = l.FormKey;
            return l;
        }
        var joins = List("SCT_ListJoins");
        joins.AddToList.SetTo(target.FormKey);
        joins.Items.Add(weapon.ToLink<IStarfieldMajorRecordGetter>());
        List("SCT_ListJoinsMissing").AddToList.SetTo(new FormKey(mod.ModKey, 0xFFF));
        List("SCT_ListAlone");
        using var g = new GameData(dir);
        g.Open(OfficialName);   // the master must be in the load order to write the mod's FormIDs
        PluginWriter.Write(mod, dir, g, new WriteOptions { GapCheck = false, FixEffects = false });
    }

    static RefIndex Read(string dir, params string[] plugins) => RefIndex.Build(dir, plugins, new HashSet<string>(), _ => { });

    [Theory]
    [InlineData("SCT_ListJoins", Verdict.Orphaned)]
    [InlineData("SCT_WeaponInList", Verdict.Orphaned)]
    [InlineData("SCT_ListJoinsMissing", Verdict.Unreferenced)]
    [InlineData("SCT_ListAlone", Verdict.Unreferenced)]
    public void SameVerdictFromTheSavedScanAsFromAFullRead(string edid, Verdict expected)
    {
        var full = new Walk(Read(dir, OfficialName, ModName));

        var cacheDir = Path.Combine(dir, "cache");
        OfficialCache.FromWalk(new Walk(Read(dir, OfficialName)), dir, [OfficialName]).Save(cacheDir, [OfficialName]);
        var small = Read(dir, ModName);
        OfficialCache.TryLoad(cacheDir, dir, [OfficialName])!.SeedRoots(small);
        var saved = new Walk(small);

        foreach (var w in new[] { full, saved })
        {
            Assert.True(w.Index.TryGetId(keys[edid], out var id));
            Assert.Equal(expected, w.VerdictOf(id));
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
