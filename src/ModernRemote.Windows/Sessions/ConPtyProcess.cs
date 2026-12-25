using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;

namespace ModernRemote.Sessions;

internal sealed partial class ConPtyProcess : IDisposable
{
    private readonly SafeFileHandle _job;
    private readonly CancellationTokenSource _closed = new();
    private readonly Channel<byte[]> _input = Channel.CreateBounded<byte[]>(128);
    private readonly Channel<byte[]> _output = Channel.CreateBounded<byte[]>(64);
    private readonly object _consoleLock = new();
    private nint _console;

    internal ConPtyProcess(TerminalLaunch launch, int columns, int rows)
    {
        var executable = launch.Resolve();
        if (!CreatePipe(out var consoleInput, out var input, 0, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        using var inputPeer = consoleInput;
        using var pendingInput = input;
        if (!CreatePipe(out var output, out var consoleOutput, 0, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        using var outputPeer = consoleOutput;
        using var pendingOutput = output;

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
            Marshal.ThrowExceptionForHR(CreatePseudoConsole((uint)((rows << 16) | columns), inputPeer, outputPeer, 0, out _console));
            var process = StartInJob(executable, launch, _job, _console);
            var reader = new FileStream(new SafeFileHandle(pendingOutput.DangerousGetHandle(), true), FileAccess.Read);
            pendingOutput.SetHandleAsInvalid();
            var writer = new FileStream(new SafeFileHandle(pendingInput.DangerousGetHandle(), true), FileAccess.Write);
            pendingInput.SetHandleAsInvalid();
            var reading = RunWorker(() => ReadOutput(reader));
            var writing = RunWorker(() => WriteInput(writer));
            Completion = RunWorker(() => Complete(process, reading, writing));
        }
        catch
        {
            _job.Dispose();
            if (_console != 0)
                ClosePseudoConsole(_console);
            _closed.Dispose();
            throw;
        }
    }

    internal ChannelReader<byte[]> Output => _output.Reader;
    internal Task<int> Completion { get; }
    internal bool Write(byte[] bytes) => !_closed.IsCancellationRequested && _input.Writer.TryWrite(bytes);

    internal void Resize(int columns, int rows)
    {
        lock (_consoleLock)
        {
            if (_console != 0)
                _ = ResizePseudoConsole(_console, (uint)((rows << 16) | columns));
        }
    }

    private void ReadOutput(FileStream reader)
    {
        using (reader)
        {
            var buffer = new byte[8192];
            try
            {
                while (reader.Read(buffer) is var read && read > 0)
                {
                    if (_closed.IsCancellationRequested)
                        continue; // Drain the pipe while ConPTY disconnects.
                    try { _output.Writer.WriteAsync(buffer.AsSpan(0, read).ToArray(), _closed.Token).AsTask().GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { }
                }
            }
            catch (IOException) { }
            finally { _output.Writer.TryComplete(); }
        }
    }

    private void WriteInput(FileStream writer)
    {
        using (writer)
        {
            try
            {
                while (_input.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
                {
                    while (!_closed.IsCancellationRequested && _input.Reader.TryRead(out var bytes))
                    {
                        writer.Write(bytes);
                        writer.Flush();
                    }
                    if (_closed.IsCancellationRequested)
                        break;
                }
            }
            catch (IOException) { }
        }
    }

    private int Complete(SafeFileHandle process, Task reading, Task writing)
    {
        using (process)
        {
            var result = WaitForSingleObject(process, uint.MaxValue) == 0 && GetExitCodeProcess(process, out var code) ? code : -1;
            _job.Dispose();
            _input.Writer.TryComplete();
            nint console;
            lock (_consoleLock)
            {
                console = _console;
                _console = 0;
            }
            ClosePseudoConsole(console);
            reading.GetAwaiter().GetResult();
            writing.GetAwaiter().GetResult();
            return result;
        }
    }

    public void Dispose()
    {
        _closed.Cancel();
        _input.Writer.TryComplete();
        _job.Dispose();
    }

    private static Task RunWorker(Action work) => Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    private static Task<int> RunWorker(Func<int> work) => Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static unsafe SafeFileHandle StartInJob(string executable, TerminalLaunch launch, SafeFileHandle job, nint console)
    {
        const nuint jobList = 0x2000D;
        const nuint pseudoConsole = 0x20016;
        const uint extendedStartup = 0x80000;
        const uint unicodeEnvironment = 0x400;
        const uint useStandardHandles = 0x100;
        nuint size = 0;
        InitializeProcThreadAttributeList(0, 2, 0, ref size);
        if (size == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        var attributes = Marshal.AllocHGlobal((nint)size);
        try
        {
            if (!InitializeProcThreadAttributeList(attributes, 2, 0, ref size))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var jobHandle = job.DangerousGetHandle();
                // Assign the job during process creation, before the terminal can start.
                if (!UpdateProcThreadAttribute(attributes, 0, jobList, &jobHandle, (nuint)sizeof(nint), 0, 0)
                    || !UpdateProcThreadAttribute(attributes, 0, pseudoConsole, (void*)console, (nuint)sizeof(nint), 0, 0))
                    throw new Win32Exception(Marshal.GetLastWin32Error());

                var startup = new StartupInfoEx { Info = new StartupInfo { Size = (uint)sizeof(StartupInfoEx), Flags = useStandardHandles }, Attributes = attributes };
                var commandLine = $"{TerminalLaunch.Quote(executable)} {launch.Arguments}\0".ToCharArray();
                var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (System.Collections.DictionaryEntry variable in Environment.GetEnvironmentVariables())
                    variables[(string)variable.Key] = (string)variable.Value!;
                variables["TERM"] = "xterm-256color";
                variables["COLORTERM"] = "truecolor";
                var environment = (string.Join('\0', variables.Select(variable => $"{variable.Key}={variable.Value}")) + "\0\0").ToCharArray();
                fixed (char* buffer = commandLine)
                fixed (char* environmentBuffer = environment)
                {
                    if (!CreateProcess(executable, buffer, 0, 0, false, extendedStartup | unicodeEnvironment,
                        (nint)environmentBuffer, launch.WorkingDirectory, in startup, out var process))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    CloseHandle(process.Thread);
                    return new SafeFileHandle(process.Process, ownsHandle: true);
                }
            }
            finally { DeleteProcThreadAttributeList(attributes); }
        }
        finally { Marshal.FreeHGlobal(attributes); }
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
    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcess(string application, char* commandLine, nint processAttributes, nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, nint environment, string currentDirectory, in StartupInfoEx startup, out ProcessInfo process);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint security, uint size);
    [LibraryImport("kernel32.dll")]
    private static partial int CreatePseudoConsole(uint size, SafeFileHandle input, SafeFileHandle output, uint flags, out nint console);
    [LibraryImport("kernel32.dll")]
    private static partial int ResizePseudoConsole(nint console, uint size);
    [LibraryImport("kernel32.dll")]
    private static partial void ClosePseudoConsole(nint console);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeFileHandle handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeFileHandle process, out int exitCode);
}
