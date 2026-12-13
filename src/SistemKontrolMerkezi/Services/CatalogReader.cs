using System.Diagnostics;
using System.Text.Json;

namespace SistemKontrolMerkezi.Services;

internal static class CatalogReader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static async Task<IReadOnlyList<TItem>?> LoadAsync<TCatalog, TItem>(
        string path,
        string resourceFileName,
        Func<TCatalog, IReadOnlyList<TItem>?> readItems,
        CancellationToken cancellationToken)
        where TCatalog : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await using var file = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.Asynchronous);
            var external = await ReadAsync(file).ConfigureAwait(false);
            if (external is not null)
            {
                return external;
            }
            Trace.TraceWarning($"Catalog data is invalid: {path}");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"External catalog could not be read ({path}): {ex.Message}");
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var resource = typeof(CatalogReader).Assembly.GetManifestResourceStream($"SistemKontrolMerkezi.Data.{resourceFileName}");
        if (resource is null)
        {
            return null;
        }

        try
        {
            return await ReadAsync(resource).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            Trace.TraceWarning($"Embedded catalog could not be read ({resourceFileName}): {ex.Message}");
            return null;
        }

        async Task<IReadOnlyList<TItem>?> ReadAsync(Stream stream)
        {
            var catalog = await JsonSerializer.DeserializeAsync<TCatalog>(stream, Options, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return catalog is null ? null : readItems(catalog);
        }
    }
}
