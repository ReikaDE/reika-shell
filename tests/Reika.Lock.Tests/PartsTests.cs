// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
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

    /// <summary>
    /// The real libpam with a service file of the test's own
    /// (<c>pam_start_confdir</c>): pam_exec gets the password through the
    /// conversation and checks it against a made-up one, and its output
    /// comes back as a module's message. Never /etc/pam.d, never an
    /// account's password.
    /// </summary>
    [Fact]
    public void PamGetsThePasswordThroughTheConversation()
    {
        const string module = "/usr/lib/security/pam_exec.so";
        Assert.SkipUnless(File.Exists(module) && File.Exists("/usr/lib/libpam.so.0"), "No libpam or pam_exec.");
        var folder = Directory.CreateTempSubdirectory("reika-lock-pam-").FullName;
        try
        {
            var check = Path.Combine(folder, "check");
            // pam_exec writes the password and a NUL to standard input.
            File.WriteAllText(check, """
                #!/bin/bash
                IFS= read -r -d '' typed
                echo "Checked by the test module."
                [ "$typed" = "made-up pässword" ]
                """);
            File.SetUnixFileMode(check, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            // pam_exec fails with a system error; a wrong password is pam_deny's
            // authentication failure, as with pam_unix.
            File.WriteAllText(Path.Combine(folder, PamAuthenticator.Service),
                $"auth [success=1 default=ignore] {module} expose_authtok stdout quiet {check}\n"
                + "auth requisite pam_deny.so\n"
                + "auth required pam_permit.so\n");
            var pam = new PamAuthenticator(folder);
            var user = Account.Current().Login;

            var right = pam.Authenticate(user, Encoding.UTF8.GetBytes("made-up pässword"));
            Assert.Equal(AuthResult.Success, right.Result);
            Assert.Contains("Checked by the test module.", right.Messages);

            var wrong = pam.Authenticate(user, Encoding.UTF8.GetBytes("made-up password"));
            Assert.Equal(AuthResult.Failed, wrong.Result);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void WithoutItsServiceFilePamIsAnErrorNotASuccess()
    {
        Assert.SkipUnless(File.Exists("/usr/lib/libpam.so.0"), "No libpam.");
        var folder = Directory.CreateTempSubdirectory("reika-lock-pam-").FullName;
        try
        {
            var outcome = new PamAuthenticator(folder).Authenticate(Account.Current().Login, "anything"u8);
            Assert.NotEqual(AuthResult.Success, outcome.Result);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
