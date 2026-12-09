// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Input;
using Reika.Services.Audio;
using Reika.Shell.Panels;
using Reika.Shell.Tray;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Audio;

/// <summary>
/// Reika's tray item for audio: the speaker (crossed when muted), the
/// level in its tooltip. Click opens the volume applet; scrolling changes
/// the output's level by 5 % without opening it, and the OSD shows it;
/// middle click mutes. Hidden while no audio server answers.
/// </summary>
sealed class VolumeButton : AppletButton
{
    const int Step = 5;
    readonly AudioMixer _mixer;

    public VolumeButton(PanelWindow panel, AudioMixer mixer) : base(panel, "Volume", "volume")
    {
        _mixer = mixer;
        AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (_mixer.State.Levels.Output is not { } output)
                return;
            var delta = e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X;
            if (delta == 0)
                return;
            // From the level shown, so steps land on multiples of 5.
            var next = (int)(Math.Round(output.Volume / (double)Step) + Math.Sign(delta)) * Step;
            _mixer.SetVolume(output, Math.Clamp(next, 0, Math.Max(100, output.Volume)));
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Bubble);
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Middle && _mixer.State.Levels.Output is { } output)
                _mixer.SetMute(output, !output.Muted);
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _mixer.StateChanged += OnChanged;
        L.LanguageChanged += OnChanged;
        Refresh();
    }

    protected override ShellApplet CreateApplet() => new VolumeApplet(Panel, this, _mixer);

    protected override void Detach()
    {
        _mixer.StateChanged -= OnChanged;
        L.LanguageChanged -= OnChanged;
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        IsVisible = _mixer.Connected;
        var output = _mixer.State.Levels.Output;
        var muted = output is null || output.Muted || output.Volume == 0;
        Glyph.Glyph = muted ? "mute" : "volume";
        Describe(output is null || output.Muted ? Strings.ShellAudioTipMuted : Strings.ShellAudioTip(output.Volume));
    }
}
