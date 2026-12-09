// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Reika.Shell.Tray;
using Reika.UI.Controls;

namespace Reika.Shell.Panels;

/// <summary>
/// A level in an applet (the design's volume row): a glyph, or a mute
/// button when the row can be muted (amber with a crossed speaker when it
/// is); the name; the level in mono, or "Muted"; and a slider. A level
/// that comes from outside while the slider is held does not move it.
/// </summary>
sealed class LevelRow : Grid
{
    readonly Icon _glyph;
    readonly Button? _mute;
    readonly TextBlock _name = new() { TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    readonly TextBlock _value = new() { Classes = { "mono", "muted" }, HorizontalAlignment = HorizontalAlignment.Right };
    readonly Slider _slider;
    readonly string _icon;
    bool _held, _setting, _muted;
    int _level;

    /// <param name="icon">The glyph, or the leading control's glyph when it mutes.</param>
    /// <param name="canMute">A mute button instead of a plain glyph.</param>
    /// <param name="minimum">The lowest the slider goes.</param>
    public LevelRow(string name, string icon, bool canMute, int minimum = 0)
    {
        Name = name;
        _icon = icon;
        ColumnDefinitions = new ColumnDefinitions("Auto,*");
        ColumnSpacing = 8;
        Margin = new Thickness(0, 2);
        _glyph = new Icon { Glyph = icon, Size = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _slider = new Slider { Name = name + "Slider", Minimum = minimum, Maximum = 100, SmallChange = 1, LargeChange = 5 };
        _slider.ValueChanged += (_, e) =>
        {
            if (!_setting)
                LevelChanged?.Invoke(this, (int)Math.Round(e.NewValue));
        };
        _slider.AddHandler(Thumb.DragStartedEvent, (_, _) => _held = true);
        _slider.AddHandler(Thumb.DragCompletedEvent, (_, _) =>
        {
            _held = false;
            Show();
        });
        Control lead;
        if (!canMute)
            lead = new Border { Width = TrayButton.Size, Height = TrayButton.Size, Child = _glyph };
        else
        {
            _mute = new Button { Name = name + "Mute", Width = TrayButton.Size, Height = TrayButton.Size, Content = _glyph };
            _mute.Classes.Add("tray");
            _mute.Res(ThemeProperty, "Reika.Shell.PanelButton");
            _mute.Click += (_, _) => MuteChanged?.Invoke(this, !_muted);
            lead = _mute;
        }
        lead.VerticalAlignment = VerticalAlignment.Center;
        var label = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { _name, _value } };
        Grid.SetColumn(_value, 1);
        var main = new StackPanel { Children = { label, _slider } };
        Grid.SetColumn(main, 1);
        Children.Add(lead);
        Children.Add(main);
    }

    /// <summary>The user moved the slider: the level in percent.</summary>
    public event EventHandler<int>? LevelChanged;

    /// <summary>The user pressed the mute button: whether to mute.</summary>
    public event EventHandler<bool>? MuteChanged;

    /// <summary>The words "Muted", for the value.</summary>
    public string MutedText { get; set; } = "";

    /// <summary>Mute and unmute descriptions for screen readers.</summary>
    public Func<bool, string>? MuteName { get; set; }

    /// <summary>The name shown, and its leading glyph's.</summary>
    public string Label
    {
        get => _name.Text ?? "";
        set
        {
            _name.Text = value;
            Avalonia.Automation.AutomationProperties.SetName(_slider, value);
        }
    }

    /// <summary>Shows a level from outside.</summary>
    public void Set(int level, bool muted)
    {
        _level = level;
        _muted = muted;
        Show();
    }

    void Show()
    {
        _value.Text = _muted ? MutedText : $"{_level}%";
        _glyph.Glyph = _muted ? "mute" : _icon;
        _glyph.Res(Icon.ForegroundProperty, Ui.Brush(_muted ? "amber" : "ink"));
        _slider.Classes.Set("muted", _muted);
        if (_mute is not null)
        {
            var tip = MuteName?.Invoke(_muted) ?? "";
            ToolTip.SetTip(_mute, tip);
            Avalonia.Automation.AutomationProperties.SetName(_mute, tip);
        }
        if (_held)
            return;
        _setting = true;
        _slider.Value = Math.Clamp(_level, _slider.Minimum, _slider.Maximum);
        _setting = false;
    }
}
