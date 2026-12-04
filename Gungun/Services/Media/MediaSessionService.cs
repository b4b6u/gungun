using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Gungun.Services.Media;

/// <summary>
/// The system's media sessions, narrowed to what the transport pill needs: whichever session is
/// current, what it is playing, and the five commands on the pill. Nothing here touches XAML except
/// the album art, which has to be decoded on the UI thread.
/// </summary>
/// <remarks>
/// Every subscription is symmetric — the session is released before the next one is adopted — so a
/// player closing and another opening leaves exactly one set of handlers alive. The system raises
/// these events on its own threads, so <see cref="Changed"/> is always raised on the dispatcher.
/// </remarks>
internal sealed class MediaSessionService : IDisposable
{
    private readonly DispatcherQueue _dispatcher;

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private ImageSource? _artwork;
    private int _generation;
    private bool _started;
    private bool _disposed;

    internal MediaSessionService(DispatcherQueue dispatcher) => _dispatcher = dispatcher;

    /// <summary>Raised on the UI thread whenever anything the pill draws has changed.</summary>
    internal event EventHandler? Changed;

    internal MediaSnapshot Snapshot { get; private set; } = MediaSnapshot.Empty;

    /// <summary>The current session's art, or null while it has none (or it is still decoding).</summary>
    internal ImageSource? Artwork => _artwork;

    /// <summary>
    /// Asks the system for its session manager and adopts whatever is playing. Requests can fail on
    /// locked-down machines; the pill then simply never appears.
    /// </summary>
    internal async Task StartAsync()
    {
        if (_started || _disposed)
        {
            return;
        }

        _started = true;

        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            Adopt(_manager.GetCurrentSession());
        }
        catch (Exception ex)
        {
            AppLogger.Log("The media session manager is unavailable; the transport pill stays hidden", ex);
        }
    }

    /// <summary>Play or pause, whichever the session is not doing.</summary>
    internal Task TogglePlayPauseAsync() => InvokeAsync(session => session.TryTogglePlayPauseAsync());

    internal Task SkipNextAsync() => InvokeAsync(session => session.TrySkipNextAsync());

    internal Task SkipPreviousAsync() => InvokeAsync(session => session.TrySkipPreviousAsync());

    internal Task ToggleShuffleAsync() =>
        InvokeAsync(session => session.TryChangeShuffleActiveAsync(!Snapshot.Shuffle));

    /// <summary>Off → all → one → off, the order Windows' own transport uses.</summary>
    internal Task CycleRepeatAsync() =>
        InvokeAsync(session => session.TryChangeAutoRepeatModeAsync(ToSystem(MediaRepeatCycle.Next(Snapshot.Repeat))));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ReleaseSession();

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager = null;
        }
    }

    /// <summary>
    /// Sends one transport command. A player that refuses returns false instead of throwing, and the
    /// ones that do throw only ever fail this one command, so the pill keeps working either way.
    /// </summary>
    private async Task InvokeAsync(Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> command)
    {
        if (_session is not { } session)
        {
            return;
        }

        try
        {
            await command(session);
        }
        catch (Exception ex)
        {
            AppLogger.Log("A media transport command was refused", ex);
        }

        // Not every player raises PlaybackInfoChanged before the click settles, so read the state
        // back rather than trusting that the event is on its way.
        UpdatePlayback();
    }

    /// <summary>Stops listening to the session we hold, before replacing or dropping it.</summary>
    private void ReleaseSession()
    {
        if (_session is not { } session)
        {
            return;
        }

        session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
        session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
        _session = null;

        _generation++;
        _artwork = null;
    }

    /// <summary>Points the pill at a session (or at nothing) and reads it once.</summary>
    private void Adopt(GlobalSystemMediaTransportControlsSession? session)
    {
        ReleaseSession();

        if (session is null)
        {
            Snapshot = MediaSnapshot.Empty;
            Raise();
            return;
        }

        _session = session;
        session.MediaPropertiesChanged += OnMediaPropertiesChanged;
        session.PlaybackInfoChanged += OnPlaybackInfoChanged;

        // The pill appears with the title and art in place rather than growing into them.
        Snapshot = MediaSnapshot.Empty with { HasSession = true };
        _ = UpdatePropertiesAsync();
        UpdatePlayback();
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args) =>
        Post(() => Adopt(PickSession(sender)));

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args) =>
        Post(() => _ = UpdatePropertiesAsync());

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args) =>
        Post(UpdatePlayback);

    /// <summary>
    /// The session the system calls current, or failing that the first one actually playing: some
    /// players keep a session open without ever taking the current slot.
    /// </summary>
    private static GlobalSystemMediaTransportControlsSession? PickSession(
        GlobalSystemMediaTransportControlsSessionManager manager)
    {
        if (manager.GetCurrentSession() is { } current)
        {
            return current;
        }

        try
        {
            return manager.GetSessions().FirstOrDefault(session =>
                session.GetPlaybackInfo().PlaybackStatus ==
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The media session list could not be read", ex);
            return null;
        }
    }

    /// <summary>Reads the transport state: what it is doing, and which buttons it will accept.</summary>
    private void UpdatePlayback()
    {
        if (_session is not { } session)
        {
            return;
        }

        GlobalSystemMediaTransportControlsSessionPlaybackInfo? info;

        try
        {
            info = session.GetPlaybackInfo();
        }
        catch (Exception ex)
        {
            AppLogger.Log("The media playback state could not be read", ex);
            return;
        }

        var controls = info?.Controls;

        // A player that publishes no control set still accepts every command, so only an explicit
        // false disables a button: "no answer" must not look like a dead pill.
        static bool Allowed(bool? reported) => reported ?? true;

        Snapshot = Snapshot with
        {
            IsPlaying = info?.PlaybackStatus switch
            {
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => true,
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => false,
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => false,
                // Changing, Opened and Closed say nothing about intent: keep the last answer.
                _ => Snapshot.IsPlaying,
            },
            Shuffle = info?.IsShuffleActive ?? false,
            Repeat = FromSystem(info?.AutoRepeatMode),
            CanShuffle = Allowed(controls?.IsShuffleEnabled),
            CanPrevious = Allowed(controls?.IsPreviousEnabled),
            CanPlayPause = Allowed(controls?.IsPlayEnabled) || Allowed(controls?.IsPauseEnabled),
            CanNext = Allowed(controls?.IsNextEnabled),
            CanRepeat = Allowed(controls?.IsRepeatEnabled),
        };

        Raise();
    }

    /// <summary>Reads the title, artist and album art of the session we hold.</summary>
    private async Task UpdatePropertiesAsync()
    {
        if (_session is not { } session)
        {
            return;
        }

        var generation = ++_generation;

        try
        {
            var properties = await session.TryGetMediaPropertiesAsync();
            if (Superseded(session, generation))
            {
                return;
            }

            Snapshot = Snapshot with
            {
                Title = properties?.Title ?? string.Empty,
                Artist = properties?.Artist ?? string.Empty,
            };

            var artwork = await LoadArtworkAsync(properties?.Thumbnail);
            if (Superseded(session, generation))
            {
                return;
            }

            _artwork = artwork;
            Raise();
        }
        catch (Exception ex)
        {
            AppLogger.Log("The media title and art could not be read", ex);
        }
    }

    /// <summary>
    /// Whether the read that is finishing has been overtaken: the track changed, or the player did,
    /// while it was waiting on the system. Stale answers are dropped rather than painted.
    /// </summary>
    private bool Superseded(GlobalSystemMediaTransportControlsSession session, int generation) =>
        generation != _generation || !ReferenceEquals(_session, session);

    /// <summary>Decodes the album art, which has to happen on the UI thread: it becomes a brush.</summary>
    private async Task<ImageSource?> LoadArtworkAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null)
        {
            return null;
        }

        try
        {
            // The stream has to outlive the decode, so it is disposed only once the bitmap is built.
            using var stream = await reference.OpenReadAsync();
            return await OnUiThreadAsync(stream);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The album art could not be opened", ex);
            return null;
        }
    }

    private Task<ImageSource?> OnUiThreadAsync(IRandomAccessStream stream)
    {
        var completion = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!_dispatcher.TryEnqueue(async () =>
            {
                try
                {
                    var bitmap = new BitmapImage();
                    await bitmap.SetSourceAsync(stream);
                    completion.TrySetResult(bitmap);
                }
                catch (Exception ex)
                {
                    AppLogger.Log("The album art could not be decoded", ex);
                    completion.TrySetResult(null);
                }
            }))
        {
            completion.TrySetResult(null);
        }

        return completion.Task;
    }

    /// <summary>Raises the change notification on the UI thread, from whichever thread asked.</summary>
    private void Raise()
    {
        if (_dispatcher.HasThreadAccess)
        {
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        Post(() => Changed?.Invoke(this, EventArgs.Empty));
    }

    private void Post(Action action)
    {
        if (_disposed)
        {
            return;
        }

        if (_dispatcher.HasThreadAccess)
        {
            action();
            return;
        }

        _dispatcher.TryEnqueue(() => action());
    }

    private static MediaPlaybackAutoRepeatMode ToSystem(MediaRepeat repeat) => repeat switch
    {
        MediaRepeat.Track => MediaPlaybackAutoRepeatMode.Track,
        MediaRepeat.List => MediaPlaybackAutoRepeatMode.List,
        _ => MediaPlaybackAutoRepeatMode.None,
    };

    private static MediaRepeat FromSystem(MediaPlaybackAutoRepeatMode? repeat) => repeat switch
    {
        MediaPlaybackAutoRepeatMode.Track => MediaRepeat.Track,
        MediaPlaybackAutoRepeatMode.List => MediaRepeat.List,
        _ => MediaRepeat.Off,
    };
}
