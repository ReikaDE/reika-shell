# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The authentication prompt (polkit): a program asks to do something that
# needs administrator rights. The title comes from polkit and the program;
# the shell adds only the tag, the program's name, and the status line.

auth-tag = Administrator access
# $program: the program's name.
auth-asking = { $program } is asking for permission
# What pkexec will run. $command: the command line.
auth-runs = Runs { $command }
auth-identity = Authenticate as
# $login: an account's login name.
auth-you = { $login } (you)
auth-password = Password
# $login: the account whose password is asked for.
auth-password-for = Password for { $login }
auth-prompt = Enter the password for { $login } to continue.
auth-verifying = Verifying…
auth-granted = Access granted
auth-wrong = Wrong password. { $left ->
        [one] One try left.
       *[other] { $left } tries left.
    }
# $program: the program's name.
auth-failed = Authentication failed. { $program } was not given access.
auth-error = The password cannot be checked now.
auth-caps-lock = Caps Lock is on
auth-details = Details
auth-hide-details = Hide details
auth-cancel = Cancel
auth-authenticate = Authenticate
auth-action = Action
auth-vendor = Vendor
auth-program = Program
auth-process = Process
# $pid: the process's id; $user: who started it.
auth-process-by = PID { $pid } · started by { $user }
auth-process-pid = PID { $pid }
