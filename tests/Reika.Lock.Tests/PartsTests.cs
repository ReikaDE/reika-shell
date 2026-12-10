// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Shell.Power;

namespace Reika.Lock.Tests;

/// <summary>The lock's parts without a compositor.</summary>
public sealed class PartsTests
{
    sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void ThreeWrongPasswordsMakeAWaitAndItsEndStartsAgain()
    {
        var clock = new Clock();
        var tries = new Attempts(clock);
        Assert.Equal(3, tries.Left);
        tries.Failed();
        tries.Failed();
        Assert.Equal(1, tries.Left);
        Assert.Equal(TimeSpan.Zero, tries.Remaining);
        tries.Failed();
        Assert.Equal(Attempts.Wait, tries.Remaining);
        clock.Now += TimeSpan.FromSeconds(29);
        Assert.Equal(TimeSpan.FromSeconds(1), tries.Remaining);
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.Equal(TimeSpan.Zero, tries.Remaining);
        Assert.Equal(3, tries.Left);
    }

    [Theory]
    [InlineData("ada", "Ada Lovelace,,,", "Ada Lovelace")]
    [InlineData("ada", "", "ada")]
    [InlineData("ada", " ,room 1", "ada")]
    [InlineData("rei", "綾波 レイ", "綾波 レイ")]
    public void TheNameShownIsTheCommentsFirstFieldElseTheLogin(string login, string gecos, string expected)
        => Assert.Equal(expected, Account.NameOf(login, gecos));

    [Fact]
    public void TheCurrentAccountIsTheProcesssUser()
        => Assert.Equal(Environment.UserName, Account.Current().Login);
}
