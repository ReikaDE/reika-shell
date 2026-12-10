// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Desktop;

namespace Reika.Shell;

/// <summary>
/// Calls back when the installed programs change: a file in an
/// <c>applications/</c> folder of the data folders came, went, or changed
/// (a package installed or removed, a user's own entry), or such a folder
/// was made. <see cref="Quiet"/> after the last change, so a package's many
/// files make one call. The call comes on a thread pool thread.
/// </summary>
sealed class ApplicationsWatcher : IDisposable
{
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    readonly XdgEnvironment _environment;
    readonly Action _changed;
    readonly Timer _timer;
    readonly List<FileSystemWatcher> _watchers = [];
    readonly Lock _lock = new();
    bool _disposed;

    public ApplicationsWatcher(XdgEnvironment environment, Action changed)
    {
        _environment = environment;
        _changed = changed;
        _timer = new Timer(_ => Fire());
        lock (_lock)
            Watch();
    }

    void Fire()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            // A folder made since: watch it too.
            Watch();
        }
        _changed();
    }

    void Watch()
    {
        foreach (var watcher in _watchers)
            watcher.Dispose();
        _watchers.Clear();
        foreach (var data in _environment.AllDataDirs.Distinct(StringComparer.Ordinal))
        {
            var folder = Path.Join(data, "applications");
            if (Directory.Exists(folder))
                Add(folder, null, recursive: true);
            else if (Directory.Exists(data))
                Add(data, "applications", recursive: false);
        }
    }

    void Add(string folder, string? filter, bool recursive)
    {
        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = recursive,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
            };
            if (filter is not null)
                watcher.Filter = filter;
            watcher.Created += OnChange;
            watcher.Deleted += OnChange;
            watcher.Changed += OnChange;
            watcher.Renamed += OnChange;
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Out of inotify watches, for example: new programs then show
            // at the next login, as before.
            Log.Write($"applications: cannot watch {folder}: {e.Message}");
        }
    }

    // On the watcher's thread: the quiet time starts again.
    void OnChange(object? sender, FileSystemEventArgs e)
    {
        lock (_lock)
        {
            if (!_disposed)
                _timer.Change(Quiet, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            foreach (var watcher in _watchers)
                watcher.Dispose();
            _watchers.Clear();
        }
        _timer.Dispose();
    }
}
