// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Power;

/// <summary>What the power prompt can do, from the least to the most final.</summary>
enum PowerAction
{
    Lock,
    Sleep,
    Logout,
    Restart,
    Shutdown,
}

/// <summary>What a power prompt shows.</summary>
/// <param name="Actions">The tiles, in this order.</param>
/// <param name="Selected">The tile selected on opening.</param>
/// <param name="Countdown">Seconds until the selected action runs by itself; 0 for none.</param>
/// <param name="Account">Whose login it is.</param>
/// <param name="Host">The computer's name.</param>
/// <param name="Facts">When the login started, and who else is signed in.</param>
/// <param name="Clock24">Whether times have 24 hours.</param>
sealed record PowerPromptOptions(
    IReadOnlyList<PowerAction> Actions,
    PowerAction Selected,
    int Countdown,
    Account Account,
    string Host,
    LoginFacts Facts,
    bool Clock24);

/// <summary>
/// The design's <c>PowerPrompt</c> without its backdrop (the shell draws the
/// wallpaper and the scrim under it; the lock screen has them already): who
/// is signed in, the tiles, the card with the status, the countdown's ticks,
/// a line about other users, Cancel and the confirm button, and the bottom
/// bar with the keys, the battery, and the time.
/// </summary>
/// <remarks>
/// Opening with a countdown runs it; choosing another tile stops it, and
/// then only the button acts. ←/→ choose, Enter confirms, Esc cancels.
/// Not in this version: Switch user (it needs the greeter), the programs
/// still working (the session's logout waits for windows), and updates.
/// </remarks>
sealed class PowerPrompt : Panel
{
    const int Ticks = 20;

    readonly PowerPromptOptions _options;
    readonly Dictionary<PowerAction, PowerTile> _tiles = [];
    readonly TextBlock _line = new() { FontSize = 14, LineHeight = 20, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _ticks = new() { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _others;
    readonly TextBlock _othersText = new() { FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _cancel;
    readonly Button _confirm;
    readonly Icon _confirmIcon = new() { Size = 16, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _confirmText = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _battery;
    readonly TextBlock _batteryText = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _time = new() { Classes = { "mono" }, VerticalAlignment = VerticalAlignment.Center };
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    PowerAction _action;
    int _left;
    bool _counting;
    PowerAction? _going;
    string? _failure;

    public PowerPrompt(PowerPromptOptions options)
    {
        _options = options;
        _action = options.Actions.Contains(options.Selected) ? options.Selected : options.Actions[0];
        _left = options.Countdown;
        _counting = options.Countdown > 0;
        Name = "PowerPrompt";
        AutomationProperties.SetName(this, Strings.PowerPrompt);

        // Who is signed in.
        var avatar = new ChamferBorder
        {
            Width = 52,
            Height = 52,
            Corners = ChamferCorners.Diagonal,
            Chamfer = 8,
            EdgeThickness = 1,
            Child = new TextBlock
            {
                Text = options.Account.Initial,
                FontSize = 22,
                LineHeight = 28,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            }.AsData().Res(TextBlock.ForegroundProperty, Ui.Brush("magenta")),
        }.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-300")).Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("magenta"));
        var since = options.Facts.Since is { } start
            ? Strings.PowerSince(start.ToLocalTime().ToString(options.Clock24 ? Strings.PowerTime24 : Strings.PowerTime12, L.Culture), options.Host)
            : Strings.PowerSinceHost(options.Host);
        var who = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                avatar,
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = options.Account.Name, FontSize = 20, LineHeight = 26, FontWeight = FontWeight.SemiBold }.AsData(),
                        new TextBlock { Name = "PowerSince", Text = since, Classes = { "muted" } },
                    },
                },
            },
        };

        // The tiles.
        var tiles = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(tiles, Strings.PowerActions);
        foreach (var action in options.Actions)
        {
            var tile = new PowerTile(action, Glyph(action), Label(action));
            tile.Chosen += (_, _) => Choose(action);
            _tiles[action] = tile;
            tiles.Children.Add(tile);
        }

        // The card.
        for (var i = 0; i < Ticks; i++)
            _ticks.Children.Add(new Border { Width = 7, Height = 12 });
        _others = new StackPanel
        {
            Name = "PowerOthers",
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { new Icon { Glyph = "users", Size = 14, VerticalAlignment = VerticalAlignment.Center }, _othersText },
        }.Res(TextElement.ForegroundProperty, Ui.Brush("amber"));
        _cancel = new Button { Name = "PowerCancel", Content = Strings.PowerCancel };
        _cancel.Click += (_, _) => Cancel();
        _confirm = new Button
        {
            Name = "PowerConfirm",
            Classes = { "primary" },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _confirmIcon, _confirmText } },
        };
        _confirm.Click += (_, _) => Confirm();
        var card = new ChamferBorder
        {
            Name = "PowerCard",
            Width = 588,
            HorizontalAlignment = HorizontalAlignment.Center,
            Corners = ChamferCorners.Diagonal,
            AccentSide = AccentSide.Top,
            AccentThickness = 2,
            Padding = new Thickness(24, 16),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new DockPanel { MinHeight = 20, Children = { _ticks.Docked(Dock.Right), _line } },
                    _others,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Margin = new Thickness(0, 4, 0, 0),
                        Children = { _cancel, _confirm },
                    },
                },
            },
        }.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-100"))
            .Res(ChamferBorder.AccentBrushProperty, Ui.Brush("cyan"))
            .Res(ChamferBorder.ChamferProperty, "Reika.Radius.Chamfer");
        _ticks.Margin = new Thickness(16, 0, 0, 0);

        Children.Add(new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 44),
            Spacing = 24,
            Children = { who, tiles, card },
        });

        // The bottom bar.
        _battery = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            IsVisible = false,
            Children = { new Icon { Glyph = "battery", Size = 16, VerticalAlignment = VerticalAlignment.Center }, _batteryText },
        };
        var keys = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                KeyCap("←"), KeyCap("→"), Muted(Strings.PowerKeysChoose + " ·"),
                KeyCap("Enter"), Muted(Strings.PowerKeysConfirm + " ·"),
                KeyCap("Esc"), Muted(Strings.PowerKeysCancel),
            },
        };
        var barContent = new DockPanel
        {
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _battery, _time } }.Docked(Dock.Right),
                keys,
            },
        }.Res(TextElement.ForegroundProperty, Ui.Brush("ink-muted"));
        var bar = new ChamferBorder
        {
            Name = "PowerBar",
            Height = 44,
            VerticalAlignment = VerticalAlignment.Bottom,
            Corners = ChamferCorners.None,
            AccentSide = AccentSide.Top,
            AccentThickness = 1,
            Padding = new Thickness(16, 0),
            Child = barContent,
        }.Res(ChamferBorder.BackgroundProperty, Ui.Brush("plate")).Res(ChamferBorder.AccentBrushProperty, Ui.Brush("line"));
        TextElement.SetFontSize(bar, 12);
        Children.Add(bar);

        KeyDown += OnKey;
        _timer.Tick += (_, _) => Tick();
        AttachedToVisualTree += (_, _) =>
        {
            if (_counting)
                _timer.Start();
        };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
        Update();
    }

    /// <summary>The selected tile.</summary>
    public PowerAction Action => _action;

    /// <summary>The action was confirmed, by the button, Enter, or the countdown's end.</summary>
    public event EventHandler<PowerAction>? Confirmed;

    /// <summary>Cancel or Esc.</summary>
    public event EventHandler? Canceled;

    /// <summary>A tile was chosen (for the host's log).</summary>
    public event EventHandler<PowerAction>? Chose;

    /// <summary>Puts the keyboard on the selected tile.</summary>
    public void FocusSelected() => _tiles[_action].Focus(NavigationMethod.Directional);

    /// <summary>The action did not start: the prompt takes input again and says why.</summary>
    public void Failed(string reason)
    {
        _going = null;
        _failure = reason;
        Update();
        FocusSelected();
    }

    /// <summary>The bar's battery (null hides it) and time.</summary>
    public void SetBar(int? battery, DateTime now)
    {
        _battery.IsVisible = battery is not null;
        _batteryText.Text = battery is { } percent ? Strings.PowerBattery(percent) : "";
        _time.Text = now.ToString(_options.Clock24 ? Strings.PowerTime24 : Strings.PowerTime12, L.Culture);
    }

    /// <summary>Stops the countdown, as choosing a tile does (the screen lost the keyboard, say).</summary>
    public void StopCountdown()
    {
        if (!_counting)
            return;
        _counting = false;
        _timer.Stop();
        Update();
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left or Key.Right when _going is null:
                var i = IndexOf(_action) + (e.Key == Key.Right ? 1 : -1);
                if (i >= 0 && i < _options.Actions.Count)
                {
                    Choose(_options.Actions[i]);
                    FocusSelected();
                }
                e.Handled = true;
                break;
            case Key.Enter:
                Confirm();
                e.Handled = true;
                break;
            case Key.Escape:
                Cancel();
                e.Handled = true;
                break;
        }
    }

    int IndexOf(PowerAction action)
    {
        for (var i = 0; i < _options.Actions.Count; i++)
        {
            if (_options.Actions[i] == action)
                return i;
        }
        return -1;
    }

    void Choose(PowerAction action)
    {
        if (_going is not null)
            return;
        _action = action;
        _counting = false;
        _failure = null;
        _timer.Stop();
        Update();
        Chose?.Invoke(this, action);
    }

    void Tick()
    {
        if (!_counting)
            return;
        _left--;
        if (_left <= 0)
        {
            _timer.Stop();
            Confirm();
            return;
        }
        Update();
    }

    void Confirm()
    {
        if (_going is not null)
            return;
        _timer.Stop();
        _counting = false;
        _going = _action;
        _failure = null;
        Update();
        Confirmed?.Invoke(this, _action);
    }

    void Cancel()
    {
        if (_going is not null)
            return;
        _timer.Stop();
        Canceled?.Invoke(this, EventArgs.Empty);
    }

    void Update()
    {
        var going = _going is not null;
        foreach (var (action, tile) in _tiles)
        {
            tile.IsSelected = action == _action;
            tile.IsEnabled = !going;
        }
        _cancel.IsEnabled = _confirm.IsEnabled = !going;
        _confirmIcon.Glyph = Glyph(_action);
        _confirmText.Text = _counting ? LabelNow(_action) : Label(_action);

        string tone;
        _line.Inlines = null;
        if (_going is { } doing)
        {
            _line.Text = Doing(doing);
            tone = "cyan";
        }
        else if (_failure is { } failure)
        {
            _line.Text = Strings.PowerFailed(failure);
            tone = "danger";
        }
        else if (_counting)
        {
            // The number in cyan, as the design's "Shutting down in 27 s".
            var text = DoingIn(_action, _left);
            var number = _left.ToString(L.Culture);
            var at = text.IndexOf(number, StringComparison.Ordinal);
            if (at < 0)
            {
                _line.Text = text;
            }
            else
            {
                _line.Text = null;
                _line.Inlines =
                [
                    new Run(text[..at]),
                    new Run(number) { FontWeight = FontWeight.Medium, Foreground = this.BrushOf("cyan") },
                    new Run(text[(at + number.Length)..]),
                ];
            }
            tone = "ink";
        }
        else
        {
            _line.Text = Strings.PowerChoose;
            tone = "ink-muted";
        }
        _line.Res(TextBlock.ForegroundProperty, Ui.Brush(tone));
        _line.FontWeight = tone == "ink-muted" ? FontWeight.Normal : FontWeight.SemiBold;
        AutomationProperties.SetLiveSetting(_line, _failure is not null ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);

        _ticks.IsVisible = _counting;
        var lit = _options.Countdown > 0 ? (int)Math.Ceiling(_left * (double)Ticks / _options.Countdown) : 0;
        for (var i = 0; i < Ticks; i++)
            ((Border)_ticks.Children[i]).Res(Border.BackgroundProperty, Ui.Brush(i < lit ? "cyan" : "surface-400"));

        var ends = _action is PowerAction.Logout or PowerAction.Restart or PowerAction.Shutdown;
        var others = _options.Facts.Others;
        _others.IsVisible = ends && others.Count > 0;
        var names = string.Join(", ", others);
        _othersText.Text = _action == PowerAction.Logout ? Strings.PowerOthersLogout(others.Count, names) : Strings.PowerOthersEnd(others.Count, names);
    }

    static TextBlock Muted(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };

    static Border KeyCap(string text) => new Border
    {
        Padding = new Thickness(5, 1),
        BorderThickness = new Thickness(1),
        VerticalAlignment = VerticalAlignment.Center,
        // Keys go by the names on them.
        Child = new TextBlock { Text = text, Classes = { "mono" }, FontSize = 11, LineHeight = 14 }.AsData().Res(TextBlock.ForegroundProperty, Ui.Brush("ink")),
    }.Res(Border.BackgroundProperty, Ui.Brush("surface-300")).Res(Border.BorderBrushProperty, Ui.Brush("line-strong"));

    public static string Glyph(PowerAction action) => action switch
    {
        PowerAction.Lock => "lock",
        PowerAction.Sleep => "moon",
        PowerAction.Logout => "logout",
        PowerAction.Restart => "restart",
        _ => "power",
    };

    public static string Label(PowerAction action) => action switch
    {
        PowerAction.Lock => Strings.PowerLock,
        PowerAction.Sleep => Strings.PowerSleep,
        PowerAction.Logout => Strings.PowerLogout,
        PowerAction.Restart => Strings.PowerRestart,
        _ => Strings.PowerShutdown,
    };

    static string LabelNow(PowerAction action) => action switch
    {
        PowerAction.Lock => Strings.PowerLockNow,
        PowerAction.Sleep => Strings.PowerSleepNow,
        PowerAction.Logout => Strings.PowerLogoutNow,
        PowerAction.Restart => Strings.PowerRestartNow,
        _ => Strings.PowerShutdownNow,
    };

    static string DoingIn(PowerAction action, int seconds) => action switch
    {
        PowerAction.Lock => Strings.PowerLockingIn(seconds),
        PowerAction.Sleep => Strings.PowerSleepingIn(seconds),
        PowerAction.Logout => Strings.PowerLoggingOutIn(seconds),
        PowerAction.Restart => Strings.PowerRestartingIn(seconds),
        _ => Strings.PowerShuttingDownIn(seconds),
    };

    static string Doing(PowerAction action) => action switch
    {
        PowerAction.Lock => Strings.PowerLocking,
        PowerAction.Sleep => Strings.PowerSleeping,
        PowerAction.Logout => Strings.PowerLoggingOut,
        PowerAction.Restart => Strings.PowerRestarting,
        _ => Strings.PowerShuttingDown,
    };
}

/// <summary>
/// One tile: 104 × 100, chamfered, a 30 px icon over the label. Selected:
/// cyan haze, a cyan edge with an inner glow, a cyan icon.
/// </summary>
sealed class PowerTile : ChamferBorder
{
    readonly Icon _icon;
    readonly Border _glow = new() { IsHitTestVisible = false };
    bool _selected;

    public PowerTile(PowerAction action, string glyph, string label)
    {
        Name = "Power" + action;
        Width = 104;
        Height = 100;
        Corners = ChamferCorners.Diagonal;
        EdgeThickness = 1;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        this.Res(ChamferProperty, "Reika.Radius.Chamfer");
        _icon = new Icon { Glyph = glyph, Size = 30, HorizontalAlignment = HorizontalAlignment.Center };
        Child = new Panel
        {
            Children =
            {
                _glow,
                new StackPanel
                {
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        _icon,
                        new TextBlock { Text = label, FontSize = 13, LineHeight = 18, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center }
                            .Res(TextBlock.ForegroundProperty, Ui.Brush("ink")),
                    },
                },
            },
        };
        AutomationProperties.SetName(this, label);
        AutomationProperties.SetControlTypeOverride(this, AutomationControlType.RadioButton);
        PointerPressed += (_, e) =>
        {
            if (!IsEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;
            e.Handled = true;
            Focus(NavigationMethod.Pointer);
            Chosen?.Invoke(this, EventArgs.Empty);
        };
        PointerEntered += (_, _) => Update();
        PointerExited += (_, _) => Update();
        Update();
    }

    public event EventHandler? Chosen;

    public bool IsSelected
    {
        get => _selected;
        set
        {
            _selected = value;
            Update();
        }
    }

    void Update()
    {
        var hover = IsPointerOver && IsEnabled;
        this.Res(BackgroundProperty, Ui.Brush(_selected ? "cyan-haze" : hover ? "surface-300" : "surface-100"));
        this.Res(EdgeBrushProperty, Ui.Brush(_selected ? "cyan" : "line-strong"));
        _icon.Res(Icon.ForegroundProperty, Ui.Brush(_selected ? "cyan" : hover ? "ink" : "ink-muted"));
        // The design's inset 18 px glow.
        _glow.BoxShadow = _selected && this.BrushOf("cyan-glow") is ISolidColorBrush glow
            ? new BoxShadows(new BoxShadow { IsInset = true, Blur = 18, Color = glow.Color })
            : default;
    }
}
