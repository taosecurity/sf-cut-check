# sf-cut-check: instructions for AI assistants

These steps are for an AI assistant (or anyone) helping a Starfield player or mod author use sf-cut-check. Every
command here was run once on sf-cut-check 0.3.3 before release. The [README](README.md) has the full description.

## 1. What it is for

sf-cut-check reads Starfield's plugins and reports records the game can never use: cut content in the official files,
or records a mod adds that nothing uses. It starts from the places the game begins using content (quests that start
with the game, the story manager, worlds and cells, default objects, Gameplay Options groups, planets, the player),
follows every link, and lists what it can't reach, each with a verdict and a reason.

Use it:
- when someone asks what was cut from Starfield, or whether a record is used;
- when a mod author wants to find unused records in their own plugin (`scan --plugin`);
- to explain why one record is or isn't used (`why`).

Don't use it:
- to check a plugin for errors (use a plugin checker such as sf-mod-check or xEdit's Check for Errors);
- to find conflicts between mods;
- to fix or clean a plugin (it never changes files);
- for games other than Starfield.

## 2. Prerequisites

1. Windows 10 or 11 (x64) for the stand-alone exe; nothing else is needed, because the exe has .NET 10 inside it. Or, to build from
   source on Windows or Linux, the .NET 10 SDK or a newer one (`dotnet --list-sdks` shows a line starting `10.` or higher).
2. Starfield installed, so its `Data` folder (the one holding `Starfield.esm`) can be read. sf-cut-check only reads it.
3. About 3 GB of free memory. A run takes 2 to 3 minutes.

## 3. Install

Pick one. Files come from https://github.com/taosecurity/sf-cut-check/releases (version 0.3.3 shown here).

1. **Stand-alone exe (Windows):** download `sf-cut-check-0.3.3-win-x64.zip` and its `.sha256` file, check the checksum,
   and unzip it:

       certutil -hashfile sf-cut-check-0.3.3-win-x64.zip SHA256
       mkdir C:\Tools\sf-cut-check
       tar -xf sf-cut-check-0.3.3-win-x64.zip -C C:\Tools\sf-cut-check

   Compare the printed hash with the one in `sf-cut-check-0.3.3-win-x64.zip.sha256`. The program is then
   `C:\Tools\sf-cut-check\sf-cut-check.exe`.

   The tool was called `sfcutcheck` up to 0.1.8. The `sfcutcheck.cmd` alias that 0.1.9 shipped is gone in 0.2.0:
   always run `sf-cut-check.exe`.

   The exe isn't code-signed, so the first run may show Windows SmartScreen's "Windows protected your PC"
   (More info, then Run anyway). Tell the user that's expected for an unsigned download, and that the matching
   checksum is the check that matters. If the user prefers, build from source instead (option 2).

2. **From source (Windows or Linux):**

       git clone https://github.com/taosecurity/sf-cut-check
       cd sf-cut-check
       dotnet build src -c Release
       dotnet test tests/SfCutCheck.Tests

   The program is then `src/bin/Release/net10.0/sf-cut-check` (`sf-cut-check.exe` on Windows). The tests need no game
   files, and all of them pass.

## 4. Prove the install works

    sf-cut-check --version

Its first line is `sf-cut-check 0.3.3 by Richard Bejtlich - GPL-3.0 - https://github.com/taosecurity/sf-cut-check`
(two credit lines follow). Every other command prints that same first line on stderr. `--version` doesn't
read the game, so then run any real command (step 5.1, or a `why` from step 5.4) to prove it can find and read the
game files.

## 5. Common tasks

Below, `sf-cut-check` stands for the full path of the program, for example `C:\Tools\sf-cut-check\sf-cut-check.exe`. Add
`--data "<Data folder>"` to any command when the game isn't found by itself (step 6). The `C:\Temp\...` folders in
the examples are only examples: `--out` and `--log` take any folder the user can write to, and `--out` makes the
folder if it doesn't exist.

1. **List cut and unused content in the official files:**

       sf-cut-check scan --out C:\Temp\cutscan

   It writes `report.html` (open it in a browser), `report.csv` and `report.json` to `C:\Temp\cutscan`, and prints a
   summary by verdict and record type.

2. **Only some record types:**

       sf-cut-check scan --types "Weapon,Armor,Quest" --out C:\Temp\cutscan-items

   Quote the list in PowerShell. Type names are Mutagen's: Weapon, Armor, Quest, Npc, Book, MiscItem, DialogTopic,
   Scene, Spell, Perk, LeveledItem and so on. The summary table shows the names used.

3. **Find unused records in a mod (mod authors):**

       sf-cut-check scan --plugin MyMod.esm --out C:\Temp\mymod-cut

   Give a plugin name from the Data folder, or a full path to a plugin anywhere (a build folder). For Mod Organizer 2,
   give the full path and add `--masters-dir "<mod folder>"` for each folder that holds one of its masters. The last
   line starts `RESULT:`. Exit code 1 means some content records the mod adds (or the types chosen with `--types` or `--all-types`) are Orphaned or Unreferenced; 3 means none are, but some of the records the mod adds could not be checked (CannotCheck), including records of types the run leaves out; 0 means none, and no record the mod adds was unchecked. The RESULT line names any dead records the run left out by type (structure records by default, or the types outside `--types` when it's given).

   Tell the user that the official files are scanned too, because a mod's records are usually reached through
   Bethesda's records. The first run takes 2-3 minutes and saves that scan. Later runs for any mod take seconds while
   the official files are unchanged; a tool update can also cause a new scan (step 6). The console says "against the saved scan" when it's used. `--no-cache` scans the
   official files again.

4. **Explain one record or several:**

       sf-cut-check why CUT_Skill_Mindfulness 0DF320:Starfield.esm

   These are two different records: a skill given by its EditorID (CUT_Skill_Mindfulness, FormID 28AE15), and one of
   Sam Coe's companion chat quests given by its FormID (0DF320). Give EditorIDs, or FormIDs as `FormID:Plugin.esm`.
   A full load-order FormID as the console shows it works too when the plugin name is given: `0128AE15:Starfield.esm`
   for a full plugin, `FE001800:MyLight.esm` for a light one, `FD01ABCD:MyMedium.esm` for a medium one.

   For each record it prints a header line (type, FormID and EditorID), a `name:` line (only when the record has an
   in-game name), `verdict:`, and `reason:` (the same text as the reports' `reason`, only when the verdict isn't
   Reached). A reached record gets the path from a starting point instead: `reached from root rule ...`, preceded by
   `verdict rule ...` when a rule along the way (such as `ship-technician`) decided the verdict. Then come the records
   that link to it and the records it links to, each with its verdict in brackets, up to 20 of each. Each link line
   starts with its kind: `links`, `contains`, `owns`, or `checks` (the link is only in a condition).
   `[no plugin read defines it]` in place of a verdict means the linked FormID isn't defined in any plugin read (often
   a built-in engine form); it isn't an error. `why` reads all the plugins each time (about 2 minutes) and never uses
   or writes the saved scan, so give every record you need in one call.

5. **Search by EditorID:**

       sf-cut-check find Flamethrower Trident --max 40
       sf-cut-check find cut unused --word --types "Weapon,Ammunition"

   It lists matching records grouped by verdict, with counts and the in-game name in quotes. Maybe and DevOnly rows end with their reason in
   brackets, such as `(checked-only: checked by ...)`. `--word` matches whole words in the EditorID.

6. **Make a troubleshooting log:**

       sf-cut-check scan --out C:\Temp\cutscan --log C:\Temp\sf-cut-check.log

   `--verbose` prints the same lines in the terminal instead, each starting with `log:`.

7. **Read only some plugins** (for example a quick test on one official creation):

       sf-cut-check scan --plugins "Starfield.esm,SFBGS007.esm" --out C:\Temp\cut-sfbgs007

8. **In-game names in another language** (for `scan`, `why` and `find`):

       sf-cut-check find Supernova --language de

   Exit code 2 with the list of languages found means the code is unknown or the game has no string files for it.

## 6. Inputs

- **The Data folder:**
  - `--data`, or if it isn't given, Steam's usual folder
    `C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data`, then wherever Mutagen's install finder says the
    game is (other Steam libraries, the Xbox app), then Game Pass's usual `<drive>:\XboxGames\Starfield\Content\Data`
    on each drive. The `--log` file says which folder was used and why.
  - Vortex links mods into the real Data folder, so `--plugin MyMod.esm` works as is.
  - Mod Organizer 2 keeps mods in their own folders: see task 5.3.
- **The official plugins:** Starfield.esm, Constellation.esm, OldMars.esm, BlueprintShips-Starfield.esm,
  ShatteredSpace.esm, SFBGS*.esm, BlueprintShips-SFBGS*.esm and sfta##.esm, whichever are in the Data folder. Use
  `--plugins a.esm,b.esm` to read others instead.
- **Options:**
  - `--types`: limit the report to these record types. A name that is not a record type stops the run with exit code 2 (`unknown record type for --types: Bogus.`).
  - `--all-types`: also report structure records (placed references, navmeshes, keywords).
  - `--out <folder>`: where the reports go, `out\scan` under the current folder by default.
  - `--max N`: the most rows `find` lists for each text (shared between the verdicts; default 40).
  - `--word`: whole-word matching in `find` (a run of whole words, so `SamCoe` finds `COM_Sam_Coe_Neon01`).
  - `--skip Type,Type`: leave record types out of the index.
  - `--no-cache`: with `scan --plugin`, scan the official files again instead of using the saved scan.
  - `--language <code>`: the language of the in-game names (default `en`; also `de`, `es`, `fr`, `it`, `ja`, `pl`,
    `ptbr`, `zhhans`, the codes in the game's string file names, or Mutagen's names such as `German`). A plugin with
    no text in it keeps English names. It changes names only, never verdicts.
- **The saved scan of the official files:** `%LOCALAPPDATA%\sf-cut-check\official-<key>.txt` (or the folder in the
  `SF_CUT_CHECK_CACHE_DIR` environment variable; the old name `SFCUTCHECK_CACHE_DIR` still works for now, but the new name is preferred). Up to 0.1.8 it was
  in `%LOCALAPPDATA%\sfcutcheck`, which can be deleted. It holds about 520,000 lines (FormID and tier, plus the ship technicians and their keywords, and one packed line per plugin with the FormIDs that exist or that a reached record names; about 16 MB). It's safe to delete,
  and it's rebuilt when the official files' sizes or dates change, when the Data folder is another one (moved or
  copied), or when an sf-cut-check update brings a new Mutagen version (0.3.0 does) or changes what is saved or the
  rules (0.3.1, 0.3.2 and 0.3.3 do). Saving a scan deletes, in that folder, the saved scans that this version can't use, the
  earlier ones of the same Data folder, and `official-*.txt.tmp` files over an hour old (0.3.2).

## 7. Outputs

- **`report.html`**, **`report.csv`**, **`report.json`** in `--out`. One row per reported record:
  - `verdict`, `type`, `formkey` (`FormID:Plugin.esm`), `plugin`, `editorid`, `name` (in-game name, in the `--language` language, English by default);
  - `hint` (a Bethesda marker word in the EditorID, such as cut or zz);
  - `reason` (the rule that decides the verdict);
  - `linked_from` (how many records link to it) and `first_links_from` (up to 3 of them).
- **The verdicts:**
  - **Unreferenced:** nothing links to it.
  - **Orphaned:** only unreached records link to it.
  - **DevOnly:** only test or debug cells lead to it.
  - **Maybe:** reached only through a recipe, research project, engine-picked record or condition check.
  - **CannotCheck:** it or its links couldn't be read. Never treat this as cut.
- **Reached records** are counted in the summary but not listed.
- **Explaining results to the user:** [RESULTS.md](RESULTS.md) has each verdict in plain words with a real example,
  what it means for players, and the steps for using cut content in a mod. Quote from it, and check one record
  with `why` before telling the user it's cut.
- **The console** shows a summary: plugins read, root counts per rule, records by verdict, and the reported records
  by type and verdict, then the report paths. With `--plugin`, a `RESULT:` line comes last.
- **Exit codes:**
  - 0: done.
  - 1: `why` couldn't find a record, or `scan --plugin` found content records (or the chosen types) nothing reaches.
  - 3: `scan --plugin` found no dead record, but some of the records the plugin adds could not be checked (CannotCheck, records of types the run leaves out included), so the result is not a clean "nothing cut".
  - 2: couldn't run. The message on stderr says what stopped it: an interior cell, a worldspace or a quest it can't read, or a record it can't read inside one of them, an unknown option, a `--types` name that is not a record type, an option given without its value, no Starfield.esm in the Data
    folder, an `--out` or `--log` folder it can't write to, a plugin or master not found, or a `--language` code
    that's unknown or has no string files (the message lists the languages found).
- **The log:** only with `--log <file>` (written there, with times) or `--verbose` (stderr). It never changes stdout.

## 8. Limits

- **It never** changes, cleans or writes any plugin or game file, connects to the internet, or uploads anything.
- **Scripts aren't read.** A record only a script fetches by ID (`Game.GetFormFromFile`) looks unused. Script
  properties are read. Treat Orphaned or Unreferenced as "nothing in the plugins uses it", not proof that no script
  does.
- **Scenes and topics:** every one inside a running quest counts as used.
- **Interior cells** aren't starting points: one counts as used only when a door, quest alias, location, pack-in,
  ship (including the placed ship a ship's own cells belong to) or script property leads to it (the `in` link in
  `why`; for a cell, `why` also lists the outside links into the references inside it). Interior test cells stay
  DevOnly. A cell the engine or a quest picks by keyword, with no link in the data, shows as not used.
- **A mod that revives unused official content:** check it with `scan --plugin MyMod.esm --no-cache`. With the saved
  scan, a record in an unused official chain that the mod brings back can come out as a false Orphaned, and a ship
  builder recipe (and what it makes) as a false Maybe.
- **Unreadable records:** one is CannotCheck unless the game reaches it, a note on the screen and in the report counts
  them, and what only they use can look unused. `--log` lists them. An unreadable interior cell, worldspace or
  quest, or an unreadable record stored inside one of them, still stops the run (exit code 2); the message names the
  plugin and the record (for a cell of a worldspace, only the plugin).
- **Later versions:** a later whole version of an unreadable record decides. A later partial form doesn't, and neither
  does a later version of a cell whose location or linked references couldn't be read.
- **Content added under an official FormKey without a record:** with the saved scan, a weapon, item or other content
  that a mod adds there counts as reached, and so does what it uses, when a used official record only checks that
  FormKey in a condition. `--no-cache` gives the right answer, Maybe.
- **Known gaps:** a `--log` name that is a hard link of a plugin isn't recognized; `--log` given twice leaves
  the first file empty.
- **Long-path log names:** a `--log` path with the `\\?\` prefix is refused (its colon looks like a file stream).
- **Overrides:** links from every version of a record count.
- **The reports** list FormIDs, EditorIDs and names from Bethesda's plugins. They're made from the user's own copy
  of the game; suggest the user doesn't post the whole files publicly.
- **Mutagen.Bethesda.Starfield 0.55.0** reads every official record's links; a few links point at records no plugin
  defines. It reads script properties that 0.2.3's Mutagen 0.54.4 left out, so 0.3.0 calls about 171,000 more official
  records Reached (1,928 of them reported records, the rest mostly placed references inside ship interiors); see [MUTAGEN-GAPS.md](MUTAGEN-GAPS.md).
- **Story manager nodes count whatever their conditions.** A quest under a story manager branch the game never runs
  (a disabled debug branch) is Reached, and so is what it links to.
- **Diagnostics:** `sf-cut-check spike` prints the index size, the time, the memory, and the records it couldn't read.
- **Starfield only.**
