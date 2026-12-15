using System;
using System.Runtime.InteropServices;
using DynamicIsland.Interop;

namespace DynamicIsland.Services;

/// <summary>
/// Watches the default playback device's master volume and follows the default device when it changes.
/// Events fire on a COM worker thread; callers marshal to the UI thread themselves.
/// </summary>
internal sealed class VolumeService : IAudioEndpointVolumeCallback, IMMNotificationClient, IDisposable
{
    private const int eRender = 0;
    private const int eMultimedia = 1;
    private const int CLSCTX_ALL = 0x17;

    private readonly object _gate = new();
    private IMMDeviceEnumerator? _enumerator;
    private IAudioEndpointVolume? _endpoint;
    private Guid _ownContext = Guid.NewGuid();
    private bool _disposed;

    /// <summary>Level 0..1, muted.</summary>
    public event Action<float, bool>? VolumeChanged;

    public bool IsAvailable => _endpoint != null;

    public void Start()
    {
        try
        {
            _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            _enumerator.RegisterEndpointNotificationCallback(this);
            BindDefaultDevice();
        }
        catch (Exception ex)
        {
            Log.Error("Volume service failed to start", ex);
        }
    }

    private void BindDefaultDevice()
    {
        lock (_gate)
        {
            if (_disposed || _enumerator == null) return;
            ReleaseEndpoint();

            if (_enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out var device) != 0 || device == null)
                return; // no output device right now

            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj) == 0)
            {
                _endpoint = (IAudioEndpointVolume)obj;
                _endpoint.RegisterControlChangeNotify(this);
            }
            Marshal.ReleaseComObject(device);
        }
    }

    private void ReleaseEndpoint()
    {
        if (_endpoint == null) return;
        try { _endpoint.UnregisterControlChangeNotify(this); } catch { /* device already gone */ }
        Marshal.ReleaseComObject(_endpoint);
        _endpoint = null;
    }

    public (float level, bool muted) Get()
    {
        lock (_gate)
        {
            if (_endpoint == null) return (0, false);
            _endpoint.GetMasterVolumeLevelScalar(out var level);
            _endpoint.GetMute(out var muted);
            return (level, muted);
        }
    }

    public void Nudge(float delta)
    {
        lock (_gate)
        {
            if (_endpoint == null) return;
            _endpoint.GetMasterVolumeLevelScalar(out var level);
            float next = Math.Clamp(level + delta, 0f, 1f);
            _endpoint.SetMasterVolumeLevelScalar(next, ref _ownContext);
            if (next > 0)
            {
                _endpoint.GetMute(out var muted);
                if (muted) _endpoint.SetMute(false, ref _ownContext);
            }
        }
    }

    // AUDIO_VOLUME_NOTIFICATION_DATA: GUID (16) | BOOL bMuted (4) | float fMasterVolume (4) | ...
    int IAudioEndpointVolumeCallback.OnNotify(IntPtr data)
    {
        if (data == IntPtr.Zero) return 0;
        bool muted = Marshal.ReadInt32(data, 16) != 0;
        float level = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(data, 20));
        VolumeChanged?.Invoke(level, muted);
        return 0;
    }

    int IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string? id)
    {
        if (flow == eRender && role == eMultimedia)
        {
            // Rebinding inside the callback can deadlock; hop off the notification thread.
            System.Threading.Tasks.Task.Run(BindDefaultDevice);
        }
        return 0;
    }

    int IMMNotificationClient.OnDeviceStateChanged(string deviceId, int newState) => 0;
    int IMMNotificationClient.OnDeviceAdded(string deviceId) => 0;
    int IMMNotificationClient.OnDeviceRemoved(string deviceId) => 0;
    int IMMNotificationClient.OnPropertyValueChanged(string deviceId, PropertyKey key) => 0;

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseEndpoint();
            if (_enumerator != null)
            {
                try { _enumerator.UnregisterEndpointNotificationCallback(this); } catch { }
                Marshal.ReleaseComObject(_enumerator);
                _enumerator = null;
            }
        }
    }
}
