using System.Text;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Windows yerleşik CLI araçlarını (shutdown, powercfg, netsh, ipconfig, winget)
/// arayüzü dondurmadan ve yalnızca ArgumentList ile güvenli biçimde çalıştıran sözleşme.
/// </summary>
public interface IProcessRunner
{
    Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null,
        Action<string>? onErrorLine = null,
        Encoding? outputEncoding = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Yönetici yükseltmesini reddeden paketler (ör. msstore veya elevationProhibited Winget yükleyicileri)
    /// için standart kullanıcı (Medium IL) jetonuyla çalıştırmayı dener.
    /// </summary>
    Task<CommandResult> RunUnelevatedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null,
        Action<string>? onErrorLine = null,
        Encoding? outputEncoding = null,
        CancellationToken cancellationToken = default) =>
        RunAsync(fileName, arguments, onOutputLine, onErrorLine, outputEncoding, cancellationToken);
}
