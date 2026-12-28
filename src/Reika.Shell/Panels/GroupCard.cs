// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Surfaces;
using Reika.UI;

namespace Reika.Shell.Panels;

/// <summary>
/// A window in a <see cref="TaskGroupPopup"/>: its icon and title over a
/// live picture of it, or a sketch when the compositor has none.
/// </summary>
sealed class GroupCard : Button
{
    // The picture has 6 px around it, inside the card's line of 1 px.
    const double CardWidth = 150, ViewWidth = CardWidth - 14, ViewHeight = 84;

    readonly AppIcon _icon = new(14);
    readonly TextBlock _title = new TextBlock
    {
        FontSize = 12,
        LineHeight = 16,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    }.AsData();
    readonly WindowPicture _picture;

    public GroupCard(PanelWindow panel, ShellToplevel window, int index)
    {
        Window = window;
        Name = $"Card-{window.Id}";
        Width = CardWidth;
        Padding = default;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Classes.Add("card");
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        this.Res(BackgroundProperty, Ui.Brush("surface-300"));

        DockPanel.SetDock(_icon, Dock.Left);
        _icon.Margin = new Thickness(0, 0, 6, 0);
        _picture = new WindowPicture(ViewWidth, index);
        var view = new Panel { Height = ViewHeight, Margin = new Thickness(6, 0, 6, 6), Children = { _picture } };
        view.Res(Panel.BackgroundProperty, Ui.Brush("surface-000"));
        Content = new StackPanel
        {
            Children =
            {
                new DockPanel { Margin = new Thickness(8, 6), Children = { _icon, _title } },
                view,
            },
        };

        _picture.SizeChangedTo += (_, size) => panel.Log($"preview {Window.Id}: {size}");
        Update(window);
    }

    public ShellToplevel Window { get; private set; }

    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>Shows the window as it is now.</summary>
    public void Update(ShellToplevel window)
    {
        Window = window;
        _icon.Names = AppIcon.For(window.Icon, window.AppId);
        _title.Text = window.Title;
        _picture.Window = window.Identifier;
        Classes.Set("current", TaskFocus.IsActive(window));
        AutomationProperties.SetName(this, window.Title);
    }
}
