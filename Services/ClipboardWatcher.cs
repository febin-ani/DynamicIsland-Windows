using System;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using DynamicIsland.Interop;

namespace DynamicIsland.Services;

/// <summary>
/// In-memory clipboard text history (never written to disk). Lives on the UI thread.
/// Skips content that password managers mark as private.
/// </summary>
internal sealed class ClipboardWatcher : IDisposable
{
    private const int MaxItems = 20;
    private const int MaxItemLength = 10_000;

    private readonly HwndSource _source;
    // SetDataObject(copy: true) raises WM_CLIPBOARDUPDATE more than once, so ignore our own text for a moment.
    private string? _ownText;
    private DateTime _ownTextUntil;

    public ObservableCollection<string> History { get; } = new();
    public event Action<string>? Copied;

    public ClipboardWatcher(HwndSource source)
    {
        _source = source;
        _source.AddHook(WndProc);
        Native.AddClipboardFormatListener(_source.Handle);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_CLIPBOARDUPDATE)
        {
            // Read after the message returns; the clipboard owner may still hold it open.
            _ = OnClipboardUpdatedAsync();
        }
        return IntPtr.Zero;
    }

    private async Task OnClipboardUpdatedAsync()
    {
        string? text = null;
        for (int attempt = 0; attempt < 5 && text == null; attempt++)
        {
            try
            {
                var data = Clipboard.GetDataObject();
                if (data == null) return;
                if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") ||
                    data.GetDataPresent("Clipboard Viewer Ignore"))
                    return;
                if (!data.GetDataPresent(DataFormats.UnicodeText)) return;
                text = data.GetData(DataFormats.UnicodeText) as string;
            }
            catch (COMException)
            {
                await Task.Delay(40); // clipboard busy, try again shortly
            }
        }

        if (string.IsNullOrWhiteSpace(text)) return;
        if (text == _ownText && DateTime.UtcNow < _ownTextUntil) return;
        if (text.Length > MaxItemLength) text = text[..MaxItemLength];

        History.Remove(text);
        History.Insert(0, text);
        while (History.Count > MaxItems) History.RemoveAt(History.Count - 1);
        Copied?.Invoke(text);
    }

    /// <summary>Puts text back on the clipboard without re-announcing it as a new copy.</summary>
    public bool Restore(string text)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                _ownText = text;
                _ownTextUntil = DateTime.UtcNow.AddSeconds(1);
                Clipboard.SetDataObject(text, copy: true);
                History.Remove(text);
                History.Insert(0, text);
                return true;
            }
            catch (COMException)
            {
                System.Threading.Thread.Sleep(30);
            }
        }
        return false;
    }

    public void Clear() => History.Clear();

    public void Dispose()
    {
        Native.RemoveClipboardFormatListener(_source.Handle);
        _source.RemoveHook(WndProc);
    }
}
