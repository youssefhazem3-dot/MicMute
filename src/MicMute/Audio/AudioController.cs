using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MicMute;

/// <summary>Owns the active microphone on a dedicated STA dispatcher; native callbacks only queue work.</summary>
public class AudioController : IDisposable
{
    private const string NoMicrophoneMessage = "No active audio capture devices found.";

    private readonly AudioWorkQueue _workQueue;
    private readonly AudioMuteState _muteState = new();
    private ICaptureEndpointSource? _source;
    private ICaptureEndpoint? _current;
    private string _targetDeviceId = string.Empty;
    private string _currentId = string.Empty;
    private string _currentName = "No Device";
    private volatile bool _syncAllMicrophones;
    private volatile bool _lockMuteState;
    private int _cachedMuteState = -1;
    private int _disposed;

    // Audio-thread state.
    private bool? _intendedMute;   // last mute state the user saw; survives losing or switching the microphone
    private bool? _pendingMute;    // explicit request that arrived while no microphone was available
    private bool? _holdRestoreMute; // state to return to when the Hold shortcut is released
    private bool _missingReported;

    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public event EventHandler? DevicesChanged;
    public event EventHandler<MuteStateChangedEventArgs>? MuteStateChanged;
    public event EventHandler<string>? WarningNotification;

    public AudioController() : this(static () => new WasapiCaptureSource()) { }

    internal AudioController(Func<ICaptureEndpointSource> createSource)
    {
        _workQueue = new AudioWorkQueue();
        try
        {
            _workQueue.InvokeAsync(() =>
            {
                _source = createSource();
                _source.EndpointsChanged += NotifyDevicesChanged;
            }).GetAwaiter().GetResult();
        }
        catch { _workQueue.Dispose(); throw; }
    }

    public bool IsMuted => !IsDisposed && Volatile.Read(ref _cachedMuteState) == 1;
    public string CurrentDeviceName => Volatile.Read(ref _currentName);
    public string CurrentDeviceId => Volatile.Read(ref _currentId);

    public bool SyncAllMicrophones
    {
        get => _syncAllMicrophones;
        set => _syncAllMicrophones = value;
    }

    public bool LockMuteState
    {
        get => _lockMuteState;
        set
        {
            _lockMuteState = value;
            if (!value) return;
            Queue(() =>
            {
                if (_current == null) return;
                try { RecordState(_muteState.Current ?? _current.Mute); }
                catch (Exception ex) { DiagnosticLogger.LogWarning("Mute Lock could not read the microphone: " + ex.Message); }
            });
        }
    }

    /// <summary>
    /// Sets the mute state. Without a microphone the request is remembered and applied to the next one,
    /// so "Always Start Muted" still works when a headset appears after MicMute has started.
    /// </summary>
    public void SetMute(bool value, bool showOsd = true) => Queue(() => SetMuteOnAudioThread(value, showOsd));

    public void ToggleMute()
    {
        Queue(() =>
        {
            _holdRestoreMute = null; // a deliberate toggle wins over a shortcut that is still held
            if (TryReadMute(out bool current)) SetMuteOnAudioThread(!current, showOsd: true);
        });
    }

    /// <summary>Hold shortcut pressed: flips the mute state and remembers what to return to.</summary>
    public void BeginHold()
    {
        Queue(() =>
        {
            if (!TryReadMute(out bool current)) return;
            _holdRestoreMute ??= current;
            SetMuteOnAudioThread(!_holdRestoreMute.Value, showOsd: true);
        });
    }

    /// <summary>
    /// Hold shortcut released: returns to the state from before the press. This never flips the current
    /// state, so another app changing mute meanwhile cannot leave push-to-talk reversed.
    /// </summary>
    public void EndHold()
    {
        Queue(() =>
        {
            if (_holdRestoreMute is not bool restore) return;
            _holdRestoreMute = null;
            SetMuteOnAudioThread(restore, showOsd: true);
        });
    }

    public void SetTargetDevice(string deviceId)
    {
        Queue(() => { _targetDeviceId = deviceId ?? string.Empty; UpdateActiveDevice(); });
    }

    public void ForceUpdateActiveDevice() => Queue(UpdateActiveDevice);

    /// <summary>
    /// Lists the microphones to choose from. The first entry has an empty ID and means
    /// "follow the Windows default microphone".
    /// </summary>
    public Task<List<AudioDevice>> GetDeviceChoicesAsync()
    {
        if (IsDisposed) return Task.FromResult(new List<AudioDevice>());
        return _workQueue.InvokeAsync(() =>
        {
            var devices = new List<AudioDevice>();
            if (IsDisposed || _source == null) return devices;
            foreach (ICaptureEndpoint endpoint in _source.EnumerateActive())
            {
                using (endpoint) { devices.Add(new AudioDevice(endpoint.Id, endpoint.Name)); }
            }
            if (devices.Count > 0)
            {
                using ICaptureEndpoint? fallback = _source.FindDefault();
                devices.Insert(0, new AudioDevice(string.Empty, fallback == null ? "Windows default" : $"Windows default ({fallback.Name})"));
            }
            return devices;
        });
    }

    private void SetMuteOnAudioThread(bool value, bool showOsd)
    {
        if (IsDisposed) return;
        if (_current == null) UpdateActiveDevice();
        if (_current == null)
        {
            _pendingMute = value;
            return;
        }

        _pendingMute = null;
        _intendedMute = value;
        bool? before = _muteState.Current;
        Exception? failure = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_current == null) break;
            try
            {
                _current.Mute = value;
                if (_syncAllMicrophones) ApplyToOtherMicrophones(value, _current.Id);
                RecordState(value);
                if (before != value) MuteStateChanged?.Invoke(this, new MuteStateChangedEventArgs(value, showOsd));
                return;
            }
            catch (Exception ex)
            {
                failure = ex;
                if (attempt == 0) UpdateActiveDevice(); // the endpoint may have been invalidated; rebind once
            }
        }
        DiagnosticLogger.LogError("Setting the mute state failed", failure);
        WarningNotification?.Invoke(this, "Failed to set mute state: " + (failure?.Message ?? NoMicrophoneMessage));
    }

    private bool TryReadMute(out bool muted)
    {
        muted = false;
        if (_current == null) UpdateActiveDevice();
        for (int attempt = 0; _current != null && attempt < 2; attempt++)
        {
            try { muted = _current.Mute; return true; }
            catch (Exception ex)
            {
                DiagnosticLogger.LogWarning("Reading the mute state failed: " + ex.Message);
                if (attempt == 0) UpdateActiveDevice();
            }
        }
        if (_current != null && _muteState.Current is bool known) { muted = known; return true; }
        WarningNotification?.Invoke(this, NoMicrophoneMessage);
        return false;
    }

    private void ApplyToOtherMicrophones(bool value, string activeId)
    {
        if (IsDisposed || _source == null) return;
        try
        {
            foreach (ICaptureEndpoint endpoint in _source.EnumerateActive())
            {
                using (endpoint)
                {
                    if (string.Equals(endpoint.Id, activeId, StringComparison.OrdinalIgnoreCase)) continue;
                    try { endpoint.Mute = value; }
                    catch (Exception ex) { DiagnosticLogger.LogWarning("Sync All Mics skipped a microphone: " + ex.Message); }
                }
            }
        }
        catch (Exception ex) { DiagnosticLogger.LogWarning("Sync All Mics could not list microphones: " + ex.Message); }
    }

    private void UpdateActiveDevice()
    {
        if (IsDisposed || _source == null) return;
        ICaptureEndpoint? candidate = _targetDeviceId.Length > 0 ? _source.FindActiveById(_targetDeviceId) : null;
        candidate ??= _source.FindDefault();

        if (candidate != null && _current != null && TryRefreshCurrent(candidate)) return;

        DetachCurrentDevice();
        if (candidate == null)
        {
            if (!_missingReported) WarningNotification?.Invoke(this, NoMicrophoneMessage);
            _missingReported = true;
            MuteStateChanged?.Invoke(this, new MuteStateChangedEventArgs(false, false));
            return;
        }
        _missingReported = false;
        Bind(candidate);
    }

    /// <summary>Re-reads the microphone already in use. Returns false when it must be bound again.</summary>
    private bool TryRefreshCurrent(ICaptureEndpoint candidate)
    {
        try
        {
            if (!string.Equals(candidate.Id, _currentId, StringComparison.OrdinalIgnoreCase) || !_current!.IsActive) return false;
            bool muted = _current.Mute; // also detects endpoints invalidated by the audio service
            if (_lockMuteState && _intendedMute is bool locked && locked != muted)
            {
                _current.Mute = locked;
                muted = locked;
            }
            if (_syncAllMicrophones) ApplyToOtherMicrophones(muted, _currentId);
            string name = candidate.Name;
            bool changed = _muteState.Current != muted || name != _currentName;
            Volatile.Write(ref _currentName, name);
            RecordState(muted);
            if (changed) MuteStateChanged?.Invoke(this, new MuteStateChangedEventArgs(muted, false));
            candidate.Dispose();
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogWarning("Current microphone was invalidated and will be bound again: " + ex.Message);
            return false;
        }
    }

    private void Bind(ICaptureEndpoint endpoint)
    {
        bool? previous = _intendedMute;
        _current = endpoint;
        try
        {
            Volatile.Write(ref _currentId, endpoint.Id);
            Volatile.Write(ref _currentName, endpoint.Name);
            endpoint.Subscribe(muted => OnMuteNotification(endpoint, muted));
            bool muted = endpoint.Mute;

            // A muted user stays muted on the new microphone. The reverse is never forced, because that
            // would unmute a microphone someone muted on purpose; only an explicit request or Mute Lock may.
            bool? required = _pendingMute ?? (_lockMuteState || previous == true ? previous : null);
            if (required is bool value && value != muted)
            {
                try
                {
                    endpoint.Mute = value;
                    muted = value;
                }
                catch (Exception ex)
                {
                    // Show the real state rather than pretending the microphone is muted.
                    DiagnosticLogger.LogError("Could not carry the mute state to the new microphone", ex);
                    WarningNotification?.Invoke(this, "Could not change the new microphone: " + ex.Message);
                }
            }
            bool wasRequested = _pendingMute.HasValue;
            _pendingMute = null;
            if (_syncAllMicrophones) ApplyToOtherMicrophones(muted, endpoint.Id);
            RecordState(muted);
            // If switching microphones changed what the user last saw, tell them.
            bool showOsd = !wasRequested && previous is bool before && before != muted;
            MuteStateChanged?.Invoke(this, new MuteStateChangedEventArgs(muted, showOsd));
        }
        catch (Exception ex)
        {
            DetachCurrentDevice();
            DiagnosticLogger.LogError("Microphone could not be initialized", ex);
            WarningNotification?.Invoke(this, "Failed to initialize microphone: " + ex.Message);
            MuteStateChanged?.Invoke(this, new MuteStateChangedEventArgs(false, false));
        }
    }

    private void OnMuteNotification(ICaptureEndpoint source, bool muted)
    {
        // Never read COM or wait for the UI from this callback: unregister/dispose may wait for it.
        Queue(() =>
        {
            if (!ReferenceEquals(source, _current)) return;
            try
            {
                if (_lockMuteState && (_intendedMute ?? _muteState.Current) is bool locked && muted != locked)
                {
                    source.Mute = locked;
                    if (_syncAllMicrophones) ApplyToOtherMicrophones(locked, source.Id);
                    RecordState(locked);
                    return;
                }
                if (!_muteState.TryApplyNotification(muted, () => source.Mute, out bool current)) return;
                RecordState(current);
                if (_syncAllMicrophones) ApplyToOtherMicrophones(current, source.Id);
                MuteStateChanged?.Invoke(this, new MuteStateChangedEventArgs(current, true));
            }
            catch (Exception ex) { WarningNotification?.Invoke(this, "Could not read microphone state: " + ex.Message); }
        });
    }

    private void RecordState(bool muted)
    {
        _intendedMute = muted;
        _muteState.RecordLocalChange(muted);
        Volatile.Write(ref _cachedMuteState, muted ? 1 : 0);
    }

    private void DetachCurrentDevice()
    {
        ICaptureEndpoint? previous = _current;
        _current = null;
        Volatile.Write(ref _currentId, string.Empty);
        Volatile.Write(ref _currentName, "No Device");
        Volatile.Write(ref _cachedMuteState, -1);
        _muteState.Reset();
        previous?.Dispose();
    }

    private void NotifyDevicesChanged()
    {
        Queue(() =>
        {
            UpdateActiveDevice();
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    private void Queue(Action action)
    {
        if (IsDisposed) return;
        Task queued = _workQueue.InvokeAsync(() => { if (!IsDisposed) action(); });
        _ = queued.ContinueWith(task =>
            DiagnosticLogger.LogError("Audio operation failed", task.Exception?.GetBaseException()),
            TaskContinuationOptions.OnlyOnFaulted);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        DevicesChanged = null;
        MuteStateChanged = null;
        WarningNotification = null;
        Task cleanup = _workQueue.InvokeAsync(() =>
        {
            // Quitting while the Hold shortcut is down must not leave push-to-talk open.
            if (_holdRestoreMute is bool restore && _current != null)
            {
                try { _current.Mute = restore; } catch (Exception ex) { DiagnosticLogger.LogError("Could not restore the mute state on exit", ex); }
            }
            DetachCurrentDevice();
            _source?.Dispose();
            _source = null;
        });
        bool finished;
        try { finished = cleanup.Wait(TimeSpan.FromMilliseconds(100)); }
        catch (AggregateException ex)
        {
            DiagnosticLogger.LogError("Audio cleanup failed", ex.GetBaseException());
            finished = true;
        }
        if (finished) _workQueue.Dispose();
        else _ = cleanup.ContinueWith(_ => _workQueue.Dispose(), TaskScheduler.Default);
        GC.SuppressFinalize(this);
    }
}
