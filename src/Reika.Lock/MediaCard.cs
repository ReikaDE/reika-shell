// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.UI.Controls;

namespace Reika.Lock;

/// <summary>
/// Now playing (the design's <c>rk-lock-media</c>): the track and its
/// artist, with previous, play or pause, and next, which stay usable while
/// locked. Only on the screen with the password panel, and only while a
/// player plays or is paused.
/// </summary>
sealed class MediaCard : ChamferBorder
{
    readonly NowPlaying _source;
    readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 16 };
    readonly TextBlock _artist = new() { Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 16 };
    readonly Button _previous, _playPause, _next;
    readonly PlayGlyph _playGlyph = new();
    bool _here;

    public MediaCard(NowPlaying source)
    {
        _source = source;
        Name = "LockMedia";
        Width = 320;
        HorizontalAlignment = HorizontalAlignment.Left;
        Corners = ChamferCorners.Diagonal;
        EdgeThickness = 1;
        Padding = new Thickness(12, 8);
        this.Res(BackgroundProperty, Ui.Brush("surface-100"));
        this.Res(EdgeBrushProperty, Ui.Brush("line-strong"));
        this.Res(ChamferProperty, "Reika.Radius.ChamferSm");
        _previous = Control("LockMediaPrevious", new Icon { Glyph = "prev", Size = 14 }, Strings.LockMediaPrevious, "Previous");
        _playPause = Control("LockMediaPlayPause", _playGlyph, Strings.LockMediaPlay, "PlayPause");
        _next = Control("LockMediaNext", new Icon { Glyph = "next", Size = 14 }, Strings.LockMediaNext, "Next");
        var note = new Border
        {
            Width = 32,
            Height = 32,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Icon { Glyph = "tracks", Size = 18 }.Res(Icon.ForegroundProperty, Ui.Brush("cyan")),
        }.Res(Border.BackgroundProperty, Ui.Brush("surface-300"));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _artist } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _previous, _playPause, _next } };
        var row = new DockPanel { Children = { note.Docked(Dock.Left), buttons.Docked(Dock.Right), text } };
        note.Margin = new Thickness(0, 0, 8, 0);
        buttons.Margin = new Thickness(8, 0, 0, 0);
        TextElement.SetFontSize(row, 13);
        Child = row;
        AttachedToVisualTree += (_, _) =>
        {
            _source.Changed += OnChanged;
            Show();
        };
        DetachedFromVisualTree += (_, _) => _source.Changed -= OnChanged;
        Show();
    }

    /// <summary>Whether this screen shows now playing (the one with the password panel).</summary>
    public bool ShowHere
    {
        get => _here;
        set
        {
            _here = value;
            Show();
        }
    }

    Button Control(string name, Control glyph, string label, string member)
    {
        var button = new Button { Name = name, Width = 28, Height = 28, Content = glyph };
        // From the application: the card is in no window yet.
        if (Application.Current?.TryGetResource("Reika.HeaderButton", null, out var theme) == true)
            button.Theme = theme as Avalonia.Styling.ControlTheme;
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => _source.Send(member);
        return button;
    }

    void OnChanged(object? sender, EventArgs e) => Show();

    void Show()
    {
        var track = _source.Current;
        IsVisible = _here && track is not null;
        if (track is null)
            return;
        _title.Text = track.Title;
        _artist.Text = track.Artist;
        _artist.IsVisible = track.Artist.Length > 0;
        _previous.IsEnabled = track.CanPrevious;
        _next.IsEnabled = track.CanNext;
        _playPause.IsEnabled = track.CanPlayPause;
        _playGlyph.Playing = track.Playing;
        AutomationProperties.SetName(_playPause, track.Playing ? Strings.LockMediaPause : Strings.LockMediaPlay);
    }
}

/// <summary>Play or pause, drawn as the toolkit's glyphs are (which have neither).</summary>
sealed class PlayGlyph : Control
{
    static readonly Geometry Play = Geometry.Parse("M7 5l12 7-12 7z");
    static readonly Geometry Pause = Geometry.Parse("M7 5h3v14H7z M14 5h3v14h-3z");

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<PlayGlyph>();

    bool _playing;

    public PlayGlyph()
    {
        Width = Height = 14;
    }

    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    /// <summary>Playing shows pause; else play.</summary>
    public bool Playing
    {
        get => _playing;
        set
        {
            _playing = value;
            InvalidateVisual();
        }
    }

    static PlayGlyph() => AffectsRender<PlayGlyph>(ForegroundProperty);

    public override void Render(DrawingContext context)
    {
        if (Foreground is not { } brush)
            return;
        var scale = Bounds.Width / 24;
        var pen = new Pen(brush, 1.5, lineCap: PenLineCap.Square, lineJoin: PenLineJoin.Miter);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
            context.DrawGeometry(null, pen, _playing ? Pause : Play);
    }
}
