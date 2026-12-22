# Changelog

## 0.3.3 (2026-12-22)

### What's new

Four wrong verdicts are fixed. Each was found on made-up plugins, in unusual cases: records that can't be read, an OR flag on the last of several recipe conditions, and records of official plugins that don't exist. It uses the same plugin reader as 0.3.2 (BuildKit 0.10.0, Mutagen 0.55.0). The first `scan --plugin` after the update scans the official files again, and saving that scan removes 0.3.2's saved scan. The saved scan is about 16 MB (was 15) and takes about half a second longer to load. The official files' verdicts don't change.

### Example

A made-up plugin adds a topic to a quest that has a link that can't be read, and holds no record of the quest itself. 0.3.2 then calls the quest unused. 0.3.3 keeps it CannotCheck.

### Fixes

Each of these is in 0.3.2. Versions older than 0.3.2 weren't tested.

- **A later plugin with only topics or scenes.** A plugin that adds topics or scenes to a quest, and holds no quest record, no longer clears the CannotCheck mark of a quest that can't be checked.
- **One bad link inside a quest or cell.** A quest, topic, cell or worldspace keeps its own links when a record stored inside it has a link that can't be read, so what a running quest or a reached cell uses is no longer called unused because of it. The inner record is still counted as unreadable.
- **The OR flag on a recipe's last condition.** A ship builder recipe with that flag on its last condition counts as gated by its ship technician. 0.3.2 did this only when the recipe had one condition.
- **Official records that don't exist, with the saved scan.** A mod's record that belongs to an official record that doesn't exist (such as a form list that joins a missing official list) is no longer called reached. A mod's own record under an official plugin's FormKey is no longer a starting point just for that. If a used official record names the missing record, what belongs to it still counts as reached, as with `--no-cache`. One rare case still differs: when used official records only check the missing record in a condition, a weapon, item or other content that a mod adds under its FormKey is Reached with the saved scan and Maybe with `--no-cache`, which is right.

## 0.3.2 (2026-12-22)

### What's new

One record that the plugin reader can't read no longer ends the whole scan. The scan goes on, that record is CannotCheck unless the game reaches it, and the screen and the report say how many records couldn't be read. An unreadable interior cell, worldspace or quest, or an unreadable record stored inside one of them, still stops the run. Saving a scan now also removes the earlier saved scans of the same Data folder, so game updates no longer leave a file of about 15 MB each. It reads plugins through BuildKit 0.10.0 (was 0.9.1), with the same Mutagen, 0.55.0. The first `scan --plugin` after the update scans the official files again, and saving that scan removes 0.3.1's saved scan. The official files' verdicts don't change.

### Example

A made-up mod with two records that can't be read. 0.3.1 stops on the first with exit code 2 and checks nothing. 0.3.2 finishes, and prints:

    note: 2 records couldn't be read, in whole or in part; one the game doesn't reach is CannotCheck. A record that only they use can look unused, so check such a record in the Creation Kit or xEdit before you call it cut. --log <file> lists each record that couldn't be read.

### Fixes

Each of these is in 0.3.1. Versions older than 0.3.1 weren't tested.

- **Unreadable records.** One record that can't be read no longer ends the scan. When one still stops the run, the message names the plugin and the record (for a cell of a worldspace, only the plugin). The reports and the RESULT line say the reader couldn't read a CannotCheck record "or its links", not only its links.
- **Form lists with the saved scan.** A mod's form list that only an unreached official form list owns is Orphaned, as with `--no-cache`, not Unreferenced.
- **A later version of an unreadable record.** When a later plugin replaces the record with a whole version that can be read, that version decides.
- **A lone OR condition.** A ship builder recipe whose only condition has the OR flag counts as gated by its ship technician.
- **Old saved scans.** Saving a scan removes the earlier saved scans of the same Data folder and what interrupted saves left (`.tmp` files over an hour old). A saved scan now belongs to one Data folder, so a moved or copied game folder is scanned once more.
- **"Couldn't save" after a good save.** The log no longer says this when only the search for old saved scans failed.
- **Log counts.** Ship technician recipes are no longer also counted under `recipe` in the log, and each count is logged once, the same as on the screen.
- **Invisible characters.** The console also escapes the variation selectors U+E0100 to U+E01EF.
- **The 0.3.1 claim about the saved scan.** 0.3.1 said the saved scan gives a mod's ship builder recipes the same verdicts as `--no-cache`. That isn't so for a mod that brings back unused official content: a recipe and what it makes can stay Maybe, and a record can be a false Orphaned. This isn't fixed; `--no-cache` gives the right answer, and Known limits says so.

## 0.3.1 (2026-12-22)

### What's new

`scan --plugin` with the saved scan now applies the `ship-technician` rule to a mod's own ship builder recipes, so it gives them the same verdicts as `--no-cache` does, without reading the official files each time (not for a mod that brings back unused official content; see 0.3.2). A good plugin with a very large list in its header (over 65,535 bytes, which the file stores behind an XXXX size marker) is now read; 0.3.0 could call such a plugin damaged, depending on the list's contents (it now reads plugins through BuildKit 0.9.1). The first `scan --plugin` after the update scans the official files again, because the saved scan now keeps more about them. In a plain `scan`, the "recipe" starting-point count in the console and report.json is lower by the number of ship technician recipes, which are now counted once; no verdict changes because of that.

### Example

A made-up mod with seven ship builder recipes, checked against the saved scan. On 0.3.0:

    RESULT: SctMod.esm adds 18 records, and the game reaches all of them. 14 are reached only through a recipe, research project or condition check, so they're marked Maybe. None is reached only from test cells.

On 0.3.1, the same as with `--no-cache`:

    RESULT: SctMod.esm adds 18 records, and the game reaches all of them. 6 are reached only through a recipe, research project or condition check, so they're marked Maybe. None is reached only from test cells.

### Fixes

- **Ship technician recipes with the saved scan.** The saved scan keeps what the rule needs from the official files.
- **Large header lists.** A plugin whose header uses the XXXX size marker is read, not refused.
- **Recipes counted once.** A recipe the `ship-technician` rule counts is no longer also counted under `recipe`.
- **Unreadable official records.** With the saved scan, the official records that couldn't be read are kept and written to the log one by one.
- **Invisible characters.** The console also escapes invisible characters outside the Basic Multilingual Plane (tag characters).
- **Old saved scans.** Saving a scan deletes the saved scans in the same folder that this version can't use.
- **Usage text.** It names `--no-cache`.
- **Docs.** README and AGENTS.md drop the limits fixed here, and no longer say the old `SFCUTCHECK_CACHE_DIR` name works only up to 0.2.0. AGENTS.md says building from source needs the .NET 10 SDK or a newer one.

## 0.3.0 (2026-12-17)

### What's new

sf-cut-check now runs on .NET 10, and the release zip holds one stand-alone exe with .NET 10 inside it, so you still install nothing. It reads plugins with Mutagen 0.55.0 (through BuildKit 0.8.0), which reads script properties that Mutagen 0.54.4 left out (on activators and some quests, for example a ship vendor's list of ships) and the 7 official records 0.54.4 couldn't read. Those links are real, so on the official files 1,928 reported records that 0.2.3 called Orphaned, Unreferenced, Maybe or DevOnly are now Reached (the report lists 21,388 records instead of 23,316), and about 169,000 placed references inside ship interiors are now reached too. The first run after the update scans the official files again, because the saved scan now remembers which Mutagen made it. Building from source needs the .NET 10 SDK. `scan --types ,` and `find --types ,` (no names at all) now stop with exit code 2 and a message, instead of scanning nothing and printing "nothing to report". `scan --plugin` now counts every record that could not be checked, and exits 3 when there is no dead record but some records were unchecked. A damaged plugin's error says whether the damaged file is the plugin you named or one of its masters. The build and test workflow runs on .NET 10, with its actions pinned by commit.

### Example

    > sf-cut-check scan --plugins ExampleMod.esm --types ,
    --types needs at least one record type name, such as Weapon, Armor or Quest, separated by commas.

On 0.2.3 the same command printed "nothing to report".

### Fixes

- **Empty `--types`.** A list with no names (`--types ,` or `--types ""`) is refused with exit 2 and a message. The refusal is also written to the `--log` file, as is the unknown-name refusal.
- **CannotCheck count.** The `RESULT:` line and exit code 3 of `scan --plugin` count every CannotCheck record.
- **Damaged plugin wording.** The error names whether the plugin or one of its masters is damaged.
- **Saved scan from an older version.** The saved scan's key now holds the Mutagen version, so `scan --plugin` after the update doesn't reuse a scan 0.2.3 saved, which lacked the new script-property links and could call a mod's record Orphaned when it isn't.
- **Results docs.** The README example, MUTAGEN-GAPS.md and two RESULTS.md examples show the 0.3.0 results; a Known limits line says story manager nodes count whatever their conditions.
- **Docs.** README and AGENTS.md name the .NET 10 runtime and SDK, with no "or newer" claim, and the Known limits list the console-escaping and long-path `--log` edges.

## 0.2.3 (2026-12-10)

### What's new

`scan --types` and `find --types` now say so when a name is not a record type. `scan --types Bogus` used to print "nothing to report", which reads like a clean result. It now stops with exit code 2 and a message that names the unknown type. `scan --plugin` now exits with 3, not 0, when it found no dead record but some records could not be checked, because that result is not a clean "nothing cut". Messages with a count say "1 record" and "1 more type", not "1 records".

### Example

    > sf-cut-check scan --plugins Starfield.esm --types Weapon,Bogus
    unknown record type for --types: Bogus. Use record type names such as Weapon, Armor or Quest, separated by commas (the Type column of report.csv shows the names).

### Fixes

- **Unknown `--types` name.** Refused with exit 2 and a message, instead of an empty report.
- **Exit code 3.** `scan --plugin` with no dead record but some CannotCheck records exits 3 (it used to exit 0).
- **Plurals.** "1 record" in the read progress, the log and the list of more types.
- **Docs.** AGENTS.md says 256 tests pass.
## 0.2.2 (2026-12-10)

### What's new

The `RESULT:` line of `scan --plugin` reads correctly in more cases. With one dead record it says "nothing in the game reaches 1 of them. The reports list it as Orphaned or Unreferenced". A plugin that only changes records other plugins add now says it adds no records of its own, so there is nothing to check, instead of "adds 0 records, and the game reaches all of them". When some records could not be checked, the line says how many and that the reports list them as CannotCheck. The header of a `find` with no hits no longer ends in "records; ". `--log` now refuses a name that points at a plugin, an archive, a program, a folder or a stream, and a damaged plugin is named in its error message. The console shows format and line-separator characters in names as `\uXXXX` escapes instead of passing them to your terminal, and `--masters-dir` accepts a path with a trailing separator. The repository now has a build and test workflow, and the release zip is made by it. The README's "Limits" section is now "Known limits" and lists the gaps found in the 2026-11 review.

### Example

`scan --plugin` on a made-up plugin `ExampleMod.esm` that adds 12 records, one of which nothing reaches:

    > sf-cut-check scan --plugin ExampleMod.esm
    ...
    RESULT: ExampleMod.esm adds 12 records, and nothing in the game reaches 1 of them. The reports list it as Orphaned or Unreferenced.

On 0.2.1 the same line said "1 of them. The reports list them as Orphaned or Unreferenced."

### Fixes

- **`scan --plugin` RESULT line.** One dead record gets singular wording; a plugin with only overrides says it adds no records of its own; records that could not be checked are counted and named as CannotCheck.
- **`find` with no hits.** The header no longer ends in "records; ".
- **`--log` names.** A plugin, archive, program, folder, stream or link name is refused with a message that says why, instead of being written over.
- **Terminal text.** Format (Cf) and line-separator (Zl, Zp) characters in plugin, record and file names are shown as `\uXXXX`, so a name can't change what your terminal shows.
- **`--masters-dir`.** A trailing separator is stripped.
- **Damaged plugins and the saved scan.** A skipped plugin is reported as "not found or damaged" (it used to say only "not found"). If an official file can't be read, the official scan stops with exit 2 and nothing is saved, so a later `--plugin` run never reuses an incomplete scan.
- **Docs.** README and AGENTS.md add a Known limits line for a mod that revives unused official content (check it with `--no-cache`) and for the gaps the reviews left open.

## 0.2.1 (2026-11-27)

### What's new

The `RESULT:` line of `scan --plugin` now tells you which records it counted. Until now, a plugin whose only dead records were structure records (placed references, cells, keywords) got "the game reaches all of them", because the run leaves structure records out of its report unless you add `--all-types`. The line now names how many dead records the run left out, and the exit code still follows the records the run reports. Also, `find --word` now matches a run of whole words (so `--word SamCoe` finds `COM_Sam_Coe_Neon01`), and an option given without its value (for example `--types` at the end of the command, or `--types` followed by another option) stops with a usage message and exit code 2 instead of an error trace.

### Example

`scan --plugin` on a real Creation (`SFBGS047.esm`, official Steam files, November 2026) ends with this line; the plugin-reading lines that come first are left out:

    > sf-cut-check scan --plugin SFBGS047.esm
    ...
    RESULT: SFBGS047.esm adds 40 records, and nothing in the game reaches 4 of them. The reports list them as Orphaned or Unreferenced.

When the run has left dead structure records out, the same line ends with one more sentence, for example: "The run leaves out 3 structure records that nothing in the game reaches (placed references, cells, keywords and the like). Add --all-types to check them."

### Fixes

- **`scan --plugin` RESULT line.** It named only the records the run reports. It now also names the dead records left out by type (structure records, or types outside `--types`), and says "all of its content records" instead of "all of them" when some were left out. README and AGENTS.md say what the exit code counts.
- **`find --word`.** It compared the whole search text with each single word of the EditorID, so a text that spans two words, such as `SamCoe` for `COM_Sam_Coe_Neon01`, never matched, and digits were dropped. It now matches a run of consecutive whole words, ignores capital letters (`samcoe` finds it too), and treats a run of digits as a word of its own, so `--word Neon02` doesn't find `COM_Sam_Coe_Neon01`.
- **A missing option value.** `sf-cut-check scan --types`, or `--types` followed by another option such as `--all-types`, stops with the usage text and exit code 2.

## 0.2.0 (2026-11-21)

### What's new

Ship builder recipes that a ship technician offers now count as used. A recipe whose only conditions are a technician's `VendorSM_` vendor keyword (and maybe the player's level) is Reached when a technician the game reaches carries that keyword, so about 109,000 ship parts and their pieces move from Maybe to Reached. The saved scan of the official files now also keeps the records Mutagen couldn't read, so `scan --plugin` marks them CannotCheck exactly as a full scan does. The `sfcutcheck.cmd` alias from 0.1.9 is gone.

### Example

`why` shows the technician who offers a ship recipe (the plugin-reading lines that come first are left out):

    > sf-cut-check why co_SMC_Shields_Dogstar_104D_Guardian_lvl76
    ConstructibleObject 00455A:Starfield.esm co_SMC_Shields_Dogstar_104D_Guardian_lvl76
    verdict: Reached
    verdict rule ship-technician: a ship builder recipe a reached ship technician offers (its only conditions are a VendorSM_ keyword the technician carries, and maybe the player's level)
    reached from root rule start-game-quest (a quest that starts when the game starts):
        Quest 0EE9FD:Starfield.esm CF_Unique
          -links-> Npc 01539E:Starfield.esm CF_JasmineDurand
            -offers-> ConstructibleObject 00455A:Starfield.esm co_SMC_Shields_Dogstar_104D_Guardian_lvl76
    linked from 0 record(s):
    links to 6 record(s):
        checks   Keyword 1453B0:Starfield.esm VendorSM_BasicParts_Dogstar_Shields  [Reached]
        links    Keyword 29C476:Starfield.esm Category_ShipMod_Shields  [Reached]
        links    Keyword 29C480:Starfield.esm WorkbenchShipBuildingKeyword  [Reached]
        checks   000014:Starfield.esm  [no plugin read defines it]
        links    Perk 2C59DC:Starfield.esm Skill_StarshipDesign  [Reached]
        links    FormList 004555:Starfield.esm SMCSet_Shields_Dogstar_104D_Guardian_lvl76  [Reached]

### Accuracy

The results change. On the official Steam files (November 2026), 0.2.0 finds Reached 6,970,818, Maybe 22,473, DevOnly 126,675, Orphaned 488,432 and Unreferenced 51,209, with 23,316 reported records. 0.1.9 found Reached 6,861,715 and Maybe 131,576 (the other verdicts are the same), with 25,020 reported.

- **A new root rule, `ship-technician`, is added.** A ship builder recipe (workbench `WorkbenchShipBuildingKeyword`) counts as Reached when every condition is either "has keyword `VendorSM_...`" (one keyword) or "the player's level is at least N", and an NPC the game reaches carries that keyword on its own record. `why` shows the technician as `-offers->`. On the official files, 602 of the 604 recipes of that shape are Reached; the other 2 (vehicle recipes in SFBGS004.esm) name a keyword no NPC carries and stay Maybe. Every one of the 109,103 changed records went from Maybe to Reached.
- Ship recipes with other conditions (a quest stage, a perk) stay Maybe, as before.
- The about 20 cells the engine loads by name or keyword still show as not used. No starting point was added for them, because neither the plugin data, the game exe nor the official scripts name any of them (RESULTS.md lists them).
- With the saved scan, `scan --plugin` still treats a mod's own ship builder recipes as Maybe, whatever keyword gates them and even when the mod adds its own technician, because the saved scan doesn't keep the official EditorIDs the rule needs (the ship builder workbench keyword is one of them). Add `--no-cache` to read the official files with the mod; the rule then applies.
- The first run after the update scans the official files again, because the rules and the saved scan's layout changed.

### Rename

- The `sfcutcheck.cmd` alias that 0.1.9 shipped is gone: run `sf-cut-check.exe`. The old `SFCUTCHECK_CACHE_DIR` environment variable still works in 0.2.0, which is the last release that reads it; use `SF_CUT_CHECK_CACHE_DIR`.

### Fixes

- The saved scan of the official files now lists the official records whose links or cell fields Mutagen couldn't read, so a `scan --plugin` run gives them CannotCheck, the same verdict as a full scan. Before, they took the tier saved for them. The saved file has a format version in its name, so a 0.1.9 file is never misread: it's simply rebuilt. A line the reader doesn't know also makes it scan again.
- README "Limits" now says how a relative `SF_CUT_CHECK_CACHE_DIR` is used (as given, from the current folder).
- AGENTS.md gives the saved scan's real size (about 700,000 lines, about 22 MB).

## 0.1.9 (2026-11-20)

### What's new

The tool has a new name, **sf-cut-check** (`sf-cut-check.exe`, repo `github.com/taosecurity/sf-cut-check`), and its results are more accurate. Interior cells now count as used only when something leads to them, form lists that the DLCs add to base-game lists now count with those lists, and `why` and `find` show each record's in-game name, in any of the game's languages with the new `--language` option.

### Example

`why` now prints the in-game name and the reason (the plugin-reading lines that come first are left out):

    > sf-cut-check why Ammo_Supernova
    Ammunition 091157:Starfield.esm Ammo_Supernova
    name: Supernova Ammo
    verdict: Orphaned
    reason: only records the game never reaches link to it
    linked from 3 record(s):
        links    Weapon 0307FE:Starfield.esm SWC_StarbornWeapon_Supernova02_lvl30  [Unreferenced]
        links    Weapon 0307FF:Starfield.esm SWC_StarbornWeapon_Supernova03_lvl56  [Unreferenced]
        links    Weapon 091151:Starfield.esm SWC_StarbornWeapon_Supernova01_lvl16  [Unreferenced]
    links to 3 record(s):
        links    Keyword 0F4AE8:Starfield.esm ObjectTypeAmmo  [Reached]
        links    Transform 03D201:Starfield.esm Inv_DefaultTransform_Z015  [Reached]
        links    Projectile 091155:Starfield.esm Projectile_Supernova  [Orphaned]

### Rename

- The command is `sf-cut-check`. For this release only, the zip also holds `sfcutcheck.cmd`, which runs `sf-cut-check.exe` with the same arguments and prints one line on stderr saying the name changed.
- The saved scan of the official files moved to `%LOCALAPPDATA%\sf-cut-check` (the old `%LOCALAPPDATA%\sfcutcheck` folder can be deleted). Its environment variable is `SF_CUT_CHECK_CACHE_DIR`; the old `SFCUTCHECK_CACHE_DIR` still works. The first run after the update scans the official files again, because the rules changed.
- report.json's `tool` field and the report page's byline say `sf-cut-check`.

### Accuracy

The results change. On the official Steam files (November 2026), 0.1.9 finds Reached 6,861,715, Maybe 131,576, DevOnly 126,675, Orphaned 488,432 and Unreferenced 51,209, with 25,020 reported records. 0.1.8 found 7,478,997, 7,357, 116,915, 5,167 and 51,171, with 23,857 reported.

- **Interior cells are no longer starting points by themselves.** One counts as used only when something leads to it: a door whose destination is inside it, a quest alias or location that names a reference inside it, its own location, a pack-in, a script property, or (for a ship's own cells) the placed ship they belong to. About 3,000 of the game's 16,707 interiors are no longer reached (cells are listed with `--all-types`), most of them pack-in storage cells. Interior test cells stay DevOnly.
- A cell the engine or a quest picks only by keyword, with no link in the data, shows as not used.
- For a cell, links from the records it holds itself (its navmeshes) no longer count, so a cell nothing outside leads to is Unreferenced.
- **Form lists with AddToList** (the DLCs use them to add ship modules, photo mode poses, help pages and outpost furniture to base-game lists) now count as used when the list they add to does. About 58,900 records, mostly ship habitat pack-ins from SFBGS006.esm, move from Orphaned to Maybe.
- A record reached through a record that is only checked in a condition now reads "via checked-only: <checked record>, checked by <checker>". Before, 28 rows on the official files named the wrong checker.
- Ship builder recipes stay Maybe: almost all of them depend on the ship technician's vendor keyword, the player's level or a quest, which the tool can't confirm from the files.

### New and changed output

- **`--language <code>`** picks the language of the in-game names in the reports, `why` and `find` (`en` by default; `de`, `es`, `fr`, `it`, `ja`, `pl`, `ptbr`, `zhhans`, or Mutagen's names such as `German`). An unknown code, or one with no string files, stops with exit code 2 and lists the languages found. report.json has a `language` field, and the report page's "What was checked" names the language. Verdicts never change with it.
- `why` prints a `name:` line (the in-game name) and a `reason:` line (the same text as the reports' reason). For a cell it lists the outside links into the references inside it first, under "links into the N record(s) inside it from outside". The step from a placed reference to its cell shows as the new link kind `in`, and the step from a list to a form list that adds to it as `owns`.
- `find` shows each record's in-game name in quotes after its EditorID, and the reason at the end of Maybe and DevOnly rows.
- `why` counts "linked from" the same way as the reports and the verdict: for a cell, the records inside it are counted separately ("plus N inside it").
- RESULTS.md lists the known engine-picked cells that show as not used.

### Fixes from the release review

- A cell whose location or linked references Mutagen can't read no longer stops the whole scan; it comes out CannotCheck, and the first few are logged.
- `--language`: names in a plugin that isn't localized aren't counted as "kept in English"; string files are found without regard to case (Linux, Proton); the Localization archive is listed first, and the other archives are opened only while the chosen language hasn't been found.
- When the old `%LOCALAPPDATA%\sfcutcheck` folder is still there, a scan that saves its result says it can be deleted.

### Download

Download `sf-cut-check-0.1.9-win-x64.zip` and its `.sha256` file below, right-click the zip, choose **Extract All...**, and run `sf-cut-check.exe` from a Command Prompt in that folder. The [README](https://github.com/taosecurity/sf-cut-check#install) has the steps.

## 0.1.8 (2026-11-16)

This is a speed release. The results are the same as 0.1.7: on the official files both index 7,659,607 records and
37,222,256 links and write identical reports.

- A full scan reads each placed reference once less. A record that holds others (a worldspace, a cell, a quest)
  is now compared only with the records directly inside it, and what was read there is reused when the scan
  reaches those records (code review finding 10). The first scan of the official files went from 137 s to 127 s,
  and its peak memory from 3.46 GB to 3.11 GB, on the author's PC.
- The release's `.sha256` file has a plain line ending, so `sha256sum -c` works on Linux.

## 0.1.7 (2026-11-16)

This is a security and attribution release.

- A plugin whose master list holds a path instead of a file name (a network path such as `\\server\share\x.esm`,
  a drive or `..`) is refused with a clear message. Before this, checking such a crafted mod could make Windows
  contact another computer and send the user's login hash. It is built on BuildKit 0.3.1, which has the same check.
- Text from plugins (EditorIDs, names) is printed with control characters shown as `\xNN`, so a mod can't hide
  terminal escape codes in it.
- The tool says who made it: one line on stderr at the start of each run, `--version` with credits, a byline and
  credits on the report page, and the author in report.json and the exe's file properties.

## 0.1.6 (2026-11-11)

This is the first version.

- `scan` reads the official plugins, walks from the game's starting points (start-game quests, the story manager,
  worlds and cells, default objects, game settings, Gameplay Options groups, stars and planets, the player) and
  reports what nothing reaches: Maybe, DevOnly, Orphaned, Unreferenced and CannotCheck, each with its reason.
- `scan --plugin <file>` reports the records a mod adds that nothing reaches (exit 1 if any). The official files are
  scanned once and the result saved, so later checks take seconds until the game files change (`--no-cache` to
  scan again).
- Every report says what was checked: the target, the game folder, whether the official files were read or came
  from the saved scan, the plugins read, what's shown, the result, and the version and date.
- RESULTS.md and a panel at the top of the report explain each verdict in plain words, with a real example, what
  it means for players and how to use cut content in a mod.
- Attribution appears as a byline at the start of each run (stderr) and in `--version`, a byline and credits footer on the
  report page, `author`, `license` and `url` in report.json, and the author and copyright in the exe's file properties.
- `why` prints the path from a starting point to a record, or what links to it.
- `find` lists records by EditorID text with their verdicts.
- Reports come as CSV, JSON and a self-contained HTML page with filters. In-game names come from the string tables.
- Links found only in conditions are "checks": a check on content (a quest, item, NPC, spell...) gives Maybe, a check
  on logic data (a condition record, global, form list...) reaches it.
- `--verbose` and `--log <file>` give a troubleshooting log; errors name the file and the fix.
- `--masters-dir` reads masters outside the Data folder (Mod Organizer 2). Game Pass's usual Data folder is found when
  Steam's isn't there.
