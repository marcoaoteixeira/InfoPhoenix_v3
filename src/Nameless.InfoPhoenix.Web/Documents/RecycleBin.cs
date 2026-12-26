using System.Runtime.InteropServices;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Deletes files to the Windows Recycle Bin.
/// </summary>
/// <remarks>
///     Windows deletes for good, without a word, a file that the Recycle Bin does not take (for example on a network
///     path, or above 260 characters). Only <c>IFileOperation</c> tells that before it happens, and lets it be
///     cancelled. It is Windows that says it, so what it says after the deletion is checked too.
/// </remarks>
public class RecycleBin {
    // Windows said that a file would be recycled and deleted it for good: from then on it is not believed, until the
    // Web starts again. Volatile: a run writes it, and a preview reads it on another thread.
    private volatile bool _isUnreliable;

    /// <summary>
    ///     Whether the file would go to the Recycle Bin. Deletes nothing. Always <see langword="false" /> after a
    ///     <see cref="Delete" /> that lost a file.
    /// </summary>
    public virtual bool Accepts(string path) => !_isUnreliable && Run(path, new Sink(dryRun: true, allowForGood: false)).Recycles;

    /// <summary>
    ///     Deletes the file, to the Recycle Bin when it takes it, and for good only with
    ///     <paramref name="allowForGood" />. Throws <see cref="IOException" /> when the file is still there, and without
    ///     <paramref name="allowForGood" /> also when it is gone but not in the Recycle Bin.
    /// </summary>
    public virtual void Delete(string path, bool allowForGood) {
        if (!File.Exists(path)) {
            return;
        }

        var sink = Run(path, new Sink(dryRun: false, allowForGood));

        if (File.Exists(path)) {
            throw new IOException($"Windows did not delete '{path}'.");
        }

        // Too late for this file, but the caller stops before the next one.
        if (!allowForGood && !sink.Recycled) {
            _isUnreliable = true;

            throw new IOException($"Windows deleted '{path}' for good: PostDeleteItem gave 0x{sink.Result:X8} and no item "
                                  + "in the Recycle Bin.");
        }
    }

    // One operation for each file: an error from the sink ends the whole operation.
    private static Sink Run(string path, Sink sink) {
        // No window and no question; to the Recycle Bin.
        const uint Flags = 0x0004 /* FOF_SILENT */ | 0x0010 /* FOF_NOCONFIRMATION */ | 0x0040 /* FOF_ALLOWUNDO */
                           | 0x0400 /* FOF_NOERRORUI */ | 0x2000 /* FOF_NO_CONNECTED_ELEMENTS */
                           | 0x00080000 /* FOFX_RECYCLEONDELETE */;

        object? operation = null;
        object? item = null;

        try {
            var id = typeof(IShellItem).GUID;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out var shellItem);
            item = shellItem;

            var fileOperation = (IFileOperation)(object)new FileOperation();
            operation = fileOperation;
            fileOperation.SetOperationFlags(Flags);
            fileOperation.DeleteItem(shellItem, sink);
            // Its result says nothing about a file that stays: the caller looks for the file.
            _ = fileOperation.PerformOperations();

            return sink;
        }
        catch (COMException ex) {
            throw new IOException($"Windows could not delete '{path}'.", ex);
        }
        finally {
            Release(operation);
            Release(item);
        }
    }

    private static void Release(object? comObject) {
        if (comObject is not null && OperatingSystem.IsWindows()) { // always; the analyzer wants to know
            Marshal.FinalReleaseComObject(comObject);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid id, out IShellItem item);

    [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
    private sealed class FileOperation;

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem;

    // The methods up to the last one in use, in the order of the COM interface: the unused ones only keep the place.
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation {
        void Advise();
        void Unadvise();
        void SetOperationFlags(uint flags);
        void SetProgressMessage();
        void SetProgressDialog();
        void SetProperties();
        void SetOwnerWindow();
        void ApplyPropertiesToItem();
        void ApplyPropertiesToItems();
        void RenameItem();
        void RenameItems();
        void MoveItem();
        void MoveItems();
        void CopyItem();
        void CopyItems();
        void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
        void DeleteItems();
        void NewItem();
        [PreserveSig] int PerformOperations();
    }

    [ComImport, Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IntPtr item, IntPtr newName);
        [PreserveSig] int PostRenameItem(uint flags, IntPtr item, IntPtr newName, int result, IntPtr created);
        [PreserveSig] int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName);
        [PreserveSig] int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName, int result, IntPtr created);
        [PreserveSig] int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName);
        [PreserveSig] int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName, int result, IntPtr created);
        [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
        [PreserveSig] int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr created);
        [PreserveSig] int PreNewItem(uint flags, IntPtr folder, IntPtr newName);
        [PreserveSig] int PostNewItem(uint flags, IntPtr folder, IntPtr newName, IntPtr template, uint attributes, int result, IntPtr created);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    // Windows calls PreDeleteItem before it deletes, and an error from it leaves the file there.
    private sealed class Sink(bool dryRun, bool allowForGood) : IFileOperationProgressSink {
        private const int Ok = 0;
        private const int Abort = unchecked((int)0x80004004); // E_ABORT
        private const uint RecycleIfPossible = 0x80; // TSF_DELETE_RECYCLE_IF_POSSIBLE

        public bool Recycles { get; private set; }

        // Known after the deletion: whether there is an item in the Recycle Bin, and the HRESULT.
        public bool Recycled { get; private set; }

        public int Result { get; private set; }

        public int PreDeleteItem(uint flags, IntPtr item) {
            Recycles = (flags & RecycleIfPossible) != 0;

            return !dryRun && (Recycles || allowForGood) ? Ok : Abort;
        }

        public int StartOperations() => Ok;
        public int FinishOperations(int result) => Ok;
        public int PreRenameItem(uint flags, IntPtr item, IntPtr newName) => Ok;
        public int PostRenameItem(uint flags, IntPtr item, IntPtr newName, int result, IntPtr created) => Ok;
        public int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName) => Ok;
        public int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName, int result, IntPtr created) => Ok;
        public int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName) => Ok;
        public int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr newName, int result, IntPtr created) => Ok;

        // "created" is the item in the Recycle Bin, and null when the file was deleted for good.
        public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr created) {
            (Recycled, Result) = (created != IntPtr.Zero, result);

            return Ok;
        }

        public int PreNewItem(uint flags, IntPtr folder, IntPtr newName) => Ok;
        public int PostNewItem(uint flags, IntPtr folder, IntPtr newName, IntPtr template, uint attributes, int result, IntPtr created) => Ok;
        public int UpdateProgress(uint total, uint done) => Ok;
        public int ResetTimer() => Ok;
        public int PauseTimer() => Ok;
        public int ResumeTimer() => Ok;
    }
}
