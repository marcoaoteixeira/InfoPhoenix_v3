using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Ties another process to this one: Windows closes it when the job is disposed or when this process ends, even if
///     it is killed.
/// </summary>
internal sealed class KillOnCloseJob : IDisposable {
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;

    private readonly SafeFileHandle _job;

    public KillOnCloseJob(Process process) {
        _job = CreateJobObject(IntPtr.Zero, name: null);

        if (_job.IsInvalid || !SetLimits(KillOnJobClose) || !AssignProcessToJobObject(_job, process.SafeHandle)) {
            throw new Win32Exception();
        }
    }

    /// <summary>
    ///     From now on the process lives on by itself.
    /// </summary>
    public void LetGo() {
        if (!SetLimits(0)) {
            throw new Win32Exception();
        }
    }

    public void Dispose() {
        _job.Dispose();
    }

    private bool SetLimits(uint flags) {
        var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = flags } };

        return SetInformationJobObject(_job, ExtendedLimitInformation, ref limits, Marshal.SizeOf<ExtendedLimits>());
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits limits, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    // JOBOBJECT_BASIC_LIMIT_INFORMATION and JOBOBJECT_EXTENDED_LIMIT_INFORMATION; only Flags is used.
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint Flags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits {
        public BasicLimits Basic;
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }
}
