// 0.2.2 code review round 1: a damaged plugin is reported as damaged (not only "not found"), and an unreadable official
// file never ends up in the saved official scan. Each case runs the built sf-cut-check.dll as a child process, with the
// saved-scan folder pointed into the test's own temp folder. Made-up plugins only.
using System.Diagnostics;
using Xunit;

public class SkippedPluginTests
{
    static readonly string Shared = Path.Combine(AppContext.BaseDirectory, "shared", "damaged-plugins");
    static readonly string Dll = Path.Combine(AppContext.BaseDirectory, "sf-cut-check.dll");

    static (int Exit, string Output) Run(string cacheDir, params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["SF_CUT_CHECK_CACHE_DIR"] = cacheDir;
        psi.ArgumentList.Add(Dll);
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000)) { p.Kill(true); Assert.Fail("sf-cut-check ran past 120 seconds"); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    static string NewData(string root)
    {
        var data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(Shared, "SharedTest-Plain.esm"), Path.Combine(data, "Starfield.esm"));
        return data;
    }

    [Fact]
    public void DamagedPluginInPluginsListIsCalledDamaged()
    {
        var root = Path.Combine(Path.GetTempPath(), "sfcc-skip-" + Guid.NewGuid().ToString("N"));
        try
        {
            var data = NewData(root);
            File.Copy(Path.Combine(Shared, "SharedTest-CutBody.esm"), Path.Combine(data, "SharedTest-CutBody.esm"));
            var (exit, text) = Run(Path.Combine(root, "cache"), "scan", "--data", data, "--plugins", "Starfield.esm,SharedTest-CutBody.esm", "--no-cache", "--out", Path.Combine(root, "out"));
            Assert.Equal(0, exit);
            Assert.Contains("damaged", text);
            var report = File.ReadAllText(Path.Combine(root, "out", "report.json"));
            Assert.Contains("found or are damaged: SharedTest-CutBody.esm", report);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void UnreadableOfficialFileIsNotSavedInTheOfficialScan()
    {
        var root = Path.Combine(Path.GetTempPath(), "sfcc-skip-" + Guid.NewGuid().ToString("N"));
        try
        {
            var data = NewData(root);
            // SFBGS004.esm is an official name; here it is a cut-short file, so the official scan can't read it.
            File.Copy(Path.Combine(Shared, "SharedTest-CutBody.esm"), Path.Combine(data, "SFBGS004.esm"));
            File.Copy(Path.Combine(Shared, "SharedTest-Plain.esm"), Path.Combine(data, "SharedTest-Mod.esm"));
            var cache = Path.Combine(root, "cache");
            var (exit, text) = Run(cache, "scan", "--data", data, "--plugin", "SharedTest-Mod.esm", "--out", Path.Combine(root, "out"));
            Assert.Equal(2, exit);
            Assert.Contains("SFBGS004.esm", text);
            Assert.Contains("Nothing was saved", text);
            Assert.False(Directory.Exists(cache) && Directory.GetFiles(cache, "*", SearchOption.AllDirectories).Length > 0, "an incomplete official scan was saved");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
