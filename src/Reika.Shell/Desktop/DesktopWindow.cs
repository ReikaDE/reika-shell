// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Desktop;

/// <summary>
/// A screen's desktop, under every window: the wallpaper (the user's
/// image, or Reika's own), and on the primary screen the desktop icons.
/// It covers the whole screen, panels included.
/// </summary>
sealed class DesktopWindow : ShellWindow
{
    readonly Panel _root = new();
    readonly Wallpaper _drawn = new();
    readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    string? _imagePath;

    public DesktopWindow(string output, bool primary, bool icons)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Background,
            Edges = ShellEdges.Top | ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
            // Under the panels too.
            ExclusiveZone = -1,
            // The icons take keys once clicked.
            Keyboard = icons ? ShellKeyboard.OnDemand : ShellKeyboard.None,
            Namespace = "reika-desktop",
            Output = output,
        })
    {
        OutputName = output;
        Primary = primary;
        HasIcons = icons;
        _root.Children.Add(_drawn);
        _root.Children.Add(_image);
        if (icons)
            _root.Children.Add(new DesktopIcons(this, Folder(), ShellHost.Mime, new DesktopPlaces(PlacesFile())));
        Content = _root;
        PointerReleased += OnReleased;
        ApplyWallpaper();
        ShellHost.SettingsChanged += OnSettings;
        Opened += (_, _) => Log($"opened, scale {RenderScaling}");
        Closed += (_, _) =>
        {
            ShellHost.SettingsChanged -= OnSettings;
            Log("closed");
        };
    }

    public string OutputName { get; }

    /// <summary>Whether it is the primary screen's, with the icons.</summary>
    public bool Primary { get; }

    /// <summary>Whether it shows the Desktop folder's items.</summary>
    public bool HasIcons { get; }

    /// <summary>The same wallpaper for another window, which has to ask again when the settings change.</summary>
    public Control WallpaperCopy()
    {
        ApplyWallpaper();
        return _image.Source is { } image ? new Image { Source = image, Stretch = Stretch.UniformToFill } : new Wallpaper();
    }

    static string Folder()
    {
        var home = ShellHost.Apps.Environment.Home;
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(home, ".config");
        return DesktopFolder.Path(home, config);
    }

    static string? PlacesFile()
    {
        var home = ShellHost.Apps.Environment.Home;
        var state = Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } s ? s : Path.Combine(home, ".local", "state");
        return home.Length == 0 && state.Length == 0 ? null : Path.Combine(state, "reika", "shell", "desktop-places");
    }

    void OnSettings(object? sender, EventArgs e) => ApplyWallpaper();

    /// <summary>A right click on the wallpaper (not on an icon): the settings of how it looks.</summary>
    void OnReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (e.Handled || e.InitialPressMouseButton != Avalonia.Input.MouseButton.Right
            || SettingsApp.Menu(
                ("DesktopWallpaper", "appearance", Strings.ShellDesktopWallpaper, "moon"),
                ("DesktopDisplays", "displays", Strings.ShellDesktopDisplays, "display")) is not { } menu)
            return;
        e.Handled = true;
        menu.Opened += (_, _) =>
        {
            Ui.FocusMenu(menu);
            Ui.CloseWithWindow(menu);
            Log("menu opened");
        };
        menu.Closed += (_, _) => Log("menu closed");
        menu.ShowAt(_root, showAtPointer: true);
    }

    /// <summary>The user's image when it can be read, else Reika's own.</summary>
    void ApplyWallpaper()
    {
        var path = ShellHost.Settings.Wallpaper;
        if (path == _imagePath)
            return;
        _imagePath = path;
        var old = _image.Source as IDisposable;
        _image.Source = null;
        old?.Dispose();
        if (path.Length > 0)
        {
            try
            {
                _image.Source = new Bitmap(path);
                Log($"wallpaper: {path}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                Log($"wallpaper: {path} cannot be shown ({e.Message}); Reika's own instead");
            }
        }
        _image.IsVisible = _image.Source is not null;
        _drawn.IsVisible = !_image.IsVisible;
        if (_drawn.IsVisible)
            Log("wallpaper: Reika's own");
    }

    public void Log(string what) => Shell.Log.Write($"desktop {OutputName}: {what}");
}
