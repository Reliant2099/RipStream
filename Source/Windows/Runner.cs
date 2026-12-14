using System;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Cutroom
{
    internal static class Runner
    {
        // Use the Windows C runtime rules even when the path ends in backslashes.
        // No shell interprets the command line.
        private static void AppendArg(StringBuilder line, string arg)
        {
            if (arg == null || arg.IndexOf('\0') >= 0) throw new ArgumentException("Invalid tool argument.");
            if (line.Length != 0) line.Append(' ');
            line.Append('"');
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                line.Append('\\', c == '"' ? 2 * slashes + 1 : slashes).Append(c);
                slashes = 0;
            }
            line.Append('\\', 2 * slashes).Append('"');
        }

        private static Task Drain(Stream pipe, Action<string> callback)
        {
            return Task.Factory.StartNew(delegate {
                using (var reader = new StreamReader(pipe, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        if (callback != null) callback(line);
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        public static int Run(string exe, string[] args, string directory, CancellationToken cancel,
                              Action<string> stdout, Action<string> stderr)
        {
            cancel.ThrowIfCancellationRequested();
            if (String.IsNullOrWhiteSpace(exe) || !Path.IsPathRooted(exe))
                throw new ArgumentException("Expected a full path to the tool.", "exe");
            exe = Path.GetFullPath(exe);
            var line = new StringBuilder();
            AppendArg(line, exe);
            foreach (var arg in args) AppendArg(line, arg);

            using (var job = CreateJobObject(IntPtr.Zero, null))
            using (var output = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
            using (var errors = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
            using (var input = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable))
            {
                var start = new StartupInfo {
                    cb = Marshal.SizeOf(typeof(StartupInfo)), flags = STARTF_USESTDHANDLES,
                    stdin = input.ClientSafePipeHandle.DangerousGetHandle(),
                    stdout = output.ClientSafePipeHandle.DangerousGetHandle(),
                    stderr = errors.ClientSafePipeHandle.DangerousGetHandle()
                };
                // Assign the job before even a fast helper can launch its own child.
                ProcessInfo info;
                if (!CreateProcess(exe, line, IntPtr.Zero, IntPtr.Zero, true,
                    CREATE_SUSPENDED | CREATE_NO_WINDOW, IntPtr.Zero, directory, ref start, out info))
                    throw new Win32Exception();

                bool grouped = false, resumed = false, finished = false;
                Task readOut = null, readErr = null;
                int exitCode = 0;
                try
                {
                    var limits = new JobLimits { flags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE };
                    grouped = !job.IsInvalid && SetInformationJobObject(job, JobObjectExtendedLimitInformation,
                        ref limits, Marshal.SizeOf(typeof(JobLimits))) && AssignProcessToJobObject(job, info.process);

                    input.DisposeLocalCopyOfClientHandle();
                    input.Dispose(); // No interactive prompts.
                    output.DisposeLocalCopyOfClientHandle();
                    errors.DisposeLocalCopyOfClientHandle();
                    readOut = Drain(output, stdout);
                    readErr = Drain(errors, stderr);
                    cancel.ThrowIfCancellationRequested();
                    if (ResumeThread(info.thread) == UInt32.MaxValue) throw new Win32Exception();
                    resumed = true;
                    // Poll on the worker, keeping cancellation off the UI thread.
                    while (!cancel.IsCancellationRequested && !readOut.IsFaulted && !readErr.IsFaulted)
                    {
                        uint state = WaitForSingleObject(info.process, 80);
                        if (state == WAIT_TIMEOUT) continue;
                        if (state != 0 || !GetExitCodeProcess(info.process, out exitCode)) throw new Win32Exception();
                        finished = true;
                        break;
                    }
                }
                finally
                {
                    if (grouped) job.Dispose(); // Also closes pipes inherited by any remaining helpers.
                    if (!finished)
                    {
                        if (!grouped && resumed) StopTree(info.process, info.pid);
                        else if (!grouped) TerminateProcess(info.process, 1);
                        WaitForSingleObject(info.process, 5000);
                    }
                    CloseHandle(info.thread);
                    CloseHandle(info.process);
                    if (readOut != null && readErr != null)
                        Task.WhenAll(readOut, readErr).GetAwaiter().GetResult();
                }
                cancel.ThrowIfCancellationRequested();
                return exitCode;
            }
        }

        // Hosts may disallow nested jobs. Stop each parent before listing its
        // children. The lifetime check excludes stale or recycled process IDs.
        private static void StopTree(IntPtr process, uint pid)
        {
            TerminateProcess(process, 1);
            long started, ended, unused;
            if (WaitForSingleObject(process, 2000) != 0 ||
                !GetProcessTimes(process, out started, out ended, out unused, out unused)) return;
            using (var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0))
            {
                var entry = new ProcessEntry { size = Marshal.SizeOf(typeof(ProcessEntry)) };
                if (snapshot.IsInvalid || !Process32First(snapshot, ref entry)) return;
                do
                {
                    if (entry.parent != pid) continue;
                    using (var child = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_TERMINATE | SYNCHRONIZE,
                                                   false, entry.pid))
                    {
                        long born;
                        if (!child.IsInvalid && GetProcessTimes(child.DangerousGetHandle(), out born, out unused,
                                out unused, out unused) && born >= started && born <= ended)
                            StopTree(child.DangerousGetHandle(), entry.pid);
                    }
                } while (Process32Next(snapshot, ref entry));
            }
        }

        private const uint CREATE_SUSPENDED = 4, CREATE_NO_WINDOW = 0x08000000, STARTF_USESTDHANDLES = 0x100;
        private const uint WAIT_TIMEOUT = 258, JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        private const int JobObjectExtendedLimitInformation = 9;
        private const uint TH32CS_SNAPPROCESS = 2, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000,
                           PROCESS_TERMINATE = 1, SYNCHRONIZE = 0x100000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            public int size;
            public uint usage, pid;
            public UIntPtr heap;
            public uint module, threads, parent, priority, flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            public int cb;
            public IntPtr reserved, desktop, title;
            public uint x, y, width, height, columns, rows, fill, flags;
            public ushort show, reserved2;
            public IntPtr reserved3, stdin, stdout, stderr;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo { public IntPtr process, thread; public uint pid, tid; }

        [StructLayout(LayoutKind.Sequential)]
        private struct JobLimits
        {
            public long processTime, jobTime;
            public uint flags;
            public UIntPtr minWorkingSet, maxWorkingSet;
            public uint activeLimit;
            public UIntPtr affinity;
            public uint priority, scheduling;
            public ulong readOps, writeOps, otherOps, readBytes, writeBytes, otherBytes;
            public UIntPtr processMemory, jobMemory, peakProcessMemory, peakJobMemory;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcess(string app, StringBuilder command, IntPtr processAttr,
            IntPtr threadAttr, bool inherit, uint flags, IntPtr environment, string directory,
            ref StartupInfo start, out ProcessInfo info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref JobLimits limits, int size);
        [DllImport("kernel32.dll")]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr process, out int code);
        [DllImport("kernel32.dll")]
        private static extern bool TerminateProcess(IntPtr process, uint code);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")]
        private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Process32First(SafeFileHandle snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Process32Next(SafeFileHandle snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll")]
        private static extern SafeFileHandle OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")]
        private static extern bool GetProcessTimes(IntPtr handle, out long created, out long ended,
            out long kernel, out long user);
    }
}
