// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Audio;
using Reika.Shell.Panels;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Audio;

/// <summary>
/// The tray's audio popup (the design's <c>VolumeApplet</c>): the output
/// devices as a radio list with diamond markers, the output's and the
/// microphone's levels, and a level per program. Its own changes show no
/// OSD: the popup is the feedback.
/// </summary>
sealed class VolumeApplet : ShellApplet
{
    readonly AudioMixer _mixer;
    readonly StackPanel _devices = new() { Name = "Outputs" };
    readonly TextBlock _outputs = Section(() => Strings.ShellAudioOutput);
    readonly LevelRow _output = new("Output", "volume", canMute: true);
    readonly LevelRow _input = new("Microphone", "mic", canMute: true);
    readonly StackPanel _programs = new() { Name = "Programs" };
    readonly TextBlock _nothing = new() { Name = "NothingPlaying", Classes = { "muted" }, Margin = new Thickness(0, 4) };
    readonly TextBlock _noServer = new() { Name = "NoAudioServer", Classes = { "muted" }, Margin = new Thickness(0, 8) };
    readonly StackPanel _body;
    readonly Dictionary<uint, LevelRow> _streams = [];

    public VolumeApplet(PanelWindow panel, Control at, AudioMixer mixer)
        : base(panel, at, "VolumeApplet", "volume", 340, () => Strings.ShellAudio, "audio")
    {
        _mixer = mixer;
        _output.LevelChanged += (_, level) => With(_mixer.State.Levels.Output, d => _mixer.SetVolume(d, level));
        _output.MuteChanged += (_, muted) => With(_mixer.State.Levels.Output, d => _mixer.SetMute(d, muted));
        _input.LevelChanged += (_, level) => With(_mixer.State.Levels.Input, d => _mixer.SetVolume(d, level));
        _input.MuteChanged += (_, muted) => With(_mixer.State.Levels.Input, d => _mixer.SetMute(d, muted));
        _body = new StackPanel
        {
            Spacing = 4,
            Children = { _outputs, _devices, _output, _input, Section(() => Strings.ShellAudioPrograms), _programs, _nothing },
        };
        Applet.Content = new StackPanel { Children = { _noServer, _body } };
        SettingsLink("SoundSettings", "sound", () => Strings.ShellAudioSettings);
        Refresh();
    }

    static TextBlock Section(Func<string> text)
    {
        var section = new TextBlock { Classes = { "label" }, Margin = new Thickness(0, 8, 0, 2) };
        section.Bind(TextBlock.TextProperty, L.Observe(text));
        return section;
    }

    static void With(AudioDevice? device, Action<AudioDevice> act)
    {
        if (device is not null)
            act(device);
    }

    protected override void OnOpened()
    {
        Osd.OsdHost.AudioQuiet++;
        _mixer.StateChanged += OnState;
        L.LanguageChanged += OnState;
        Refresh();
    }

    protected override void OnClosed()
    {
        Osd.OsdHost.AudioQuiet--;
        _mixer.StateChanged -= OnState;
        L.LanguageChanged -= OnState;
    }

    void OnState(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        var state = _mixer.State;
        _noServer.Text = Strings.ShellAudioNoServer;
        _noServer.IsVisible = !_mixer.Connected;
        _body.IsVisible = _mixer.Connected;
        if (!_mixer.Connected)
            return;
        RefreshDevices(state);
        Level(_output, Strings.ShellAudioOutput, state.Levels.Output);
        Level(_input, Strings.ShellAudioMicrophone, state.Levels.Input);
        RefreshPrograms(state);
    }

    void Level(LevelRow row, string label, AudioDevice? device)
    {
        row.IsVisible = device is not null;
        if (device is null)
            return;
        row.Label = label;
        row.MutedText = Strings.ShellAudioMuted;
        row.MuteName = muted => muted ? Strings.ShellAudioUnmute(label) : Strings.ShellAudioMute(label);
        row.Set(device.Volume, device.Muted);
    }

    void RefreshDevices(AudioState state)
    {
        _devices.Children.Clear();
        // One output needs no choice.
        _outputs.IsVisible = _devices.IsVisible = state.Outputs.Count > 1;
        if (state.Outputs.Count <= 1)
            return;
        foreach (var device in state.Outputs)
            _devices.Children.Add(DeviceRow(device, device.Name == state.DefaultOutput));
    }

    Button DeviceRow(AudioDevice device, bool chosen)
    {
        var marker = new Border
        {
            Width = 10,
            Height = 10,
            Margin = new Thickness(2, 0),
            BorderThickness = new Thickness(chosen ? 0 : 1),
            RenderTransform = new RotateTransform(45),
            VerticalAlignment = VerticalAlignment.Center,
        };
        marker.Res(Border.BorderBrushProperty, Ui.Brush("line-strong"));
        if (chosen)
            marker.Res(Border.BackgroundProperty, Ui.Brush("cyan"));
        var title = new TextBlock { Text = device.Description, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        // Ink, not the ghost button's cyan: the marker shows the choice.
        title.Res(TextBlock.ForegroundProperty, Ui.Brush("ink"));
        var text = new StackPanel { Children = { title } };
        if (device.Port.Length > 0 && device.Port != device.Description)
            text.Children.Add(new TextBlock { Text = device.Port, Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis });
        var row = new Button
        {
            Name = "Output " + device.Name,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { marker, text } },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 6),
        };
        row.Classes.Add("ghost");
        row.Classes.Add("device");
        Avalonia.Automation.AutomationProperties.SetName(row, device.Description);
        row.Click += (_, _) =>
        {
            if (!chosen)
                _mixer.SetDefault(device);
        };
        return row;
    }

    void RefreshPrograms(AudioState state)
    {
        var streams = state.Streams.Where(s => s.CanChange).ToList();
        foreach (var gone in _streams.Keys.Except(streams.Select(s => s.Index)).ToList())
        {
            _programs.Children.Remove(_streams[gone]);
            _streams.Remove(gone);
        }
        foreach (var stream in streams)
        {
            if (!_streams.TryGetValue(stream.Index, out var row))
            {
                var index = stream.Index;
                row = new LevelRow("Program " + index, "tracks", canMute: true);
                row.LevelChanged += (_, level) => WithStream(index, s => _mixer.SetVolume(s, level));
                row.MuteChanged += (_, muted) => WithStream(index, s => _mixer.SetMute(s, muted));
                _streams[index] = row;
                _programs.Children.Add(row);
            }
            var label = stream.Program;
            row.Label = label;
            row.MutedText = Strings.ShellAudioMuted;
            row.MuteName = muted => muted ? Strings.ShellAudioUnmute(label) : Strings.ShellAudioMute(label);
            row.Set(stream.Volume, stream.Muted);
        }
        _nothing.Text = Strings.ShellAudioNoPrograms;
        _nothing.IsVisible = streams.Count == 0;
    }

    void WithStream(uint index, Action<AudioStream> act)
    {
        if (_mixer.State.Streams.FirstOrDefault(s => s.Index == index) is { } stream)
            act(stream);
    }
}
