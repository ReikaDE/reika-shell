// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Network;
using Reika.UI;
using Reika.UI.Controls;

namespace Reika.Shell.Network;

/// <summary>
/// A network in range (the design's <c>rk-net-row</c>): signal, name, and
/// whether it is open; a click opens the form to join it below.
/// </summary>
sealed class NetworkRow : ChamferBorder
{
    readonly SignalBars _signal = new();
    readonly TextBlock _name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }.AsData();
    readonly TextBlock _word = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    readonly Icon _lock = new() { Glyph = "lock", Size = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _unsupported = new() { FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 8, 8) };
    bool _expanded;

    public NetworkRow(WifiNetwork network, Func<string, bool> isPassword)
    {
        Network = network;
        Form = new JoinForm(network.Name, isPassword) { Margin = new Thickness(8, 0, 8, 8) };
        _lock.Res(Icon.ForegroundProperty, Ui.Brush("ink-muted"));
        _unsupported.Classes.Add("muted");
        Grid.SetColumn(_name, 1);
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _word, _lock } };
        Grid.SetColumn(end, 2);
        Header = new Button
        {
            Name = "Network " + network.Id,
            Padding = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12, Children = { _signal, _name, end } },
        };
        Header.Res(ThemeProperty, "Reika.Shell.PanelButton");
        AccentThickness = 2;
        this.Res(AccentBrushProperty, Ui.Brush("cyan"));
        Child = new StackPanel { Children = { Header, _unsupported, Form } };
        Set(network);
    }

    public WifiNetwork Network { get; private set; }

    /// <summary>What is clicked.</summary>
    public Button Header { get; }

    public JoinForm Form { get; }

    bool Supported => Network.Security is WifiSecurity.Open or WifiSecurity.Password || Network.SavedId is not null;

    /// <summary>Whether the form is shown.</summary>
    public bool Expanded
    {
        get => _expanded;
        set
        {
            if (_expanded == value)
                return;
            _expanded = value;
            if (value)
                Form.AskPassword = Network.Security == WifiSecurity.Password && Network.SavedId is null;
            else
                Form.Clear();
            Refresh();
        }
    }

    public void Set(WifiNetwork network)
    {
        Network = network;
        Refresh();
    }

    public void Refresh()
    {
        var level = NetworkButton.Level(Network.Strength);
        _signal.Set(level);
        _name.Text = Network.Name;
        _lock.IsVisible = Network.Security != WifiSecurity.Open;
        _word.Text = Network.SavedId is not null ? Strings.NetworkSaved : Network.Security == WifiSecurity.Open ? Strings.NetworkOpen : null;
        _word.IsVisible = _word.Text is not null;
        _word.Res(TextBlock.ForegroundProperty, Ui.Brush(Network.SavedId is null ? "amber" : "ink-muted"));
        _unsupported.Text = Strings.NetworkFailedSupport;
        _unsupported.IsVisible = _expanded && !Supported;
        Form.IsVisible = _expanded && Supported;
        Form.Refresh();
        AccentSide = _expanded ? AccentSide.Left : AccentSide.None;
        if (_expanded)
            this.Res(BackgroundProperty, Ui.Brush("surface-300"));
        else
            Background = null;
        AutomationProperties.SetName(Header, Strings.NetworkRow(Network.Name, level,
            Network.Security == WifiSecurity.Open ? Strings.NetworkOpen : Strings.NetworkSecured));
    }
}
