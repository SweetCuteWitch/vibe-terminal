using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using static VibeTerminal.Core.Terminal.NativeMethods;

namespace VibeTerminal.Core.Terminal;

/// <summary>A shell process attached to a Windows pseudoconsole (ConPTY).</summary>
public sealed class ConPtySession : IDisposable
{
    private static readonly Lazy<IntPtr> Job = new(CreateKillOnCloseJob);

    private IntPtr _hpc;
    private readonly FileStream _input;
    private readonly FileStream _output;
    private readonly IntPtr _hProcess;
    private readonly object _writeLock = new();
    private int _disposed;
    private int _exited;

    public int ProcessId { get; }
    public bool HasExited => Volatile.Read(ref _exited) == 1;

    private Action<string>? _outputHandlers;
    private int _readStarted;

    /// <summary>Raised on a background thread with decoded UTF-8 output.
    /// Reading starts on the first subscription, so no output is lost.</summary>
    public event Action<string>? Output
    {
        add
        {
            _outputHandlers += value;
            if (Interlocked.Exchange(ref _readStarted, 1) == 0)
                new Thread(ReadLoop) { IsBackground = true, Name = "conpty-read" }.Start();
        }
        remove => _outputHandlers -= value;
    }
    /// <summary>Raised on a background thread when the shell process exits.</summary>
    public event Action<int>? Exited;

    private ConPtySession(IntPtr hpc, FileStream input, FileStream output, PROCESS_INFORMATION pi)
    {
        _hpc = hpc;
        _input = input;
        _output = output;
        _hProcess = pi.hProcess;
        ProcessId = pi.dwProcessId;
        CloseHandle(pi.hThread);
    }

    public static ConPtySession Start(string commandLine, string workingDirectory, short cols, short rows)
        => Start(commandLine, workingDirectory, cols, rows, null);

    public static ConPtySession Start(string commandLine, string workingDirectory, short cols, short rows,
        IReadOnlyDictionary<string, string>? extraEnvironment)
    {
        if (!CreatePipe(out var inRead, out var inWrite, IntPtr.Zero, 0)) throw new Win32Exception();
        if (!CreatePipe(out var outRead, out var outWrite, IntPtr.Zero, 0)) throw new Win32Exception();

        int hr = CreatePseudoConsole(new COORD { X = cols, Y = rows }, inRead, outWrite, 0, out var hpc);
        // The pseudoconsole duplicated these ends; we no longer need them.
        inRead.Dispose();
        outWrite.Dispose();
        if (hr != 0) throw new Win32Exception(hr);

        IntPtr envBlock = extraEnvironment is { Count: > 0 } ? BuildEnvironmentBlock(extraEnvironment) : IntPtr.Zero;
        IntPtr size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
        IntPtr attrList = Marshal.AllocHGlobal(size);
        try
        {
            if (!InitializeProcThreadAttributeList(attrList, 1, 0, ref size)) throw new Win32Exception();
            if (!UpdateProcThreadAttribute(attrList, 0, PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE, hpc, IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception();

            var si = new STARTUPINFOEX();
            si.StartupInfo.cb = Marshal.SizeOf<STARTUPINFOEX>();
            si.lpAttributeList = attrList;
            // Without this the child inherits the parent's (possibly redirected) std handles
            // and writes there instead of into the pseudoconsole.
            si.StartupInfo.dwFlags = STARTF_USESTDHANDLES;

            var cmd = (commandLine + "\0").ToCharArray();
            if (!CreateProcessW(null, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT, envBlock,
                    workingDirectory, ref si, out var pi))
            {
                var err = new Win32Exception();
                ClosePseudoConsole(hpc);
                inWrite.Dispose();
                outRead.Dispose();
                throw err;
            }

            AssignProcessToJobObject(Job.Value, pi.hProcess);

            var session = new ConPtySession(hpc,
                new FileStream(inWrite, FileAccess.Write, 1),
                new FileStream(outRead, FileAccess.Read, 1),
                pi);
            session.StartBackgroundThreads();
            return session;
        }
        finally
        {
            DeleteProcThreadAttributeList(attrList);
            Marshal.FreeHGlobal(attrList);
            if (envBlock != IntPtr.Zero) Marshal.FreeHGlobal(envBlock);
        }
    }

    private static IntPtr BuildEnvironmentBlock(IReadOnlyDictionary<string, string> extra)
    {
        var vars = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            vars[(string)e.Key] = (string?)e.Value ?? "";
        foreach (var (k, v) in extra) vars[k] = v;
        var sb = new StringBuilder();
        foreach (var (k, v) in vars) sb.Append(k).Append('=').Append(v).Append('\0');
        sb.Append('\0');
        return Marshal.StringToHGlobalUni(sb.ToString());
    }

    private void StartBackgroundThreads()
    {
        new Thread(WaitLoop) { IsBackground = true, Name = "conpty-wait" }.Start();
    }

    private void ReadLoop()
    {
        var decoder = new UTF8Encoding(false).GetDecoder();
        var buf = new byte[16 * 1024];
        var chars = new char[16 * 1024 + 4];
        try
        {
            while (true)
            {
                int n = _output.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                int c = decoder.GetChars(buf, 0, n, chars, 0, flush: false);
                if (c > 0) _outputHandlers?.Invoke(new string(chars, 0, c));
            }
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    private void WaitLoop()
    {
        WaitForSingleObject(_hProcess, INFINITE);
        GetExitCodeProcess(_hProcess, out uint code);
        CloseHandle(_hProcess);
        Volatile.Write(ref _exited, 1);
        Exited?.Invoke(unchecked((int)code));
    }

    public void Write(string input)
    {
        if (Volatile.Read(ref _disposed) == 1) return;
        var bytes = Encoding.UTF8.GetBytes(input);
        lock (_writeLock)
        {
            try { _input.Write(bytes, 0, bytes.Length); _input.Flush(); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }
    }

    public void Resize(short cols, short rows)
    {
        if (Volatile.Read(ref _disposed) == 1 || cols <= 0 || rows <= 0) return;
        ResizePseudoConsole(_hpc, new COORD { X = cols, Y = rows });
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        if (!HasExited)
        {
            try { Process.GetProcessById(ProcessId).Kill(entireProcessTree: true); } catch { }
        }
        // Close input first: avoids a ClosePseudoConsole hang on some Windows builds.
        lock (_writeLock) _input.Dispose();
        var hpc = Interlocked.Exchange(ref _hpc, IntPtr.Zero);
        if (hpc != IntPtr.Zero) ClosePseudoConsole(hpc);
        _output.Dispose();
    }

    private static IntPtr CreateKillOnCloseJob()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref info, Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>());
        return job;
    }
}
