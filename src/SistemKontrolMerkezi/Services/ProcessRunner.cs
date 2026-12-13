using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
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
}
