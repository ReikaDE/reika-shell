// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Network;
using Reika.UI;
using Reika.UI.Controls;

namespace Reika.Shell.Network;

/// <summary>
/// A connection there is (the design's <c>rk-net-current</c>): signal or
/// cable, name, state in words, and what can be done.
/// </summary>
sealed class ConnectionCard : ChamferBorder
{
    readonly SignalBars _signal = new();
    readonly Icon _cable = new() { Glyph = "wired", Size = 16, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _name = new TextBlock { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
    readonly Icon _stateIcon = new() { Size = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _state = new() { Name = "ConnectionState", FontSize = 12 };
    readonly Button _signIn = new() { Name = "SignIn", Classes = { "small" } };
    readonly Button _leave = new() { Name = "Disconnect", Classes = { "ghost", "small" } };
    readonly StackPanel _buttons;

    public ConnectionCard()
    {
        Padding = new Thickness(12);
        AccentSide = AccentSide.Top;
        AccentThickness = 2;
        this.Res(AccentBrushProperty, Ui.Brush("cyan"));
        this.Res(BackgroundProperty, Ui.Brush("surface-300"));
        _cable.Res(Icon.ForegroundProperty, Ui.Brush("cyan"));
        _signIn.Click += (_, _) => SignIn?.Invoke(this, EventArgs.Empty);
        _leave.Click += (_, _) => Leave?.Invoke(this, EventArgs.Empty);
        _buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _signIn, _leave } };
        var text = new StackPanel
        {
            Children = { _name, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _stateIcon, _state } } },
        };
        Grid.SetColumn(text, 1);
        Child = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, Children = { _signal, _cable, text } },
                _buttons,
            },
        };
    }

    /// <summary>Open the sign-in page.</summary>
    public event EventHandler? SignIn;

    /// <summary>Disconnect, or give up connecting.</summary>
    public event EventHandler? Leave;

    /// <param name="connection">The connection.</param>
    /// <param name="internet">What is known of the internet; not through this connection when unknown.</param>
    /// <param name="strength">Its signal, for Wi-Fi.</param>
    /// <param name="canSignIn">Its sign-in page can be opened.</param>
    public void Set(NetworkConnection connection, InternetAccess internet, int strength, bool canSignIn)
    {
        var wifi = connection.Kind == NetworkKind.Wifi;
        _signal.IsVisible = wifi;
        _signal.Set(NetworkButton.Level(strength));
        _cable.IsVisible = !wifi;
        _name.Text = connection.Name;
        _state.Text = NetworkButton.Words(connection, internet);
        var connected = connection.Stage == LinkStage.Connected;
        var trouble = connected && internet is (InternetAccess.SignIn or InternetAccess.Limited);
        var color = trouble ? "amber" : connected ? "phosphor" : "ink-muted";
        _stateIcon.Glyph = trouble ? "warning" : "check";
        _stateIcon.IsVisible = connected;
        _stateIcon.Res(Icon.ForegroundProperty, Ui.Brush(color));
        _state.Res(TextBlock.ForegroundProperty, Ui.Brush(color));
        _signIn.Content = Strings.NetworkSignInOpen;
        _signIn.IsVisible = connected && canSignIn && internet == InternetAccess.SignIn;
        _leave.Content = connected ? Strings.NetworkDisconnect : Strings.NetworkCancel;
        // A cable is pulled out.
        _leave.IsVisible = wifi;
        _buttons.IsVisible = _signIn.IsVisible || _leave.IsVisible;
    }
}
