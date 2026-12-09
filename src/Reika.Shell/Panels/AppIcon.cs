// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Reika.UI.Controls;

namespace Reika.Shell.Panels;

/// <summary>
/// A program's icon from the icon theme, sharp at the screen's scale; the
/// design's window glyph when the theme has none of its names.
/// </summary>
sealed class AppIcon : Decorator
{
    readonly Panels.IconView _image = new();
    readonly Icon _fallback = new() { Glyph = "window" };
    IReadOnlyList<string> _names = [];

    public AppIcon(double size)
    {
        Size = size;
        Width = Height = size;
        _image.Width = _image.Height = size;
        _fallback.Size = size;
        Child = _image;
    }

    public double Size { get; }

    /// <summary>The design's glyph shown when the theme has none of the names.</summary>
    public string FallbackGlyph
    {
        get => _fallback.Glyph ?? "window";
        set => _fallback.Glyph = value;
    }

    /// <summary>The icon names to try in order.</summary>
    public IReadOnlyList<string> Names
    {
        get => _names;
        set
        {
            if (_names.SequenceEqual(value))
                return;
            _names = value;
            Refresh();
        }
    }

    /// <summary>The names for a window: its own icon, its program's, its app ID.</summary>
    public static IReadOnlyList<string> For(string icon, string appId)
    {
        var names = new List<string>();
        if (icon.Length > 0)
            names.Add(icon);
        if (appId.Length > 0)
        {
            if (ShellHost.Apps.ForAppId(appId) is { Icon.Length: > 0 } entry)
                names.Add(entry.Icon);
            names.Add(appId);
            names.Add(appId.ToLowerInvariant());
        }
        return names;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ShellHost.IconsChanged += OnIcons;
        if (TopLevel.GetTopLevel(this) is { } top)
            top.ScalingChanged += OnIcons;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ShellHost.IconsChanged -= OnIcons;
        if (TopLevel.GetTopLevel(this) is { } top)
            top.ScalingChanged -= OnIcons;
        base.OnDetachedFromVisualTree(e);
    }

    void OnIcons(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
            return;
        var scale = (int)Math.Ceiling(top.RenderScaling);
        var tint = this.BrushOf("ink") is ISolidColorBrush ink ? ink.Color : Colors.White;
        var bitmap = ShellHost.Icons.First(_names, (int)Size, scale, tint);
        _image.Source = bitmap;
        Child = bitmap is null ? _fallback : _image;
    }
}
