using System.Runtime.InteropServices;

namespace SmartDesktop.Shell.Windows.Interop;

/// <summary>
/// 桌面项枚举用的补充声明。桌面视图的 IFolderView::Item 在本机返回 S_OK + 空指针，
/// 因此改用 IShellFolder::EnumObjects 拿子 PIDL，再用 IFolderView::GetItemPosition 读位置。
/// </summary>
internal static class ShellFolderGuids
{
    internal static readonly Guid ShellFolder = new("000214E6-0000-0000-C000-000000000046");
    internal static readonly Guid DesktopFolderId = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
}

internal static class ShellFolderConstants
{
    internal const uint ShtcnfFolders = 0x20;      // SHCONTF_FOLDERS
    internal const uint ShtcnfNonFolders = 0x40;   // SHCONTF_NONFOLDERS
    internal const uint ShtcnfIncludeHidden = 0x80;
}

[ComImport]
[Guid("000214E6-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellFolder
{
    [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr bindContext, IntPtr name, out uint eaten, out IntPtr pidl,
        ref uint attributes);
    [PreserveSig] int EnumObjects(IntPtr hwnd, uint flags, out IntPtr enumIdList);
    [PreserveSig] int BindToObject(IntPtr pidl, IntPtr bindContext, [In] ref Guid riid, out IntPtr result);
    [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr bindContext, [In] ref Guid riid, out IntPtr result);
    [PreserveSig] int CompareIDs(IntPtr param, IntPtr pidl1, IntPtr pidl2);
    [PreserveSig] int CreateViewObject(IntPtr hwnd, [In] ref Guid riid, out IntPtr result);
    [PreserveSig] int GetAttributesOf(uint count, IntPtr pidls, ref uint attributes);
    [PreserveSig] int GetUIObjectOf(IntPtr hwnd, uint count, IntPtr pidls, [In] ref Guid riid, IntPtr reserved,
        out IntPtr result);
    [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr name);
    [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, IntPtr name, uint flags, out IntPtr newPidl);
}

[ComImport]
[Guid("000214F2-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEnumIDList
{
    [PreserveSig] int Next(uint count, out IntPtr pidl, out uint fetched);
    [PreserveSig] int Skip(uint count);
    [PreserveSig] int Reset();
    [PreserveSig] int Clone(out IntPtr clone);
}

internal static class ShellFolderNative
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHGetKnownFolderIDList")]
    internal static extern int SHGetKnownFolderIDList([In] ref Guid folderId, uint flags, IntPtr token, out IntPtr pidl);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHCreateItemFromIDList")]
    internal static extern int SHCreateItemFromIDList(IntPtr pidl, [In] ref Guid riid, out IntPtr item);

    /// <summary>用「父文件夹 + 子 PIDL」直接取 IShellItem，避免手工拼接绝对 PIDL。</summary>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHCreateItemWithParent")]
    internal static extern int SHCreateItemWithParent(IntPtr parentPidl, IShellFolder parentFolder, IntPtr childPidl,
        [In] ref Guid riid, out IntPtr item);
}
