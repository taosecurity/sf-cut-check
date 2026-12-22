// 0.3.2: one record Mutagen can't read no longer ends the whole scan. Before, the error came out of the loop over the
// plugin's records, and the run stopped with exit code 2.
//
// Made-up plugins in a temp folder. Mutagen can't write a record it can't read, so the tests write a good plugin and
// then add bytes to one record: a second FLLD field on an armor, or a component with a name Mutagen doesn't know.
//   SCT_Quest         a start-game quest whose script names the good armors, the good magic effect and SCT_WeaponUsed
//   SCT_ArmorBroken   between two good armors; its script is all that names SCT_WeaponOnlyBroken
//   SCT_EffectBroken  before a good magic effect
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace SfCutCheck.Tests;

public sealed class UnreadableRecordTests : IDisposable
{
    const string Name = "SctUnreadable.esm";
    static readonly string Dll = Path.Combine(AppContext.BaseDirectory, "sf-cut-check.dll");
    readonly string root = Directory.CreateTempSubdirectory("sfcutcheck-unreadable-").FullName;
    readonly string data;
    readonly Dictionary<string, FormKey> keys = new();

    public UnreadableRecordTests()
    {
        data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "shared", "damaged-plugins", "SharedTest-Plain.esm"), Path.Combine(data, "Starfield.esm"));

        var mod = Plugin.New(Name, PluginStyle.Full, "test", "made-up plugin with records Mutagen can't read");
        static ScriptObjectProperty Prop(FormKey k, int n) => new() { Name = $"P{n}", Object = new FormLink<IStarfieldMajorRecordGetter>(k) };

        keys["SCT_WeaponUsed"] = mod.Weapons.AddNew("SCT_WeaponUsed").FormKey;
        keys["SCT_WeaponOnlyBroken"] = mod.Weapons.AddNew("SCT_WeaponOnlyBroken").FormKey;
        keys["SCT_ArmorBefore"] = mod.Armors.AddNew("SCT_ArmorBefore").FormKey;
        var broken = mod.Armors.AddNew("SCT_ArmorBroken");
        keys["SCT_ArmorBroken"] = broken.FormKey;
        broken.VirtualMachineAdapter = new VirtualMachineAdapter
        {
            Scripts = new ExtendedList<ScriptEntry>
            {
                new ScriptEntry { Name = "SCT_ArmorScript", Properties = new ExtendedList<ScriptProperty> { Prop(keys["SCT_WeaponOnlyBroken"], 0) } },
            },
        };
        keys["SCT_ArmorAfter"] = mod.Armors.AddNew("SCT_ArmorAfter").FormKey;
        keys["SCT_EffectBroken"] = mod.MagicEffects.AddNew("SCT_EffectBroken").FormKey;
        keys["SCT_EffectAfter"] = mod.MagicEffects.AddNew("SCT_EffectAfter").FormKey;

        keys["SCT_List"] = mod.FormLists.AddNew("SCT_List").FormKey;

        var cell = new Cell(mod) { EditorID = "SCT_Cell" };
        keys["SCT_Cell"] = cell.FormKey;
        var placed = new PlacedObject(mod) { EditorID = "SCT_Placed" };
        placed.Base.SetTo(keys["SCT_WeaponUsed"]);
        keys["SCT_Placed"] = placed.FormKey;
        cell.Persistent.Add(placed);
        mod.Cells.Add(new CellBlock { SubBlocks = new ExtendedList<CellSubBlock> { new CellSubBlock { Cells = new ExtendedList<Cell> { cell } } } });

        var quest = mod.Quests.AddNew("SCT_Quest");
        keys["SCT_Quest"] = quest.FormKey;
        quest.Data = new QuestData { Flags = Quest.Flag.StartGameEnabled };
        var props = new ExtendedList<ScriptProperty>();
        foreach (var e in new[] { "SCT_ArmorBefore", "SCT_ArmorAfter", "SCT_EffectAfter", "SCT_WeaponUsed" }) props.Add(Prop(keys[e], props.Count));
        quest.VirtualMachineAdapter = new QuestAdapter
        {
            Scripts = new ExtendedList<ScriptEntry> { new ScriptEntry { Name = "SCT_QuestScript", Properties = props } },
        };
        var topic = new DialogTopic(mod) { EditorID = "SCT_Topic" };
        keys["SCT_Topic"] = topic.FormKey;
        quest.DialogTopics.Add(topic);
        var world = mod.Worldspaces.AddNew("SCT_World");
        keys["SCT_World"] = world.FormKey;
        var outside = new Cell(mod) { EditorID = "SCT_OutsideCell" };
        keys["SCT_OutsideCell"] = outside.FormKey;
        world.TopCell = outside;

        // For the records stored inside others: what only the outer record's own fields name.
        keys["SCT_KeywordChecked"] = mod.Keywords.AddNew("SCT_KeywordChecked").FormKey;
        var check = new HasKeywordConditionData { RunOnType = Condition.RunOnType.Subject };
        check.FirstParameter.Link.SetTo(keys["SCT_KeywordChecked"]);
        quest.DialogConditions.Add(new ConditionFloat { Data = check, ComparisonValue = 1 });
        var scene = new Scene(mod) { EditorID = "SCT_Scene" };
        keys["SCT_Scene"] = scene.FormKey;
        quest.Scenes.Add(scene);
        keys["SCT_TopicKeyword"] = mod.Keywords.AddNew("SCT_TopicKeyword").FormKey;
        topic.Keyword.SetTo(keys["SCT_TopicKeyword"]);
        var line = new DialogResponses(mod) { EditorID = "SCT_Line" };
        keys["SCT_Line"] = line.FormKey;
        topic.Responses.Add(line);
        var usedCell = new Cell(mod) { EditorID = "SCT_CellUsed" };
        keys["SCT_CellUsed"] = usedCell.FormKey;
        props.Add(Prop(usedCell.FormKey, props.Count));
        keys["SCT_CellLight"] = mod.LightingTemplates.AddNew("SCT_CellLight").FormKey;
        usedCell.LightingTemplate.SetTo(keys["SCT_CellLight"]);
        var usedPlaced = new PlacedObject(mod) { EditorID = "SCT_PlacedInUsed" };
        keys["SCT_PlacedInUsed"] = usedPlaced.FormKey;
        usedCell.Temporary.Add(usedPlaced);
        mod.Cells[0].SubBlocks[0].Cells.Add(usedCell);
        keys["SCT_WorldWater"] = mod.Waters.AddNew("SCT_WorldWater").FormKey;
        world.Water.SetTo(keys["SCT_WorldWater"]);
        keys["SCT_OutsideLight"] = mod.LightingTemplates.AddNew("SCT_OutsideLight").FormKey;
        outside.LightingTemplate.SetTo(keys["SCT_OutsideLight"]);
        var outsidePlaced = new PlacedObject(mod) { EditorID = "SCT_PlacedOutside" };
        keys["SCT_PlacedOutside"] = outsidePlaced.FormKey;
        outside.Persistent.Add(outsidePlaced);

        // A quest nothing starts; its script is all that names SCT_WeaponOnlyIdle.
        keys["SCT_WeaponOnlyIdle"] = mod.Weapons.AddNew("SCT_WeaponOnlyIdle").FormKey;
        var idle = mod.Quests.AddNew("SCT_QuestIdle");
        keys["SCT_QuestIdle"] = idle.FormKey;
        idle.Data = new QuestData();
        idle.VirtualMachineAdapter = new QuestAdapter
        {
            Scripts = new ExtendedList<ScriptEntry>
            {
                new ScriptEntry { Name = "SCT_IdleScript", Properties = new ExtendedList<ScriptProperty> { Prop(keys["SCT_WeaponOnlyIdle"], 0) } },
            },
        };

        var weaponMod = new WeaponModification(mod) { EditorID = "SCT_WeaponMod" };
        keys["SCT_WeaponMod"] = weaponMod.FormKey;
        mod.ObjectModifications.Add(weaponMod);

        // A ship builder recipe that a technician the quest names offers.
        var gate = mod.Keywords.AddNew("VendorSM_SctParts");
        var tech = mod.Npcs.AddNew("SCT_Technician");
        tech.Keywords = new ExtendedList<IFormLinkGetter<IKeywordGetter>> { gate.ToLink<IKeywordGetter>() };
        props.Add(Prop(tech.FormKey, props.Count));
        var recipe = mod.ConstructibleObjects.AddNew("SCT_Recipe");
        keys["SCT_Recipe"] = recipe.FormKey;
        recipe.WorkbenchKeyword.SetTo(mod.Keywords.AddNew(Rules.ShipBuilderWorkbench).FormKey);
        var offered = new HasKeywordConditionData { RunOnType = Condition.RunOnType.Subject };
        offered.FirstParameter.Link.SetTo(gate.FormKey);
        recipe.Conditions.Add(new ConditionFloat { Data = offered, CompareOperator = CompareOperator.EqualTo, ComparisonValue = 1 });
        mod.WriteToBinary(Path.Combine(data, Name), new BinaryWriteParameters());
    }

    // An armor with two world models and, apart from them at the end, two light layers (FLLD) with no model of their own.
    static readonly byte[] TwoLightLayers =
    [
        .. Field("MOD2", Encoding.ASCII.GetBytes("Sct\\Made.nif\0")), .. Field("MOD4", Encoding.ASCII.GetBytes("Sct\\Made.nif\0")),
        .. Field("BO64", new byte[8]), .. Field("FLLD", [1, 0, 0, 0]), .. Field("FLLD", [1, 0, 0, 0]),
    ];
    static readonly byte[] UnknownComponent = [.. Field("BFCB", Encoding.ASCII.GetBytes("SctNoSuchComponent\0")), .. Field("BFCE", [])];

    static byte[] Field(string name, byte[] value)
    {
        var size = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(size, (ushort)value.Length);
        return [.. Encoding.ASCII.GetBytes(name), .. size, .. value];
    }

    /// <summary>Adds bytes to one record of the plugin, right after its EditorID or at its end, and corrects the size of
    /// the record and of every group around it.</summary>
    void Break(string edid, byte[] extra, bool atEnd = false) => Edit(Name, edid, extra, atEnd);

    /// <summary>Takes one record out of a plugin and leaves the group of records stored inside it.</summary>
    void Cut(string plugin, string edid) => Edit(plugin, edid, null, false);

    void Edit(string plugin, string edid, byte[]? extra, bool atEnd)
    {
        var path = Path.Combine(data, plugin);
        var cut = 0;
        var d = File.ReadAllBytes(path);
        var sizesAt = new List<int>();
        var insertAt = -1;
        bool Find(int p, int end)
        {
            while (p < end)
            {
                var size = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p + 4));
                if (d.AsSpan(p, 4).SequenceEqual("GRUP"u8))
                {
                    if (Find(p + 24, p + size)) { sizesAt.Add(p + 4); return true; }
                    p += size;
                    continue;
                }
                if (!d.AsSpan(p, 4).SequenceEqual("TES4"u8) && (BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p + 12)) & 0xFFFFFF) == keys[edid].ID)
                {
                    Assert.True(d.AsSpan(p + 24, 4).SequenceEqual("EDID"u8), "the record doesn't start with its EditorID");
                    if (extra == null) { insertAt = p; cut = 24 + size; return true; }
                    insertAt = atEnd ? p + 24 + size : p + 24 + 6 + BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 28));
                    sizesAt.Add(p + 4);
                    return true;
                }
                p += 24 + size;
            }
            return false;
        }
        Assert.True(Find(0, d.Length), $"{edid} isn't in the file");
        foreach (var at in sizesAt)
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(at), BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at)) + (extra?.Length ?? 0) - cut);
        File.WriteAllBytes(path, [.. d[..insertAt], .. extra ?? [], .. d[(insertAt + cut)..]]);
    }

    RefIndex Read(params string[] skip) => RefIndex.Build(data, [Name], new HashSet<string>(skip), _ => { });

    Verdict V(Walk w, string edid)
    {
        Assert.True(w.Index.TryGetId(keys[edid], out var id), $"{edid} isn't in the index");
        return w.VerdictOf(id);
    }

    (int Exit, string Output) Run(params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["SF_CUT_CHECK_CACHE_DIR"] = Path.Combine(root, "cache");
        psi.ArgumentList.Add(Dll);
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000)) { p.Kill(true); Assert.Fail("sf-cut-check ran past 120 seconds"); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    [Theory]
    [InlineData("SCT_ArmorBroken", "Armor")]
    [InlineData("SCT_EffectBroken", "MagicEffect")]
    public void TheOtherRecordsAreStillRead(string edid, string type)
    {
        var good = new Walk(Read());
        Assert.NotEqual(Verdict.CannotCheck, V(good, edid));

        if (type == "Armor") Break(edid, TwoLightLayers, atEnd: true); else Break(edid, UnknownComponent);
        var w = new Walk(Read());

        Assert.Equal(Verdict.CannotCheck, V(w, edid));
        var failed = Assert.Single(w.Index.Failed);
        Assert.Equal((keys[edid], type), (failed.Key, failed.Type));
        Assert.True(w.Index.TryGetId(keys[edid], out var id));
        Assert.Equal(type, w.Index.TypeOf(id));
        Assert.Equal(edid, w.Index.EditorIdOf(id));   // `why` and `find` still find it by name
        // Every other record is there with the verdict it had, except what only the unreadable record uses.
        foreach (var other in keys.Keys.Where(k => k != edid && k != "SCT_WeaponOnlyBroken"))
            Assert.Equal(V(good, other), V(w, other));
        if (type == "Armor") Assert.Equal(Verdict.Unreferenced, V(w, "SCT_WeaponOnlyBroken"));
    }

    [Fact]
    public void AnUnreadableFieldTheScanNeedsMarksOnlyItsRecord()
    {
        // A form list whose AddToList field is cut to 2 bytes: Mutagen opens the record and fails when the field is read.
        Break("SCT_List", Field("ANAM", [1, 2]));
        var w = new Walk(Read());
        Assert.Equal(Verdict.CannotCheck, V(w, "SCT_List"));
        Assert.Equal(keys["SCT_List"], Assert.Single(w.Index.Failed).Key);
        Assert.Equal(Verdict.Reached, V(w, "SCT_ArmorAfter"));
    }

    [Theory]
    [InlineData("SCT_Topic", "BNAM", "SCT_Quest")]
    [InlineData("SCT_Scene", "PNAM", "SCT_Quest")]
    [InlineData("SCT_Line", "ANAM", "SCT_Quest", "SCT_Topic")]
    [InlineData("SCT_PlacedInUsed", "XEMI", "SCT_CellUsed")]
    [InlineData("SCT_PlacedOutside", "XEMI", "SCT_World", "SCT_OutsideCell")]
    public void AnUnreadableLinkInsideARecordLeavesTheOuterRecordsLinks(string inner, string field, params string[] outer)
    {
        // 0.3.3: the outer record lost all its links, so what only a running quest or a reached cell uses looked unused.
        var good = new Walk(Read());
        Break(inner, Field(field, [1, 2]), atEnd: true);
        var w = new Walk(Read());

        Assert.Equal(keys[inner], Assert.Single(w.Index.Failed).Key);   // only the inner record counts as unreadable
        // Only the unreadable record itself still loses its links: the topic names SCT_TopicKeyword.
        foreach (var other in keys.Keys.Where(k => inner != "SCT_Topic" || k != "SCT_TopicKeyword")) Assert.Equal(V(good, other), V(w, other));
        foreach (var edid in outer) Assert.Equal(Links(good, edid), Links(w, edid));
        Assert.Contains((keys["SCT_KeywordChecked"], LinkKind.Checks), Links(w, "SCT_Quest"));   // still only a check
    }

    HashSet<(FormKey, LinkKind)> Links(Walk w, string edid)
    {
        Assert.True(w.Index.TryGetId(keys[edid], out var id));
        return w.Outbound(id).Select(l => (w.Index.KeyOf(l.To), l.Kind)).ToHashSet();
    }

    [Theory]
    [InlineData("SCT_Quest", "KWDA", "SCT_Topic", "BNAM")]
    [InlineData("SCT_CellUsed", "LTMP", "SCT_PlacedInUsed", "XEMI")]
    public void AnOuterRecordWithAnUnreadableLinkOfItsOwnStaysMarked(string outer, string ownField, string inner, string field)
    {
        Break(outer, Field(ownField, [1, 2]), atEnd: true);
        Assert.Equal(keys[outer], Assert.Single(Read().Failed).Key);
        Break(inner, Field(field, [1, 2]), atEnd: true);
        Assert.Equal(new[] { keys[outer], keys[inner] }.ToHashSet(), Read().Failed.Select(f => f.Key).ToHashSet());
    }

    const string LaterName = "SctLater.esm";

    /// <summary>A later plugin with its own version of SCT_ArmorBroken, made while that record can still be read.</summary>
    void WriteLater(bool partial)
    {
        using var game = new GameData(data);
        var armor = game.TryOpen(Name)!.Armors[keys["SCT_ArmorBroken"]];
        var later = Plugin.New(LaterName, PluginStyle.Full, "test", "made-up later version of a record");
        if (partial) later.Armors.GetOrAddAsOverride(armor).MajorRecordFlagsRaw |= 0x4000;
        else later.Armors.GetOrAddAsOverride(armor);
        PluginWriter.Write(later, data, game, new WriteOptions { GapCheck = false, FixEffects = false });
    }

    /// <summary>What makes SCT_ArmorBroken unreadable: all of it, or only its links (a race link cut to 2 bytes).</summary>
    void BreakArmor(bool whole)
    {
        if (whole) Break("SCT_ArmorBroken", TwoLightLayers, atEnd: true);
        else Break("SCT_ArmorBroken", Field("RNAM", [1, 2]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALaterVersionThatCanBeReadDecides(bool whole)
    {
        WriteLater(partial: false);
        BreakArmor(whole);
        Assert.Equal(Verdict.CannotCheck, V(new Walk(Read()), "SCT_ArmorBroken"));   // the first version alone

        var full = new Walk(RefIndex.Build(data, [Name, LaterName], new HashSet<string>(), _ => { }));
        Assert.Equal(Verdict.Unreferenced, V(full, "SCT_ArmorBroken"));
        Assert.Equal(Verdict.Orphaned, V(full, "SCT_WeaponOnlyBroken"));   // the later version names it
        Assert.Empty(full.Index.Failed);
        Assert.Empty(full.Index.FailedIds);

        // The other way round, the version the game uses can't be read.
        var reversed = new Walk(RefIndex.Build(data, [LaterName, Name], new HashSet<string>(), _ => { }));
        Assert.Equal(Verdict.CannotCheck, V(reversed, "SCT_ArmorBroken"));
        Assert.Single(reversed.Index.Failed);
    }

    [Fact]
    public void ARecipeWhoseLaterVersionCannotBeReadIsNotReached()
    {
        // 0.3.2, code review round 2: the technician of the earlier version still opened the recipe.
        using (var game = new GameData(data))
        {
            var recipe = game.TryOpen(Name)!.ConstructibleObjects[keys["SCT_Recipe"]];
            var other = Plugin.New(LaterName, PluginStyle.Full, "test", "made-up other version of a recipe");
            other.ConstructibleObjects.GetOrAddAsOverride(recipe);
            PluginWriter.Write(other, data, game, new WriteOptions { GapCheck = false, FixEffects = false });
        }
        string[] order = [LaterName, Name];   // the version the game uses is the one broken below
        Assert.Equal(Verdict.Reached, V(new Walk(RefIndex.Build(data, order, new HashSet<string>(), _ => { })), "SCT_Recipe"));
        Break("SCT_Recipe", UnknownComponent);
        var w = new Walk(RefIndex.Build(data, order, new HashSet<string>(), _ => { }));
        Assert.Single(w.Index.Failed);
        Assert.Equal(Verdict.CannotCheck, V(w, "SCT_Recipe"));
    }

    [Fact]
    public void AnUnreadableObjectModificationHasATypeNameThatTypesTakes()
    {
        Break("SCT_WeaponMod", UnknownComponent);
        var type = Assert.Single(Read().Failed).Type;
        Assert.Contains(type, TypeNames.Known()!);
        Assert.Contains(type, Rules.CheckDoesntReach);   // a condition check alone doesn't reach one, as for one that can be read
    }

    [Theory]
    [InlineData("XLCN")]   // the location
    [InlineData("XLKR")]   // linked references
    public void ACellWithAnUnreadableFieldIsCounted(string field)
    {
        Break("SCT_Cell", Field(field, [1, 2]), atEnd: true);
        var ix = Read();
        Assert.True(ix.TryGetId(keys["SCT_Cell"], out var id));
        Assert.Contains(id, ix.CellFieldFailedIds);
        Assert.Contains(id, ix.FailedIds);   // what the note counts
    }

    [Fact]
    public void ALaterPartialFormDoesNotDecide()
    {
        // A partial form holds only some fields; the game takes the rest from the version that can't be read.
        WriteLater(partial: true);
        BreakArmor(whole: false);
        var full = new Walk(RefIndex.Build(data, [Name, LaterName], new HashSet<string>(), _ => { }));
        Assert.Equal(Verdict.CannotCheck, V(full, "SCT_ArmorBroken"));
        Assert.Single(full.Index.Failed);
    }

    [Theory]
    [InlineData(false, Verdict.Unreferenced)]
    [InlineData(true, Verdict.CannotCheck)]
    public void AModsVersionOfAnUnreadableOfficialRecordDecidesWithTheSavedScanToo(bool partial, Verdict expected)
    {
        // The first plugin stands in for the official files, the later one for a mod.
        WriteLater(partial);
        BreakArmor(whole: false);
        var full = new Walk(RefIndex.Build(data, [Name, LaterName], new HashSet<string>(), _ => { }));

        var cacheDir = Path.Combine(root, "cache");
        OfficialCache.FromWalk(new Walk(Read()), data, [Name]).Save(cacheDir, [Name]);
        var small = RefIndex.Build(data, [LaterName], new HashSet<string>(), _ => { });
        OfficialCache.TryLoad(cacheDir, data, [Name])!.SeedRoots(small);
        var saved = new Walk(small);

        Assert.Equal(expected, V(full, "SCT_ArmorBroken"));
        Assert.Equal(expected, V(saved, "SCT_ArmorBroken"));
        Assert.Equal(full.Index.Failed.Count, small.Failed.Count);
    }

    [Theory]
    [InlineData("topic", true)]
    [InlineData("scene", true)]
    [InlineData("topic", false)]
    public void APluginWithOnlyTopicsOrScenesForAQuestDoesNotDecide(string holds, bool unreadable)
    {
        // 0.3.3: Mutagen makes an empty quest for such a plugin, and it counted as a whole later version of the quest.
        var later = Plugin.New(LaterName, PluginStyle.Full, "test", "made-up plugin that adds to a quest");
        var part = new Quest(keys["SCT_QuestIdle"], StarfieldRelease.Starfield) { EditorID = "SCT_QuestIdle", Data = new QuestData() };
        if (holds == "topic") part.DialogTopics.Add(new DialogTopic(later) { EditorID = "SCT_LaterTopic" });
        else part.Scenes.Add(new Scene(later) { EditorID = "SCT_LaterScene" });
        later.Quests.Add(part);
        using (var game = new GameData(data))
        {
            game.TryOpen(Name);
            PluginWriter.Write(later, data, game, new WriteOptions { GapCheck = false, FixEffects = false });
        }
        Cut(LaterName, "SCT_QuestIdle");
        if (unreadable) Break("SCT_QuestIdle", Field("KWDA", [1, 2]), atEnd: true);

        var full = new Walk(RefIndex.Build(data, [Name, LaterName], new HashSet<string>(), _ => { }));
        var cacheDir = Path.Combine(root, "cache");
        OfficialCache.FromWalk(new Walk(Read()), data, [Name]).Save(cacheDir, [Name]);
        var small = RefIndex.Build(data, [LaterName], new HashSet<string>(), _ => { });
        OfficialCache.TryLoad(cacheDir, data, [Name])!.SeedRoots(small);
        foreach (var w in new[] { full, new Walk(small) })
        {
            Assert.Equal(unreadable, V(w, "SCT_QuestIdle") == Verdict.CannotCheck);
            Assert.Equal(unreadable ? 1 : 0, w.Index.Failed.Count);
        }
    }

    [Fact]
    public void AnUnreadableRecordOfASkippedTypeIsSkipped()
    {
        Break("SCT_ArmorBroken", TwoLightLayers, atEnd: true);
        var ix = Read("Armor");
        Assert.Empty(ix.Failed);
        Assert.False(ix.TryGetId(keys["SCT_ArmorBroken"], out var id) && ix.Defined.Contains(id));
    }

    [Fact]
    public void RecordsComeInMutagensOrder()
    {
        // The scan reads group by group; a record missed, or read in another place, could change a verdict or its evidence.
        using var game = new GameData(data);
        var mod = game.TryOpen(Name)!;
        var expected = mod.EnumerateMajorRecords().Select(r => r.FormKey).ToList();
        Assert.True(expected.Count >= keys.Count);
        Assert.Equal(expected, RefIndex.RecordsOf(mod, (_, _, e) => throw e).Select(r => r.FormKey));
    }

    [Fact]
    public void TheSavedScanKeepsAnUnreadableOfficialRecord()
    {
        // The made-up plugin as an official file: its unreadable record is CannotCheck from the saved scan too.
        Break("SCT_ArmorBroken", TwoLightLayers, atEnd: true);
        var cacheDir = Path.Combine(root, "cache");
        OfficialCache.FromWalk(new Walk(Read()), data, [Name]).Save(cacheDir, [Name]);
        Assert.Equal(1, OfficialCache.TryLoad(cacheDir, data, [Name])!.FailedLinksCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScanPluginFinishesAndSaysWhatItMeans(bool noCache)
    {
        Break("SCT_ArmorBroken", TwoLightLayers, atEnd: true);
        Break("SCT_EffectBroken", UnknownComponent);
        var log = Path.Combine(root, "scan.log");
        var outDir = Path.Combine(root, "out");
        string[] args = ["scan", "--data", data, "--plugin", Path.Combine(data, Name), "--out", outDir, "--log", log];
        var (exit, text) = Run(noCache ? [.. args, "--no-cache"] : args);

        Assert.True(exit == 1, text);   // SCT_WeaponOnlyBroken has nothing left that links to it
        var note = ResultText.UnreadableText(2)!;
        Assert.StartsWith("2 records couldn't be read, in whole or in part; one the game doesn't reach is CannotCheck. A record that only they use can look unused", note);
        Assert.Contains(note, text);
        Assert.Contains(note, File.ReadAllText(log));
        using var report = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(outDir, "report.json")));
        Assert.Contains(note, report.RootElement.GetProperty("run").GetProperty("checked").EnumerateArray().Select(v => v.GetString()));
        Assert.Contains("CannotCheck", File.ReadAllLines(Path.Combine(outDir, "report.csv")).Single(l => l.Contains("SCT_ArmorBroken")));
    }

    [Fact]
    public void ACleanScanSaysNothingAboutUnreadableRecords()
    {
        var (_, text) = Run("scan", "--data", data, "--plugin", Path.Combine(data, Name), "--out", Path.Combine(root, "out"));
        Assert.Contains("RESULT:", text);
        Assert.DoesNotContain("couldn't be read", text);
    }

    [Theory]
    [InlineData("SCT_Placed")]
    [InlineData("SCT_Topic")]
    [InlineData("SCT_Cell")]
    [InlineData("SCT_Quest")]
    [InlineData("SCT_World")]
    public void AnUnreadableRecordThatStopsTheRunIsNamed(string edid)
    {
        // Mutagen reads what a cell, a worldspace or a quest holds in one go, so a bad record inside one stops the run.
        // So does a bad quest or worldspace itself: past it, the records it holds would be missing without a word
        // (code review round 1 of 0.3.2: a mod could get "the game reaches all of them" with nothing in it checked).
        Break(edid, UnknownComponent);
        var (exit, text) = Run("scan", "--data", data, "--plugin", Path.Combine(data, Name), "--out", Path.Combine(root, "out"));
        Assert.True(exit == 2, text);
        Assert.Contains($"record {keys[edid]} {edid} in {Name} couldn't be read: ", text);
        Assert.Contains("An interior cell, a worldspace, a quest, or a record stored inside one of them can't be skipped, so nothing was checked.", text);
        Assert.DoesNotContain("RESULT:", text);
    }

    [Fact]
    public void AnUnreadableWorldspaceCellStopsTheRunWithoutItsName()
    {
        // The limit README names: it stops the run too, and Mutagen's error doesn't say which record it was.
        const string edid = "SCT_OutsideCell";
        Break(edid, UnknownComponent);
        var (exit, text) = Run("scan", "--data", data, "--plugin", Path.Combine(data, Name), "--out", Path.Combine(root, "out"));
        Assert.True(exit == 2, text);
        Assert.Contains($"sf-cut-check stopped while reading {Name}: ", text);
        Assert.DoesNotContain(keys[edid].ToString(), text);
    }

    [Fact]
    public void AFileThatMayNotBeReadIsTheOneNamed()
    {
        // 0.3.2, code review round 3: the message named the plugin read before it.
        var path = Path.Combine(data, Name);
        (int Exit, string Output) RunDenied()
        {
            Assert.Throws<UnauthorizedAccessException>(() => File.ReadAllBytes(path));
            return Run("scan", "--data", data, "--plugins", $"Starfield.esm,{Name}", "--out", Path.Combine(root, "out"));
        }
        (int Exit, string Output) result;
        if (OperatingSystem.IsWindows())
        {
            var file = new FileInfo(path);
            var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny);
            var acl = file.GetAccessControl();
            acl.AddAccessRule(rule);
            file.SetAccessControl(acl);
            try { result = RunDenied(); }
            finally { acl.RemoveAccessRule(rule); file.SetAccessControl(acl); }
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.None);
            try { result = RunDenied(); }
            finally { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
        }
        Assert.True(result.Exit == 2, result.Output);
        Assert.Contains($"sf-cut-check stopped while reading {Name}: UnauthorizedAccessException: ", result.Output);
    }

    [Fact]
    public void AQuestWhoseStartFlagCannotBeReadStopsTheRun()
    {
        // 0.3.2, code review round 3: the run went on without the quest as a starting point, so what it uses was Orphaned.
        Break("SCT_Quest", Field("DNAM", [1, 2]), atEnd: true);
        var (exit, text) = Run("scan", "--data", data, "--plugin", Path.Combine(data, Name), "--out", Path.Combine(root, "out"));
        Assert.True(exit == 2, text);
        Assert.Contains($"record {keys["SCT_Quest"]} SCT_Quest in {Name} couldn't be read: ", text);
        Assert.DoesNotContain("RESULT:", text);
    }

    [Fact]
    public void ACellThatStaysCannotCheckIsInTheNote()
    {
        // A later whole version of a cell doesn't clear an unreadable location; the note left such a cell out
        // (0.3.2, code review round 3).
        var later = Plugin.New(LaterName, PluginStyle.Full, "test", "made-up later version of a cell");
        var cell = new Cell(keys["SCT_Cell"], StarfieldRelease.Starfield) { EditorID = "SCT_Cell" };
        later.Cells.Add(new CellBlock { SubBlocks = new ExtendedList<CellSubBlock> { new CellSubBlock { Cells = new ExtendedList<Cell> { cell } } } });
        using (var game = new GameData(data))
        {
            game.TryOpen(Name);
            PluginWriter.Write(later, data, game, new WriteOptions { GapCheck = false, FixEffects = false });
        }
        Break("SCT_Cell", Field("XLCN", [1, 2]), atEnd: true);
        var outDir = Path.Combine(root, "out");
        var (_, text) = Run("scan", "--data", data, "--plugins", $"{Name},{LaterName}", "--all-types", "--out", outDir);
        Assert.Contains(File.ReadAllLines(Path.Combine(outDir, "report.csv")), l => l.Contains("SCT_Cell") && l.Contains("CannotCheck"));
        Assert.Contains(ResultText.UnreadableText(1)!, text);
        Assert.Contains("be read, in whole or in part", File.ReadAllText(Path.Combine(outDir, "report.json")));   // JSON escapes the apostrophe
    }

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
