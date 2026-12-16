using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>A file or folder parked on the shelf. Only the path is kept; nothing is copied.</summary>
internal sealed record ShelfItem(string Path, string Name, ImageSource? Icon);

/// <summary>
/// Files dropped on the island, waiting to be dragged into another app.
/// Kept in memory only: the shelf is empty again after a restart.
/// </summary>
internal sealed class FileShelf
{
    public const int MaxItems = 30;

    public ObservableCollection<ShelfItem> Items { get; } = new();

    /// <summary>Adds paths that exist and aren't already on the shelf. Returns how many were added.</summary>
    public int Add(IEnumerable<string> paths)
    {
        int added = 0;
        foreach (var path in paths)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) continue;
            if (Items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) continue;
            if (Items.Count >= MaxItems) Items.RemoveAt(Items.Count - 1); // oldest goes
            Items.Insert(0, new ShelfItem(path, DisplayName(path), ShellIcon.For(path)));
            added++;
        }
        return added;
    }

    public void Remove(ShelfItem item) => Items.Remove(item);

    public void Clear() => Items.Clear();

    /// <summary>Drops items whose file was moved or deleted since it was shelved.</summary>
    public void Prune()
    {
        foreach (var gone in Items.Where(i => !File.Exists(i.Path) && !Directory.Exists(i.Path)).ToList())
            Items.Remove(gone);
    }

    private static string DisplayName(string path)
    {
        var name = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(name) ? path : name; // a drive root like C:\ has no file name
    }
}

/// <summary>The icon Explorer shows for a file or folder.</summary>
internal static class ShellIcon
{
    private const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    public static ImageSource? For(string path)
    {
        var info = new SHFILEINFO();
        if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON) == IntPtr.Zero
            || info.hIcon == IntPtr.Zero)
            return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Log.Warn($"No icon for a shelf item: {ex.GetType().Name}");
            return null;
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }
}
