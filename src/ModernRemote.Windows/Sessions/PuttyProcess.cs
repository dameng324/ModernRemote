using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ModernRemote.Sessions;

internal sealed class PuttyProcess : IDisposable
{
    private readonly SafeFileHandle _job;
    private readonly SafeFileHandle _process;

    internal PuttyProcess(string executable, IReadOnlyList<string> arguments)
    {
        _job = CreateJobObject(0, 0);
        try
        {
            if (_job.IsInvalid)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            const int extendedLimitInformation = 9;
            const uint killOnJobClose = 0x2000;
            var limits = new ExtendedJobLimits { Basic = new BasicJobLimits { Flags = killOnJobClose } };
            if (!SetInformationJobObject(_job, extendedLimitInformation, in limits, (uint)Marshal.SizeOf<ExtendedJobLimits>()))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            _process = StartInJob(executable, arguments, _job);
        }
        catch
        {
            _job.Dispose();
            throw;
        }
    }

    internal bool WaitForExit(uint milliseconds)
    {
        const uint signaled = 0;
        const uint timedOut = 258;
        return WaitForSingleObject(_process, milliseconds) switch
        {
            signaled => true,
            timedOut => false,
            _ => throw new Win32Exception(Marshal.GetLastWin32Error()),
        };
    }

    internal int ExitCode => GetExitCodeProcess(_process, out var code)
        ? code : throw new Win32Exception(Marshal.GetLastWin32Error());

    public void Dispose()
    {
        _job.Dispose();
        _process.Dispose();
    }

    private static unsafe SafeFileHandle StartInJob(string executable, IReadOnlyList<string> arguments, SafeFileHandle job)
    {
        const nuint jobList = 0x2000D;
        const uint extendedStartup = 0x80000;
        nuint size = 0;
        InitializeProcThreadAttributeList(0, 1, 0, ref size);
        if (size == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        var attributes = Marshal.AllocHGlobal((nint)size);
        try
        {
            if (!InitializeProcThreadAttributeList(attributes, 1, 0, ref size))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var jobHandle = job.DangerousGetHandle();
                // Assign the job during process creation, before the terminal can start.
                if (!UpdateProcThreadAttribute(attributes, 0, jobList, &jobHandle, (nuint)sizeof(nint), 0, 0))
                    throw new Win32Exception(Marshal.GetLastWin32Error());

                var startup = new StartupInfoEx { Info = new StartupInfo { Size = (uint)sizeof(StartupInfoEx) }, Attributes = attributes };
                var commandLine = BuildCommandLine(executable, arguments);
                fixed (char* buffer = commandLine)
                {
                    if (!CreateProcess(executable, buffer, 0, 0, false, extendedStartup, 0, 0, in startup, out var process))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    CloseHandle(process.Thread);
                    return new SafeFileHandle(process.Process, ownsHandle: true);
                }
            }
            finally { DeleteProcThreadAttributeList(attributes); }
        }
        finally { Marshal.FreeHGlobal(attributes); }
    }

    private static char[] BuildCommandLine(string executable, IReadOnlyList<string> arguments)
    {
        var command = new StringBuilder().Append('"').Append(executable).Append('"');
        foreach (var argument in arguments)
        {
            if (argument.Contains('\0'))
                throw new ArgumentException("PuTTYNG 参数不能包含空字符。");
            command.Append(" \"");
            var backslashes = 0;
            foreach (var character in argument)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (character == '"')
                    command.Append('\\', backslashes + 1);
                command.Append('\\', backslashes).Append(character);
                backslashes = 0;
            }
            command.Append('\\', backslashes * 2).Append('"');
        }
        return command.Append('\0').ToString().ToCharArray();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicJobLimits
    {
        public long ProcessUserTime, JobUserTime;
        public uint Flags;
        public nuint MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedJobLimits
    {
        public BasicJobLimits Basic;
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WrittenBytes, OtherBytes;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public uint Size;
        public nint Reserved, Desktop, Title;
        public uint X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public ushort Show, ReservedSize;
        public nint ReservedData, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo Info;
        public nint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process, Thread;
        public uint ProcessId, ThreadId;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(nint securityAttributes, nint name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, in ExtendedJobLimits data, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint list, int count, uint flags, ref nuint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern unsafe bool UpdateProcThreadAttribute(nint list, uint flags, nuint attribute, void* value, nuint size, nint previous, nint returnSize);
    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint list);
    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern unsafe bool CreateProcess(string application, char* commandLine, nint processAttributes, nint threadAttributes,
        bool inheritHandles, uint flags, nint environment, nint currentDirectory, in StartupInfoEx startup, out ProcessInfo process);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeFileHandle handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeFileHandle process, out int exitCode);
}
