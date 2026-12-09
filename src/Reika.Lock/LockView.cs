// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Reika.Shell.Desktop;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Lock;

/// <summary>The status line's tone, in the design's order of priority.</summary>
enum StatusTone
{
    /// <summary>The muted prompt.</summary>
    Prompt,
    /// <summary>Verifying (cyan).</summary>
    Busy,
    /// <summary>A wrong password, the wait (danger, an alert).</summary>
    Error,
    /// <summary>Caps Lock (amber).</summary>
    Warning,
}

/// <summary>
/// One screen's lock (the design's <c>LockScreen</c>): the wallpaper under a
/// scanline scrim, the clock and date at the bottom left with now-playing,
/// and either the password panel (on one screen) or the "move the pointer
/// here" plate, over the bottom bar. Notification content never shows.
/// </summary>
sealed class LockView : Panel
{
    readonly StackPanel _left;
    readonly TextBlock _hours = new();
    readonly TextBlock _separator = new() { Text = ":" };
    readonly TextBlock _minutes = new();
    readonly TextBlock _designator = new() { FontSize = 28, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 0, 14) };
    readonly TextBlock _date = new() { FontSize = 20, LineHeight = 26, FontWeight = FontWeight.SemiBold };
    readonly MediaCard _media;
    readonly ChamferBorder _auth;
    readonly TranslateTransform _shake = new();
    readonly TextBlock _status = new() { FontSize = 12, LineHeight = 16, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MinHeight = 16 };
    readonly Button _go;
    readonly Button _hint;
    readonly TextBlock _notifications = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _battery;
    readonly TextBlock _batteryText = new() { VerticalAlignment = VerticalAlignment.Center };
    bool _prompt;

    public LockView(string output, LockModel model)
    {
        OutputName = output;
        Model = model;
        Name = "Lock";
        AutomationProperties.SetName(this, Strings.LockScreen);
        Children.Add(WallpaperOf(model.WallpaperPath));
        Children.Add(new Scrim());

        // The clock, the date, and now playing, at the bottom left.
        foreach (var part in new[] { _hours, _separator, _minutes })
        {
            part.Classes.Add("mono");
            part.Res(TextBlock.FontSizeProperty, "Reika.Type.LockClock.Size");
            part.Res(TextBlock.FontWeightProperty, "Reika.Type.LockClock.Weight");
            part.Res(TextBlock.LetterSpacingProperty, "Reika.Type.LockClock.LetterSpacing");
            // Taller than the type's 112, which cuts the digits off at the bottom.
            part.LineHeight = 132;
        }
        _separator.Res(TextBlock.ForegroundProperty, Ui.Brush("cyan"));
        _designator.Classes.Add("mono");
        var clock = new StackPanel
        {
            Name = "LockClock",
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(-6, -10, 0, -10),
            Children = { _hours, _separator, _minutes, _designator },
        };
        _media = new MediaCard(model.Media) { Margin = new Thickness(0, 16, 0, 0) };
        _left = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(64, 0, 0, 88),
            Spacing = 8,
            Children =
            {
                new TextBlock { Classes = { "label" }, Text = Strings.LockLabel(model.Host).ToUpper(L.Culture) },
                clock,
                _date,
                _media,
            },
        };
        Children.Add(_left);

        // The password panel.
        Field = new PasswordField { Name = "LockPassword", Placeholder = Strings.LockPassword };
        AutomationProperties.SetName(Field, Strings.LockPassword);
        _go = new Button
        {
            Name = "LockGo",
            Classes = { "primary" },
            Width = 42,
            Height = 40,
            Padding = new Thickness(0),
            Content = new Icon { Glyph = "arrow", Size = 18 },
        };
        AutomationProperties.SetName(_go, Strings.LockUnlock);
        _go.Click += (_, _) => Field.RaiseSubmit();
        var field = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { _go, Field } };
        DockPanel.SetDock(_go, Dock.Right);
        var avatar = new ChamferBorder
        {
            Width = 72,
            Height = 72,
            Corners = ChamferCorners.Diagonal,
            Chamfer = 10,
            EdgeThickness = 1,
            Child = new TextBlock
            {
                Text = model.Account.Initial,
                FontSize = 30,
                LineHeight = 36,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            }.Res(TextBlock.ForegroundProperty, Ui.Brush("magenta")),
        }.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-300")).Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("magenta"));
        _auth = new ChamferBorder
        {
            Name = "LockAuth",
            Width = 340,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 96, 0),
            Corners = ChamferCorners.Diagonal,
            EdgeThickness = 1,
            Padding = new Thickness(24, 32, 24, 24),
            RenderTransform = _shake,
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    avatar,
                    new TextBlock { Text = model.Account.Name, FontSize = 20, LineHeight = 26, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
                    field,
                    _status,
                },
            },
        }.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-100"))
            .Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("line-strong"))
            .Res(ChamferBorder.ChamferProperty, "Reika.Radius.Chamfer");
        avatar.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(_auth);

        // The plate of the other screens.
        _hint = new Button
        {
            Name = "LockHint",
            Classes = { "ghost" },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 96, 0),
            Padding = new Thickness(16, 12),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                Children =
                {
                    new Icon { Glyph = "lock", Size = 16, VerticalAlignment = VerticalAlignment.Center }.Res(Icon.ForegroundProperty, Ui.Brush("cyan")),
                    new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = Strings.LockHintTitle, FontWeight = FontWeight.Bold, FontSize = 13 }.Res(TextBlock.ForegroundProperty, Ui.Brush("ink")),
                            new TextBlock { Text = Strings.LockHint, FontWeight = FontWeight.Normal, FontSize = 13 }.Res(TextBlock.ForegroundProperty, Ui.Brush("ink-muted")),
                        },
                    },
                },
            },
        }.Res(Button.BackgroundProperty, Ui.Brush("plate")).Res(Button.BorderBrushProperty, Ui.Brush("line-strong"));
        _hint.Click += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        Children.Add(_hint);

        // The bottom bar.
        _battery = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { new Icon { Glyph = "battery", Size = 16, VerticalAlignment = VerticalAlignment.Center }, _batteryText },
        }.Res(TextElement.ForegroundProperty, Ui.Brush("ink-muted"));
        var bar = new ChamferBorder
        {
            Name = "LockBar",
            Height = 44,
            VerticalAlignment = VerticalAlignment.Bottom,
            Corners = ChamferCorners.None,
            AccentSide = AccentSide.Top,
            AccentThickness = 1,
            Padding = new Thickness(16, 0),
            Child = new DockPanel
            {
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _battery } }.Docked(Dock.Right),
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _notifications } },
                },
            },
        }.Res(ChamferBorder.BackgroundProperty, Ui.Brush("plate")).Res(ChamferBorder.AccentBrushProperty, Ui.Brush("line"));
        TextElement.SetFontSize(bar, 12);
        Children.Add(bar);

        PointerEntered += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        PointerPressed += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        AttachedToVisualTree += (_, _) =>
        {
            model.Changed += OnModel;
            Refresh();
        };
        DetachedFromVisualTree += (_, _) => model.Changed -= OnModel;
        SetPrompt(false);
    }

    public string OutputName { get; }

    public LockModel Model { get; }

    /// <summary>The password field (used only while this view has the prompt).</summary>
    public PasswordField Field { get; }

    /// <summary>The pointer came here, or the plate was clicked: the prompt should move here.</summary>
    public event EventHandler? Activated;

    /// <summary>Whether this screen shows the password panel; else the plate.</summary>
    public bool HasPrompt => _prompt;

    public void SetPrompt(bool prompt)
    {
        _prompt = prompt;
        _auth.IsVisible = prompt;
        _hint.IsVisible = !prompt;
        _media.ShowHere = prompt;
        if (!prompt && Field.Length > 0)
        {
            Field.Clear();
            Log.Write($"lock: a half-typed password on {OutputName} cleared");
        }
    }

    /// <summary>The status line, and whether the panel takes input.</summary>
    public void SetStatus(string text, StatusTone tone, bool enabled)
    {
        _status.Text = text;
        _status.Res(TextBlock.ForegroundProperty, Ui.Brush(tone switch
        {
            StatusTone.Busy => "cyan",
            StatusTone.Error => "danger",
            StatusTone.Warning => "amber",
            _ => "ink-muted",
        }));
        AutomationProperties.SetLiveSetting(_status, tone == StatusTone.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        Field.IsEnabled = enabled;
        _go.IsEnabled = enabled;
    }

    /// <summary>The design's short shake of a wrong password.</summary>
    public void Shake()
    {
        Field.Invalid = true;
        var step = 0;
        Avalonia.Threading.DispatcherTimer.Run(() =>
        {
            step++;
            _shake.X = step >= 6 ? 0 : step % 2 == 1 ? -8 : 8;
            return step < 6;
        }, TimeSpan.FromMilliseconds(53));
    }

    void OnModel(object? sender, EventArgs e) => Refresh();

    /// <summary>The clock, the bar, from the model.</summary>
    void Refresh()
    {
        var now = Model.Now;
        var culture = L.Culture;
        _hours.Text = now.ToString(Model.Clock24 ? Strings.LockHours24 : Strings.LockHours12, culture);
        _minutes.Text = now.ToString(Strings.LockMinutes, culture);
        _designator.Text = Model.Clock24 ? "" : now.ToString(Strings.LockDesignator, culture);
        _designator.IsVisible = !Model.Clock24;
        // The design's blink: two seconds, half of it shown.
        _separator.Opacity = now.Second % 2 == 0 ? 1 : 0;
        AutomationProperties.SetName(_left, now.ToString("t", culture));
        _date.Text = now.ToString(Strings.LockDate, culture);
        _notifications.Text = Model.Notifications is int count and > 0 ? Strings.LockNotifications(count) : "";
        _notifications.IsVisible = Model.Notifications is > 0;
        _battery.IsVisible = Model.Battery is not null;
        _batteryText.Text = Model.Battery is { } percent ? Strings.LockBattery(percent) : "";
    }

    /// <summary>The user's wallpaper when it can be read, else Reika's own.</summary>
    static Control WallpaperOf(string path)
    {
        if (path.Length > 0)
        {
            try
            {
                return new Image { Source = new Bitmap(path), Stretch = Stretch.UniformToFill };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                Log.Write($"lock: wallpaper {path} cannot be shown ({e.Message}); Reika's own instead");
            }
        }
        return new Wallpaper();
    }
}

/// <summary>The design's scrim: <c>scrim</c> with a 1 px <c>scanline</c> every 4 px.</summary>
sealed class Scrim : Control
{
    public Scrim() => IsHitTestVisible = false;

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (this.BrushOf("scrim") is { } scrim)
            context.FillRectangle(scrim, bounds);
        if (this.BrushOf("scanline") is not { } line)
            return;
        // On whole device pixels, from the bottom as CSS's 0deg gradient.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var step = 4 / scale * Math.Max(1, Math.Round(scale));
        var thickness = 1 / scale * Math.Max(1, Math.Round(scale));
        for (var y = bounds.Height - thickness; y > -thickness; y -= step)
            context.FillRectangle(line, new Rect(0, y, bounds.Width, thickness));
    }
}
