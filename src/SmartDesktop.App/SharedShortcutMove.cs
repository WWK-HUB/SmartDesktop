using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SmartDesktop.App;

internal static class SharedShortcutMove
{
    private const uint Silent = 0x0004;
    private const uint NoErrorUi = 0x0400;
    private const uint NoConnectedItems = 0x2000;
    private const uint ShowElevationPrompt = 0x00040000;
    private const uint EarlyFailure = 0x00100000;
    private static readonly Guid ShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    internal static void Move(nint owner, string source, string destination)
    {
        var directory = Path.GetDirectoryName(destination)!;
        if (!DesktopArchive.IsShortcutFile(source) || Path.Exists(destination) ||
            !StringComparer.OrdinalIgnoreCase.Equals(Volume(source), Volume(directory)))
            throw new IOException("公用桌面快捷方式只能在同一磁盘中搬移，且目标位置必须无同名项目。");

        IFileOperation? operation = null;
        IShellItem? item = null;
        IShellItem? folder = null;
        var sink = new ShortcutMoveProgress(source, destination);
        try
        {
            operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"), throwOnError: true)!)!;
            operation.SetOperationFlags(Silent | NoErrorUi | NoConnectedItems | ShowElevationPrompt | EarlyFailure);
            if (owner != 0) operation.SetOwnerWindow(owner);
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(source, 0, ShellItem, out item));
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(directory, 0, ShellItem, out folder));
            operation.MoveItem(item, folder, Path.GetFileName(destination), sink);
            operation.PerformOperations();
            if (Path.Exists(source) || !DesktopArchive.IsShortcutFile(destination))
                throw new IOException("Windows 未完成公用桌面快捷方式的搬移。请检查权限、确认未取消操作，并处理同名项目后重试。");
        }
        catch (COMException error)
        {
            throw new IOException("Windows 未完成公用桌面快捷方式的搬移。请检查权限或确认未取消操作。", error);
        }
        finally
        {
            if (folder is not null) Marshal.ReleaseComObject(folder);
            if (item is not null) Marshal.ReleaseComObject(item);
            if (operation is not null) Marshal.ReleaseComObject(operation);
        }
    }

    private static string Volume(string path)
    {
        var volume = new StringBuilder(32768);
        if (!GetVolumePathName(path, volume, (uint)volume.Capacity))
            throw new IOException("无法确认公用桌面的磁盘位置。请检查目录权限。");
        return volume.ToString();
    }

    [DllImport("kernel32.dll", EntryPoint = "GetVolumePathNameW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumePathName(string path, StringBuilder volume, uint size);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid,
        out IShellItem item);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem;

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        // The unused methods preserve the slots of the Windows SDK IFileOperation interface.
        void Advise();
        void Unadvise();
        void SetOperationFlags(uint flags);
        void SetProgressMessage();
        void SetProgressDialog();
        void SetProperties();
        void SetOwnerWindow(nint handle);
        void ApplyPropertiesToItem();
        void ApplyPropertiesToItems();
        void RenameItem();
        void RenameItems();
        void MoveItem(IShellItem source, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string name,
            [MarshalAs(UnmanagedType.Interface)] IShortcutMoveProgress sink);
        void MoveItems();
        void CopyItem();
        void CopyItems();
        void DeleteItem();
        void DeleteItems();
        void NewItem();
        void PerformOperations();
    }
}

[ComVisible(true), Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShortcutMoveProgress
{
    [PreserveSig] int StartOperations();
    [PreserveSig] int FinishOperations(int result);
    [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
    [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int result, nint created);
    [PreserveSig] int PreMoveItem(uint flags, nint item, nint folder, nint name);
    [PreserveSig] int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint created);
    [PreserveSig] int PreCopyItem(uint flags, nint item, nint folder, nint name);
    [PreserveSig] int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint created);
    [PreserveSig] int PreDeleteItem(uint flags, nint item);
    [PreserveSig] int PostDeleteItem(uint flags, nint item, int result, nint created);
    [PreserveSig] int PreNewItem(uint flags, nint folder, nint name);
    [PreserveSig] int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint created);
    [PreserveSig] int UpdateProgress(uint total, uint done);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
}

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class ShortcutMoveProgress(string source, string destination) : IShortcutMoveProgress
{
    private const int Cancel = unchecked((int)0x800704C7);
    public int StartOperations() => 0;
    public int FinishOperations(int result) => 0;
    public int PreRenameItem(uint flags, nint item, nint name) => Cancel;
    public int PostRenameItem(uint flags, nint item, nint name, int result, nint created) => 0;
    public int PreMoveItem(uint flags, nint item, nint folder, nint name) =>
        (flags & 3) != 0 || !DesktopArchive.IsShortcutFile(source) || Path.Exists(destination) ? Cancel : 0;
    public int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint created) => 0;
    public int PreCopyItem(uint flags, nint item, nint folder, nint name) => Cancel;
    public int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint created) => 0;
    public int PreDeleteItem(uint flags, nint item) => Cancel;
    public int PostDeleteItem(uint flags, nint item, int result, nint created) => 0;
    public int PreNewItem(uint flags, nint folder, nint name) => Cancel;
    public int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint created) => 0;
    public int UpdateProgress(uint total, uint done) => 0;
    public int ResetTimer() => 0;
    public int PauseTimer() => 0;
    public int ResumeTimer() => 0;
}
