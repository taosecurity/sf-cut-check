// 0.2.2 code review round 1: a damaged plugin is reported as damaged (not only "not found"), and an unreadable official
// file never ends up in the saved official scan. Each case runs the built sf-cut-check.dll as a child process, with the
// saved-scan folder pointed into the test's own temp folder. Made-up plugins only.
using System.Diagnostics;
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Starfield;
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

    // 0.3.1: a list over 65,535 bytes in the header is stored behind an XXXX size marker. 0.3.0 took the FormIDs in it for
    // header fields and, depending on their bytes (as with this list), called a good plugin damaged.
    [Fact]
    public void PluginWithAVeryLargeHeaderListIsScanned()
    {
        var root = Path.Combine(Path.GetTempPath(), "sfcc-skip-" + Guid.NewGuid().ToString("N"));
        try
        {
            var data = NewData(root);
            var path = Path.Combine(data, "SctBigHeader.esm");
            var mod = Plugin.New("SctBigHeader.esm", PluginStyle.Full, "test", "made-up mod with a very large header list");
            mod.Weapons.AddNew("SCT_BigHeaderWeapon");
            mod.WriteToBinary(path, new BinaryWriteParameters());
            var plugin = File.ReadAllBytes(path);
            var headerEnd = 24 + BitConverter.ToInt32(plugin, 4);
            var list = Enumerable.Range(0x00100800, 20000).SelectMany(BitConverter.GetBytes).ToArray();
            byte[] field = [.. "XXXX"u8, 4, 0, .. BitConverter.GetBytes(list.Length), .. "ONAM"u8, 0, 0, .. list];
            File.WriteAllBytes(path, [.. plugin[..4], .. BitConverter.GetBytes(headerEnd - 24 + field.Length), .. plugin[8..headerEnd], .. field, .. plugin[headerEnd..]]);
            var (exit, text) = Run(Path.Combine(root, "cache"), "scan", "--data", data, "--plugin", "SctBigHeader.esm", "--no-cache", "--out", Path.Combine(root, "out"));
            Assert.DoesNotContain("damaged", text);
            Assert.Contains("SctBigHeader.esm adds 1 record", text);
            Assert.Equal(1, exit);   // the weapon is read, and nothing links to it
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
