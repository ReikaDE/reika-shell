// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Globalization;

namespace Reika.Lock;

/// <summary>What pam_faillock says of the account now.</summary>
/// <param name="Left">Wrong passwords left before it locks the account.</param>
/// <param name="LockedUntil">When it unlocks; null when it is not locked.</param>
/// <param name="Forever">Locked until an administrator unlocks it (<c>unlock_time = never</c>).</param>
/// <param name="UnlockTime">How long a lock lasts; zero for never.</param>
sealed record FaillockState(int Left, DateTimeOffset? LockedUntil, bool Forever, TimeSpan UnlockTime)
{
    public bool Locked => Forever || LockedUntil is not null;
}

/// <summary>
/// pam_faillock's record of the account, read as its own <c>faillock</c>
/// command reads it: <c>faillock.conf</c> for the limits, and the tally file
/// in its folder (<c>/run/faillock/LOGIN</c>, which belongs to the user).
/// The lock reads it because pam_faillock locks the account at the last
/// wrong password allowed, but says so only at the next try. No tally file
/// means pam_faillock does not check this account here: nothing is known.
/// </summary>
static class Faillock
{
    public const string Conf = "/etc/security/faillock.conf";

    // struct tally { char source[52]; uint16_t reserved; uint16_t status; uint64_t time; }
    const int Record = 64;
    const ushort Valid = 0x1;

    /// <summary>The settings that matter here, with pam_faillock's defaults.</summary>
    internal sealed record Settings(string Dir, int Deny, TimeSpan FailInterval, TimeSpan UnlockTime, bool EvenDenyRoot);

    public static FaillockState? Read(string login, string conf, DateTimeOffset now)
    {
        var settings = ReadSettings(conf);
        if (settings.Deny <= 0 || (login == "root" && !settings.EvenDenyRoot))
            return null;
        byte[] tally;
        try
        {
            tally = File.ReadAllBytes(Path.Join(settings.Dir, login));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return State(Failures(tally), settings, now);
    }

    internal static Settings ReadSettings(string conf)
    {
        var settings = new Settings("/var/run/faillock", 3, TimeSpan.FromSeconds(900), TimeSpan.FromSeconds(600), false);
        string[] lines;
        try
        {
            lines = File.ReadAllLines(conf);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return settings;
        }
        foreach (var raw in lines)
        {
            var line = raw.Split('#', 2)[0].Trim();
            if (line.Length == 0)
                continue;
            var parts = line.Split('=', 2);
            var key = parts[0].Trim();
            var value = parts.Length == 2 ? parts[1].Trim() : null;
            settings = key switch
            {
                "dir" when !string.IsNullOrEmpty(value) => settings with { Dir = value },
                "deny" when Number(value) is { } n => settings with { Deny = (int)Math.Min(n, int.MaxValue) },
                "fail_interval" when Number(value) is { } n => settings with { FailInterval = TimeSpan.FromSeconds(n) },
                "unlock_time" when value == "never" => settings with { UnlockTime = TimeSpan.Zero },
                "unlock_time" when Number(value) is { } n => settings with { UnlockTime = TimeSpan.FromSeconds(n) },
                "even_deny_root" => settings with { EvenDenyRoot = true },
                _ => settings,
            };
        }
        return settings;
    }

    static long? Number(string? value)
        => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>The times of the valid failures in a tally file.</summary>
    internal static List<DateTimeOffset> Failures(ReadOnlySpan<byte> tally)
    {
        var times = new List<DateTimeOffset>();
        for (var at = 0; at + Record <= tally.Length; at += Record)
        {
            var status = BinaryPrimitives.ReadUInt16LittleEndian(tally[(at + 54)..]);
            var time = BinaryPrimitives.ReadUInt64LittleEndian(tally[(at + 56)..]);
            if ((status & Valid) != 0 && time <= long.MaxValue / 2)
                times.Add(DateTimeOffset.FromUnixTimeSeconds((long)time));
        }
        return times;
    }

    /// <summary>As pam_faillock's check: the failures within the interval before the latest.</summary>
    internal static FaillockState State(IReadOnlyList<DateTimeOffset> failures, Settings settings, DateTimeOffset now)
    {
        var minutes = settings.UnlockTime;
        if (failures.Count == 0)
            return new FaillockState(settings.Deny, null, false, minutes);
        var latest = failures.Max();
        var counted = failures.Count(t => t > latest - settings.FailInterval);
        if (counted >= settings.Deny)
        {
            if (settings.UnlockTime == TimeSpan.Zero)
                return new FaillockState(0, null, true, minutes);
            var until = latest + settings.UnlockTime;
            if (until >= now)
                return new FaillockState(0, until, false, minutes);
            // Unlocked by time: the next wrong one starts again.
            return new FaillockState(settings.Deny, null, false, minutes);
        }
        // Failures older than the interval no longer count for the next one.
        var recent = failures.Count(t => t > now - settings.FailInterval);
        return new FaillockState(Math.Max(settings.Deny - recent, 1), null, false, minutes);
    }
}
