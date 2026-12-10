// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Reika.Shell.Power;

namespace Reika.Lock.Tests;

/// <summary>
/// Tests that run libpam in this process, alone: no other test runs beside
/// them. pam_exec sets SIGCHLD to its default while its program runs and
/// then puts back what it found. A child of another test that ends meanwhile
/// is not reaped until another child ends; and if .NET installs its own
/// SIGCHLD handler meanwhile (at this process's first <c>Process.Start</c>),
/// pam_exec takes it away for good: no child is reaped again and every
/// <c>WaitForExit</c> waits forever.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PamCollection
{
    public const string Name = "PAM";
}

/// <summary>The lock's PAM conversation, with the real libpam.</summary>
[Collection(PamCollection.Name)]
public sealed class PamTests
{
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
