// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Notifications;
using Reika.Shell.Panels;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Notifications;

/// <summary>A notification's tone: the color of its top edge and icon, always with words.</summary>
enum NotificationTone
{
    Info,
    Attention,
    Success,
    Danger,
}

/// <summary>
/// One notification, as the design's <c>Notification</c> draws it on
/// screen (a card with the program, the time, the title, the body, up to
/// two buttons, and ×), or as a row of the history (smaller, on
/// surface-300, without buttons). A click on it is its default action.
/// </summary>
sealed class NotificationCard : ChamferBorder
{
    /// <summary>The on-screen card's width.</summary>
    public const double CardWidth = 340;

    readonly bool _history;
    readonly Decorator _tile = new() { Width = 32, Height = 32 };
    readonly IconView _picture = new();
    readonly Icon _glyph = new() { Glyph = "bell", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public NotificationCard(Notification notification, bool history)
    {
        Notification = notification;
        _history = history;
        Name = $"{(history ? "History" : "Notification")}-{notification.Id}";
        Tone = ToneOf(notification);
        Padding = history ? new Thickness(8) : new Thickness(12);
        this.Res(BackgroundProperty, Ui.Brush(history ? "surface-300" : "surface-100"));
        if (!history)
        {
            this.Res(EdgeBrushProperty, Ui.Brush("line-strong"));
            EdgeThickness = 1;
            Corners = ChamferCorners.TopRight;
            this.Res(ChamferProperty, "Reika.Radius.ChamferSm");
            Width = CardWidth;
        }
        AccentSide = AccentSide.Top;
        AccentThickness = 2;
        this.Res(AccentBrushProperty, Ui.Brush(history && Tone == NotificationTone.Info ? "line-strong" : ToneToken(Tone)));
        Cursor = notification.HasDefaultAction ? new Cursor(StandardCursorType.Hand) : Cursor.Default;

        // The tile: the picture, or the bell in the tone's color.
        var size = history ? 16 : 18;
        _glyph.Size = size;
        _glyph.Res(Icon.ForegroundProperty, Ui.Brush(ToneToken(Tone)));
        _picture.Width = _picture.Height = notification.Image is null ? size : 32;
        _picture.HorizontalAlignment = HorizontalAlignment.Center;
        _picture.VerticalAlignment = VerticalAlignment.Center;
        var tileFrame = new Border { Width = 32, Height = 32, Child = _tile, VerticalAlignment = VerticalAlignment.Top };
        tileFrame.Res(Border.BackgroundProperty, Ui.Brush(history ? "surface-200" : "surface-300"));

        var app = new TextBlock
        {
            Text = AppName(notification),
            Classes = { "label" },
            TextTrimming = TextTrimming.CharacterEllipsis,
        }.AsData();
        app.Res(TextBlock.ForegroundProperty, Ui.Brush("ink-muted"));
        var time = new TextBlock { Text = Time(notification), Classes = { "mono" }, FontSize = 11, LineHeight = 14, VerticalAlignment = VerticalAlignment.Center };
        time.Res(TextBlock.ForegroundProperty, Ui.Brush("ink-muted"));
        var meta = new DockPanel { Margin = history ? default : new Thickness(0, 0, 22, 0) };
        DockPanel.SetDock(time, Dock.Right);
        meta.Children.Add(time);
        meta.Children.Add(app);

        var title = new TextBlock
        {
            Text = notification.Summary,
            FontWeight = FontWeight.SemiBold,
            FontSize = history ? 13 : 14,
            LineHeight = history ? 18 : 20,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
        }.AsData();
        var text = new StackPanel { Spacing = 2, Children = { meta, title } };
        if (Body(notification.Body, history ? 2 : 4) is { } body)
            text.Children.Add(body);
        if (!history && notification.Actions.Count > 0 && NotificationCenter.IsOpen(notification.Id))
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var (action, i) in notification.Actions.Take(2).Select((a, i) => (a, i)))
            {
                var button = new Button { Name = $"Action-{action.Key}", Content = action.Label };
                button.Classes.Add("small");
                if (i > 0)
                    button.Classes.Add("ghost");
                var key = action.Key;
                button.Click += (_, e) =>
                {
                    e.Handled = true;
                    NotificationCenter.Invoke(notification.Id, key);
                };
                actions.Children.Add(button);
            }
            text.Children.Add(actions);
        }

        var dismiss = new Button { Name = "Dismiss", Content = new Icon { Glyph = "close", Size = 12 }, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Top };
        dismiss.Res(ThemeProperty, "Reika.HeaderButton");
        dismiss.Bind(ToolTip.TipProperty, L.Observe(() => Strings.ShellNotificationsDismiss));
        dismiss.Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellNotificationsDismiss));
        dismiss.Click += (_, e) =>
        {
            e.Handled = true;
            Dismissed?.Invoke(this, EventArgs.Empty);
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,*,Auto"), ColumnSpacing = history ? 12 : 12 };
        Grid.SetColumn(tileFrame, 0);
        Grid.SetColumn(text, 1);
        Grid.SetColumn(dismiss, 2);
        grid.Children.Add(tileFrame);
        grid.Children.Add(text);
        if (history)
            grid.Children.Add(dismiss);
        else
        {
            // Over the corner, as the design's rk-note-x.
            Grid.SetColumnSpan(text, 2);
            dismiss.HorizontalAlignment = HorizontalAlignment.Right;
            dismiss.Margin = new Thickness(0, -6, -4, 0);
            grid.Children.Add(dismiss);
        }
        Child = grid;
        Avalonia.Automation.AutomationProperties.SetName(this, $"{AppName(notification)}: {notification.Summary}");

        PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && notification.HasDefaultAction)
            {
                e.Handled = true;
                Activated?.Invoke(this, EventArgs.Empty);
            }
            else if (e.InitialPressMouseButton == MouseButton.Middle)
            {
                e.Handled = true;
                Dismissed?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public Notification Notification { get; }

    public NotificationTone Tone { get; }

    /// <summary>× or a middle click.</summary>
    public event EventHandler? Dismissed;

    /// <summary>A click on the card with a default action.</summary>
    public event EventHandler? Activated;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ShellHost.IconsChanged += OnIcons;
        RefreshPicture();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ShellHost.IconsChanged -= OnIcons;
        base.OnDetachedFromVisualTree(e);
    }

    void OnIcons(object? sender, EventArgs e) => RefreshPicture();

    void RefreshPicture()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return;
        var tint = this.BrushOf(ToneToken(Tone)) is ISolidColorBrush b ? b.Color : Colors.White;
        var bitmap = NotificationPictures.For(Notification, (int)_glyph.Size, (int)Math.Ceiling(top.RenderScaling), tint);
        _picture.Source = bitmap;
        _tile.Child = bitmap is null ? _glyph : _picture;
    }

    /// <summary>The tone: critical is attention; categories that end in error or success say so.</summary>
    public static NotificationTone ToneOf(Notification n)
    {
        var category = n.Category;
        if (category.EndsWith(".error", StringComparison.Ordinal) || category.EndsWith(".failed", StringComparison.Ordinal))
            return NotificationTone.Danger;
        if (n.Urgency == NotificationUrgency.Critical)
            return NotificationTone.Attention;
        if (category.EndsWith(".complete", StringComparison.Ordinal))
            return NotificationTone.Success;
        return NotificationTone.Info;
    }

    public static string ToneToken(NotificationTone tone) => tone switch
    {
        NotificationTone.Attention => "amber",
        NotificationTone.Success => "phosphor",
        NotificationTone.Danger => "danger",
        _ => "cyan",
    };

    /// <summary>Who sent it: the name it gave, its program's name, or the entry.</summary>
    public static string AppName(Notification n)
    {
        if (n.AppName.Length > 0)
            return n.AppName;
        if (n.DesktopEntry.Length > 0)
            return ShellHost.Apps.ForAppId(n.DesktopEntry)?.Name.For(L.Culture) ?? n.DesktopEntry;
        return "";
    }

    /// <summary>When it came: "now" within a minute, else the clock's format.</summary>
    public static string Time(Notification n)
    {
        var local = n.Received.ToLocalTime();
        if (ClockButton.Now() - local < TimeSpan.FromMinutes(1))
            return Strings.ShellNotificationsNow;
        return local.ToString(ShellHost.Settings.Clock24 ? Strings.ShellClockTime24 : Strings.ShellClockTime12, L.Culture);
    }

    /// <summary>The body with its styles, or null without one.</summary>
    static TextBlock? Body(string body, int lines)
    {
        var runs = NotificationMarkup.Parse(body);
        if (runs.Count == 0)
            return null;
        // A program's own words, as its name and the summary above.
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxLines = lines, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
        block.Res(TextBlock.ForegroundProperty, Ui.Brush("ink-muted"));
        block.Inlines ??= [];
        foreach (var r in runs)
        {
            var run = new Run(r.Text);
            if (r.Bold)
                run.FontWeight = FontWeight.SemiBold;
            if (r.Italic)
                run.FontStyle = FontStyle.Italic;
            if (r.Underline)
                run.TextDecorations = TextDecorations.Underline;
            block.Inlines.Add(run);
        }
        return block;
    }
}
