// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;

namespace Reika.Lock;

/// <summary>Who is logged in: the login name for PAM, and the name to show.</summary>
sealed record Account(string Login, string Name)
{
    [StructLayout(LayoutKind.Sequential)]
    unsafe struct Passwd
    {
        public byte* Name;
        public byte* Password;
        public uint Uid;
        public uint Gid;
        public byte* Gecos;
        public byte* Dir;
        public byte* Shell;
    }

    [DllImport("libc", EntryPoint = "getuid")]
    static extern uint GetUid();

    [DllImport("libc", EntryPoint = "getpwuid_r")]
    static extern unsafe int GetPwUid(uint uid, Passwd* entry, byte* buffer, nuint size, Passwd** result);

    /// <summary>
    /// The process's user from the password database (by its uid, not the
    /// environment), and the real name from its comment when there is one.
    /// </summary>
    public static unsafe Account Current()
    {
        var buffer = new byte[16384];
        Passwd entry;
        Passwd* found = null;
        fixed (byte* b = buffer)
        {
            if (GetPwUid(GetUid(), &entry, b, (nuint)buffer.Length, &found) == 0 && found is not null)
            {
                var login = Marshal.PtrToStringUTF8((nint)entry.Name) ?? "";
                var gecos = entry.Gecos is null ? "" : Marshal.PtrToStringUTF8((nint)entry.Gecos) ?? "";
                return new Account(login, NameOf(login, gecos));
            }
        }
        return new Account(Environment.UserName, Environment.UserName);
    }

    /// <summary>The comment's first field (the full name), else the login name.</summary>
    internal static string NameOf(string login, string gecos)
    {
        var name = gecos.Split(',')[0].Trim();
        return name.Length > 0 ? name : login;
    }

    /// <summary>The avatar's letter.</summary>
    public string Initial => Name.Length == 0 ? "?" : char.IsSurrogate(Name[0]) && Name.Length > 1
        ? Name[..2] : Name[..1].ToUpperInvariant();
}
