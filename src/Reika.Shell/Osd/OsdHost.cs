// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Audio;
using Reika.Services.Power;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI.Controls;

namespace Reika.Shell.Osd;

/// <summary>What an OSD shows.</summary>
enum OsdKind
{
    Volume,
    Microphone,
    Brightness,
    Text,
}

/// <summary>
/// The on-screen display (the design's <c>Osd</c>): one at a time, on the
/// screen with the pointer, centered 40 px from the panel's edge, for 1.6 s;
/// a new change replaces the one shown and starts the time again. It shows
/// what changed, whoever changed it: the output's and the microphone's
/// level and mute, the backlight, and the desktop. The keys keep working
/// while the shell is down. Use on the UI thread.
/// </summary>
static class OsdHost
{
    public static readonly TimeSpan Time = TimeSpan.FromMilliseconds(1600);

    static ShellWindow? _window;
    static OsdCard? _card;
    static readonly DispatcherTimer s_timer = new() { Interval = Time };
    static AudioWatcher? _audio;
    static BacklightWatcher? _backlight;
    static string? _desktop;

    /// <summary>For tests and logs: what was shown last.</summary>
    internal static string Last { get; private set; } = "";

    public static void Start(string[] args)
    {
        s_timer.Tick += (_, _) => Hide();
        if (!args.Contains("--no-audio"))
        {
            _audio = new AudioWatcher(SynchronizationContext.Current, "Reika shell", Program.Option(args, "--audio-server"));
            _audio.Diagnostic += (_, what) => Log.Write($"audio: {what}");
            _audio.Changed += (_, e) => OnAudio(e.Previous, e.Current);
            if (!_audio.Start())
                Log.Write("audio: not watched");
        }
        _backlight = Program.Option(args, "--backlights") is { } root
            ? new BacklightWatcher(SynchronizationContext.Current, root)
            : new BacklightWatcher(SynchronizationContext.Current);
        _backlight.Changed += (_, _) =>
        {
            if (_backlight.Level is { } level)
                ShowLevel(OsdKind.Brightness, level, false);
        };
        Log.Write(_backlight.Start() ? $"backlight: {_backlight.Device}, {_backlight.Level} %" : "backlight: none");
        _desktop = ActiveDesktop();
        ShellWindows.DesktopsChanged += (_, _) => OnDesktops();
    }

    /// <summary>A level changed on the same device; not when a device comes, goes, or becomes the default.</summary>
    static void OnAudio(AudioLevels previous, AudioLevels current)
    {
        if (Changed(previous.Output, current.Output) is { } output)
            ShowLevel(OsdKind.Volume, output.Volume, output.Muted);
        else if (Changed(previous.Input, current.Input) is { } input)
            ShowLevel(OsdKind.Microphone, input.Volume, input.Muted);
    }

    static AudioDevice? Changed(AudioDevice? before, AudioDevice? now) =>
        before is not null && now is not null && before.Name == now.Name
            && (before.Volume != now.Volume || before.Muted != now.Muted) ? now : null;

    static string? ActiveDesktop() =>
        ShellWindows.Desktops.FirstOrDefault(d => d.Active) is { } d
            ? Pager.Named(d) ? Strings.ShellTaskDesktop(d.Number, d.Name) : Strings.ShellTaskDesktopNumber(d.Number)
            : null;

    static void OnDesktops()
    {
        var now = ActiveDesktop();
        if (now == _desktop)
            return;
        var before = _desktop;
        _desktop = now;
        // Not for the first list, nor when the desktops go.
        if (before is not null && now is not null)
            ShowText("grid", now);
    }

    public static void ShowLevel(OsdKind kind, int value, bool muted) =>
        Show(kind, value, muted, null, null);

    public static void ShowText(string icon, string text) =>
        Show(OsdKind.Text, 0, false, icon, text);

    static void Show(OsdKind kind, int value, bool muted, string? icon, string? text)
    {
        Last = kind == OsdKind.Text ? $"text {text}" : $"{kind.ToString().ToLowerInvariant()} {value}{(muted ? " muted" : "")}";
        Log.Write($"osd: {Last}");
        if (!ShellWindow.IsSupported || Program.Options.Contains("--no-osd"))
            return;
        if (_window is null || _card is null)
        {
            _card = new OsdCard();
            _window = Window(_card);
            var window = _window;
            window.Closed += (_, _) =>
            {
                if (_window != window)
                    return;
                _window = null;
                _card = null;
                s_timer.Stop();
            };
            _card.Set(kind, value, muted, icon, text);
            window.Show();
        }
        else
            _card.Set(kind, value, muted, icon, text);
        s_timer.Stop();
        s_timer.Start();
    }

    static void Hide()
    {
        s_timer.Stop();
        if (_window is { } window)
        {
            _window = null;
            _card = null;
            window.Close();
        }
    }

    static ShellWindow Window(OsdCard card)
    {
        var edge = ShellHost.Settings.Edge;
        var window = new ShellWindow(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            // Only the panel's edge: centered along it.
            Edges = edge switch
            {
                PanelEdge.Top => ShellEdges.Top,
                PanelEdge.Left => ShellEdges.Left,
                PanelEdge.Right => ShellEdges.Right,
                _ => ShellEdges.Bottom,
            },
            Width = 300,
            Height = 60,
            // Clear of the panel, which keeps its zone: 40 px from it.
            Margin = edge switch
            {
                PanelEdge.Top => new Thickness(0, 40, 0, 0),
                PanelEdge.Left => new Thickness(40, 0, 0, 0),
                PanelEdge.Right => new Thickness(0, 0, 40, 0),
                _ => new Thickness(0, 0, 0, 40),
            },
            Keyboard = ShellKeyboard.None,
            Namespace = "reika-osd",
            Output = null,
        })
        {
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent,
            SizeToContent = SizeToContent.WidthAndHeight,
            Content = card,
            // Clicks go through to what is under it.
            IsHitTestVisible = false,
        };
        return window;
    }

    public static void Stop()
    {
        Hide();
        _audio?.Dispose();
        _backlight?.Dispose();
    }
}

/// <summary>
/// The OSD's card: the icon, 20 ticks of 5 % lit in cyan, and the value in
/// mono; muted, an amber edge, icon, and MUTE, with the ticks keeping the
/// level in ink-muted; or an icon and a line of text.
/// </summary>
sealed class OsdCard : ChamferBorder
{
    readonly Icon _icon = new() { Size = 22, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _ticks = new() { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _value = new() { Name = "OsdValue", Classes = { "mono" }, FontSize = 14, LineHeight = 18, Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _text = new() { Name = "OsdText", FontSize = 14, LineHeight = 18, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };

    public OsdCard()
    {
        Name = "Osd";
        Margin = new Thickness(8);
        Padding = new Thickness(16, 10);
        this.Res(BackgroundProperty, Ui.Brush("surface-100"));
        this.Res(EdgeBrushProperty, Ui.Brush("line-strong"));
        EdgeThickness = 1;
        Corners = ChamferCorners.TopRight;
        this.Res(ChamferProperty, "Reika.Radius.ChamferSm");
        AccentSide = AccentSide.Top;
        AccentThickness = 2;
        for (var i = 0; i < 20; i++)
            _ticks.Children.Add(new Border { Width = 8, Height = 14 });
        Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { _icon, _ticks, _value, _text } };
    }

    public void Set(OsdKind kind, int value, bool muted, string? icon, string? text)
    {
        var level = Math.Clamp(value, 0, 100);
        var isText = kind == OsdKind.Text;
        muted = muted || (kind == OsdKind.Volume && level == 0);
        var tone = muted ? "amber" : "cyan";
        this.Res(AccentBrushProperty, Ui.Brush(tone));
        _icon.Res(Icon.ForegroundProperty, Ui.Brush(tone));
        _icon.Glyph = icon ?? kind switch
        {
            OsdKind.Volume => muted ? "mute" : "volume",
            OsdKind.Microphone => muted ? "mute" : "mic",
            OsdKind.Brightness => "brightness",
            _ => "bell",
        };
        _ticks.IsVisible = _value.IsVisible = !isText;
        _text.IsVisible = isText;
        _text.Text = text ?? "";
        var lit = (int)Math.Round(level / 5.0);
        for (var i = 0; i < _ticks.Children.Count; i++)
        {
            var tick = (Border)_ticks.Children[i];
            tick.Res(Border.BackgroundProperty, Ui.Brush(i < lit ? muted ? "ink-muted" : "cyan" : "surface-400"));
        }
        _value.Text = muted ? Strings.ShellOsdMute : level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _value.Res(TextBlock.ForegroundProperty, Ui.Brush(muted ? "amber" : "ink"));
        var name = kind switch
        {
            OsdKind.Volume => Strings.ShellOsdVolume,
            OsdKind.Microphone => Strings.ShellOsdMicrophone,
            OsdKind.Brightness => Strings.ShellOsdBrightness,
            _ => "",
        };
        Avalonia.Automation.AutomationProperties.SetName(this, isText ? text ?? "" : muted ? Strings.ShellOsdMuted(name) : Strings.ShellOsdLevel(name, level));
        Avalonia.Automation.AutomationProperties.SetLiveSetting(this, Avalonia.Automation.AutomationLiveSetting.Polite);
    }
}
