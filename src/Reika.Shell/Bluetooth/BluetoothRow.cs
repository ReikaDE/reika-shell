// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Bluetooth;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Bluetooth;

/// <summary>Pairing or connecting a device did not work.</summary>
/// <param name="Result">How it ended.</param>
/// <param name="Pairing">While pairing, not while connecting a paired one.</param>
readonly record struct BluetoothTrouble(BluetoothResult Result, bool Pairing);

/// <summary>What the user does in a row.</summary>
enum BluetoothAction
{
    Pair,
    Connect,
    Disconnect,
    Forget,
    /// <summary>Yes, to a pairing's question.</summary>
    Accept,
    /// <summary>No to a question, or giving up what is being done.</summary>
    Cancel,
    /// <summary>Takes note of what did not work.</summary>
    Dismiss,
}

/// <summary>
/// A device (the design's <c>rk-bt-row</c>): what it is, its name, state,
/// and battery. Below, what a pairing asks, what did not work, or, after a
/// click, what can be done with it.
/// </summary>
sealed class BluetoothRow : ChamferBorder
{
    /// <summary>Below this many percent, a battery is low.</summary>
    const int Low = 20;

    readonly Icon _kind = new() { Size = 18, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _name = new TextBlock { FontWeight = FontWeight.SemiBold, LineHeight = 18, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
    readonly Icon _check = new() { Glyph = "bluetooth", Size = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _state = new() { FontSize = 12, LineHeight = 16 };
    readonly Icon _battery = new() { Glyph = "battery", Size = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _level = new() { FontSize = 11, Classes = { "mono" }, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _charge;
    readonly StackPanel _below = new() { Name = "Below", Spacing = 8, Margin = new Thickness(8, 4, 8, 8) };
    // What the lower part was made for; it is made anew when that changes.
    (BluetoothDevice, PairingRequest?, BluetoothTrouble?, bool, string)? _made;

    public BluetoothRow(string id)
    {
        Id = id;
        _check.Res(Icon.ForegroundProperty, Ui.Brush("phosphor"));
        var text = new StackPanel
        {
            Children = { _name, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _check, _state } } },
        };
        Grid.SetColumn(text, 1);
        _charge = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _battery, _level } };
        Grid.SetColumn(_charge, 2);
        Header = new Button
        {
            Name = "Device " + id[(id.LastIndexOf('/') + 1)..],
            Padding = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12, Children = { _kind, text, _charge } },
        };
        Header.Res(ThemeProperty, "Reika.Shell.PanelButton");
        AccentThickness = 2;
        this.Res(AccentBrushProperty, Ui.Brush("cyan"));
        Child = new StackPanel { Children = { Header, _below } };
    }

    public string Id { get; }

    /// <summary>What is clicked.</summary>
    public Button Header { get; }

    /// <summary>It asks or says something, so a click does not open or close it.</summary>
    public bool Speaks { get; private set; }

    /// <summary>The user wants something done.</summary>
    public event EventHandler<BluetoothAction>? Asked;

    /// <returns>Whether it asks or says something new, and should be in view.</returns>
    public bool Set(BluetoothDevice device, PairingRequest? request, BluetoothTrouble? trouble, bool expanded)
    {
        _kind.Glyph = GlyphOf(device.Kind);
        _kind.Res(Icon.ForegroundProperty, Ui.Brush(device.Connected ? "cyan" : "ink-muted"));
        _name.Text = device.Name;
        // An answered question is over; what failed is not shown over a new try.
        if (device.Work != BluetoothWork.None)
            trouble = null;
        var connected = device is { Connected: true, Work: BluetoothWork.None } && trouble is null;
        _check.IsVisible = connected;
        _state.Text = Words(device, trouble);
        _state.Res(TextBlock.ForegroundProperty, Ui.Brush(trouble is not null ? "danger" : connected ? "phosphor" : "ink-muted"));
        _charge.IsVisible = device is { Connected: true, Battery: not null };
        if (device.Battery is { } percent)
        {
            var low = percent < Low;
            _level.Text = low ? Strings.BluetoothBatteryLow(percent) : Strings.BluetoothBattery(percent);
            _level.Res(TextBlock.ForegroundProperty, Ui.Brush(low ? "amber" : "ink-muted"));
            _battery.Res(Icon.ForegroundProperty, Ui.Brush(low ? "amber" : "ink-muted"));
        }
        AutomationProperties.SetName(Header, _charge.IsVisible
            ? Strings.BluetoothRowBattery(device.Name, _state.Text, device.Battery!.Value)
            : Strings.BluetoothRow(device.Name, _state.Text));

        // Digits typed and the battery do not change it.
        var made = (device with { Battery = null }, request is null ? null : request with { Typed = 0 }, trouble, expanded, L.Language);
        if (_made == made)
            return false;
        var spoke = _made is { } last ? (last.Item2, last.Item3) : default;
        _made = made;
        // The button that had the keyboard goes: the row keeps it.
        var focused = _below.IsKeyboardFocusWithin;
        var ring = focused && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control had && had.Classes.Contains(":focus-visible");
        _below.Children.Clear();
        Speaks = request is not null || trouble is not null || device.Work != BluetoothWork.None;
        if (request is not null)
            Question(request);
        else if (trouble is { } what)
            Trouble(device, what);
        else if (device.Work is BluetoothWork.Pairing or BluetoothWork.Connecting)
            Buttons((Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Cancel));
        else if (device.Work == BluetoothWork.None && expanded)
            Actions(device);
        _below.IsVisible = _below.Children.Count > 0;
        AccentSide = _below.IsVisible ? AccentSide.Left : AccentSide.None;
        if (_below.IsVisible)
            this.Res(BackgroundProperty, Ui.Brush("surface-300"));
        else
            Background = null;
        if (focused)
            Header.Focus(ring ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        return (request is not null || trouble is not null) && spoke != (made.Item2, trouble);
    }

    static string GlyphOf(BluetoothDeviceKind kind) => kind switch
    {
        BluetoothDeviceKind.Mouse => "mouse",
        BluetoothDeviceKind.Keyboard => "keyboard",
        BluetoothDeviceKind.Headphones => "headphones",
        BluetoothDeviceKind.Speaker => "speaker",
        BluetoothDeviceKind.Phone => "phone",
        BluetoothDeviceKind.Computer => "display",
        BluetoothDeviceKind.Gamepad => "gamepad",
        _ => "bluetooth",
    };

    static string Words(BluetoothDevice device, BluetoothTrouble? trouble) => device.Work switch
    {
        BluetoothWork.Pairing => Strings.BluetoothPairing,
        BluetoothWork.Connecting => Strings.BluetoothConnecting,
        BluetoothWork.Disconnecting => Strings.BluetoothDisconnecting,
        _ when trouble is { } what => what.Pairing ? Strings.BluetoothPairFailed : Strings.BluetoothConnectFailed,
        _ when device.Connected => Strings.BluetoothConnected,
        _ when device.Paired => Strings.BluetoothNotConnected,
        _ => device.Kind switch
        {
            BluetoothDeviceKind.Mouse => Strings.BluetoothKindMouse,
            BluetoothDeviceKind.Keyboard => Strings.BluetoothKindKeyboard,
            BluetoothDeviceKind.Headphones => Strings.BluetoothKindHeadphones,
            BluetoothDeviceKind.Speaker => Strings.BluetoothKindSpeaker,
            BluetoothDeviceKind.Phone => Strings.BluetoothKindPhone,
            BluetoothDeviceKind.Computer => Strings.BluetoothKindComputer,
            BluetoothDeviceKind.Gamepad => Strings.BluetoothKindGamepad,
            BluetoothDeviceKind.Tablet => Strings.BluetoothKindTablet,
            _ => Strings.BluetoothKindOther,
        },
    };

    // ---- The lower part ----

    void Say(string text, string? color = null)
    {
        var line = new TextBlock { Name = "Says", Text = text, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
        if (color is not null)
            line.Res(TextBlock.ForegroundProperty, Ui.Brush(color));
        // Read out as it appears.
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        _below.Children.Add(line);
    }

    void Buttons(params (string Text, string Name, string Class, BluetoothAction Action)[] buttons)
    {
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        foreach (var (text, name, style, action) in buttons)
        {
            var button = new Button { Name = name, Content = text, Classes = { "small", style } };
            button.Click += (_, _) => Asked?.Invoke(this, action);
            row.Children.Add(button);
        }
        _below.Children.Add(row);
    }

    void Code(string code)
    {
        var digits = new TextBlock
        {
            Name = "Code",
            // In two halves, as devices show it.
            Text = code.Length == 6 ? code[..3] + " " + code[3..] : code,
            Classes = { "mono" },
            FontSize = 26,
            LineHeight = 32,
            FontWeight = FontWeight.Medium,
            LetterSpacing = 3,
        }.AsData();
        // One by one for screen readers, not as a number.
        AutomationProperties.SetName(digits, Strings.BluetoothCode(string.Join(' ', code.AsEnumerable())));
        var box = new ChamferBorder
        {
            Padding = new Thickness(12, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            AccentSide = AccentSide.Top,
            AccentThickness = 2,
            Child = digits,
        };
        box.Res(AccentBrushProperty, Ui.Brush("cyan"));
        box.Res(BackgroundProperty, Ui.Brush("surface-200"));
        _below.Children.Add(box);
    }

    void Question(PairingRequest request)
    {
        switch (request.Step)
        {
            case PairingStep.CompareCode:
                Say(request.Incoming ? Strings.BluetoothAskedCompare(request.Name) : Strings.BluetoothCompare(request.Name));
                Code(request.Code);
                Buttons((Strings.BluetoothCodesMatch, "Accept", "primary", BluetoothAction.Accept), (Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Cancel));
                break;
            case PairingStep.TypeCode:
                Say(Strings.BluetoothType(request.Name));
                Code(request.Code);
                Say(request.Kind == BluetoothDeviceKind.Keyboard ? Strings.BluetoothWaitingKeyboard : Strings.BluetoothWaitingDevice, "ink-muted");
                Buttons((Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Cancel));
                break;
            case PairingStep.Allow:
                Say(Strings.BluetoothAsked(request.Name));
                Buttons((Strings.BluetoothAllow, "Accept", "primary", BluetoothAction.Accept), (Strings.BluetoothRefuse, "Cancel", "ghost", BluetoothAction.Cancel));
                break;
        }
    }

    void Trouble(BluetoothDevice device, BluetoothTrouble trouble)
    {
        Say((trouble.Pairing, trouble.Result) switch
        {
            (true, BluetoothResult.Refused) => Strings.BluetoothPairRefused(device.Name),
            (true, BluetoothResult.NotSupported) => Strings.BluetoothPairPin(device.Name),
            (true, _) => Strings.BluetoothPairTryAgain(device.Name),
            (false, BluetoothResult.Forgotten) => Strings.BluetoothConnectForgotten(device.Name),
            (false, BluetoothResult.NotSupported) => Strings.BluetoothConnectNothing(device.Name),
            (false, _) => Strings.BluetoothConnectTryAgain(device.Name),
        }, "danger");
        var dismiss = (Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Dismiss);
        switch (trouble)
        {
            case { Pairing: false, Result: BluetoothResult.Forgotten }:
                Buttons((Strings.BluetoothForget, "Forget", "primary", BluetoothAction.Forget), dismiss);
                break;
            case { Result: BluetoothResult.NotSupported }:
                Buttons((Strings.BluetoothClose, "Cancel", "ghost", BluetoothAction.Dismiss));
                break;
            default:
                Buttons((Strings.BluetoothTryAgain, "TryAgain", "primary", trouble.Pairing ? BluetoothAction.Pair : BluetoothAction.Connect), dismiss);
                break;
        }
    }

    void Actions(BluetoothDevice device)
    {
        if (!device.Paired)
        {
            Buttons((Strings.BluetoothPair, "Pair", "primary", BluetoothAction.Pair));
            return;
        }
        Buttons(device.Connected ? (Strings.BluetoothDisconnect, "Disconnect", "secondary", BluetoothAction.Disconnect)
            : (Strings.BluetoothConnect, "Connect", "primary", BluetoothAction.Connect),
            (Strings.BluetoothForget, "Forget", "ghost", BluetoothAction.Forget));
    }
}
