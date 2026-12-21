using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using DynamicIsland.Interop;

namespace DynamicIsland.Services;

/// <summary>What is using the camera and microphone right now.</summary>
internal sealed record PrivacyState(bool Camera, IReadOnlyList<string> MicApps)
{
    public static readonly PrivacyState None = new(false, Array.Empty<string>());
    public bool Mic => MicApps.Count > 0;
    public bool Any => Camera || Mic;

    public bool SameAs(PrivacyState o) => Camera == o.Camera && MicApps.SequenceEqual(o.MicApps);
}

/// <summary>
/// Polls once a second, without admin rights:
/// - Microphone: apps with an open capture stream on any input device (the Core Audio session list).
/// - Camera: a webcam powered up to D0. Webcams sleep in D3 when nothing streams; Windows keeps
///   which app uses the camera in a database only admins can read, so the camera has no app name.
/// Raises <see cref="Changed"/> on a thread-pool thread.
/// </summary>
internal sealed class PrivacyService : IDisposable
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);
    private const int eCapture = 1, DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 0x17;

    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "DynamicIsland", "audiodg", "System", "Idle",
    };

    private readonly int _ownPid = Environment.ProcessId;
    private Timer? _timer;
    private int _polling;
    private IMMDeviceEnumerator? _devices;

    public PrivacyState Current { get; private set; } = PrivacyState.None;
    public event Action? Changed;

    public void Start() => _timer = new Timer(_ => Tick(), null, TimeSpan.Zero, Poll);

    private void Tick()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            bool camera = false;
            try { camera = CameraPowered(); }
            catch (Exception ex) { Log.Warn($"Camera check failed: {ex.Message}"); }

            IReadOnlyList<string> mic = Array.Empty<string>();
            try { mic = MicApps(); }
            catch (Exception ex) { Log.Warn($"Microphone check failed: {ex.GetType().Name} {ex.Message}"); }

            var next = new PrivacyState(camera, mic);
            if (!next.SameAs(Current))
            {
                Current = next;
                Changed?.Invoke();
            }
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    // ---------- microphone ----------

    private IReadOnlyList<string> MicApps()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        _devices ??= (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        if (_devices.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out var collection) != 0 || collection == null)
            return Array.Empty<string>();
        try
        {
            collection.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var device) != 0 || device == null) continue;
                try { ReadDevice(device, names); }
                finally { Marshal.ReleaseComObject(device); }
            }
        }
        finally { Marshal.ReleaseComObject(collection); }
        return names.ToList();
    }

    private void ReadDevice(IMMDevice device, SortedSet<string> names)
    {
        var iid = typeof(IAudioSessionManager2).GUID;
        if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var managerObj) != 0) return;
        var manager = (IAudioSessionManager2)managerObj;
        try
        {
            if (manager.GetSessionEnumerator(out var sessions) != 0 || sessions == null) return;
            try
            {
                sessions.GetCount(out int n);
                for (int i = 0; i < n; i++)
                {
                    if (sessions.GetSession(i, out var obj) != 0 || obj == null) continue;
                    try
                    {
                        var control = (IAudioSessionControl2)obj;
                        control.GetState(out int state);
                        if (state != 1) continue; // AudioSessionStateActive: the app is recording now
                        control.GetProcessId(out uint pid);
                        if (pid == 0 || pid == _ownPid) continue;
                        string? name = ProcessNameOf((int)pid);
                        if (name == null || Ignored.Contains(name)) continue;
                        names.Add(MediaService.FriendlyAppName(name));
                    }
                    catch (InvalidCastException) { }
                    finally { Marshal.ReleaseComObject(obj); }
                }
            }
            finally { Marshal.ReleaseComObject(sessions); }
        }
        finally { Marshal.ReleaseComObject(manager); }
    }

    private static string? ProcessNameOf(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch { return null; }
    }

    // ---------- camera ----------

    private const string CameraClass = "{ca3e7ab9-b4c3-4ae6-8251-579ef933890f}";
    private const string ImageClass = "{6bdd1fc6-810f-11d0-bec7-08002be2f71f}"; // older webcams (and scanners)
    private const uint CM_GETIDLIST_FILTER_PRESENT = 0x100, CM_GETIDLIST_FILTER_CLASS = 0x200;
    private const int PowerDeviceD0 = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    // DEVPKEY_Device_PowerData: a CM_POWER_DATA whose second ULONG is the device's current D-state.
    private static DEVPROPKEY PowerDataKey = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 32 };

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint len, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, uint len, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint devInst, string id, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint type, byte[] buffer, ref uint size, uint flags);

    private static bool CameraPowered()
    {
        var ids = DeviceIds(CameraClass);
        // The Image class also holds scanners, which may stay powered: only use it for cameras when
        // the machine has no device in the Camera class.
        if (ids.Count == 0) ids = DeviceIds(ImageClass);
        foreach (var id in ids)
        {
            if (CM_Locate_DevNodeW(out uint dev, id, 0) != 0) continue;
            var buf = new byte[64];
            uint size = (uint)buf.Length;
            if (CM_Get_DevNode_PropertyW(dev, ref PowerDataKey, out _, buf, ref size, 0) != 0 || size < 8) continue;
            if (BitConverter.ToInt32(buf, 4) == PowerDeviceD0) return true;
        }
        return false;
    }

    private static List<string> DeviceIds(string classGuid)
    {
        const uint flags = CM_GETIDLIST_FILTER_CLASS | CM_GETIDLIST_FILTER_PRESENT;
        if (CM_Get_Device_ID_List_SizeW(out uint len, classGuid, flags) != 0 || len <= 1) return new();
        var buf = new char[len];
        if (CM_Get_Device_ID_ListW(classGuid, buf, len, flags) != 0) return new();
        return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
        if (_devices != null)
        {
            try { Marshal.ReleaseComObject(_devices); } catch { }
            _devices = null;
        }
    }
}
