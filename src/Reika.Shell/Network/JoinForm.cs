// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Reika.Services.Network;

namespace Reika.Shell.Network;

/// <summary>
/// What joins a network, inside its row or for a hidden one: the name (a
/// hidden one's), the password, Connect, and why it did not work.
/// </summary>
sealed class JoinForm : StackPanel
{
    readonly TextBox? _name;
    readonly TextBox _password;
    readonly Button _show;
    readonly Button _connect;
    readonly Button _cancel;
    readonly Grid _row;
    readonly TextBlock _message = new() { Name = "JoinMessage", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
    readonly Func<string, bool> _isPassword;
    bool _passwordShown;
    bool _askPassword;
    bool _busy;
    JoinResult? _failed;

    /// <param name="network">The network's name, for screen readers; null for a hidden network, which asks for it.</param>
    /// <param name="isPassword">Whether this can be a password.</param>
    public JoinForm(string? network, Func<string, bool> isPassword)
    {
        _isPassword = isPassword;
        Spacing = 8;
        if (network is null)
        {
            _name = new TextBox { Name = "HiddenName", MaxLength = 32, FocusAdorner = null };
            _name.TextChanged += (_, _) => Edited();
            _name.KeyDown += OnKey;
            Children.Add(_name);
        }
        _show = new Button { Name = "ShowPassword", Classes = { "ghost", "small" }, Padding = new Thickness(4, 0), Focusable = false };
        _show.Click += (_, _) =>
        {
            _passwordShown = !_passwordShown;
            Refresh();
        };
        _password = new TextBox { Name = "Password", PasswordChar = '•', IsUndoEnabled = false, FocusAdorner = null, InnerRightContent = _show };
        _password.Res(TextBox.FontFamilyProperty, "Reika.Font.Mono");
        // No input method, and nothing that learns words.
        TextInputOptions.SetContentType(_password, TextInputContentType.Password);
        TextInputOptions.SetIsSensitive(_password, true);
        _password.TextChanged += (_, _) => Edited();
        _password.KeyDown += OnKey;
        _connect = new Button { Name = "Connect", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
        _connect.Click += (_, _) => Submit();
        _cancel = new Button { Name = "CancelJoin", Classes = { "ghost" } };
        _cancel.Click += (_, _) => Canceled?.Invoke(this, EventArgs.Empty);
        Grid.SetColumn(_connect, 1);
        Grid.SetColumn(_cancel, 2);
        _row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 8, Children = { _password, _connect, _cancel } };
        Children.Add(_row);
        _message.Res(TextBlock.ForegroundProperty, Ui.Brush("amber"));
        Children.Add(_message);
        Network = network;
        Refresh();
    }

    string? Network { get; }

    /// <summary>The user wants to join.</summary>
    public event EventHandler? Submitted;

    /// <summary>The user gives up while it is joining.</summary>
    public event EventHandler? Canceled;

    /// <summary>The name typed, for a hidden network.</summary>
    public string HiddenName => _name?.Text ?? "";

    /// <summary>The password typed; null without one.</summary>
    public string? Password => _password.IsVisible || _busy ? _password.Text is { Length: > 0 } text ? text : null : null;

    /// <summary>The network needs a password that is not saved.</summary>
    public bool AskPassword
    {
        get => _askPassword;
        set
        {
            if (value == _askPassword)
                return;
            _askPassword = value;
            Refresh();
        }
    }

    /// <summary>It is joining.</summary>
    public bool Busy
    {
        get => _busy;
        set
        {
            _busy = value;
            Refresh();
        }
    }

    /// <summary>Says why it did not work; null for nothing.</summary>
    public void Fail(JoinResult? result)
    {
        _failed = result is JoinResult.Joined or JoinResult.Canceled ? null : result;
        if (result == JoinResult.PasswordNeeded)
        {
            _askPassword = true;
            _password.SelectAll();
        }
        Refresh();
    }

    /// <summary>Forgets what was typed.</summary>
    public void Clear()
    {
        _password.Text = "";
        if (_name is not null)
            _name.Text = "";
        _passwordShown = false;
        _failed = null;
        Refresh();
    }

    /// <summary>Puts the keyboard where the user goes on.</summary>
    public void FocusFirst()
    {
        if (_name is { Text: null or "" })
            _name.Focus();
        else if (_password.IsVisible)
            _password.Focus();
        else
            (_busy ? _cancel : _connect).Focus(NavigationMethod.Tab);
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        e.Handled = true;
        if (sender == _name && _password.Text is null or "")
            _password.Focus();
        else
            Submit();
    }

    void Submit()
    {
        if (!_busy && Ready)
            Submitted?.Invoke(this, EventArgs.Empty);
    }

    bool Ready => (_name is null || _name.Text is { Length: > 0 })
        // A hidden network without a password is an open one.
        && (!_askPassword || (_name is not null && _password.Text is null or "") || _isPassword(_password.Text ?? ""));

    void Edited()
    {
        _failed = null;
        Refresh();
    }

    public void Refresh()
    {
        if (_name is not null)
        {
            _name.PlaceholderText = Strings.NetworkHiddenName;
            AutomationProperties.SetName(_name, Strings.NetworkHiddenName);
            _name.IsEnabled = !_busy;
        }
        _password.IsVisible = _askPassword && !_busy;
        _password.PlaceholderText = _name is null ? Strings.NetworkPassword : Strings.NetworkPasswordIfAny;
        _password.RevealPassword = _passwordShown;
        AutomationProperties.SetName(_password, Network is null ? Strings.NetworkPassword : Strings.NetworkPasswordFor(Network));
        _show.IsVisible = _password.Text is { Length: > 0 };
        _show.Content = _passwordShown ? Strings.NetworkPasswordHide : Strings.NetworkPasswordShow;
        // Without the password's field, Connect starts at the left.
        _row.ColumnDefinitions[0].Width = _password.IsVisible ? GridLength.Star : new GridLength(0);
        _row.ColumnSpacing = _password.IsVisible ? 8 : 0;
        _connect.Content = _busy ? Strings.NetworkConnecting : Strings.NetworkConnect;
        _connect.IsEnabled = !_busy && Ready;
        _cancel.IsVisible = _busy;
        _cancel.Content = Strings.NetworkCancel;
        _message.IsVisible = _failed is not null;
        _message.Text = _failed switch
        {
            null => null,
            JoinResult.PasswordNeeded => _password.Text is { Length: > 0 } ? Strings.NetworkFailedPassword : Strings.NetworkFailedSaved,
            JoinResult.NotFound => Strings.NetworkFailedRange,
            JoinResult.NoAnswer => Strings.NetworkFailedAnswer,
            JoinResult.NoAddress => Strings.NetworkFailedAddress,
            JoinResult.NotSupported => Strings.NetworkFailedSupport,
            _ => Strings.NetworkFailed,
        };
    }
}
