using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SistemKontrolMerkezi.Services;

internal sealed record ApplicationRelease(
    Version Version,
    Uri Download,
    Uri Checksum,
    long Size,
    string ReleaseNotes,
    Uri? ReleasePage);

internal sealed class ApplicationUpdateService : IDisposable
{
    private const int MaxHttpsRedirects = 5;
    private readonly HttpClient _client = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(15) };
    private static readonly Version s_currentVersion = CreateCurrentVersion();
    public static Version CurrentVersion => s_currentVersion;

    private static Version CreateCurrentVersion()
    {
        var raw = typeof(ApplicationUpdateService).Assembly.GetName().Version ?? new Version(1, 0, 0, 0);
        return new Version(raw.Major, raw.Minor, Math.Max(0, raw.Build), Math.Max(0, raw.Revision));
    }

    public ApplicationUpdateService()
    {
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("EdictOfObliteration/" + CurrentVersion.ToString(3));
        _client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _client.DefaultRequestHeaders.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
    }

    public static bool IsConfigured()
    {
        try
        {
            string? raw = TryReadUpdatesConfigJson();
            if (string.IsNullOrWhiteSpace(raw)) return false;
            using var config = JsonDocument.Parse(raw);
            string repo = config.RootElement.TryGetProperty("repository", out var repoProp) && repoProp.ValueKind == JsonValueKind.String
                ? repoProp.GetString() ?? ""
                : "";
            return IsValidRepository(repo);
        }
        catch
        {
            return false;
        }
    }

    private static string? TryReadUpdatesConfigJson()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Data", "updates.json");
        if (File.Exists(path))
        {
            try
            {
                string diskJson = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(diskJson))
                {
                    using var _ = JsonDocument.Parse(diskJson);
                    return diskJson;
                }
            }
            catch
            {
                // Harici dosya bozuksa gömülü kopyaya düş.
            }
        }

        using var stream = typeof(ApplicationUpdateService).Assembly
            .GetManifestResourceStream("SistemKontrolMerkezi.Data.updates.json");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static bool IsValidRepository(string repo) =>
        Regex.IsMatch(repo, @"\A[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+\z")
        && !repo.EndsWith("/..", StringComparison.Ordinal)
        && !repo.EndsWith("/.", StringComparison.Ordinal);

    public async Task<ApplicationRelease?> CheckAsync(CancellationToken token)
    {
        string? rawConfig = TryReadUpdatesConfigJson();
        if (string.IsNullOrWhiteSpace(rawConfig))
            throw new InvalidOperationException(L.T("GitHub deposu henüz ayarlanmadı.", "The GitHub repository has not been configured yet."));
        using var config = JsonDocument.Parse(rawConfig);
        string repo = config.RootElement.TryGetProperty("repository", out var repoProp) && repoProp.ValueKind == JsonValueKind.String
            ? repoProp.GetString() ?? ""
            : "";
        if (!IsValidRepository(repo))
            throw new InvalidOperationException(L.T("GitHub deposu henüz ayarlanmadı. Data/updates.json içine kullanıcı/depo yazılmalı.", "Configure owner/repository in Data/updates.json first."));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await GetHttpsAsync(new Uri($"https://api.github.com/repos/{repo}/releases/latest"), HttpCompletionOption.ResponseContentRead, timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            throw new InvalidOperationException(L.T(
                "GitHub API istek sınırı aşıldı. Lütfen birkaç dakika sonra tekrar deneyin.",
                "GitHub API rate limit exceeded. Please try again in a few minutes."));
        }

        response.EnsureSuccessStatusCode();
        using var release = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
        var root = release.RootElement;
        string tag = root.TryGetProperty("tag_name", out var tagProp) && tagProp.ValueKind == JsonValueKind.String
            ? (tagProp.GetString() ?? "").Trim()
            : "";
        string versionPart = tag.TrimStart('v', 'V').Split(['-', '+'], 2)[0].Trim();
        if (!Version.TryParse(versionPart, out var version))
            throw new InvalidDataException(L.T("Sürüm numarası geçersiz.", "Invalid release version."));
        var normalized = new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
        if (normalized <= CurrentVersion) return null;
        if (!root.TryGetProperty("assets", out var assetsProp) || assetsProp.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException(L.T("Yayında dosya listesi bulunamadı.", "The release does not contain an asset list."));
        var assets = assetsProp.EnumerateArray().ToArray();
        JsonElement Find(string name) => assets.FirstOrDefault(a =>
            a.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String && nameProp.GetString() == name);
        var exe = Find("EdictOfObliteration.exe");
        var hash = Find("EdictOfObliteration.exe.sha256");
        if (exe.ValueKind == JsonValueKind.Undefined || hash.ValueKind == JsonValueKind.Undefined)
            throw new InvalidDataException(L.T("Yayında EXE veya doğrulama dosyası eksik.", "The release is missing its EXE or checksum."));
        Uri Address(JsonElement asset)
        {
            string? rawUrl = asset.TryGetProperty("browser_download_url", out var urlProp) && urlProp.ValueKind == JsonValueKind.String
                ? urlProp.GetString()
                : null;
            if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                || !uri.AbsolutePath.StartsWith($"/{repo}/releases/download/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.T("Güvenilmeyen indirme adresi.", "Untrusted download address."));
            return uri;
        }
        if (!exe.TryGetProperty("size", out var sizeProp) || !sizeProp.TryGetInt64(out long size) || size <= 0)
            throw new InvalidDataException(L.T("Yayın dosya boyutu geçersiz.", "Invalid release asset size."));

        string notes = root.TryGetProperty("body", out var bodyProp) && bodyProp.ValueKind == JsonValueKind.String
            ? (bodyProp.GetString() ?? "").Trim()
            : string.Empty;
        Uri? htmlUrl = null;
        if (root.TryGetProperty("html_url", out var htmlProp) && htmlProp.ValueKind == JsonValueKind.String
            && Uri.TryCreate(htmlProp.GetString(), UriKind.Absolute, out var parsedPage)
            && parsedPage.Scheme == Uri.UriSchemeHttps
            && parsedPage.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            htmlUrl = parsedPage;
        }

        return new ApplicationRelease(normalized, Address(exe), Address(hash), size, notes, htmlUrl);
    }

    public async Task DownloadAsync(
        ApplicationRelease release,
        string destination,
        CancellationToken token,
        IProgress<double>? progress = null,
        Action<string>? onStageChanged = null)
    {
        if (string.Equals(Path.GetFullPath(destination), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            throw new IOException(L.T("Çalışan EXE'nin üzerine indirilemez. Başka bir konum seçin.", "Choose a location other than the running EXE."));

        onStageChanged?.Invoke(L.T("SHA-256 doğrulama dosyası indiriliyor…", "Downloading SHA-256 checksum…"));
        string checksumBody;
        using (var checksumTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            checksumTimeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var checksumResponse = await GetHttpsAsync(release.Checksum, HttpCompletionOption.ResponseContentRead, checksumTimeout.Token);
            checksumResponse.EnsureSuccessStatusCode();
            checksumBody = await checksumResponse.Content.ReadAsStringAsync(checksumTimeout.Token);
        }
        string expected = (checksumBody.TrimStart('\uFEFF')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? "")
            .TrimStart('\uFEFF');
        if (!Regex.IsMatch(expected, @"\A[0-9a-fA-F]{64}\z")) throw new InvalidDataException(L.T("SHA-256 dosyası geçersiz.", "Invalid SHA-256 file."));

        onStageChanged?.Invoke(L.T("Yeni sürüm indiriliyor…", "Downloading new release…"));
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using var response = await GetHttpsAsync(release.Download, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(token))
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
            {
                byte[] buffer = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, token)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                    totalRead += read;
                    if (release.Size > 0)
                    {
                        progress?.Report(Math.Clamp((double)totalRead / release.Size, 0d, 1d));
                    }
                }

                if (output.Length != release.Size) throw new InvalidDataException(L.T("İndirme boyutu uyuşmuyor.", "Download size mismatch."));

                onStageChanged?.Invoke(L.T("SHA-256 bütünlüğü doğrulanıyor…", "Verifying SHA-256 integrity…"));
                output.Position = 0;
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(output, token));
                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T("SHA-256 doğrulaması başarısız.", "SHA-256 verification failed."));
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private async Task<HttpResponseMessage> GetHttpsAsync(Uri initialUri, HttpCompletionOption completionOption, CancellationToken token)
    {
        Uri current = initialUri;
        for (int redirect = 0; redirect <= MaxHttpsRedirects; redirect++)
        {
            if (current.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException(L.T("Yalnızca HTTPS bağlantıları desteklenir.", "Only HTTPS connections are allowed."));

            var response = await _client.GetAsync(current, completionOption, token);
            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                Uri? location = response.Headers.Location;
                response.Dispose();
                if (location is null)
                    throw new InvalidDataException(L.T("Geçersiz yönlendirme yanıtı.", "Invalid redirect response."));

                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                continue;
            }

            return response;
        }

        throw new InvalidDataException(L.T("Çok fazla HTTPS yönlendirmesi.", "Too many HTTPS redirects."));
    }

    public void Dispose() => _client.Dispose();
}
