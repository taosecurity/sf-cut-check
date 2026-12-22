# Privacy

sf-cut-check runs on your own computer. It collects no data and sends nothing anywhere.

## What it does not do

- It makes no network connections.
- It has no telemetry, analytics, crash reporting or update checks.
- It never changes a plugin or any game file.

## What it reads

- The official plugins in the game's Data folder (Starfield.esm, the DLC and Bethesda's creations), from `--data`,
  Steam's usual folder, or Game Pass's usual folder.
- With `--plugin`, that plugin and its masters (from the plugin's own folder, any `--masters-dir` folders, and the
  Data folder).
- The game's string tables, to show in-game names in the reports.

## What it writes

- The reports `report.csv`, `report.json` and `report.html`, in the folder you give `--out` (`out\scan` under the
  current folder by default).
- With `--log <file>`, a troubleshooting log at that path. It holds the Data folder path, plugin names, sizes and
  dates, and counts. No personal data beyond the folder paths on your computer.

- The saved scan of the official files, `%LOCALAPPDATA%\sf-cut-check\official-<key>.txt` (about 16 MB): a list of
  official record IDs (which ones exist or are named by a reached record) and how far the scan reached them, the records it couldn't read, the ship technicians and their
  keywords, the official plugins' names, when and by which version it was made, and a hash of the Data folder (never
  its path), so `scan --plugin` can skip re-reading the game. It's made by a plain `scan` or the first
  `scan --plugin`.
- When it saves one, it deletes these files in the same folder: saved scans this version can't use, earlier saved
  scans of the same Data folder, and its own temporary files (`official-<key>.txt.tmp`) over an hour old. It deletes
  only files with its own name and first line, or a temporary file with its own name that is empty or ends inside
  that first line.

Nothing else is written. Delete the report folder, the log file and the `%LOCALAPPDATA%\sf-cut-check` folder to remove
everything sf-cut-check made (versions up to 0.1.8, called sfcutcheck, used `%LOCALAPPDATA%\sfcutcheck`).
