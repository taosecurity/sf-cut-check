# What the plugin reader can't read, or doesn't tell us

sf-cut-check reads plugins with Mutagen.Bethesda.Starfield 0.55.0 (https://github.com/Mutagen-Modding/Mutagen). This
page lists what that leaves out on the official files (18 plugins from the Steam version, checked 2026-12-17 with
sf-cut-check 0.3.0), and what could be improved. It names FormIDs and EditorIDs only, never record contents.

Run `sf-cut-check spike` to see the same lists on your copy of the game.

## 1. Records whose links can't be read (none)

Mutagen 0.55.0 reads the links of every official record: `spike` reports 0 failures. Mutagen 0.54.4 (sf-cut-check
0.2.3 and older) threw on 7 records in Starfield.esm: Cell 000025 and the navmeshes 110AD3, 14FC69, 17FEC6, 1BA29E,
1BA29F and 2F01CA. All 7 were inside reached cells, so none showed as CannotCheck.

If a record's links ever fail again (a game update, or a mod), sf-cut-check keeps the records inside it linked, and
the report shows the record as CannotCheck; it never calls it cut.

A mod can hold a record Mutagen can't read at all. Since 0.3.2 the scan goes on past such a record too. The
exceptions are in the README's Known limits: a quest or worldspace read this way doesn't list what it holds, and an
interior cell, or a record stored inside a cell, worldspace or quest, still stops the run.

## 2. Links to records no plugin defines (207, plus 11,123 expected)

- **11,123 expected:** these links go to FormIDs below 0x800 in Starfield.esm, the engine's own hard-coded forms
  (PlayerRef 000014, built-in actor values and keywords). No plugin defines them, so they're expected.
- **207 go elsewhere:**
  - 160 come from one Terran Armada cell, `SFTERAssaultShip001DestroyedCreatedExterior` (0AB27A:SFBGS050.esm), and
    point at SFBGS050 IDs that don't exist.
  - 27 come from quests (for example UC08 and SE_TradeShip_LIST).
  - 17 come from SFBGS00D navmeshes.
  - The rest are single links: GenericBaseForm MQ_PlayerStarbornShip, SurfacePattern PatternVecteraMineVideoWorld,
    and Planet AlgorabIIPlanetData pointing into SFBGS050.
- **Likely cause:** leftovers in Bethesda's data (records deleted but still linked). A plugin reader mistaking a
  field for a FormID is possible but not shown.
- **To improve:** read the Terran Armada cell's raw subrecords and check whether those 160 values are really FormID
  fields. If they aren't, it's a field definition to report to Mutagen.

## 3. What the link list doesn't tell us

`EnumerateFormLinks()` gives the linked FormKey only, not the field it came from.

1. **Conditions:** handled. sf-cut-check finds each record's conditions by reflection (`src/Conditions.cs`), and links
   found only in conditions become "checks". A check on content (a quest, item, NPC, spell...) gives Maybe. A check
   on logic data (a condition record, global, form list...) reaches it, because the game reads that data to run the
   check.
2. **Owner fields point up:** handled by hand. A scene names its quest, and a story manager node names its parent;
   `Rules.OwnersOf` adds the reverse link for 13 such fields. A field that's missing from that list makes a whole
   subtree look unreached. For example, the location parent field was missing at first, and 3,340 locations came out
   unreferenced until it was added.
3. **Script code isn't read.** Links made only inside Papyrus (`Game.GetFormFromFile`, forms found at run time) are
   invisible. Script properties are seen. A later version could scan compiled scripts for FormID constants.

## 4. Fields the plugin reader doesn't read

Mutagen 0.55.0 reads script properties that 0.54.4 left out (on activators and some quests, for example a ship
vendor's list of ships). Those links are real: the game's scripts use the forms their properties name. So on the
official files 171,406 records change verdict from 0.2.3 to 0.3.0, almost all to Reached. 169,466 are structure
records such as placed references, 169,360 of them inside the ship interior cells of BlueprintShips-Starfield.esm,
which the ship vendor lists now reach. 1,928 are reported records that are now Reached (most were Orphaned or
Unreferenced), and 12 test records move from Unreferenced to Orphaned. The saved scan is rebuilt after the update,
because its key holds the Mutagen version.

Mutagen is known to lose some Starfield fields when writing plugins. sf-cut-check only reads, so the question is
whether a field it skips holds a link. Check again if a known cut or reachable item comes out wrong.
