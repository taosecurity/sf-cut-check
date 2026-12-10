// 0.2.2: the house shared test sets (tools\pmt\shared-tests, copied to tests\shared): set 1 out-paths (the --log file) and
// set 3 damaged-plugins. Every case runs the built sf-cut-check.dll as a child process, so a crash (a stack overflow in a
// master loop, say) can never take down the test host. Made-up plugins only; Starfield.esm here is a copy of the plain one.
using System.Diagnostics;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

public class SharedSetsTests(ITestOutputHelper output)
{
    static readonly string Shared = Path.Combine(AppContext.BaseDirectory, "shared");
    static readonly string Dll = Path.Combine(AppContext.BaseDirectory, "sf-cut-check.dll");

    static JsonElement Load(params string[] parts) => JsonDocument.Parse(File.ReadAllText(Path.Combine([Shared, .. parts]))).RootElement;

    static IEnumerable<string> Ids(string file, string arrayName, string idName) =>
        Load(file).GetProperty(arrayName).EnumerateArray().Select(c => c.GetProperty(idName).GetString()!);

    public static IEnumerable<object[]> OutCases() => Ids("out-paths.json", "cases", "id").Select(i => new object[] { i });
    public static IEnumerable<object[]> PluginCases() => Ids(Path.Combine("damaged-plugins", "manifest.json"), "files", "file").Select(i => new object[] { i });

    static JsonElement Adoption() => Load("ADOPTION.json");

    /// <summary>The kind-letter line for a case the tool leaves as a known limit, or null.</summary>
    static string? KnownLimit(string id) =>
        Adoption().GetProperty("known_limits").TryGetProperty(id, out var v) ? v.GetString() : null;

    static (int Exit, string Output) Run(string workDir, params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = workDir };
        psi.ArgumentList.Add(Dll);
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000)) { p.Kill(true); Assert.Fail("sf-cut-check ran past 60 seconds"); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    static void NoCrash(int exit, string text)
    {
        Assert.InRange(exit, 0, 127);
        Assert.DoesNotContain("Unhandled exception", text);
        Assert.DoesNotContain("Stack overflow", text);
        Assert.DoesNotContain("   at ", text);
    }

    /// <summary>A Data folder: the made-up plugins plus a Starfield.esm (a copy of the plain plugin), in a new temp folder.</summary>
    static string MakeData(string root)
    {
        var data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        foreach (var f in Directory.GetFiles(Path.Combine(Shared, "damaged-plugins"), "*.esm")) File.Copy(f, Path.Combine(data, Path.GetFileName(f)));
        File.Copy(Path.Combine(Shared, "damaged-plugins", "SharedTest-Plain.esm"), Path.Combine(data, "Starfield.esm"));
        return data;
    }

    static string NewTemp()
    {
        var d = Path.Combine(Path.GetTempPath(), "sfcc-shared-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Theory]
    [MemberData(nameof(PluginCases))]
    public void DamagedPlugin(string file)
    {
        if (KnownLimit(file) is { } limit) { output.WriteLine($"known limit, case skipped: {limit}"); return; }
        var entry = Load("damaged-plugins", "manifest.json").GetProperty("files").EnumerateArray().First(f => f.GetProperty("file").GetString() == file);
        var answer = entry.GetProperty("answer").GetString()!;
        var root = NewTemp();
        try
        {
            var data = MakeData(root);
            if (file == "SharedTest-MasterOutside.esm") File.Copy(Path.Combine(data, "SharedTest-Plain.esm"), Path.Combine(root, "SharedTest-Outside.esm"));
            var (exit, text) = Run(root, "scan", "--data", data, "--plugin", file, "--no-cache", "--out", Path.Combine(root, "out"));
            output.WriteLine($"exit {exit}: {text[..Math.Min(text.Length, 600)]}");
            NoCrash(exit, text);
            if (answer == "read") { Assert.Equal(0, exit); return; }
            // read_or_finding and the like: any normal exit. Where the file is refused or reported, the message names it.
            if (exit != 0) Assert.Contains(Path.GetFileNameWithoutExtension(file), text);
            if (answer is "finding" or "refuse") Assert.NotEqual(0, exit);
            // The terminal-text cases must not fake a result line or carry a raw escape code.
            if (entry.TryGetProperty("text_rule", out _))
            {
                Assert.DoesNotContain('\u001b', text);
                Assert.DoesNotContain("\nRESULT: OK", text);
            }
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Set 5 (paths-and-programs), the spellings pairs: the tool compares one pair, a --masters-dir folder against the
    /// folder of the --plugin it was given. A trailing separator, mixed slashes and dot segments must still read as the same folder.</summary>
    [Theory]
    [InlineData("trailing-separator", "{0}{1}")]
    [InlineData("mixed-slashes", "{2}")]
    [InlineData("dot-segments", "{0}{1}..{1}{3}")]
    public void MastersDirSpelledDifferentlyIsTheSameFolder(string name, string spelling)
    {
        var root = NewTemp();
        try
        {
            var data = MakeData(root);
            var sep = Path.DirectorySeparatorChar.ToString();
            var mods = Path.Combine(root, "mods");
            Directory.CreateDirectory(mods);
            File.Copy(Path.Combine(data, "SharedTest-Plain.esm"), Path.Combine(mods, "SharedTest-Plain.esm"));
            var alt = mods.Replace('\\', '/');
            var arg = string.Format(spelling, mods, sep, alt, "mods");
            var log = Path.Combine(root, "run.log");
            var (exit, text) = Run(root, "scan", "--data", data, "--plugin", Path.Combine(mods, "SharedTest-Plain.esm"), "--masters-dir", arg, "--no-cache", "--out", Path.Combine(root, "out"), "--log", log);
            output.WriteLine($"{name}: exit {exit}: {text[..Math.Min(text.Length, 400)]}");
            NoCrash(exit, text);
            Assert.Equal(0, exit);
            Assert.DoesNotContain("also has a", File.ReadAllText(log));
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }

    [Theory]
    [MemberData(nameof(OutCases))]
    public void LogPath(string id)
    {
        if (KnownLimit(id) is { } limit) { output.WriteLine($"known limit, case skipped: {limit}"); return; }
        var c = Load("out-paths.json").GetProperty("cases").EnumerateArray().First(x => x.GetProperty("id").GetString() == id);
        if (c.TryGetProperty("only_if", out var cond) && !OperatingSystem.IsWindows()) { output.WriteLine($"skipped: only on {cond.GetString()}"); return; }
        if (c.TryGetProperty("clean_dir", out _)) { output.WriteLine("not applicable: the tool empties no folder"); return; }
        var root = NewTemp();
        try
        {
            var data = MakeData(root);
            var t = Path.Combine(root, "t");
            Directory.CreateDirectory(t);
            // The tool's input is a plugin, so the case's input.json is a plugin here (same bytes as the plain one).
            string Name(string s) => s.Replace("input.json", "Input.esm", StringComparison.Ordinal).Replace("INPUT.JSON", "INPUT.ESM", StringComparison.Ordinal);
            var plain = File.ReadAllBytes(Path.Combine(data, "SharedTest-Plain.esm"));
            foreach (var d in c.TryGetProperty("dirs", out var ds) ? ds.EnumerateArray() : default) Directory.CreateDirectory(Path.Combine(t, Name(d.GetString()!)));
            foreach (var f in c.TryGetProperty("files", out var fs) ? fs.EnumerateArray() : default)
                File.WriteAllBytes(Path.Combine(t, Name(f.GetString()!)), Name(f.GetString()!).EndsWith(".esm") ? plain : "input"u8.ToArray());
            if (c.TryGetProperty("links", out var ls))
                foreach (var l in ls.EnumerateArray())
                {
                    var from = Path.Combine(t, Name(l.GetProperty("from").GetString()!));
                    var to = Path.Combine(t, Name(l.GetProperty("to").GetString()!));
                    try
                    {
                        if (l.GetProperty("kind").GetString() == "symlink") File.CreateSymbolicLink(from, to);
                        else { output.WriteLine("skipped: hard links aren't made by this test"); return; }
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { output.WriteLine($"skipped: the system refused the link ({e.Message})"); return; }
                }
            var logArg = Name(c.GetProperty("out").GetString()!);
            var log = Path.IsPathRooted(logArg) ? logArg : Path.Combine(t, logArg);
            var plugin = File.Exists(Path.Combine(t, "Input.esm")) ? Path.Combine(t, "Input.esm") : "SharedTest-Plain.esm";
            var existedBefore = File.Exists(log) || Directory.Exists(log);
            var (exit, text) = Run(t, "scan", "--data", data, "--plugin", plugin, "--no-cache", "--out", Path.Combine(root, "out"), "--log", log);
            output.WriteLine($"exit {exit}: {text[..Math.Min(text.Length, 500)]}");
            NoCrash(exit, text);
            if (c.GetProperty("expect").GetString() == "write")
            {
                Assert.Equal(0, exit);
                Assert.True(File.Exists(log) && new FileInfo(log).Length > 0, "the log wasn't written");
            }
            else
            {
                Assert.Equal(2, exit);
                Assert.Contains("--log", text);
                if (File.Exists(Path.Combine(t, "Input.esm"))) Assert.Equal(plain, File.ReadAllBytes(Path.Combine(t, "Input.esm")));
                if (!existedBefore && (File.Exists(log) || Directory.Exists(log))) Assert.Fail("a file was made at the refused log path");
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
