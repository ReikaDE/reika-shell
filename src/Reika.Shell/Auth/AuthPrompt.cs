// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.UI.Controls;

namespace Reika.Shell.Auth;

/// <summary>The status line's tone, in the lock screen's order.</summary>
enum AuthTone
{
    Prompt,
    Busy,
    Error,
    Warning,
}

/// <summary>
/// The design's <c>AuthPrompt</c> card: 460 px, an amber top edge, the
/// tag, the program's icon with polkit's message as the title and who asks,
/// what pkexec runs, the account (a choice when several may answer), the
/// lock screen's password field, the status line, the details, and
/// Details, Cancel, and Authenticate.
/// </summary>
sealed class AuthPrompt : ChamferBorder
{
    readonly AuthRequest _request;
    readonly ComboBox? _identity;
    readonly TextBlock _status = new() { Name = "AuthStatus", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap, MinHeight = 16 };
    readonly FingerLine _finger = new(380) { Name = "AuthFinger" };
    readonly Grid _details = new() { Name = "AuthDetailsTable", ColumnDefinitions = new ColumnDefinitions("88,*"), IsVisible = false };
    readonly Border _detailsFrame;
    readonly Button _detailsButton;
    readonly Button _cancel;
    readonly Button _go;
    readonly TranslateTransform _shake = new();
    bool _enabled = true;

    public AuthPrompt(AuthRequest request, Control? icon)
    {
        _request = request;
        Field = new PasswordField { Name = "AuthPassword", Placeholder = Strings.AuthPassword };
        Name = "AuthPrompt";
        Width = 460;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Corners = ChamferCorners.Diagonal;
        AccentSide = AccentSide.Top;
        AccentThickness = 2;
        Padding = new Thickness(24, 16);
        RenderTransform = _shake;
        this.Res(BackgroundProperty, Ui.Brush("surface-100"));
        this.Res(AccentBrushProperty, Ui.Brush("amber"));
        this.Res(ChamferProperty, "Reika.Radius.Chamfer");
        AutomationProperties.SetName(this, request.Message);

        var tag = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new Icon { Glyph = "shield", Size = 14, VerticalAlignment = VerticalAlignment.Center }.Res(Icon.ForegroundProperty, Ui.Brush("amber")),
                new TextBlock { Classes = { "label" }, Text = Strings.AuthTag.ToUpper(Reika.Localization.Localization.Culture), VerticalAlignment = VerticalAlignment.Center }
                    .Res(TextBlock.ForegroundProperty, Ui.Brush("amber")),
            },
        };

        var tile = new ChamferBorder
        {
            Width = 44,
            Height = 44,
            Corners = ChamferCorners.Diagonal,
            EdgeThickness = 1,
            VerticalAlignment = VerticalAlignment.Top,
            Child = icon ?? new Icon { Glyph = "apps", Size = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                .Res(Icon.ForegroundProperty, Ui.Brush("cyan")),
        }.Res(BackgroundProperty, Ui.Brush("surface-300")).Res(EdgeBrushProperty, Ui.Brush("line-strong")).Res(ChamferProperty, "Reika.Radius.ChamferSm");
        var head = new DockPanel
        {
            Children =
            {
                tile.Docked(Dock.Left),
                new StackPanel
                {
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        // polkit's words, in the language the agent registered with.
                        new TextBlock { Name = "AuthTitle", Text = request.Message, FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }.AsData(),
                        new TextBlock { Text = Strings.AuthAsking(request.ProgramName), Classes = { "muted" }, TextWrapping = TextWrapping.Wrap },
                    },
                },
            },
        };

        var body = new StackPanel { Spacing = 12, Children = { tag, head } };
        if (request.CommandLine is { } command)
            body.Children.Add(new TextBlock { Name = "AuthDetail", Text = Strings.AuthRuns(command), TextWrapping = TextWrapping.Wrap });

        if (request.Identities.Count > 1)
        {
            _identity = new ComboBox
            {
                Name = "AuthIdentity",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = request.Identities.Select(i => i.You ? Strings.AuthYou(i.Login) : i.Login).ToList(),
                SelectedIndex = 0,
            };
            AutomationProperties.SetName(_identity, Strings.AuthIdentity);
            _identity.SelectionChanged += (_, _) =>
            {
                Field.Clear();
                IdentityChanged?.Invoke(this, EventArgs.Empty);
            };
            body.Children.Add(new DockPanel
            {
                Children =
                {
                    new TextBlock { Text = Strings.AuthIdentity, Classes = { "muted" }, Width = 120, VerticalAlignment = VerticalAlignment.Center }.Docked(Dock.Left),
                    _identity,
                },
            });
        }

        body.Children.Add(Field);
        body.Children.Add(_status);
        body.Children.Add(_finger);

        _detailsFrame = new Border { Padding = new Thickness(12), BorderThickness = new Thickness(1), Child = _details, IsVisible = false }
            .Res(Border.BackgroundProperty, Ui.Brush("surface-200")).Res(Border.BorderBrushProperty, Ui.Brush("line"));
        TextElement.SetFontSize(_detailsFrame, 12);
        body.Children.Add(_detailsFrame);

        _detailsButton = new Button { Name = "AuthDetails", Classes = { "ghost" }, Content = Strings.AuthDetails, Padding = new Thickness(8, 6) };
        _detailsButton.Click += (_, _) => ShowDetails(!_detailsFrame.IsVisible);
        _cancel = new Button { Name = "AuthCancel", Content = Strings.AuthCancel };
        _cancel.Click += (_, _) => Canceled?.Invoke(this, EventArgs.Empty);
        _go = new Button
        {
            Name = "AuthGo",
            Classes = { "primary" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new Icon { Glyph = "key", Size = 16, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = Strings.AuthAuthenticate, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        _go.Click += (_, _) => Field.RaiseSubmit();
        body.Children.Add(new DockPanel
        {
            Margin = new Thickness(0, 4, 0, 0),
            Children =
            {
                _detailsButton.Docked(Dock.Left),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _cancel, _go } },
            },
        });
        Child = body;

        Field.Edited += (_, _) => UpdateButtons();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _cancel.IsEnabled)
            {
                e.Handled = true;
                Canceled?.Invoke(this, EventArgs.Empty);
            }
        };
        UpdateButtons();
    }

    /// <summary>The password field.</summary>
    public PasswordField Field { get; }

    /// <summary>The account chosen to answer.</summary>
    public AuthIdentity Identity => _request.Identities[Math.Max(0, _identity?.SelectedIndex ?? 0)];

    /// <summary>Cancel or Esc.</summary>
    public event EventHandler? Canceled;

    /// <summary>Another account was chosen.</summary>
    public event EventHandler? IdentityChanged;

    /// <summary>The line of the fingerprint reader, below the password's own.</summary>
    public void SetFinger(FingerState state, int left) => _finger.Show(state, left);

    /// <summary>The status line, and whether the card takes input; Cancel may work when the rest does not.</summary>
    public void SetStatus(string text, AuthTone tone, bool enabled, bool canCancel = false)
    {
        _status.Text = text;
        _status.Res(TextBlock.ForegroundProperty, Ui.Brush(tone switch
        {
            AuthTone.Busy => "cyan",
            AuthTone.Error => "danger",
            AuthTone.Warning => "amber",
            _ => "ink-muted",
        }));
        AutomationProperties.SetLiveSetting(_status, tone == AuthTone.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        _enabled = enabled;
        Field.IsEnabled = enabled;
        if (_identity is not null)
            _identity.IsEnabled = enabled;
        _cancel.IsEnabled = enabled || canCancel;
        UpdateButtons();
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

    void UpdateButtons() => _go.IsEnabled = _enabled && Field.Length > 0;

    void ShowDetails(bool show)
    {
        _detailsFrame.IsVisible = _details.IsVisible = show;
        _detailsButton.Content = show ? Strings.AuthHideDetails : Strings.AuthDetails;
        if (!show)
            return;
        _details.Children.Clear();
        _details.RowDefinitions.Clear();
        var process = _request.Pid is { } pid
            ? _request.StartedBy is { } user ? Strings.AuthProcessBy(pid, user) : Strings.AuthProcessPid(pid)
            : null;
        var rows = new List<(string Name, string? Value, bool Mono)>
        {
            (Strings.AuthAction, _request.ActionId, true),
            (Strings.AuthVendor, _request.Vendor, false),
            (Strings.AuthProgram, _request.Program.Length > 0 ? _request.Program : null, true),
            (Strings.AuthProcess, process, true),
        };
        foreach (var (name, value, mono) in rows.Where(r => r.Value is not null))
        {
            var row = _details.RowDefinitions.Count;
            _details.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = name, Classes = { "muted" }, Margin = new Thickness(0, 2) };
            var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2) };
            if (mono)
                text.Classes.Add("mono");
            Grid.SetRow(label, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            _details.Children.Add(label);
            _details.Children.Add(text);
        }
    }
}
