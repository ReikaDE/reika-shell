// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Reika.UI.Tests;

namespace Reika.Lock.Tests;

/// <summary>
/// The headless compositor with <c>reika-lock-test</c> as its locker (the
/// lock with a stand-in for PAM; the real program never has one), driven
/// by a compositor script. The lock's log goes to a file of the test's own;
/// the compositor's is read from its state folder.
/// </summary>
sealed partial class LockRun : IDisposable
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    readonly HeadlessCompositor _comp;
    readonly string _folder;

    LockRun(HeadlessCompositor comp, string folder)
    {
        _comp = comp;
        _folder = folder;
    }

    static string Metadata(string key) => typeof(LockRun).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == key).Value!;

    /// <summary>The test build of the lock.</summary>
    public static string Lock => Path.GetFullPath(Metadata("Lock"));

    /// <summary>This repository's folder.</summary>
    public static string Repository => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Lock)!, "../../../../.."));

    /// <summary>What the stand-in for the fingerprint reader reads.</summary>
    public string FingerFile => Path.Combine(_folder, "finger");

    /// <summary>Something happens at the reader.</summary>
    public void Finger(string what) => File.AppendAllText(FingerFile, what + "\n");

    public static string? SkipReason =>
        HeadlessCompositor.Program is null ? "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one."
        : !File.Exists(Lock) ? "No reika-lock-test build."
        : null;

    /// <summary>The folder for screenshots and the lock's log.</summary>
    public string Folder => _folder;

    /// <summary>
    /// Starts the compositor with these outputs and script; <c>{shots}</c> in
    /// the script is the test's folder, <c>{lock}</c> the command that starts
    /// another lock (logging to the same file). The lock speaks
    /// <paramref name="language"/>; with <paramref name="audit"/>, it lists its
    /// texts (<c>REIKA_TEXT_AUDIT</c>). <paramref name="zoneFile"/> is its
    /// <c>/etc/localtime</c>, <paramref name="picture"/> the user's picture.
    /// </summary>
    public static async Task<LockRun> StartAsync(string script, string[]? outputs = null, string extra = "",
        string language = "en-US", bool audit = false, string? zoneFile = null, string? picture = null)
    {
        var folder = Directory.CreateTempSubdirectory("reika-lock-test-").FullName;
        var log = Path.Combine(folder, "lock.log");
        File.WriteAllText(log, "");
        File.WriteAllText(Path.Combine(folder, "finger"), "");
        extra = extra.Replace("{shots}", folder, StringComparison.Ordinal);
        var command = $"exec {(audit ? "env REIKA_TEXT_AUDIT=1 " : "")}{(zoneFile is null ? "" : $"env TZ='{zoneFile}' ")}{(picture is null ? "" : $"env REIKA_USER_PICTURE='{picture}' ")}'{Lock}' --no-power --language {language} {extra} >> '{log}' 2>&1";
        var settings = $"""
            version = 1

            [session]
            locker = "{command.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}"

            [privileged]
            "{Resolved(Lock)}" = ["lock"]
            """;
        script = script.Replace("{shots}", folder, StringComparison.Ordinal)
            .Replace("{lock}", command, StringComparison.Ordinal)
            .Replace("{gallery}", HeadlessCompositor.Gallery, StringComparison.Ordinal);
        var comp = await HeadlessCompositor.StartAsync(HeadlessCompositor.Program!, outputs, script, settings);
        return new LockRun(comp, folder);
    }

    /// <summary>The lock's log so far, every lock program's in turn.</summary>
    public string[] LockLines => Read(Path.Combine(_folder, "lock.log"));

    /// <summary>The compositor's log so far, without colors and times.</summary>
    public string[] CompLines
    {
        get
        {
            // The helper keeps its folders to itself; the log is in its state folder.
            var root = (string)typeof(HeadlessCompositor).GetField("_root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_comp)!;
            return Read(Path.Combine(root, "state", "reika", "comp.log"))
                .Select(l => Colors().Replace(l, ""))
                .ToArray();
        }
    }

    static string[] Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (FileNotFoundException)
        {
            return [];
        }
    }

    /// <summary>Waits until a condition on both logs holds.</summary>
    public async Task WaitFor(string what, Func<LockRun, bool> done)
    {
        var deadline = Stopwatch.StartNew();
        while (!done(this))
        {
            if (deadline.Elapsed > Patience)
                Assert.Fail($"Not seen in time: {what}.\nThe lock:\n{string.Join('\n', LockLines)}\nThe compositor:\n{string.Join('\n', CompLines.Where(l => !l.Contains("EGL", StringComparison.Ordinal)))}");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    public Task WaitForLock(string line, int count = 1) =>
        WaitFor($"\"{line}\" in the lock's log {count} times", r => r.LockLines.Count(l => l == line) >= count);

    public Task WaitForComp(string text, int count = 1) =>
        WaitFor($"\"{text}\" in the compositor's log {count} times", r => r.CompLines.Count(l => l.Contains(text, StringComparison.Ordinal)) >= count);

    /// <summary>The PIDs of the lock programs, in the order they started.</summary>
    public int[] LockPids => LockLines.Select(l => Pid().Match(l)).Where(m => m.Success)
        .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    /// <summary>Ctrl+Alt+L, as a script.</summary>
    public const string LockKeys = """
        key ctrl down
        key alt down
        key 38 tap
        key alt up
        key ctrl up
        """;

    static readonly Dictionary<char, int> Codes = new()
    {
        ['q'] = 16,
        ['w'] = 17,
        ['e'] = 18,
        ['r'] = 19,
        ['t'] = 20,
        ['y'] = 21,
        ['u'] = 22,
        ['i'] = 23,
        ['o'] = 24,
        ['p'] = 25,
        ['a'] = 30,
        ['s'] = 31,
        ['d'] = 32,
        ['f'] = 33,
        ['g'] = 34,
        ['h'] = 35,
        ['j'] = 36,
        ['k'] = 37,
        ['l'] = 38,
        ['z'] = 44,
        ['x'] = 45,
        ['c'] = 46,
        ['v'] = 47,
        ['b'] = 48,
        ['n'] = 49,
        ['m'] = 50,
        [' '] = 57,
    };

    /// <summary>Types lowercase letters and spaces, as a script.</summary>
    public static string Type(string text)
    {
        var script = new StringBuilder();
        foreach (var c in text)
            script.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"key {Codes[c]} tap");
        return script.ToString();
    }

    /// <summary>The program a path leads to, as the compositor sees it.</summary>
    static string Resolved(string path)
    {
        var file = new FileInfo(path);
        return file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file.FullName;
    }

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex Colors();

    [GeneratedRegex(@"^lock: started, pid (\d+)$")]
    private static partial Regex Pid();

    public void Dispose()
    {
        // The compositor first: its locker must not start again meanwhile.
        _comp.Dispose();
        foreach (var pid in LockPids)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.ProcessName.StartsWith("reika-lock", StringComparison.Ordinal))
                    process.Kill();
            }
            catch (ArgumentException)
            {
                // Gone already.
            }
        }
        // REIKA_SHOTS keeps the screenshots, as in the shell's tests.
        if (Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } shots)
        {
            Directory.CreateDirectory(shots);
            foreach (var shot in Directory.GetFiles(_folder, "*.png"))
                File.Copy(shot, Path.Combine(shots, Path.GetFileName(shot)), overwrite: true);
        }
        Directory.Delete(_folder, recursive: true);
    }
}
