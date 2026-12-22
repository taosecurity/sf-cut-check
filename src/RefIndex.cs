// The reference index: every record (FormKey) gets a small integer id; every link from one record to another is
// kept as a pair of ids plus a kind. Records themselves are not kept, so memory grows with the link count only.
//
// Two things Mutagen does that the index undoes (found in the step 1 spike, 2026-11-11):
//  - A record that holds other records (a worldspace its cells, a cell its placed references and navmeshes, a quest
//    its dialogue topics, a topic its responses) reports all of their links as its own. The index keeps a container's
//    own links only (its links minus those of the records inside it) and adds one "contains" link to each record
//    directly inside it. A container link that a record inside it also has is dropped; reachability doesn't change
//    (the inner record is reached through "contains"), only which record is named as evidence.
//  - Surface trees repeat the same pattern many times. Each record's links are de-duplicated.
// Links that name an owner (Rules.OwnersOf) are also added in the other direction, as "owns".
// Overrides: links from every version of a record are kept (union).
using BuildKit;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Aspects;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;

namespace SfCutCheck;

/// <summary>Ref: a normal link. Contains: a record stored inside another. Owns: the reverse of an owner field.
/// Checks: the link appears only in the record's conditions; the walk doesn't follow it.
/// In: from a placed reference to the interior cell it's in (0.1.9, 2026-11-20): a reached reference (the target
/// of a door, a quest alias) leads into its cell. Not counted as "something links to it" for Orphaned.</summary>
public enum LinkKind : byte { Ref = 0, Contains = 1, Owns = 2, Checks = 3, In = 4 }

public sealed class RefIndex
{
    readonly Dictionary<FormKey, int> ids = new();
    readonly List<FormKey> keys = new();
    readonly List<byte> typeOf = new();
    readonly List<string> typeNames = new();
    readonly Dictionary<string, byte> typeIds = new();
    public readonly List<int> From = new();
    public readonly List<int> To = new();
    public readonly List<LinkKind> Kind = new();
    public readonly List<(FormKey Key, string Type, string Error)> Failed = new();
    public readonly HashSet<int> FailedIds = new();
    public readonly Dictionary<string, long> LinksByType = new();
    public readonly Dictionary<int, string> EditorIds = new();
    public readonly Dictionary<int, string> Names = new();
    public int NameFailures;
    /// <summary>Cells with a field (location, linked references) Mutagen failed on, in any version: one that isn't
    /// reached is CannotCheck, because a way into it may be in the unreadable field. Kept apart from FailedIds, so a
    /// failure of the cell's own links is still recorded on its own (0.1.9 review). One bad override marks the cell
    /// for the whole load order, which errs toward "cannot check" rather than "cut".</summary>
    public readonly HashSet<int> CellFieldFailedIds = new();
    public int CellFieldFailures;

    /// <summary>How many records couldn't be read, in whole or in part, for the note. A cell can be in both sets.</summary>
    public int UnreadableCount => FailedIds.Union(CellFieldFailedIds).Count();

    void CellFieldFailed(FormKey key, int self, string field, Exception e)
    {
        CellFieldFailures++;
        CellFieldFailedIds.Add(self);
        if (CellFieldFailures <= 5) Log.Write($"{field} of cell {key} unreadable: {e.GetType().Name}: {e.Message}");
        else if (CellFieldFailures == 6) Log.Write("more cell fields unreadable; the total is logged at the end");
    }
    /// <summary>--language: the language names were read in, and the plugins whose names (some or all) stayed English
    /// because they have no strings in it.</summary>
    public Language Language { get; private set; } = Language.English;
    public readonly Dictionary<string, long> EnglishNameFallbacks = new(StringComparer.OrdinalIgnoreCase);
    public string? NameOf(int id) => Names.GetValueOrDefault(id);
    public readonly HashSet<int> Defined = new();
    /// <summary>`scan --plugin` with the saved scan: official records the plugin's records name that the saved scan lists
    /// as not reached. They exist, so what they lead to is Orphaned, not Unreferenced (0.3.2).</summary>
    public readonly HashSet<int> UnreachedOfficial = new();
    // Records of which only parts were read (IsPart): the rest is in an earlier version.
    readonly HashSet<int> partialOnly = new();
    /// <summary>Whether a whole version of the record (not only a part, see IsPart) is among the plugins read (0.3.2).</summary>
    public bool HasWholeVersion(int id) => Defined.Contains(id) && !partialOnly.Contains(id);
    const int PartialFormFlag = 0x4000;

    /// <summary>Whether this version of a record holds only a part of it: a partial form, or the empty quest Mutagen
    /// makes for a plugin that adds topics or scenes to a quest and has no quest record of its own (0.3.3).</summary>
    static bool IsPart(IMajorRecordGetter r) =>
        (r.MajorRecordFlagsRaw & PartialFormFlag) != 0
        || r is IQuestGetter q && q.MajorRecordFlagsRaw == 0 && string.IsNullOrEmpty(q.EditorID) && q.Data == null;

    /// <summary>Records that are roots by themselves (worldspaces and interior cells are added by AddWorldRoots).</summary>
    public readonly List<(int Id, RootRule Rule)> Roots = new();
    public readonly List<string> PluginsRead = new();
    public readonly List<string> Skipped = new();

    public int NodeCount => keys.Count;
    public int EdgeCount => From.Count;
    public long ContainsCount { get; private set; }
    public long OwnsCount { get; private set; }
    public long InCount { get; private set; }
    /// <summary>Interior cells by kind, worked out by AddWorldRoots (logged; shown by the scan).</summary>
    public int InteriorCells, InteriorDevRoots, InteriorLocationLinks;
    // A cell's location (Cell.Location), from every version of the cell: the location leads into the cell.
    readonly List<(int Cell, int Location)> cellLocations = new();
    // A cell's linked references (Cell.LinkedReferences): a ship's instance cell names its placed ship this way.
    readonly List<(int Cell, int Reference)> cellLinkedRefs = new();
    public int InteriorLinkedRefLinks;
    // Ship builder recipe gates (0.2.0, rule ship-technician): per recipe, its workbench keyword and the one vendor
    // keyword its conditions test, from the last version of the recipe read (-1 when that version's conditions have
    // another shape). Resolved by EditorID after every plugin is read, into TechnicianGates.
    readonly Dictionary<int, (int Workbench, int Keyword)> recipeGates = new();
    /// <summary>Ship builder recipes whose only conditions are one VendorSM_ keyword (and maybe a player-level gate),
    /// with that keyword. The walk makes each one a strong root once a reached NPC carries the keyword.</summary>
    public readonly List<(int Recipe, int Keyword)> TechnicianGates = new();
    static readonly FormKey PlayerRefKey = FormKey.Factory("000014:Starfield.esm");

    /// <summary>The one keyword a recipe's conditions test, when every condition is either "HasKeyword K == 1" on the
    /// subject or "GetLevel >= N" on the player reference, all joined by AND and with only one keyword. Null otherwise.
    /// The OR flag joins a condition to the next one, so on the last condition it joins nothing and doesn't count (0.3.3;
    /// 0.3.2 did this for a lone condition only).
    /// Whether the keyword is a technician's (VendorSM_) and the workbench the ship builder is checked later, by
    /// EditorID.</summary>
    public static FormKey? TechnicianKeyword(IConstructibleObjectGetter c)
    {
        var conds = c.Conditions;
        if (conds == null || conds.Count == 0) return null;
        FormKey? kw = null;
        for (var i = 0; i < conds.Count; i++)
        {
            var cd = conds[i];
            if (i < conds.Count - 1 && cd.Flags.HasFlag(Condition.Flag.OR)) return null;
            var d = cd.Data;
            var value = (cd as IConditionFloatGetter)?.ComparisonValue;
            if (d is IHasKeywordConditionDataGetter hk && d.RunOnType == Condition.RunOnType.Subject
                && cd.CompareOperator == CompareOperator.EqualTo && value == 1 && !hk.FirstParameter.Link.IsNull)
            {
                if (kw is { } k && k != hk.FirstParameter.Link.FormKey) return null;
                kw = hk.FirstParameter.Link.FormKey;
            }
            else if (d is IGetLevelConditionDataGetter && d.RunOnType == Condition.RunOnType.Reference
                     && d.Reference.FormKey == PlayerRefKey && cd.CompareOperator == CompareOperator.GreaterThanOrEqualTo && value != null) { }
            else return null;
        }
        return kw;
    }

    /// <summary>For a plugin read without the official files (0.3.1): adds the official NPCs the saved scan lists as
    /// carrying a technician keyword this index refers to, and the saved EditorIDs, then finds the gated recipes again.
    /// A keyword or NPC the plugin overrides keeps the plugin's EditorID, as in a full read.</summary>
    public void AddSavedTechnicians(IEnumerable<(FormKey Npc, FormKey Keyword)> carriers, IReadOnlyDictionary<FormKey, string> editorIds)
    {
        foreach (var (npc, keyword) in carriers)
        {
            if (!ids.TryGetValue(keyword, out var kw)) continue;
            var id = Id(npc);
            if (typeOf[id] == 255) typeOf[id] = TypeId("Npc");
            Add(id, kw, LinkKind.Ref, "Npc");
        }
        foreach (var (k, edid) in editorIds)
            if (ids.TryGetValue(k, out var id)) EditorIds.TryAdd(id, edid);
        ResolveTechnicianGates();
    }

    void ResolveTechnicianGates()
    {
        TechnicianGates.Clear();
        foreach (var (recipe, (wb, kw)) in recipeGates)
            if (kw >= 0 && string.Equals(EditorIdOf(wb), Rules.ShipBuilderWorkbench, StringComparison.OrdinalIgnoreCase)
                && EditorIdOf(kw) is { } k && k.StartsWith(Rules.TechnicianKeywordPrefix, StringComparison.OrdinalIgnoreCase))
                TechnicianGates.Add((recipe, kw));
    }
    /// <summary>Form lists whose AddToList names another list (0.1.9): each version counts once.</summary>
    public int AddToListLinks;
    public long VersionsRead { get; private set; }
    public long DanglingCount { get; private set; }

    public FormKey KeyOf(int id) => keys[id];
    public string TypeOf(int id) => typeOf[id] == 255 ? "?" : typeNames[typeOf[id]];
    public string? EditorIdOf(int id) => EditorIds.GetValueOrDefault(id);
    public bool TryGetId(FormKey k, out int id) => ids.TryGetValue(k, out id);

    /// <summary>"Weapon 0012AB:Starfield.esm EditorID" for messages.</summary>
    public string Describe(int id) => $"{TypeOf(id)} {KeyOf(id)}{(EditorIdOf(id) is { } e ? " " + e : "")}";

    int Id(FormKey k)
    {
        if (ids.TryGetValue(k, out var id)) return id;
        id = keys.Count;
        ids[k] = id;
        keys.Add(k);
        typeOf.Add(255);
        return id;
    }

    byte TypeId(string name)
    {
        if (typeIds.TryGetValue(name, out var t)) return t;
        if (typeNames.Count >= 255) throw new InvalidOperationException("more than 254 record types");
        t = (byte)typeNames.Count;
        typeNames.Add(name);
        typeIds[name] = t;
        return t;
    }

    public static string TypeName(IMajorRecordGetter r) => r.GetType().Name.Replace("BinaryOverlay", "");

    static bool IsPlaced(string type) => type.StartsWith("Placed", StringComparison.Ordinal);

    public long CheckLinksFound { get; private set; }

    static Dictionary<FormKey, int> CountLinks(IMajorRecordGetter r)
    {
        var total = new Dictionary<FormKey, int>();
        foreach (var l in r.EnumerateFormLinks())
            if (!l.FormKey.IsNull) total[l.FormKey] = total.GetValueOrDefault(l.FormKey) + 1;
        return total;
    }

    /// <summary>The four types that store other records inside them.</summary>
    static bool IsHolder(IMajorRecordGetter r) => r is IQuestGetter or IDialogTopicGetter or ICellGetter or IWorldspaceGetter;

    /// <summary>A copy of a record without the records stored inside it (0.3.3).</summary>
    static IMajorRecordGetter WithoutInner(IMajorRecordGetter r) => r switch
    {
        IQuestGetter q => q.DeepCopy(new Quest.TranslationMask(true) { DialogBranches = false, DialogTopics = false, Scenes = false }),
        IDialogTopicGetter t => t.DeepCopy(new DialogTopic.TranslationMask(true) { Responses = false }),
        ICellGetter c => c.DeepCopy(new Cell.TranslationMask(true) { NavigationMeshes = false, Persistent = false, Temporary = false }),
        IWorldspaceGetter w => w.DeepCopy(new Worldspace.TranslationMask(true) { TopCell = false, SubCells = false }),
        _ => throw new ArgumentException($"{TypeName(r)} holds no other records"),
    };

    /// <summary>A record's links as ids, without repeats and without links to itself. Null if Mutagen failed. With
    /// checks != null, links that occur only inside the record's conditions go there instead. When a record stored
    /// inside this one can't be read, these are the record's own links alone (0.3.3).</summary>
    HashSet<int>? LinksOf(IMajorRecordGetter r, string type, int self, bool record, HashSet<int>? checks = null) =>
        LinksOf(r, type, self, record, checks, out _);

    HashSet<int>? LinksOf(IMajorRecordGetter r, string type, int self, bool record, HashSet<int>? checks, out bool conditionsFailed)
    {
        conditionsFailed = false;
        Dictionary<FormKey, int> total;
        try
        {
            try { total = CountLinks(r); }
            catch (Exception) when (IsHolder(r))
            {
                // The bad link may be in a record inside this one, which is marked when the scan reaches it.
                r = WithoutInner(r);
                total = CountLinks(r);
            }
        }
        catch (Exception e)
        {
            if (record) Unreadable(r.FormKey, self, type, e);
            return null;
        }
        Dictionary<FormKey, int>? inConditions = null;
        if (checks != null)
        {
            try { inConditions = Conditions.LinkCounts(r); }
            catch (Exception e)
            {
                conditionsFailed = true;
                if (record) Failed.Add((r.FormKey, type, $"conditions: {e.GetType().Name}: {e.Message}"));
            }
        }
        var set = new HashSet<int>();
        foreach (var (k, n) in total)
        {
            var id = Id(k);
            if (id == self) continue;
            // Every occurrence is inside a condition: the record only tests it.
            if (inConditions != null && inConditions.GetValueOrDefault(k) >= n) { checks!.Add(id); if (record) CheckLinksFound++; }
            else set.Add(id);
        }
        return set;
    }

    // Link sets worked out for a record while its container was read, kept until the scan reaches the record itself.
    // Mutagen lists a container before the records inside it, so an entry is normally used within the same container.
    // Capped (CacheLimit links in all) so a huge worldspace can't hold millions of sets at once; past the cap a record
    // is simply read again, as before 0.1.8.
    const long CacheLimit = 8_000_000;
    readonly Dictionary<FormKey, (HashSet<int> Links, HashSet<int> Checks)> cache = new();
    long cachedLinks;
    public long CacheHits, CacheMisses, CacheFull;

    void Cache(FormKey key, HashSet<int> links, HashSet<int> checks)
    {
        long size = links.Count + checks.Count;
        if (cachedLinks + size > CacheLimit) { CacheFull++; return; }
        if (cache.TryAdd(key, (links, checks))) cachedLinks += size;
    }

    bool TakeCached(FormKey key, out (HashSet<int> Links, HashSet<int> Checks) value)
    {
        if (cache.Remove(key, out value)) { cachedLinks -= value.Links.Count + value.Checks.Count; CacheHits++; return true; }
        CacheMisses++;
        return false;
    }

    void Add(int from, int to, LinkKind kind, string type)
    {
        From.Add(from);
        To.Add(to);
        Kind.Add(kind);
        if (kind == LinkKind.Contains) ContainsCount++;
        else if (kind == LinkKind.Owns) OwnsCount++;
        else if (kind == LinkKind.In) InCount++;
        else LinksByType[type] = LinksByType.GetValueOrDefault(type) + 1;
    }

    static readonly System.Reflection.PropertyInfo[] Groups =
        [.. typeof(IStarfieldModGetter).GetProperties().Where(p => typeof(IMajorRecordGetterEnumerable).IsAssignableFrom(p.PropertyType))];

    /// <summary>Every record of a plugin, in the order mod.EnumerateMajorRecords() gives them (0.3.2). A record Mutagen
    /// fails on is passed to onUnreadable (its FormKey, type and error) and the next one is read; Mutagen's own loop ends
    /// there, which used to end the whole scan. A cell, a worldspace, a quest and what is stored inside them can't be
    /// read around: a failure there still throws, because the records inside would be missing without a word.</summary>
    public static IEnumerable<IMajorRecordGetter> RecordsOf(IStarfieldModGetter mod, Action<FormKey, string, Exception> onUnreadable)
    {
        foreach (var property in Groups)
        {
            var value = property.GetValue(mod, System.Reflection.BindingFlags.DoNotWrapExceptions, null, null, null);
            if (value is not IGroupGetter group)   // Cells: a list of blocks, not of records
            {
                foreach (var r in ((IMajorRecordGetterEnumerable)value!).EnumerateMajorRecords()) yield return r;
                continue;
            }
            var holds = group is IGroupGetter<IQuestGetter> or IGroupGetter<IWorldspaceGetter>;
            foreach (var key in group.FormKeys)
            {
                IMajorRecordGetter record;
                try { record = group[key]; }
                catch (Exception e) when (!holds) { onUnreadable(key, group.ContainedRecordRegistration.Name, e); continue; }
                yield return record;
                if (record is IMajorRecordGetterEnumerable holder)
                    foreach (var r in holder.EnumerateMajorRecords()) yield return r;
            }
        }
    }

    /// <summary>Marks a record Mutagen couldn't read (all of it, or one of the fields the scan needs), so it is
    /// CannotCheck and the scan goes on (0.3.2).</summary>
    void Unreadable(FormKey key, int self, string type, Exception e)
    {
        if (FailedIds.Add(self)) Failed.Add((key, type, $"{e.GetType().Name}: {e.Message}"));
    }

    /// <summary>The plugin being read, for the message when an error stops the run (0.3.2). Null when none is.</summary>
    public static string? Reading { get; private set; }

    public static RefIndex Build(string dataDir, IReadOnlyList<string> plugins, ISet<string> skipTypes, Action<string> progress,
        IEnumerable<string>? extraDirs = null, Language language = Language.English)
    {
        var ix = new RefIndex();
        ix.Language = language;
        using var game = new GameData(dataDir, extraDirs);
        foreach (var p in plugins)
        {
            if (!GameData.IsPlainPluginName(p))
            {
                ix.Skipped.Add(p);
                progress($"\"{GameData.Printable(p)}\": not a plain plugin file name, skipped");
                continue;
            }
            var path = game.Locate(p);
            Log.Write($"plugin {p}: {(path == null ? "not found in the Data folder" : Log.Describe(path))}");
            IStarfieldModGetter? mod;
            Reading = p;
            // BuildKit 0.3.1 refuses a plugin whose master list holds a path instead of a file name (security fix).
            try { mod = game.TryOpen(p); }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException or IOException or Mutagen.Bethesda.Plugins.Exceptions.MalformedDataException)
            {
                ix.Skipped.Add(p);
                progress($"{GameData.Printable(p)}: its header is damaged or unsafe, skipped");
                Log.Write($"skipped {p}: {e.Message}");
                continue;
            }
            if (mod == null)
            {
                ix.Skipped.Add(p);
                progress($"{p}: not found (or one of its masters is missing), skipped");
                Log.Write($"skipped {p}: {(path == null ? "the file isn't there" : "one of its masters isn't there: " + string.Join(", ", GameData.HeaderMasters(path).Where(m => game.Locate(m) == null)))}");
                continue;
            }
            ix.PluginsRead.Add(p);
            long n = 0, before = ix.EdgeCount, fallbacks = 0, translated = 0;
            // A plugin that isn't localized keeps its names in the record, in whatever language its author wrote, so
            // its names aren't counted as "kept in English" (0.1.9 review).
            var localized = mod.UsingLocalization;
            void WholeRecordUnreadable(FormKey key, string type, Exception e)
            {
                // Which kind of object modification it is can't be read; the group's own name for them isn't a type.
                if (type == "AObjectModification") type = "ObjectModification";
                if (skipTypes.Contains(type)) return;
                var id = ix.Id(key);
                ix.Defined.Add(id);
                if (ix.typeOf[id] == 255) ix.typeOf[id] = ix.TypeId(type);
                if (e is RecordException { EditorID: { Length: > 0 } edid }) ix.EditorIds[id] = edid;
                // The version the game uses can't be read, so an earlier version's technician doesn't open the recipe.
                if (ix.recipeGates.ContainsKey(id)) ix.recipeGates[id] = (-1, -1);
                ix.Unreadable(key, id, type, e);
            }
            foreach (var r in RecordsOf(mod, WholeRecordUnreadable))
            {
                var type = TypeName(r);
                if (skipTypes.Contains(type)) continue;
                n++;
                var self = ix.Id(r.FormKey);
                // A whole version replaces an earlier one that couldn't be read, so its mark goes (0.3.2); if this one
                // can't be read either, it's marked again below. A part of a record replaces only the fields it holds.
                if (IsPart(r)) { if (!ix.Defined.Contains(self)) ix.partialOnly.Add(self); }
                else
                {
                    ix.partialOnly.Remove(self);
                    if (ix.FailedIds.Remove(self)) ix.Failed.RemoveAll(f => f.Key == r.FormKey);
                }
                ix.Defined.Add(self);
                ix.typeOf[self] = ix.TypeId(type);
                if (!IsPlaced(type) && r.EditorID is { Length: > 0 } edid) ix.EditorIds[self] = edid;
                // In-game names (from the string tables) for content records only, for the reports.
                if (!IsPlaced(type) && !Rules.Structural.Contains(type) && r is INamedGetter named)
                {
                    try
                    {
                        // --language (0.1.9): another language comes from the same string lookup Mutagen opened
                        // for the plugin; a plugin with no strings in that language (or a record with no translation)
                        // keeps its English name, counted per plugin and logged.
                        if (language == Language.English) { if (named.Name is { Length: > 0 } nm) ix.Names[self] = nm; }
                        else if (r is ITranslatedNamedGetter { Name: { } ts } && ts.TryLookup(language, out var tr) && tr is { Length: > 0 }) { ix.Names[self] = tr; translated++; }
                        else if (named.Name is { Length: > 0 } nmEn) { ix.Names[self] = nmEn; if (localized) fallbacks++; }
                    }
                    catch (Exception e) { ix.NameFailures++; if (ix.NameFailures <= 5) Log.Write($"name of {r.FormKey} ({type}) unreadable: {e.GetType().Name}: {e.Message}"); }
                }
                try { if (Rules.RootOf(r) is { } rule) ix.Roots.Add((self, rule)); }
                // Past a quest whose start flag can't be read, all that only the quest uses would look unused.
                catch (Exception e) when (r is IQuestGetter) { throw RecordException.Enrich(e, r); }
                catch (Exception e) { ix.Unreadable(r.FormKey, self, type, e); }
                if (r is IConstructibleObjectGetter cobj)
                {
                    // The last version read decides (a later override with other conditions replaces the gate).
                    try
                    {
                        var gate = TechnicianKeyword(cobj);
                        ix.recipeGates[self] = cobj.WorkbenchKeyword.IsNull || gate == null ? (-1, -1)
                            : (ix.Id(cobj.WorkbenchKeyword.FormKey), ix.Id(gate.Value));
                    }
                    catch (Exception e) { ix.recipeGates[self] = (-1, -1); Log.Write($"conditions of recipe {r.FormKey} unreadable: {e.GetType().Name}: {e.Message}"); }
                }
                if (r is ICellGetter cellRec)
                {
                    // A cell Mutagen can't read must not stop the scan (0.1.9 review): it's marked as failed, so it
                    // comes out CannotCheck instead of cut, and the first few are logged.
                    try { if (!cellRec.Location.IsNull) ix.cellLocations.Add((self, ix.Id(cellRec.Location.FormKey))); }
                    catch (Exception e) { ix.CellFieldFailed(r.FormKey, self, "location", e); }
                    // A ship's instance cells name the placed ship they belong to (linked references with the keywords
                    // SpaceshipLinkedInterior / SpaceshipLinkedExterior): the placed ship leads into them (step 3b).
                    try
                    {
                        if (cellRec.LinkedReferences is { } lrs)
                            foreach (var lr in lrs)
                                if (!lr.Reference.IsNull) ix.cellLinkedRefs.Add((self, ix.Id(lr.Reference.FormKey)));
                    }
                    catch (Exception e) { ix.CellFieldFailed(r.FormKey, self, "linked references", e); }
                }
                try
                {
                    foreach (var owner in Rules.OwnersOf(r))
                        if (!owner.IsNull) ix.Add(ix.Id(owner), self, LinkKind.Owns, type);
                    if (r is IFormListGetter { AddToList.IsNull: false }) ix.AddToListLinks++;
                }
                catch (Exception e) { ix.Unreadable(r.FormKey, self, type, e); }

                // If Mutagen fails on the record's own links, keep going with none,
                // so the records inside it still get their "contains" links.
                HashSet<int> checks, own;
                if (ix.TakeCached(r.FormKey, out var cached))
                {
                    (own, checks) = cached;
                    ix.CheckLinksFound += checks.Count;
                }
                else
                {
                    checks = new HashSet<int>();
                    own = ix.LinksOf(r, type, self, record: true, checks) ?? new HashSet<int>();
                }

                if (r is IMajorRecordGetterEnumerable holder)
                {
                    // Everything stored inside this record, at any depth.
                    var inside = holder.EnumerateMajorRecords().Where(c => !ReferenceEquals(c, r) && c.FormKey != r.FormKey).ToList();
                    if (inside.Count > 0)
                    {
                        var insideIds = new HashSet<int>();
                        var deeper = new HashSet<int>();   // records inside a record that is itself inside this one
                        foreach (var c in inside)
                        {
                            var cid = ix.Id(c.FormKey);
                            insideIds.Add(cid);
                            own.Remove(cid);
                            if (c is IMajorRecordGetterEnumerable inner)
                                foreach (var g in inner.EnumerateMajorRecords())
                                    if (g.FormKey != c.FormKey) deeper.Add(ix.Id(g.FormKey));
                        }
                        // Drop from the container only what the inner records really use. A link an inner record
                        // merely checks stays the container's own (step 3 fix, 2026-11-11: DialogueFCNeon's script
                        // property for FFNeonZ08 was lost because its responses check FFNeonZ08).
                        // 0.1.8 (code review finding 10): only the records directly inside are read here, because
                        // Mutagen gives a record the links of everything inside it too. Before, every record at any
                        // depth was read again, so a placed reference was read about three times. What is read here
                        // is kept for when the scan reaches that record itself (ix.Cache).
                        foreach (var c in inside)
                        {
                            var cid = ix.Id(c.FormKey);
                            if (deeper.Contains(cid)) continue;
                            var childChecks = new HashSet<int>();
                            var cl = ix.LinksOf(c, TypeName(c), cid, record: false, childChecks, out bool condFailed);
                            if (cl != null)
                            {
                                own.ExceptWith(cl); checks.ExceptWith(cl); checks.ExceptWith(childChecks);
                                if (!condFailed && !skipTypes.Contains(TypeName(c))) ix.Cache(c.FormKey, cl, childChecks);
                            }
                            else if (c is IMajorRecordGetterEnumerable failed)
                            {
                                // Mutagen failed on this record's links (often one navmesh in a cell): fall back to
                                // the records inside it, one by one, as before.
                                foreach (var g in failed.EnumerateMajorRecords())
                                {
                                    if (g.FormKey == c.FormKey) continue;
                                    var gChecks = new HashSet<int>();
                                    var gl = ix.LinksOf(g, TypeName(g), ix.Id(g.FormKey), record: false, gChecks);
                                    if (gl != null) { own.ExceptWith(gl); checks.ExceptWith(gl); checks.ExceptWith(gChecks); }
                                }
                            }
                        }
                        foreach (var cid in insideIds)
                            if (!deeper.Contains(cid)) ix.Add(self, cid, LinkKind.Contains, type);
                    }
                }
                foreach (var to in own) ix.Add(self, to, LinkKind.Ref, type);
                foreach (var to in checks) if (!own.Contains(to)) ix.Add(self, to, LinkKind.Checks, type);
            }
            ix.VersionsRead += n;
            // Left over: records the scan never reached on their own (should be none); free them per plugin.
            if (ix.cache.Count > 0) { Log.Write($"link cache: {ix.cache.Count:N0} sets left unused after {p}"); ix.cache.Clear(); ix.cachedLinks = 0; }
            progress($"{p}: {ResultText.P(n, "record")}, {ix.EdgeCount - before:N0} links");
            Log.Write($"read {p}: {ResultText.P(n, "record")}, {ix.EdgeCount - before:N0} links; {ix.Failed.Count} records Mutagen failed on so far");
            if (language != Language.English)
            {
                Log.Write($"names in {language} from {p}: {translated:N0}; kept in English (no {language} string for them): {fallbacks:N0}");
                if (fallbacks > 0) ix.EnglishNameFallbacks[p] = fallbacks;
            }
        }
        Reading = null;
        foreach (var k in Rules.PlayerForms)
            if (ix.ids.TryGetValue(k, out var pid) && ix.Defined.Contains(pid)) ix.Roots.Add((pid, Rules.Player));
        ix.AddWorldRoots();
        ix.ResolveTechnicianGates();
        // A record overridden by the DLC or a creation meets its root rule once per version: count it once (code
        // review finding 4, 2026-11-11). Overrides are still combined: a later version that drops the rule (for
        // example clears a quest's start-game flag) doesn't remove the root. README "Limits" says so.
        var distinct = ix.Roots.Distinct().ToList();
        ix.Roots.Clear();
        ix.Roots.AddRange(distinct);
        foreach (var f in ix.Failed) Log.Write($"Mutagen failed on {f.Type} {f.Key}: {f.Error} (its own links are left out; see MUTAGEN-GAPS.md)");
        Log.Write($"names read: {ix.Names.Count:N0}; unreadable: {ix.NameFailures}");
        if (ix.CellFieldFailures > 0)
            Log.Write($"cell fields unreadable: {ix.CellFieldFailures:N0} in {ix.CellFieldFailedIds.Count:N0} cell(s); those not reached are CannotCheck");
        Log.Write($"link cache: {ix.CacheHits:N0} records read once instead of again, {ix.CacheMisses:N0} read on their own, " +
                  $"{ix.CacheFull:N0} not kept (cap {CacheLimit:N0} links)");
        ix.DanglingCount = ix.To.LongCount(t => !ix.Defined.Contains(t));
        return ix;
    }

    /// <summary>Worldspaces are roots: "world" normally, "dev-world" when their EditorID marks them as test, debug or cut
    /// content. Interior cells (cells no worldspace holds) whose EditorID marks them as developer content stay
    /// "dev-world" roots, as before. Every other interior cell is no root any more (0.1.9, 2026-11-20): it's
    /// reached only through links. Two ways in are added here: each placed reference directly inside the cell links
    /// to it ("in"), so a reached reference (a door's teleport target, a quest alias, a location's persistent
    /// references) leads into its cell; and the cell's location links to it ("owns"). Direct links to the cell (a script
    /// property, a pack-in, the story manager) were already there.</summary>
    void AddWorldRoots()
    {
        var inWorld = new HashSet<int>();
        var inside = new List<(int Cell, int Child)>();
        for (var i = 0; i < From.Count; i++)
        {
            if (Kind[i] != LinkKind.Contains) continue;
            var ft = TypeOf(From[i]);
            if (ft == "Worldspace") inWorld.Add(To[i]);
            else if (ft == "Cell" && IsPlaced(TypeOf(To[i]))) inside.Add((From[i], To[i]));
        }
        var interior = new HashSet<int>();   // interior cells that aren't developer content
        foreach (var id in Defined)
        {
            var t = TypeOf(id);
            if (t == "Worldspace")
                Roots.Add((id, Rules.IsDevName(EditorIdOf(id)) ? Rules.DevWorld : Rules.World));
            else if (t == "Cell" && !inWorld.Contains(id))
            {
                InteriorCells++;
                if (Rules.IsDevName(EditorIdOf(id))) { Roots.Add((id, Rules.DevWorld)); InteriorDevRoots++; }
                else interior.Add(id);
            }
        }
        // A pair may repeat when the DLC or a creation overrides the cell; the walk drops repeated links.
        foreach (var (cell, child) in inside)
            if (interior.Contains(cell)) Add(child, cell, LinkKind.In, "PlacedReference");
        foreach (var (cell, loc) in cellLocations.Distinct())
            if (interior.Contains(cell)) { Add(loc, cell, LinkKind.Owns, "Location"); InteriorLocationLinks++; }
        // Step 3b (2026-11-20): a ship's instance cell (BlueprintShips "REFR<ship>ID<ref>INST..." cells) is built for
        // one placed ship and names it as a linked reference; the cell itself has no other way in.
        foreach (var (cell, reference) in cellLinkedRefs.Distinct())
            if (interior.Contains(cell)) { Add(reference, cell, LinkKind.Owns, "PlacedReference"); InteriorLinkedRefLinks++; }
        Log.Write($"interior cells: {InteriorCells:N0}; dev-world roots {InteriorDevRoots:N0}; the other {interior.Count:N0} are no roots " +
                  $"and are reached only through links: {InCount:N0} \"in\" links from the placed references inside them, " +
                  $"{InteriorLocationLinks:N0} from their locations, {InteriorLinkedRefLinks:N0} from the placed ships their linked references name");
        Log.Write($"form lists that join another list (AddToList): {AddToListLinks:N0}; the target list leads to each (kind owns)");
    }

    public IEnumerable<(string Type, int Count)> CountByType() =>
        typeOf.Where(t => t != 255).GroupBy(t => t).Select(g => (typeNames[g.Key], g.Count())).OrderByDescending(x => x.Item2);
}
