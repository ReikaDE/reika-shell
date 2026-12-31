# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The fingerprint reader, in a line below the password: on the lock screen
# and in the authentication prompt. Either one is enough.

finger-ready = Or use the fingerprint reader
finger-again = Finger not read. Try again.
# $left: wrong fingers before only the password works.
finger-wrong = Finger not recognized. { $left ->
        [one] One try left.
       *[other] { $left } tries left.
    }
finger-off = Too many wrong fingers. Use your password.
# The reader is off, as nobody has been here for a while.
finger-resting = Press any key to use the fingerprint reader
finger-unavailable = The fingerprint reader cannot be used now
