// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;

namespace Reika.Lock;

/// <summary>
/// What every screen's lock shows: who, the computer's name, the clock,
/// the wallpaper, now playing, the unread notifications' count, and the
/// battery. <see cref="Changed"/> comes every second (the clock's
/// separator blinks) and when anything else changes. Use on the UI thread.
/// </summary>
sealed class LockModel : IDisposable
{
    readonly DispatcherTimer _timer;

    public LockModel(Account account, string host, string wallpaperPath, bool clock24, NowPlaying media)
    {
        Account = account;
        Host = host;
        WallpaperPath = wallpaperPath;
        Clock24 = clock24;
        Media = media;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Tick());
        _timer.Start();
    }

    public Account Account { get; }

    public string Host { get; }

    /// <summary>The user's wallpaper; empty for Reika's own.</summary>
    public string WallpaperPath { get; }

    public bool Clock24 { get; }

    public NowPlaying Media { get; }

    public DateTime Now { get; private set; } = DateTime.Now;

    /// <summary>Unread notifications, as the shell counts them; null without the shell.</summary>
    public int? Notifications { get; private set; }

    /// <summary>The battery's charge in percent; null without one.</summary>
    public int? Battery { get; private set; }

    /// <summary>Raised on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised every second, after <see cref="Changed"/>.</summary>
    public event EventHandler? Ticked;

    public void SetNotifications(int? count)
    {
        if (count == Notifications)
            return;
        Notifications = count;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetBattery(int? percent)
    {
        if (percent == Battery)
            return;
        Battery = percent;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    void Tick()
    {
        Now = DateTime.Now;
        Changed?.Invoke(this, EventArgs.Empty);
        Ticked?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => _timer.Stop();
}
