// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Reika.Config;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Overview;

/// <summary>
/// Adds and removes desktops, and writes them into the compositor's
/// settings, so they are there after the next login. The compositor changes
/// them first: from its settings alone it would always drop the last one.
/// The write comes once they have been still for a moment; a compositor that
/// reads the settings while another desktop is being added would drop that
/// one. Use on the UI thread.
/// </summary>
static class DesktopKeeper
{
    /// <summary>The compositor's limit.</summary>
    public const int Most = 6;

    static readonly TimeSpan Still = TimeSpan.FromMilliseconds(500);

    static DispatcherTimer? _timer;
    static int _before;

    public static void Add()
    {
        if (ShellWindows.Desktops.Count >= Most)
            return;
        Expect();
        ShellWindows.AddDesktop();
    }

    public static void Remove(ShellDesktop desk)
    {
        Expect();
        ShellWindows.RemoveDesktop(desk);
    }

    static void Expect()
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = Still };
            _timer.Tick += (_, _) => Save();
            ShellWindows.DesktopsChanged += (_, _) =>
            {
                if (_timer.IsEnabled)
                    Restart();
            };
        }
        if (!_timer.IsEnabled)
            _before = ShellWindows.Desktops.Count;
        Restart();
    }

    static void Restart()
    {
        _timer!.Stop();
        _timer.Start();
    }

    static void Save()
    {
        _timer!.Stop();
        var desks = ShellWindows.Desktops.OrderBy(d => d.Number).ToList();
        // None: the compositor went. As many as before: it refused.
        if (desks.Count == 0 || desks.Count == _before)
            return;
        try
        {
            SettingsFile.SaveDesktops(ConfigLayers.Standard("comp", "config.toml"),
                desks.Select(d => Pager.Named(d) ? d.Name : "").ToList());
            Log.Write($"desktops: {desks.Count}, saved");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ConfigException)
        {
            Log.Write($"desktops: {desks.Count}, for this session only: {e.Message}");
        }
    }
}
