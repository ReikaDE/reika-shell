// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace Reika.Lock.Tests;

/// <summary>pam_faillock's record, as the lock reads it.</summary>
public sealed class FaillockTests : IDisposable
{
    static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    readonly string _dir = Directory.CreateTempSubdirectory("reika-faillock-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>A tally file's records: (source, status, time).</summary>
    internal static byte[] Tally(params (string Source, ushort Status, DateTimeOffset Time)[] records)
    {
        var bytes = new byte[64 * records.Length];
        for (var i = 0; i < records.Length; i++)
        {
            var record = bytes.AsSpan(64 * i, 64);
            Encoding.ASCII.GetBytes(records[i].Source, record);
            BinaryPrimitives.WriteUInt16LittleEndian(record[54..], records[i].Status);
            BinaryPrimitives.WriteUInt64LittleEndian(record[56..], (ulong)records[i].Time.ToUnixTimeSeconds());
        }
        return bytes;
    }

    string Conf(string settings)
    {
        var path = Path.Combine(_dir, "faillock.conf");
        File.WriteAllText(path, $"# A comment\ndir = {_dir}\n{settings}\n");
        return path;
    }

    [Fact]
    public void TheRecordIsReadAsFaillockReadsIt()
    {
        Assert.SkipWhen(!File.Exists("/usr/bin/faillock"), "No faillock.");
        // faillock wants a real account: this one's record, in a folder of the test's own.
        var user = Environment.UserName;
        // TTY | VALID, and an old one that pam_faillock made invalid.
        File.WriteAllBytes(Path.Combine(_dir, user), Tally(
            ("/dev/tty1", 0x5, Now.AddMinutes(-3)),
            ("/dev/tty1", 0x4, Now.AddHours(-2)),
            ("/dev/tty1", 0x5, Now.AddMinutes(-1))));
        var failures = Faillock.Failures(File.ReadAllBytes(Path.Combine(_dir, user)));
        Assert.Equal([Now.AddMinutes(-3), Now.AddMinutes(-1)], failures);

        // Its own command lists three records, two of them valid ("V").
        var info = new ProcessStartInfo("/usr/bin/faillock") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in new[] { "--dir", _dir, "--user", user })
            info.ArgumentList.Add(arg);
        info.Environment["TZ"] = "UTC";
        using var faillock = Process.Start(info)!;
        var lines = faillock.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        faillock.WaitForExit();
        var records = lines.Where(l => l.Contains("/dev/tty1", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, records.Count);
        Assert.Equal(2, records.Count(l => l.TrimEnd().EndsWith('V')));
        Assert.Contains(records, l => l.StartsWith("2026-12-10 11:59:00", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingsHaveFaillocksDefaults()
    {
        var settings = Faillock.ReadSettings(Path.Combine(_dir, "none.conf"));
        Assert.Equal(new Faillock.Settings("/var/run/faillock", 3, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(10), false), settings);
        settings = Faillock.ReadSettings(Conf("deny = 5\nfail_interval=60\nunlock_time = never\neven_deny_root\nsilent"));
        Assert.Equal(new Faillock.Settings(_dir, 5, TimeSpan.FromMinutes(1), TimeSpan.Zero, true), settings);
    }

    [Fact]
    public void TheLastAllowedWrongPasswordLocksForUnlockTime()
    {
        var conf = Conf("deny = 3\nunlock_time = 600");
        var tally = Path.Combine(_dir, "someone");

        // No record: pam_faillock does not count here.
        Assert.Null(Faillock.Read("someone", conf, Now));

        File.WriteAllBytes(tally, Tally(("/dev/tty1", 0x5, Now.AddMinutes(-2))));
        Assert.Equal(new FaillockState(2, null, false, TimeSpan.FromMinutes(10)), Faillock.Read("someone", conf, Now));

        File.WriteAllBytes(tally, Tally(
            ("/dev/tty1", 0x5, Now.AddMinutes(-3)),
            ("/dev/tty1", 0x5, Now.AddMinutes(-2)),
            ("/dev/tty1", 0x5, Now.AddMinutes(-1))));
        var locked = Faillock.Read("someone", conf, Now)!;
        Assert.True(locked.Locked);
        Assert.Equal(Now.AddMinutes(9), locked.LockedUntil);

        // Over by time: the next wrong one starts again.
        Assert.Equal(new FaillockState(3, null, false, TimeSpan.FromMinutes(10)), Faillock.Read("someone", conf, Now.AddMinutes(10)));

        // Failures more than fail_interval apart do not add up.
        File.WriteAllBytes(tally, Tally(
            ("/dev/tty1", 0x5, Now.AddMinutes(-40)),
            ("/dev/tty1", 0x5, Now.AddMinutes(-20)),
            ("/dev/tty1", 0x5, Now.AddMinutes(-1))));
        Assert.Equal(2, Faillock.Read("someone", conf, Now)!.Left);
    }

    [Fact]
    public void NeverMeansUntilAnAdministratorUnlocks()
    {
        var conf = Conf("deny = 2\nunlock_time = never");
        File.WriteAllBytes(Path.Combine(_dir, "someone"), Tally(
            ("/dev/tty1", 0x5, Now.AddDays(-1)),
            ("/dev/tty1", 0x5, Now.AddDays(-1).AddMinutes(1))));
        var state = Faillock.Read("someone", conf, Now)!;
        Assert.True(state.Forever);
        Assert.Null(state.LockedUntil);
    }

    [Fact]
    public void RootAndDenyZeroAreNotCounted()
    {
        File.WriteAllBytes(Path.Combine(_dir, "root"), Tally(("/dev/tty1", 0x5, Now)));
        Assert.Null(Faillock.Read("root", Conf("deny = 1"), Now));
        Assert.NotNull(Faillock.Read("root", Conf("deny = 1\neven_deny_root"), Now));
        Assert.Null(Faillock.Read("root", Conf("deny = 0\neven_deny_root"), Now));
    }
}
