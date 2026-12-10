"""Build the release zip: the stand-alone exe plus the public docs, and a .sha256 file next to it.
   python -I tools\\make_release.py
Run `dotnet publish src -c Release -r win-x64 -p:SfCutCheckStandalone=true -o out\\exe` first.
Output: out\\release\\sf-cut-check-<version>-win-x64.zip and .zip.sha256 (git-ignored)."""
import hashlib
import pathlib
import re
import sys
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
DOCS = ["README.md", "AGENTS.md", "RESULTS.md", "CHANGELOG.md", "LICENSE", "NOTICE", "PRIVACY.md", "MUTAGEN-GAPS.md"]


def main() -> int:
    version = re.search(r'const string Version = "([^"]+)"', (ROOT / "src" / "Program.cs").read_text(encoding="utf-8")).group(1)
    exe = ROOT / "out" / "exe" / "sf-cut-check.exe"
    if not exe.exists():
        print(f"no {exe}: run the dotnet publish command in this script's docstring first", file=sys.stderr)
        return 2
    out = ROOT / "out" / "release"
    out.mkdir(parents=True, exist_ok=True)
    zip_path = out / f"sf-cut-check-{version}-win-x64.zip"
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(exe, "sf-cut-check.exe")
        for d in DOCS:
            z.write(ROOT / d, d)
    digest = hashlib.sha256(zip_path.read_bytes()).hexdigest()
    # LF line ending on every OS, so `sha256sum -c` on Linux reads the file name (0.1.7 had CRLF from Windows).
    with open(out / (zip_path.name + ".sha256"), "w", encoding="ascii", newline="\n") as f:
        f.write(f"{digest}  {zip_path.name}\n")
    print(zip_path)
    with zipfile.ZipFile(zip_path) as z:
        for i in z.infolist():
            print(f"    {i.file_size:>12,}  {i.filename}")
    print(f"sha256 {digest}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
