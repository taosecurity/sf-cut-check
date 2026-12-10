// The troubleshooting log (copied from sfmodcheck 0.4.0, 2026-11-11): what sf-cut-check read, which plugins and masters it opened, the root counts,
// what failed and why, how long each stage took, and the full error when it fails. Off unless asked for:
//   --verbose      log lines on stderr, each starting "log: "
//   --log <file>   the same lines, with times, written to that file
// It never writes to stdout, so the console summary is the same with or without it.
using System.Diagnostics;
using System.Text;

namespace SfCutCheck;

public static class Log
{
    static bool toStderr;
    static StreamWriter? file;
    static readonly Stopwatch clock = Stopwatch.StartNew();

    public static bool On => toStderr || file != null;

    public static void ToStderr() => toStderr = true;

    /// <summary>Opens the log file (overwrites it). Returns an error text naming the file and the fix, or null.</summary>
    public static string? ToFile(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (Refusal(path, full) is { } why) return why;
            var dir = Path.GetDirectoryName(full);
            if (dir != null && !Directory.Exists(dir))
                return $"can't write the log file {full}: the folder {dir} doesn't exist. Make the folder, or give --log a path in a folder that exists.";
            file = new StreamWriter(full, append: false, new UTF8Encoding(false)) { AutoFlush = true };
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"can't write the log file {path}: {e.Message} Give --log a path you can write to, such as a file in your Documents folder.";
        }
    }

    static readonly string[] ProtectedExtensions = [".esm", ".esp", ".esl", ".ba2", ".zip", ".7z", ".rar", ".strings", ".dlstrings", ".ilstrings", ".pex", ".psc", ".dll", ".exe"];

    /// <summary>The log is overwritten, so a name that is a plugin, an archive, a program or a folder, a file stream, or a link to
    /// one of those, is refused before anything is opened (shared test set out-paths, 2026-12-10).</summary>
    static string? Refusal(string given, string full)
    {
        var name = Path.GetFileName(full.TrimEnd(' ', '.'));
        string? bad = null;
        if (Directory.Exists(full)) bad = "is a folder";
        else if (given.Length > 2 && given.IndexOf(':', 2) >= 0 || given.Length == 2 && given[1] == ':' ) bad = "names an NTFS file stream or a drive, not a file";
        else if (ProtectedExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)) bad = "has the name of a plugin, an archive or a program";
        else
        {
            try
            {
                var target = new FileInfo(full).ResolveLinkTarget(returnFinalTarget: true);
                if (target != null && ProtectedExtensions.Contains(Path.GetExtension(target.Name.TrimEnd(' ', '.')), StringComparer.OrdinalIgnoreCase))
                    bad = $"is a link to {target.FullName}";
            }
            catch (IOException) { }
        }
        return bad == null ? null : $"won't write the log to {full}: it {bad}, and --log overwrites its file. Give --log a new file name such as sf-cut-check.log.";
    }

    public static void Write(string text)
    {
        if (!On) return;
        foreach (var line in text.Replace("\r", "").Split('\n'))
        {
            if (toStderr) Console.Error.WriteLine($"log: {line}");
            file?.WriteLine($"{clock.Elapsed.TotalSeconds,8:F2}s  {line}");
        }
    }

    /// <summary>A file's size and modified time (UTC), for the log.</summary>
    public static string Describe(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists ? $"{fi.FullName} ({fi.Length:N0} bytes, modified {fi.LastWriteTimeUtc:yyyy-MM-dd HH:mm:ss} UTC)" : $"{path} (not found)";
        }
        catch (Exception e) { return $"{path} ({e.GetType().Name}: {e.Message})"; }
    }

    public static void Close()
    {
        file?.Dispose();
        file = null;
    }
}
