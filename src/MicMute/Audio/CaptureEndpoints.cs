using System;
using System.Collections.Generic;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace MicMute;

/// <summary>One microphone. Used only on the audio thread, except for the mute callback.</summary>
internal interface ICaptureEndpoint : IDisposable
{
    string Id { get; }
    string Name { get; }
    bool IsActive { get; }
    bool Mute { get; set; }

    /// <summary>Reports every mute notification. The callback may arrive on any thread.</summary>
    void Subscribe(Action<bool> onMuteNotification);
}

/// <summary>Finds microphones. Lets tests replace the PC's real audio devices with fakes.</summary>
internal interface ICaptureEndpointSource : IDisposable
{
    /// <summary>Raised on any thread when a microphone is added, removed, renamed or made default.</summary>
    event Action? EndpointsChanged;

    ICaptureEndpoint? FindActiveById(string id);
    ICaptureEndpoint? FindDefault();
    IEnumerable<ICaptureEndpoint> EnumerateActive();
}

internal sealed class WasapiCaptureEndpoint : ICaptureEndpoint
{
    private readonly MMDevice _device;
    private AudioEndpointVolumeNotificationDelegate? _handler;

    public WasapiCaptureEndpoint(MMDevice device)
    {
        _device = device;
        Id = device.ID;
    }

    public string Id { get; }
    public string Name => _device.FriendlyName;
    public bool IsActive => _device.State == DeviceState.Active;

    public bool Mute
    {
        get => _device.AudioEndpointVolume.Mute;
        set => _device.AudioEndpointVolume.Mute = value;
    }

    public void Subscribe(Action<bool> onMuteNotification)
    {
        _handler = data => onMuteNotification(data.Muted);
        _device.AudioEndpointVolume.OnVolumeNotification += _handler;
    }

    public void Dispose()
    {
        if (_handler != null)
        {
            try { _device.AudioEndpointVolume.OnVolumeNotification -= _handler; }
            catch (Exception ex) { DiagnosticLogger.LogWarning("Failed to unsubscribe from the microphone: " + ex.Message); }
            _handler = null;
        }
        try { _device.Dispose(); }
        catch (Exception ex) { DiagnosticLogger.LogWarning("Failed to release the microphone: " + ex.Message); }
    }
}

/// <summary>Windows Core Audio implementation. Native callbacks only raise <see cref="EndpointsChanged"/>.</summary>
internal sealed class WasapiCaptureSource : ICaptureEndpointSource, IMMNotificationClient
{
    // Windows endpoint IDs start with the data flow: {0.0.0.…} is an output, {0.0.1.…} is an input.
    private const string OutputIdPrefix = "{0.0.0.";
    private static readonly Role[] DefaultRoles = { Role.Communications, Role.Console, Role.Multimedia };
    private static readonly Guid DeviceFriendlyName = new(0xa45c254e, 0xdf1c, 0x4efd, 0x80, 0x20, 0x67, 0xd1, 0x46, 0xa8, 0x50, 0xe0);
    private static readonly Guid DeviceInterfaceFriendlyName = new(0x026e516e, 0xb814, 0x414b, 0x83, 0xcd, 0x85, 0x6d, 0x6f, 0xef, 0x48, 0x22);

    private MMDeviceEnumerator? _enumerator;

    public event Action? EndpointsChanged;

    public WasapiCaptureSource()
    {
        _enumerator = new MMDeviceEnumerator();
        try { _enumerator.RegisterEndpointNotificationCallback(this); }
        catch { _enumerator.Dispose(); _enumerator = null; throw; }
    }

    public ICaptureEndpoint? FindActiveById(string id)
    {
        MMDevice? device = null;
        try
        {
            device = _enumerator?.GetDevice(id);
            if (device?.State == DeviceState.Active) return new WasapiCaptureEndpoint(device);
        }
        catch { }
        device?.Dispose();
        return null;
    }

    public ICaptureEndpoint? FindDefault()
    {
        MMDevice? device = _enumerator == null ? null : FindDefault(_enumerator);
        if (device == null)
        {
            // The audio service can invalidate an enumerator (early boot, service restart).
            MMDeviceEnumerator? fresh = null;
            try
            {
                fresh = new MMDeviceEnumerator();
                device = FindDefault(fresh);
                if (device != null)
                {
                    ReleaseEnumerator();
                    _enumerator = fresh;
                    fresh = null;
                    try { _enumerator.RegisterEndpointNotificationCallback(this); }
                    catch (Exception ex) { DiagnosticLogger.LogError("Could not watch for microphone changes", ex); }
                }
            }
            catch { }
            finally { fresh?.Dispose(); }
        }
        return device == null ? null : new WasapiCaptureEndpoint(device);
    }

    private static MMDevice? FindDefault(MMDeviceEnumerator enumerator)
    {
        foreach (Role role in DefaultRoles)
        {
            try { return enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, role); } catch { }
        }
        try
        {
            MMDeviceCollection endpoints = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            if (endpoints.Count > 0) return endpoints[0];
        }
        catch { }
        return null;
    }

    public IEnumerable<ICaptureEndpoint> EnumerateActive()
    {
        if (_enumerator == null) yield break;
        foreach (MMDevice device in _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            yield return new WasapiCaptureEndpoint(device);
        }
    }

    public void Dispose()
    {
        EndpointsChanged = null;
        ReleaseEnumerator();
    }

    private void ReleaseEnumerator()
    {
        MMDeviceEnumerator? enumerator = _enumerator;
        _enumerator = null;
        if (enumerator == null) return;
        try { enumerator.UnregisterEndpointNotificationCallback(this); } catch { }
        try { enumerator.Dispose(); } catch { }
    }

    private void RaiseIfInput(string? deviceId)
    {
        if (deviceId?.StartsWith(OutputIdPrefix, StringComparison.Ordinal) != true) EndpointsChanged?.Invoke();
    }

    void IMMNotificationClient.OnDeviceStateChanged(string deviceId, DeviceState newState) => RaiseIfInput(deviceId);
    void IMMNotificationClient.OnDeviceAdded(string deviceId) => RaiseIfInput(deviceId);
    void IMMNotificationClient.OnDeviceRemoved(string deviceId) => RaiseIfInput(deviceId);

    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Capture) EndpointsChanged?.Invoke();
    }

    void IMMNotificationClient.OnPropertyValueChanged(string deviceId, PropertyKey key)
    {
        bool isName = (key.formatId == DeviceFriendlyName && key.propertyId == 14)
            || (key.formatId == DeviceInterfaceFriendlyName && key.propertyId == 2);
        if (isName) RaiseIfInput(deviceId);
    }
}
