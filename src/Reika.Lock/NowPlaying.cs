// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace Reika.Lock;

/// <summary>What a player plays, as the lock shows it.</summary>
sealed record Track(string Player, string Title, string Artist, bool Playing, bool CanPrevious, bool CanNext, bool CanPlayPause);

/// <summary>
/// Now playing, through MPRIS on the session bus: the player that plays,
/// else one that is paused; nothing when none is, or there is no bus.
/// Previous, play or pause, and next go to that player. Its state is read
/// again whenever a player's properties change or a player comes or goes.
/// Events come on the UI thread.
/// </summary>
sealed class NowPlaying : IDisposable
{
    const string Prefix = "org.mpris.MediaPlayer2.";
    const string Path = "/org/mpris/MediaPlayer2";
    const string PlayerInterface = "org.mpris.MediaPlayer2.Player";

    DBusConnection? _connection;
    readonly List<IDisposable> _subscriptions = [];
    bool _reading, _again, _disposed;

    /// <summary>The track shown; null when there is none.</summary>
    public Track? Current { get; private set; }

    /// <summary>Raised when <see cref="Current"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Watches the players on this connection, and reads them.</summary>
    public async Task StartAsync(DBusConnection connection)
    {
        try
        {
            _subscriptions.Add(await connection.AddMatchAsync(
                new MatchRule
                {
                    Type = MessageType.Signal,
                    Sender = "org.freedesktop.DBus",
                    Interface = "org.freedesktop.DBus",
                    Member = "NameOwnerChanged",
                    // Not by Arg0Namespace: Tmds writes "arg0Namespace", which dbus-daemon refuses.
                },
                static (Message m, object? _) => m.GetBodyReader().ReadString(),
                n =>
                {
                    if (n.HasValue && n.Value.StartsWith(Prefix, StringComparison.Ordinal))
                        Dispatcher.UIThread.Post(Read);
                },
                emitOnCapturedContext: false, ObserverFlags.None, null));
            _subscriptions.Add(await connection.AddMatchAsync(
                new MatchRule
                {
                    Type = MessageType.Signal,
                    Path = Path,
                    Interface = "org.freedesktop.DBus.Properties",
                    Member = "PropertiesChanged",
                },
                static (Message m, object? _) => true,
                _ => Dispatcher.UIThread.Post(Read),
                emitOnCapturedContext: false, ObserverFlags.None, null));
        }
        catch (Exception e)
        {
            Log.Write($"media: cannot watch the players: {e.Message}");
            return;
        }
        if (_disposed)
            return;
        _connection = connection;
        Read();
    }

    /// <summary>Reads every player again; once more if something changed meanwhile.</summary>
    void Read()
    {
        if (_connection is null || _disposed)
            return;
        if (_reading)
        {
            _again = true;
            return;
        }
        _reading = true;
        Log.Run(ReadAsync(_connection), "media");
    }

    async Task ReadAsync(DBusConnection connection)
    {
        try
        {
            do
            {
                _again = false;
                var names = await connection.ListServicesAsync();
                var tracks = new List<Track>();
                foreach (var name in names.Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
                {
                    if (await ReadPlayerAsync(connection, name) is { } track)
                        tracks.Add(track);
                }
                var shown = tracks.FirstOrDefault(t => t.Playing) ?? tracks.FirstOrDefault();
                if (shown != Current && !_disposed)
                {
                    Current = shown;
                    Log.Write(shown is null ? "media: nothing playing" : $"media: {(shown.Playing ? "playing" : "paused")} in {shown.Player}");
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }
            while (_again && !_disposed);
        }
        finally
        {
            _reading = false;
        }
    }

    /// <summary>A player's track, if it plays or is paused; null if it is stopped or does not answer.</summary>
    static async Task<Track?> ReadPlayerAsync(DBusConnection connection, string name)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(name, Path, "org.freedesktop.DBus.Properties", "GetAll", "s");
            writer.WriteString(PlayerInterface);
            message = writer.CreateMessage();
        }
        Dictionary<string, VariantValue> properties;
        try
        {
            var call = connection.CallMethodAsync(message, static (Message m, object? _) =>
                m.GetBodyReader().ReadDictionaryOfStringToVariantValue(), null);
            if (await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(2))) != call)
                return null;
            properties = await call;
        }
        catch (DBusErrorReplyException)
        {
            return null;
        }
        VariantValue? Get(string key) => properties.TryGetValue(key, out var v) ? v : default(VariantValue?);
        bool Flag(string key) => Get(key) is { Type: VariantValueType.Bool } b && b.GetBool();
        var status = Get("PlaybackStatus") is { Type: VariantValueType.String } s ? s.GetString() : "";
        if (status is not ("Playing" or "Paused"))
            return null;
        string title = "", artist = "";
        if (Get("Metadata") is { Type: VariantValueType.Dictionary } metadata)
        {
            var tags = metadata.GetDictionary<string, VariantValue>();
            if (tags.TryGetValue("xesam:title", out var t) && t.Type == VariantValueType.String)
                title = t.GetString();
            if (tags.TryGetValue("xesam:artist", out var a) && a is { Type: VariantValueType.Array, ItemType: VariantValueType.String })
                artist = string.Join(", ", a.GetArray<string>());
        }
        var player = name[Prefix.Length..];
        // A player's own name stands in for a track without a title.
        if (title.Length == 0)
            title = player.Split('.')[0];
        return new Track(name, title, artist, status == "Playing",
            Flag("CanGoPrevious"), Flag("CanGoNext"), Flag("CanPlay") || Flag("CanPause"));
    }

    /// <summary>Previous, PlayPause, or Next of the shown player.</summary>
    public void Send(string member)
    {
        if (_connection is not { } connection || Current is not { } track)
            return;
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(track.Player, Path, PlayerInterface, member);
            message = writer.CreateMessage();
        }
        Log.Write($"media: {member} in {track.Player}");
        Log.Run(Ignoring(connection.CallMethodAsync(message)), "media");
    }

    static async Task Ignoring(Task call)
    {
        try
        {
            await call;
        }
        catch (DBusErrorReplyException e)
        {
            Log.Write($"media: the player refused: {e.ErrorName}");
        }
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var s in _subscriptions)
            s.Dispose();
        _subscriptions.Clear();
        _connection = null;
    }
}
