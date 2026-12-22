// 0.3.2: the files in the saved-scan folder. A made-up Data folder (one plugin with no game data), the real program,
// and a saved-scan folder of its own.
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace SfCutCheck.Tests;

public sealed class SavedScanFilesTests : IDisposable
{
    static readonly string Dll = Path.Combine(AppContext.BaseDirectory, "sf-cut-check.dll");
    readonly string root = Directory.CreateTempSubdirectory("sfcutcheck-files-").FullName;
    readonly string cache;

    public SavedScanFilesTests()
    {
        cache = Path.Combine(root, "saved scans");
        Directory.CreateDirectory(cache);
        DataFolder("data");
    }

    string DataFolder(string name)
    {
        var data = Path.Combine(root, name);
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "shared", "damaged-plugins", "SharedTest-Plain.esm"), Path.Combine(data, "Starfield.esm"));
        return data;
    }

    /// <summary>A plain scan of the official files, which saves the result. Returns the log.</summary>
    string Scan(string dataFolder = "data")
    {
        var log = Path.Combine(root, "scan.log");
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["SF_CUT_CHECK_CACHE_DIR"] = cache;
        foreach (var a in new[] { Dll, "scan", "--data", Path.Combine(root, dataFolder), "--out", Path.Combine(root, "out"), "--log", log }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000)) { p.Kill(true); Assert.Fail("sf-cut-check ran past 120 seconds"); }
        Assert.True(p.ExitCode == 0, stdout.Result + stderr.Result);
        return File.ReadAllText(log);
    }

    [Fact]
    public void AFolderThatCannotBeListedIsNotAFailedSave()
    {
        // The scan is saved, and only the search for old ones fails.
        string log;
        if (OperatingSystem.IsWindows())
        {
            var folder = new DirectoryInfo(cache);
            var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
            var acl = folder.GetAccessControl();
            acl.AddAccessRule(rule);
            folder.SetAccessControl(acl);
            try { Assert.Throws<UnauthorizedAccessException>(() => Directory.GetFiles(cache)); log = Scan(); }
            finally { acl.RemoveAccessRule(rule); folder.SetAccessControl(acl); }
        }
        else
        {
            File.SetUnixFileMode(cache, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            try { Assert.Throws<UnauthorizedAccessException>(() => Directory.GetFiles(cache)); log = Scan(); }
            finally { File.SetUnixFileMode(cache, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
        }

        Assert.Contains("saved the official scan to", log);
        Assert.DoesNotContain("couldn't save", log);
        Assert.Contains($"couldn't look for old saved scans in {cache}", log);
        Assert.Single(Directory.GetFiles(cache, "official-*.txt"));
    }

    string[] Saved() => [.. Directory.GetFiles(cache, "official-*.txt").Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal)];

    [Fact]
    public void AGameUpdateLeavesNoOldScanBehind()
    {
        DataFolder("data 2");   // the same files in a second Data folder, with a scan of its own
        Scan("data 2");
        var second = Assert.Single(Saved());
        Scan();
        var first = Assert.Single(Saved(), f => f != second);

        var esm = Path.Combine(root, "data", "Starfield.esm");
        File.SetLastWriteTimeUtc(esm, File.GetLastWriteTimeUtc(esm).AddMinutes(-5));   // "a game update"
        var log = Scan();

        Assert.Equal(2, Saved().Length);
        Assert.DoesNotContain(first, Saved());
        Assert.Contains(second, Saved());
        Assert.Contains($"removed {Path.Combine(cache, first)}", log);
        // The file says which Data folder it belongs to with a hash, never with the path.
        foreach (var f in Saved())
        {
            var text = File.ReadAllText(Path.Combine(cache, f));
            Assert.Matches("(?m)^# data folder [0-9a-f]{16}\\r?$", text);
            Assert.DoesNotContain(Path.GetFileName(root), text);
        }
    }

    [Fact]
    public void TheDataFolderCanBeWrittenInAnotherWay()
    {
        Scan();
        var one = Assert.Single(Saved());
        Scan("data" + Path.DirectorySeparatorChar);
        Scan(Path.Combine("data", "..", "data"));
        Assert.Equal(one, Assert.Single(Saved()));
    }

    [Fact]
    public void OldFilesOfAnInterruptedSaveAreRemoved()
    {
        const string First = "# sf-cut-check: saved scan of the official files. Safe to delete; it's rebuilt when needed.";
        string Put(string name, string text, int hoursOld)
        {
            var p = Path.Combine(cache, name);
            File.WriteAllText(p, text);
            File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddHours(-hoursOld));
            return p;
        }
        var gone = new[]
        {
            Put("official-1111111111111111.txt.tmp", First + "\n# made 2026-01-01 00:00 UTC\n", 48),
            Put("official-2222222222222222.txt.tmp", "", 48),           // stopped before the first line was written
            Put("official-3333333333333333.txt.tmp", First[..20], 48),
        };
        var kept = new[]
        {
            Put("official-4444444444444444.txt.tmp", First + "\n", 0),  // another run may be saving right now
            Put("official-5555555555555555.txt.tmp", "", 0),
            // Not the tool's: another first line, or not a name it gives.
            Put("official-6666666666666666.txt.tmp", "my own notes", 48),
            Put("official-7777777777777777.txt.tmp", "\nmy own notes\n", 48),
            Put("official-notes.txt.tmp", First + "\n", 48),
        };

        Scan();

        Assert.All(gone, p => Assert.False(File.Exists(p), p));
        Assert.All(kept, p => Assert.True(File.Exists(p), p));
    }

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
