using System;
using System.Collections.Generic;
using System.Linq;

namespace MicMute.Tests;

/// <summary>Stands in for Windows' microphones, so no test ever changes the real one.</summary>
internal sealed class FakeMicrophones : ICaptureEndpointSource
{
    internal sealed class Mic
    {
        private bool _muted;
        public required string Id { get; init; }
        public required string Name { get; init; }
        public bool RejectsChanges { get; set; }
        public int Writes { get; private set; }
        public event Action<bool>? Changed;

        public bool Muted
        {
            get => _muted;
            set
            {
                if (RejectsChanges) throw new InvalidOperationException("device refused");
                Writes++;
                _muted = value;
                Changed?.Invoke(value); // Windows reports every change, including our own
            }
        }
    }

    private sealed class Endpoint : ICaptureEndpoint
    {
        private readonly FakeMicrophones _owner;
        private readonly Mic _mic;
        private Action<bool>? _callback;
        public Endpoint(FakeMicrophones owner, Mic mic) { _owner = owner; _mic = mic; }
        public string Id => _mic.Id;
        public string Name => _mic.Name;
        public bool IsActive => _owner._mics.Contains(_mic);
        public bool Mute { get => IsActive ? _mic.Muted : throw new InvalidOperationException("unplugged"); set => _mic.Muted = value; }
        public void Subscribe(Action<bool> onMuteNotification) => _mic.Changed += _callback = onMuteNotification;
        public void Dispose() { if (_callback != null) _mic.Changed -= _callback; }
    }

    private readonly List<Mic> _mics = new();
    private Mic? _default;

    public event Action? EndpointsChanged;

    /// <summary>Plugs a microphone in; like Windows with a new headset, it becomes the default.</summary>
    public Mic Plug(string id, bool muted = false, bool makeDefault = true)
    {
        var mic = new Mic { Id = id, Name = "Mic " + id };
        if (muted) mic.Muted = true;
        _mics.Add(mic);
        if (makeDefault || _default == null) _default = mic;
        EndpointsChanged?.Invoke();
        return mic;
    }

    public void Unplug(Mic mic)
    {
        _mics.Remove(mic);
        if (ReferenceEquals(_default, mic)) _default = _mics.LastOrDefault();
        EndpointsChanged?.Invoke();
    }

    public ICaptureEndpoint? FindActiveById(string id) => _mics.Where(m => m.Id == id).Select(m => new Endpoint(this, m)).FirstOrDefault();
    public ICaptureEndpoint? FindDefault() => _default == null ? null : new Endpoint(this, _default);
    public IEnumerable<ICaptureEndpoint> EnumerateActive() => _mics.ToArray().Select(m => new Endpoint(this, m));
    public void Dispose() => EndpointsChanged = null;
}

internal static class TestAudio
{
    public static AudioController WithoutMicrophone() => new(() => new FakeMicrophones());

    /// <summary>Waits until everything queued so far, and the notifications it caused, has run.</summary>
    public static void Settle(this AudioController audio)
    {
        for (int i = 0; i < 4; i++) audio.GetDeviceChoicesAsync().GetAwaiter().GetResult();
    }
}
