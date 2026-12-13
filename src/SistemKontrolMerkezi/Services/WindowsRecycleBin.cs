using System.Runtime.InteropServices;

namespace SistemKontrolMerkezi.Services;

internal static class WindowsRecycleBin
{
    private const uint Silent = 0x0004, NoConfirmation = 0x0010, NoErrorUi = 0x0400;
    private const uint RecycleOnDelete = 0x00080000;
    private const uint RecycleIfPossible = 0x80;
    private const int Abort = unchecked((int)0x80004004);

    // Her dosya ayrı bir Shell işlemidir. Geri dönüşüm reddedilirse kalıcı silmeye geçilmez.
    internal static void Send(string path)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("STA");
        if (path.StartsWith(@"\\", StringComparison.Ordinal)
            || new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new IOException(L.T("Geri dönüşüm için yerel sabit disk gerekir.", "Recycling requires a local fixed drive."));

        var operation = (IFileOperation)new FileOperation();
        nint item = 0;
        try
        {
            Guid iid = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            SHCreateItemFromParsingName(path, 0, in iid, out item);
            var guard = new RecycleGuard();
            operation.SetOperationFlags(RecycleOnDelete | Silent | NoConfirmation | NoErrorUi);
            operation.DeleteItem(item, guard);
            operation.PerformOperations();
            operation.GetAnyOperationsAborted(out bool aborted);
            if (aborted || !guard.Recycled || File.Exists(path))
                throw new IOException(L.T("Geri dönüşüm doğrulanamadı.", "Recycling could not be verified."));
        }
        finally
        {
            if (item != 0)
                Marshal.Release(item);
            Marshal.FinalReleaseComObject(operation);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void SHCreateItemFromParsingName(string path, nint context, in Guid iid, out nint item);

    [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
    private class FileOperation { }

    // IFileOperation metotlarının sırası Windows SDK'daki sanal tabloyla aynı kalmalıdır.
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(nint sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage(nint message);
        void SetProgressDialog(nint dialog);
        void SetProperties(nint properties);
        void SetOwnerWindow(nint window);
        void ApplyPropertiesToItem(nint item);
        void ApplyPropertiesToItems(nint items);
        void RenameItem(nint item, nint name, nint sink);
        void RenameItems(nint items, nint name);
        void MoveItem(nint item, nint folder, nint name, nint sink);
        void MoveItems(nint items, nint folder);
        void CopyItem(nint item, nint folder, nint name, nint sink);
        void CopyItems(nint items, nint folder);
        void DeleteItem(nint item, [MarshalAs(UnmanagedType.Interface)] IProgressSink sink);
        void DeleteItems(nint items);
        void NewItem(nint folder, uint attributes, nint name, nint template, nint sink);
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
        [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int result, nint renamed);
        [PreserveSig] int PreMoveItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint moved);
        [PreserveSig] int PreCopyItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint copy);
        [PreserveSig] int PreDeleteItem(uint flags, nint item);
        [PreserveSig] int PostDeleteItem(uint flags, nint item, int result, nint recycled);
        [PreserveSig] int PreNewItem(uint flags, nint folder, nint name);
        [PreserveSig] int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint created);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class RecycleGuard : IProgressSink
    {
        public bool Recycled { get; private set; }
        public int PreDeleteItem(uint flags, nint item) => (flags & RecycleIfPossible) != 0 ? 0 : Abort;
        public int PostDeleteItem(uint flags, nint item, int result, nint recycled)
        {
            Recycled = result >= 0 && recycled != 0;
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, nint item, nint name) => Abort;
        public int PostRenameItem(uint flags, nint item, nint name, int result, nint renamed) => 0;
        public int PreMoveItem(uint flags, nint item, nint folder, nint name) => Abort;
        public int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint moved) => 0;
        public int PreCopyItem(uint flags, nint item, nint folder, nint name) => Abort;
        public int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint copy) => 0;
        public int PreNewItem(uint flags, nint folder, nint name) => Abort;
        public int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint created) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }
}
