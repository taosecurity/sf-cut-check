// 0.3.0 review nits: "--types ," is refused (it used to say "nothing to report"), and a --types refusal is written to
// the --log file. Each case runs the built sf-cut-check.dll as a child process; both refusals come before any plugin is read.
using System.Diagnostics;
using Xunit;

public class TypesRefusalTests
{
    static readonly string Dll = Path.Combine(AppContext.BaseDirectory, "sf-cut-check.dll");

    static (int Exit, string Output) Run(params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add(Dll);
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000)) { p.Kill(true); Assert.Fail("sf-cut-check ran past 60 seconds"); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    [Theory]
    [InlineData("scan")]
    [InlineData("find")]
    public void TypesWithNoNamesIsRefused(string command)
    {
        var (exit, text) = command == "find" ? Run("find", "x", "--types", ",") : Run("scan", "--types", ",");
        Assert.Equal(2, exit);
        Assert.Contains("--types needs at least one record type name", text);
        Assert.DoesNotContain("nothing to report", text);
    }

    [Fact]
    public void UnknownTypesRefusalIsWrittenToTheLogFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sfcc-types-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var log = Path.Combine(dir, "run.log");
            var (exit, text) = Run("scan", "--types", "Bogus", "--log", log);
            Assert.Equal(2, exit);
            Assert.Contains("unknown record type for --types: Bogus", text);
            var logText = File.ReadAllText(log);
            Assert.Contains("stopped: unknown record type for --types: Bogus", logText);
            // Code review round 2: the log also names the version and the arguments of the run that stopped.
            Assert.Contains(", command scan, arguments: scan --types Bogus --log", logText);
        }
        finally { Directory.Delete(dir, true); }
    }
}
