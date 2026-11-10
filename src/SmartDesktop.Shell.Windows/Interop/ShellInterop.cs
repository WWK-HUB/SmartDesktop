using System.Runtime.InteropServices;

namespace SmartDesktop.Shell.Windows.Interop;

/// <summary>
/// Windows Shell COM 声明。全部手写 [ComImport]（本阶段项目文件只读，禁止引入 CsWin32 等包）。
/// 方法顺序按 Windows SDK 10.0.26100 的 ExDisp.h / ShObjIdl_core.h 逐槽核对：
/// IFolderView 14 槽、IFolderView2 +9 槽、IShellBrowser 15 槽（含 IOleWindow 2 槽）、
/// IShellView 13 槽（含 IOleWindow 2 槽）、IShellItem 5 槽、IPersistIDList(IPersist) 3 槽、
/// IShellWindows(IDispatch) 13 槽。末尾未使用的方法不声明。
/// </summary>
internal static class ShellGuids
{
    internal static readonly Guid ShellWindowsClass = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    internal static readonly Guid ShellWindows = new("85CB6900-4D95-11CF-960C-0080C7F4EE85");
    internal static readonly Guid ServiceProvider = new("6D5140C1-7436-11CE-8034-00AA006009FA");
    internal static readonly Guid TopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    internal static readonly Guid ShellBrowser = new("000214E2-0000-0000-C000-000000000046");
    internal static readonly Guid ShellView = new("000214E3-0000-0000-C000-000000000046");
    internal static readonly Guid FolderView = new("cde725b0-ccc9-4519-917e-325d72fab4ce");
    internal static readonly Guid FolderView2 = new("1af3a467-214f-4298-908e-06b03e0b39f9");
    internal static readonly Guid ShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    internal static readonly Guid PersistIdList = new("1079acfc-29bd-11d3-8e0d-00c04f6837d5");
}

internal static class ShellConstants
{
    internal const int CsvDeskTop = 0;           // CSIDL_DESKTOP
    internal const int SwcDesktop = 8;           // SWC_DESKTOP
    internal const int SwfoNeedDispatch = 1;     // SWFO_NEEDDISPATCH

    internal const uint SigdnNormalDisplay = 0x00000000;          // SIGDN_NORMALDISPLAY
    internal const uint SigdnDesktopAbsoluteParsing = 0x80028000; // SIGDN_DESKTOPABSOLUTEPARSING

    internal const uint SfgaoFolder = 0x20000000;
    internal const uint SfgaoLink = 0x00010000;
    internal const uint SfgaoStream = 0x00400000;
    internal const uint SfgaoFileSystem = 0x40000000;

    internal const uint FwfAutoArrange = 0x0001;
    internal const uint FwfSnapToGrid = 0x0004;
    internal const uint FwfNoIcons = 0x1000;

    internal const uint SvgioAllView = 0x0002; // SVGIO_ALLVIEW
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint
{
    public int X;
    public int Y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MonitorInfo
{
    public int Size;
    public NativeRect Monitor;
    public NativeRect Work;
    public uint Flags;
}

[ComImport]
[Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class ShellWindowsClass
{
}

// IDispatch 的 4 个槽位必须先声明（ExDisp.h: IShellWindows : public IDispatch）。
[ComImport]
[Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellWindows
{
    [PreserveSig] int GetTypeInfoCount(out uint pctinfo);
    [PreserveSig] int GetTypeInfo(uint iTInfo, uint lcid, IntPtr ppTInfo);
    [PreserveSig] int GetIDsOfNames([In] ref Guid riid, IntPtr rgszNames, uint cNames, uint lcid, IntPtr rgDispId);
    [PreserveSig] int Invoke(int dispIdMember, [In] ref Guid riid, uint lcid, ushort wFlags,
        IntPtr pDispParams, IntPtr pVarResult, IntPtr pExcepInfo, IntPtr puArgErr);

    [PreserveSig] int get_Count(out int count);
    [PreserveSig] int Item([In] object index, [MarshalAs(UnmanagedType.Interface)] out object folder);
    [PreserveSig] int get__NewEnum([MarshalAs(UnmanagedType.Interface)] out object enumerator);
    [PreserveSig] int Register([MarshalAs(UnmanagedType.Interface)] object pid, int hWnd, int swClass, out int cookie);
    [PreserveSig] int RegisterPending(int threadId, [In] ref object location, [In] ref object root, int swClass, out int cookie);
    [PreserveSig] int Revoke(int cookie);
    [PreserveSig] int OnNavigate(int cookie, [In] ref object location);
    [PreserveSig] int OnActivated(int cookie, [MarshalAs(UnmanagedType.Bool)] bool active);
    [PreserveSig] int FindWindowSW([In] ref object location, [In] ref object root, int swClass, out int hwnd,
        int swfwOptions, [MarshalAs(UnmanagedType.Interface)] out object dispatch);
}

[ComImport]
[Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IServiceProviderNative
{
    [PreserveSig] int QueryService([In] ref Guid service, [In] ref Guid riid, out IntPtr serviceInterface);
}

// ShObjIdl_core.h: IShellBrowser : public IOleWindow（先 2 个 IOleWindow 槽位），随后
// InsertMenusSB, SetMenuSB, RemoveMenusSB, SetStatusTextSB, EnableModelessSB, TranslateAcceleratorSB,
// BrowseObject, GetViewStateStream, GetControlWindow, SendControlMsg, QueryActiveShellView(第13槽),
// OnViewWindowActive, SetToolbarItems
[ComImport]
[Guid("000214E2-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellBrowser
{
    [PreserveSig] int GetWindow(out IntPtr hwnd);
    [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enterMode);
    [PreserveSig] int InsertMenusSB(IntPtr sharedMenu, IntPtr menuWidths);
    [PreserveSig] int SetMenuSB(IntPtr sharedMenu, IntPtr holeMenu, IntPtr activeObject);
    [PreserveSig] int RemoveMenusSB(IntPtr sharedMenu);
    [PreserveSig] int SetStatusTextSB(IntPtr statusText);
    [PreserveSig] int EnableModelessSB([MarshalAs(UnmanagedType.Bool)] bool enable);
    [PreserveSig] int TranslateAcceleratorSB(IntPtr message, ushort id);
    [PreserveSig] int BrowseObject(IntPtr pidl, uint flags);
    [PreserveSig] int GetViewStateStream(uint mode, out IntPtr stream);
    [PreserveSig] int GetControlWindow(uint id, out IntPtr hwnd);
    [PreserveSig] int SendControlMsg(uint id, uint message, IntPtr wParam, IntPtr lParam, out IntPtr result);
    [PreserveSig] int QueryActiveShellView(out IntPtr shellView);
    [PreserveSig] int OnViewWindowActive(IntPtr shellView);
    [PreserveSig] int SetToolbarItems(IntPtr toolbar, uint count, uint flags);
}

// ShObjIdl_core.h: IShellView : public IOleWindow（先 2 个 IOleWindow 槽位），随后
// TranslateAccelerator, EnableModeless, UIActivate, Refresh, CreateViewWindow, DestroyViewWindow,
// GetCurrentInfo, AddPropertySheetPages, SaveViewState, SelectItem, GetItemObject
[ComImport]
[Guid("000214E3-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellView
{
    [PreserveSig] int GetWindow(out IntPtr hwnd);
    [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enterMode);
    [PreserveSig] int TranslateAccelerator(IntPtr message);
    [PreserveSig] int EnableModeless([MarshalAs(UnmanagedType.Bool)] bool enable);
    [PreserveSig] int UIActivate(uint state);
    [PreserveSig] int Refresh();
    [PreserveSig] int CreateViewWindow(IntPtr previousView, IntPtr browser, IntPtr rect, out IntPtr hwnd);
    [PreserveSig] int DestroyViewWindow();
    [PreserveSig] int GetCurrentInfo(IntPtr folderSettings);
    [PreserveSig] int AddPropertySheetPages(uint reserved, IntPtr callback, IntPtr parameter);
    [PreserveSig] int SaveViewState();
    [PreserveSig] int SelectItem(IntPtr pidl, uint flags);
    [PreserveSig] int GetItemObject(uint item, [In] ref Guid riid, out IntPtr result);
}

// ShObjIdl_core.h IFolderView: GetCurrentViewMode, SetCurrentViewMode, GetFolder, Item, ItemCount,
// Items, GetSelectionMarkedItem, GetFocusedItem, GetItemPosition, GetSpacing, GetDefaultSpacing,
// GetAutoArrange, SelectItem, SelectAndPositionItems
[ComImport]
[Guid("cde725b0-ccc9-4519-917e-325d72fab4ce")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView
{
    [PreserveSig] int GetCurrentViewMode(out uint viewMode);
    [PreserveSig] int SetCurrentViewMode(uint viewMode);
    [PreserveSig] int GetFolder([In] ref Guid riid, out IntPtr folder);
    [PreserveSig] int Item(int itemIndex, [In] ref Guid riid, out IntPtr item);
    [PreserveSig] int ItemCount(uint flags, out int count);
    [PreserveSig] int Items(uint flags, [In] ref Guid riid, out IntPtr items);
    [PreserveSig] int GetSelectionMarkedItem(out int itemIndex);
    [PreserveSig] int GetFocusedItem(out int itemIndex);
    [PreserveSig] int GetItemPosition(IntPtr childPidl, out NativePoint point);
    [PreserveSig] int GetSpacing(out NativePoint spacing);
    [PreserveSig] int GetDefaultSpacing(out NativePoint spacing);
    [PreserveSig] int GetAutoArrange();
    [PreserveSig] int SelectItem(int itemIndex, uint flags);
    [PreserveSig] int SelectAndPositionItems(uint count, IntPtr pidls, IntPtr points, uint flags);
}

// IFolderView2 = IFolderView 的 14 槽 + 自身到 GetCurrentFolderFlags 的 9 槽
[ComImport]
[Guid("1af3a467-214f-4298-908e-06b03e0b39f9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView2
{
    [PreserveSig] int GetCurrentViewMode(out uint viewMode);
    [PreserveSig] int SetCurrentViewMode(uint viewMode);
    [PreserveSig] int GetFolder([In] ref Guid riid, out IntPtr folder);
    [PreserveSig] int Item(int itemIndex, [In] ref Guid riid, out IntPtr item);
    [PreserveSig] int ItemCount(uint flags, out int count);
    [PreserveSig] int Items(uint flags, [In] ref Guid riid, out IntPtr items);
    [PreserveSig] int GetSelectionMarkedItem(out int itemIndex);
    [PreserveSig] int GetFocusedItem(out int itemIndex);
    [PreserveSig] int GetItemPosition(IntPtr childPidl, out NativePoint point);
    [PreserveSig] int GetSpacing(out NativePoint spacing);
    [PreserveSig] int GetDefaultSpacing(out NativePoint spacing);
    [PreserveSig] int GetAutoArrange();
    [PreserveSig] int SelectItem(int itemIndex, uint flags);
    [PreserveSig] int SelectAndPositionItems(uint count, IntPtr pidls, IntPtr points, uint flags);
    [PreserveSig] int SetGroupBy(IntPtr key, [MarshalAs(UnmanagedType.Bool)] bool ascending);
    [PreserveSig] int GetGroupBy(IntPtr key, out int ascending);
    [PreserveSig] int SetViewProperty(IntPtr pidl, IntPtr key, IntPtr value);
    [PreserveSig] int GetViewProperty(IntPtr pidl, IntPtr key, IntPtr value);
    [PreserveSig] int SetTileViewProperties(IntPtr pidl, IntPtr propertyList);
    [PreserveSig] int SetExtendedTileViewProperties(IntPtr pidl, IntPtr propertyList);
    [PreserveSig] int SetText(int type, IntPtr text);
    [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
    [PreserveSig] int GetCurrentFolderFlags(out uint flags);
}

[ComImport]
[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    [PreserveSig] int BindToHandler(IntPtr bindContext, [In] ref Guid handler, [In] ref Guid riid, out IntPtr result);
    [PreserveSig] int GetParent(out IntPtr parent);
    [PreserveSig] int GetDisplayName(uint sigdn, out IntPtr name);
    [PreserveSig] int GetAttributes(uint mask, out uint attributes);
    [PreserveSig] int Compare(IntPtr other, uint hint, out int order);
}

// IPersistIDList : IPersist，因此顺序是 GetClassID、SetIDList、GetIDList
[ComImport]
[Guid("1079acfc-29bd-11d3-8e0d-00c04f6837d5")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPersistIDList
{
    [PreserveSig] int GetClassID(out Guid classId);
    [PreserveSig] int SetIDList(IntPtr pidl);
    [PreserveSig] int GetIDList(out IntPtr pidl);
}
