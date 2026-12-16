using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Harici komutları pencere açmadan (CreateNoWindow) ve tamamen asenkron biçimde çalıştırır.
/// Güvenlik için yalnızca tam dosya yoluyla verilen araçları ve ArgumentList parametrelerini kabul eder.
/// Hem UTF-8 (winget, modern araçlar) hem OEM kod sayfası (CP857 Türkçe konsol araçları) çıktılarını
/// ve \r tabanlı canlı indirme ilerleme satırlarını kayıpsız okur.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null,
        Action<string>? onErrorLine = null,
        Encoding? outputEncoding = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(new CommandResult(-1, string.Empty, string.Empty, IsCancelled: true));
        }

        if (!TryValidateExecutable(fileName, out var validationError))
        {
            return Task.FromResult(validationError);
        }

        var startInfo = CreateBaseStartInfo(fileName);
        foreach (string arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        return RunCoreAsync(startInfo, onOutputLine, onErrorLine, outputEncoding, cancellationToken);
    }

    public async Task<CommandResult> RunUnelevatedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null,
        Action<string>? onErrorLine = null,
        Encoding? outputEncoding = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (cancellationToken.IsCancellationRequested)
        {
            return new CommandResult(-1, string.Empty, string.Empty, IsCancelled: true);
        }

        if (!TryValidateExecutable(fileName, out var validationError))
        {
            return validationError;
        }

        if (!SystemTools.IsRunningAsAdministrator())
        {
            return await RunAsync(fileName, arguments, onOutputLine, onErrorLine, outputEncoding, cancellationToken).ConfigureAwait(false);
        }

        CommandResult? unelevated = await TryRunUnelevatedCoreAsync(
            fileName, arguments, onOutputLine, onErrorLine, outputEncoding, cancellationToken).ConfigureAwait(false);

        if (unelevated is not null)
        {
            return unelevated;
        }

        // Kısıtlı jeton oluşturulamazsa güvenli biçimde standart çalıştırmaya düş.
        return await RunAsync(fileName, arguments, onOutputLine, onErrorLine, outputEncoding, cancellationToken).ConfigureAwait(false);
    }

    private static bool TryValidateExecutable(string fileName, out CommandResult validationError)
    {
        if (string.IsNullOrWhiteSpace(fileName) || !Path.IsPathFullyQualified(fileName))
        {
            validationError = new CommandResult(-1, string.Empty, L.T(
                $"Komut için tam dosya yolu gerekir ({fileName}).",
                $"The command requires a fully qualified path ({fileName})."));
            return false;
        }

        if (!File.Exists(fileName))
        {
            validationError = new CommandResult(-1, string.Empty, L.T($"Araç bulunamadı: {fileName}", $"Tool not found: {fileName}"));
            return false;
        }

        validationError = new CommandResult(0, string.Empty, string.Empty);
        return true;
    }

    private static ProcessStartInfo CreateBaseStartInfo(string fileName)
    {
        return new ProcessStartInfo
        {
            FileName = fileName,
            // Alt işlem kullanıcının yazabildiği bir çalışma dizinini devralmasın
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
    }

    private static async Task<CommandResult> RunCoreAsync(
        ProcessStartInfo startInfo,
        Action<string>? onOutputLine,
        Action<string>? onErrorLine,
        Encoding? fallbackEncoding,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = startInfo
        };

        try
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new CommandResult(-1, string.Empty, string.Empty, IsCancelled: true);
            }

            if (!process.Start())
            {
                return new CommandResult(-1, string.Empty, L.T(
                    $"İşlem başlatılamadı: {startInfo.FileName}",
                    $"Could not start the process: {startInfo.FileName}"));
            }
        }
        catch (Exception ex)
        {
            return new CommandResult(-1, string.Empty, ex.Message);
        }

        Encoding effectiveFallback = fallbackEncoding ?? SystemTools.OemEncoding;
        var stdout = new OutputCapture(onOutputLine);
        var stderr = new OutputCapture(onErrorLine);
        Task outputTask = Task.WhenAll(
            ReadStreamLinesAsync(process.StandardOutput.BaseStream, effectiveFallback, stdout, cancellationToken),
            ReadStreamLinesAsync(process.StandardError.BaseStream, effectiveFallback, stderr, cancellationToken));

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            await outputTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            return new CommandResult(
                process.ExitCode,
                stdout.Finish(),
                stderr.Finish(),
                IsCancelled: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryKillProcessTree(process);
            await ObserveStreamsAfterKillAsync(outputTask).ConfigureAwait(false);

            return new CommandResult(
                -1,
                stdout.Finish(),
                stderr.Finish(),
                IsCancelled: true);
        }
        catch (Exception ex)
        {
            // Boru veya bekleme hatasında alt işlemi sahipsiz bırakma.
            TryKillProcessTree(process);
            await ObserveStreamsAfterKillAsync(outputTask).ConfigureAwait(false);
            string capturedError = stderr.Finish();
            return new CommandResult(-1, stdout.Finish(),
                string.IsNullOrWhiteSpace(capturedError)
                    ? ex.Message
                    : capturedError + Environment.NewLine + ex.Message);
        }
    }

    private static async Task ObserveStreamsAfterKillAsync(Task outputTask)
    {
        try
        {
            await outputTask.WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Alt süreç boruyu açık tutuyorsa geç tamamlanan okumanın hatasını gözlemle.
            _ = outputTask.ContinueWith(
                static failed => Debug.WriteLine(failed.Exception),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    // İptal bekleme süresini aşan okuyucu, döndürülen metni değiştiremez.
    private sealed class OutputCapture(Action<string>? onLine)
    {
        private readonly StringBuilder _text = new();
        private bool _finished;

        public void AppendLine(string line)
        {
            lock (_text)
            {
                if (_finished)
                {
                    return;
                }
                _text.AppendLine(line);
            }

            // Yavaş bir dinleyici iptal sırasında sonucu almayı engellememeli.
            NotifyLine(onLine, line);
        }

        public string Finish()
        {
            lock (_text)
            {
                _finished = true;
                return _text.ToString().TrimEnd();
            }
        }
    }

    private static async Task ReadStreamLinesAsync(
        Stream stream,
        Encoding fallbackEncoding,
        OutputCapture output,
        CancellationToken cancellationToken)
    {
        // İptalden sonra kısa süre daha çalışabilen okuyucu kendi akışını kapatır.
        await using var ownedStream = stream.ConfigureAwait(false);
        if (fallbackEncoding.CodePage == Encoding.Unicode.CodePage)
        {
            await ReadUtf16LeStreamLinesAsync(stream, output, cancellationToken).ConfigureAwait(false);
            return;
        }

        byte[] chunk = new byte[4096];
        var lineBytes = new List<byte>(256);
        bool firstLine = true;
        bool previousWasCr = false;

        void EmitLine()
        {
            string decoded = DecodeLine(lineBytes, fallbackEncoding, firstLine);
            firstLine = false;
            lineBytes.Clear();
            output.AppendLine(decoded);
        }

        while (true)
        {
            int read = await ReadChunkAsync(stream, chunk, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            for (int i = 0; i < read; i++)
            {
                byte b = chunk[i];

                if (b == (byte)'\r')
                {
                    EmitLine();
                    previousWasCr = true;
                }
                else if (b == (byte)'\n')
                {
                    if (!previousWasCr)
                    {
                        EmitLine();
                    }
                    previousWasCr = false;
                }
                else
                {
                    previousWasCr = false;
                    lineBytes.Add(b);
                }
            }
        }

        if (lineBytes.Count > 0)
        {
            EmitLine();
        }
    }

    private static async Task ReadUtf16LeStreamLinesAsync(
        Stream stream,
        OutputCapture output,
        CancellationToken cancellationToken)
    {
        byte[] chunk = new byte[4096];
        var lineBuilder = new StringBuilder(128);
        bool previousWasCr = false;
        bool hasPendingByte = false;
        byte pendingByte = 0;
        bool checkedBom = false;

        while (true)
        {
            int read = await ReadChunkAsync(stream, chunk, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            int idx = 0;
            while (idx < read)
            {
                byte lo;
                byte hi;

                if (hasPendingByte)
                {
                    lo = pendingByte;
                    hi = chunk[idx++];
                    hasPendingByte = false;
                }
                else if (idx + 1 < read)
                {
                    lo = chunk[idx++];
                    hi = chunk[idx++];
                }
                else
                {
                    pendingByte = chunk[idx++];
                    hasPendingByte = true;
                    break;
                }

                char ch = (char)(lo | (hi << 8));
                if (!checkedBom)
                {
                    checkedBom = true;
                    if (ch == '\uFEFF')
                    {
                        continue;
                    }
                }

                if (ch == '\0')
                {
                    continue;
                }

                if (ch == '\r')
                {
                    string line = lineBuilder.ToString();
                    lineBuilder.Clear();
                    output.AppendLine(line);
                    previousWasCr = true;
                }
                else if (ch == '\n')
                {
                    if (!previousWasCr)
                    {
                        string line = lineBuilder.ToString();
                        lineBuilder.Clear();
                        output.AppendLine(line);
                    }
                    previousWasCr = false;
                }
                else
                {
                    previousWasCr = false;
                    lineBuilder.Append(ch);
                }
            }
        }

        if (lineBuilder.Length > 0)
        {
            output.AppendLine(lineBuilder.ToString());
        }
    }

    private static async ValueTask<int> ReadChunkAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // İptalden önce okunan satırları sonuçta koru.
            return 0;
        }
    }

    private static void NotifyLine(Action<string>? onLine, string line)
    {
        try
        {
            onLine?.Invoke(line);
        }
        catch (Exception ex)
        {
            // Bir dinleyici hata verse de boruyu okumaya devam et.
            Debug.WriteLine(ex);
        }
    }

    private static string DecodeLine(List<byte> bytes, Encoding fallbackEncoding, bool firstLine)
    {
        if (bytes.Count == 0)
        {
            return string.Empty;
        }

        ReadOnlySpan<byte> span = CollectionsMarshal.AsSpan(bytes);

        if (firstLine && span.StartsWith(Encoding.UTF8.Preamble))
        {
            span = span[Encoding.UTF8.Preamble.Length..];
        }

        try
        {
            return StrictUtf8.GetString(span);
        }
        catch (DecoderFallbackException)
        {
            return fallbackEncoding.GetString(span);
        }
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // İşlem zaten sonlanmış olabilir; sessizce geçilir.
        }
    }

    private static async Task<CommandResult?> TryRunUnelevatedCoreAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine,
        Action<string>? onErrorLine,
        Encoding? fallbackEncoding,
        CancellationToken cancellationToken)
    {
        nint saferLevel = 0;
        nint restrictedToken = 0;
        nint mediumSid = 0;
        nint stdoutRead = 0;
        nint stdoutWrite = 0;
        nint stderrRead = 0;
        nint stderrWrite = 0;
        PROCESS_INFORMATION procInfo = default;

        try
        {
            if (!SaferCreateLevel(SaferScopeUser, SaferLevelNormalUser, SaferLevelOpen, out saferLevel, 0)
                || !SaferComputeTokenFromLevel(saferLevel, 0, out restrictedToken, 0, 0)
                || !ConvertStringSidToSidW("S-1-16-8192", out mediumSid))
            {
                return null;
            }

            var tml = new TOKEN_MANDATORY_LABEL
            {
                Label = new SID_AND_ATTRIBUTES
                {
                    Sid = mediumSid,
                    Attributes = SeGroupIntegrity
                }
            };
            if (!SetTokenInformation(restrictedToken, TokenIntegrityLevel, ref tml, Marshal.SizeOf<TOKEN_MANDATORY_LABEL>()))
            {
                return null;
            }

            var sa = new SECURITY_ATTRIBUTES
            {
                nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(),
                bInheritHandle = true
            };

            if (!CreatePipe(out stdoutRead, out stdoutWrite, ref sa, 0)
                || !CreatePipe(out stderrRead, out stderrWrite, ref sa, 0))
            {
                return null;
            }

            SetHandleInformation(stdoutRead, HandleFlagInherit, 0);
            SetHandleInformation(stderrRead, HandleFlagInherit, 0);

            var startupInfo = new STARTUPINFOW
            {
                cb = Marshal.SizeOf<STARTUPINFOW>(),
                dwFlags = StartfUseStdHandles,
                hStdOutput = stdoutWrite,
                hStdError = stderrWrite
            };

            string commandLine = BuildCommandLine(fileName, arguments);
            if (!CreateProcessAsUserW(
                    restrictedToken,
                    fileName,
                    commandLine,
                    0,
                    0,
                    bInheritHandles: true,
                    CreateNoWindow | CreateUnicodeEnvironment,
                    0,
                    Environment.SystemDirectory,
                    ref startupInfo,
                    out procInfo))
            {
                return null;
            }

            // Yazma uçlarını kapat ki alt süreç çıkınca borular EOF üretsin.
            CloseHandle(stdoutWrite);
            stdoutWrite = 0;
            CloseHandle(stderrWrite);
            stderrWrite = 0;

            using var processHandle = new SafeProcessHandle(procInfo.hProcess, ownsHandle: true);
            procInfo.hProcess = 0;
            CloseHandle(procInfo.hThread);
            procInfo.hThread = 0;

            var stdoutStream = new FileStream(new SafeFileHandle(stdoutRead, ownsHandle: true), FileAccess.Read, 4096, isAsync: false);
            stdoutRead = 0;
            var stderrStream = new FileStream(new SafeFileHandle(stderrRead, ownsHandle: true), FileAccess.Read, 4096, isAsync: false);
            stderrRead = 0;

            Encoding effectiveFallback = fallbackEncoding ?? SystemTools.OemEncoding;
            var stdout = new OutputCapture(onOutputLine);
            var stderr = new OutputCapture(onErrorLine);
            Task outputTask = Task.WhenAll(
                ReadStreamLinesAsync(stdoutStream, effectiveFallback, stdout, cancellationToken),
                ReadStreamLinesAsync(stderrStream, effectiveFallback, stderr, cancellationToken));

            try
            {
                using var waitHandle = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(processHandle.DangerousGetHandle(), ownsHandle: false) };
                await WaitHandleAsync(waitHandle, cancellationToken).ConfigureAwait(false);
                await outputTask.WaitAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                int exitCode = GetExitCodeProcess(processHandle.DangerousGetHandle(), out int code) ? code : -1;
                return new CommandResult(exitCode, stdout.Finish(), stderr.Finish(), IsCancelled: false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                TerminateProcess(processHandle.DangerousGetHandle(), unchecked((uint)-1));
                await ObserveStreamsAfterKillAsync(outputTask).ConfigureAwait(false);
                return new CommandResult(-1, stdout.Finish(), stderr.Finish(), IsCancelled: true);
            }
            catch (Exception ex)
            {
                TerminateProcess(processHandle.DangerousGetHandle(), unchecked((uint)-1));
                await ObserveStreamsAfterKillAsync(outputTask).ConfigureAwait(false);
                string capturedError = stderr.Finish();
                return new CommandResult(-1, stdout.Finish(),
                    string.IsNullOrWhiteSpace(capturedError) ? ex.Message : capturedError + Environment.NewLine + ex.Message);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            Debug.WriteLine(ex);
            return null;
        }
        finally
        {
            if (procInfo.hThread != 0) CloseHandle(procInfo.hThread);
            if (procInfo.hProcess != 0) CloseHandle(procInfo.hProcess);
            if (stdoutRead != 0) CloseHandle(stdoutRead);
            if (stdoutWrite != 0) CloseHandle(stdoutWrite);
            if (stderrRead != 0) CloseHandle(stderrRead);
            if (stderrWrite != 0) CloseHandle(stderrWrite);
            if (mediumSid != 0) LocalFree(mediumSid);
            if (restrictedToken != 0) CloseHandle(restrictedToken);
            if (saferLevel != 0) SaferCloseLevel(saferLevel);
        }
    }

    private static Task WaitHandleAsync(WaitHandle handle, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RegisteredWaitHandle? reg = null;
        CancellationTokenRegistration ctr = default;

        reg = ThreadPool.RegisterWaitForSingleObject(
            handle,
            static (state, _) => ((TaskCompletionSource)state!).TrySetResult(),
            tcs,
            Timeout.Infinite,
            executeOnlyOnce: true);

        if (cancellationToken.CanBeCanceled)
        {
            ctr = cancellationToken.Register(
                static state => ((TaskCompletionSource)state!).TrySetCanceled(),
                tcs);
        }

        return tcs.Task.ContinueWith(
            _ =>
            {
                reg?.Unregister(null);
                ctr.Dispose();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static string BuildCommandLine(string fileName, IReadOnlyList<string> arguments)
    {
        var sb = new StringBuilder();
        AppendQuotedArg(sb, fileName);
        foreach (string arg in arguments)
        {
            sb.Append(' ');
            AppendQuotedArg(sb, arg);
        }
        return sb.ToString();
    }

    private static void AppendQuotedArg(StringBuilder sb, string arg)
    {
        if (arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c == '"'))
        {
            sb.Append(arg);
            return;
        }

        sb.Append('"');
        int backslashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
            }
            else if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }
                sb.Append(c);
            }
        }
        if (backslashes > 0)
        {
            sb.Append('\\', backslashes * 2);
        }
        sb.Append('"');
    }

    private const uint SaferScopeUser = 2;
    private const uint SaferLevelNormalUser = 0x20000;
    private const uint SaferLevelOpen = 1;
    private const int TokenIntegrityLevel = 25;
    private const uint SeGroupIntegrity = 0x00000020;
    private const uint HandleFlagInherit = 0x00000001;
    private const int StartfUseStdHandles = 0x00000100;
    private const uint CreateNoWindow = 0x08000000;
    private const uint CreateUnicodeEnvironment = 0x00000400;

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public nint lpSecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)] public bool bInheritHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SID_AND_ATTRIBUTES
    {
        public nint Sid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_MANDATORY_LABEL
    {
        public SID_AND_ATTRIBUTES Label;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public nint lpReserved2;
        public nint hStdInput;
        public nint hStdOutput;
        public nint hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public nint hProcess;
        public nint hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SaferCreateLevel(uint dwScopeId, uint dwLevelId, uint openFlags, out nint pLevelHandle, nint lpReserved);

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SaferComputeTokenFromLevel(nint levelHandle, nint inAccessToken, out nint outAccessToken, uint dwFlags, nint lpReserved);

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SaferCloseLevel(nint hLevelHandle);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool ConvertStringSidToSidW(string stringSid, out nint ptrSid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetTokenInformation(nint tokenHandle, int tokenInformationClass, ref TOKEN_MANDATORY_LABEL tokenInformation, int tokenInformationLength);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CreateProcessAsUserW(
        nint hToken,
        string? lpApplicationName,
        string? lpCommandLine,
        nint lpProcessAttributes,
        nint lpThreadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandles,
        uint dwCreationFlags,
        nint lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFOW lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CreatePipe(out nint hReadPipe, out nint hWritePipe, ref SECURITY_ATTRIBUTES lpPipeAttributes, uint nSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetHandleInformation(nint hObject, uint dwMask, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetExitCodeProcess(nint hProcess, out int lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool TerminateProcess(nint hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CloseHandle(nint hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint LocalFree(nint hMem);
}
