// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Audio;

namespace Reika.Shell.Audio;

/// <summary>
/// The shell's one connection to the audio server, shared by the OSD and
/// the volume applet. <c>--no-audio</c> leaves it out; <c>--audio-server
/// ADDRESS</c> picks a server other than the session's. Use on the UI
/// thread.
/// </summary>
static class ShellAudio
{
    /// <summary>The mixer; null with <c>--no-audio</c> or without libpulse.</summary>
    public static AudioMixer? Mixer { get; private set; }

    public static void Start(string[] args)
    {
        if (args.Contains("--no-audio"))
            return;
        var mixer = new AudioMixer(SynchronizationContext.Current, "Reika shell", Program.Option(args, "--audio-server"));
        mixer.Diagnostic += (_, what) => Log.Write($"audio: {what}");
        if (!mixer.Start())
        {
            Log.Write("audio: not watched");
            mixer.Dispose();
            return;
        }
        Mixer = mixer;
    }

    public static void Stop()
    {
        Mixer?.Dispose();
        Mixer = null;
    }
}
