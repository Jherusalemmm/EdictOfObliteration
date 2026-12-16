using System.Diagnostics;
using System.Runtime.InteropServices;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Doğrudan Windows'un yerleşik Windows Update Agent (WUA) COM API'sini
/// (Microsoft.Update.Session / Microsoft.Update.UpdateColl) özel arka plan MTA iş parçacığında
/// çalıştırarak eksik yazılım güncellemelerini tarar, indirir ve kurar.
/// Otomatik yeniden başlatma yapmaz; yalnızca RebootRequired bayrağını bildirir.
/// </summary>
public sealed class WindowsUpdateService : IWindowsUpdateService
{
    private const string SearchCriteria = "IsInstalled=0 and Type='Software' and IsHidden=0 and DeploymentAction='Installation'";

    // WUA OperationResultCode sabitleri (resmi wuapi.h)
    private const int ResultCodeSucceeded = 2;
    private const int ResultCodeSucceededWithErrors = 3;
    private const int ResultCodeFailed = 4;
    private const int ResultCodeAborted = 5;

    public Task<IReadOnlyList<WindowsUpdateItem>> ScanMissingUpdatesAsync(
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default)
    {
        return RunOnMtaThreadAsync<IReadOnlyList<WindowsUpdateItem>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            onLogLine?.Invoke(L.T("[Windows Update] Eksik yazılım güncellemeleri WUA COM API üzerinden taranıyor...", "[Windows Update] Scanning missing software updates via WUA COM API..."));

            object? sessionObj = null;
            object? searcherObj = null;
            object? searchResultObj = null;
            object? updatesObj = null;

            try
            {
                sessionObj = CreateComInstance("Microsoft.Update.Session");
                dynamic session = sessionObj;
                session.ClientApplicationID = "SistemKontrolMerkezi";

                searcherObj = session.CreateUpdateSearcher();
                dynamic searcher = searcherObj;
                searchResultObj = searcher.Search(SearchCriteria);
                cancellationToken.ThrowIfCancellationRequested();
                dynamic searchResult = searchResultObj;
                EnsureSearchSucceeded(Convert.ToInt32(searchResult.ResultCode), onLogLine);

                updatesObj = searchResult.Updates;
                dynamic updates = updatesObj;
                int count = Convert.ToInt32(updates.Count);

                var list = new List<WindowsUpdateItem>(count);
                for (int i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    object? itemObj = null;
                    try
                    {
                        itemObj = updates.Item(i);
                        dynamic item = itemObj;

                        string updateId = ExtractUpdateId(item);
                        string title = Convert.ToString(item.Title) ?? L.T("Adsız Güncelleme", "Untitled Update");
                        string kb = ExtractKbArticles(item);
                        long maxSize = SafeToInt64(item.MaxDownloadSize);
                        bool isDownloaded = SafeToBool(item.IsDownloaded);

                        if (!string.IsNullOrWhiteSpace(updateId))
                        {
                            list.Add(new WindowsUpdateItem(updateId, title.Trim(), kb, maxSize, isDownloaded));
                        }
                    }
                    finally
                    {
                        ReleaseComSafe(itemObj);
                    }
                }

                onLogLine?.Invoke(L.T($"[Windows Update] Tarama tamamlandı: {list.Count} eksik güncelleme bulundu.", $"[Windows Update] Scan complete: {list.Count} missing update(s) found."));
                return list;
            }
            finally
            {
                ReleaseComSafe(updatesObj);
                ReleaseComSafe(searchResultObj);
                ReleaseComSafe(searcherObj);
                ReleaseComSafe(sessionObj);
            }
        });
    }

    public Task<QueueJobOutcome> DownloadAndInstallUpdateAsync(
        WindowsUpdateItem targetUpdate,
        Action<string>? onLogLine = null,
        Action<string>? onProgressText = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targetUpdate);

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(new QueueJobOutcome(false, L.T("Güncelleme başlatılmadan iptal edildi.", "Update cancelled before starting.")));
        }

        return RunOnMtaThreadAsync(() =>
        {
            object? sessionObj = null;
            object? searcherObj = null;
            object? searchResultObj = null;
            object? updatesObj = null;
            object? matchedUpdateObj = null;
            object? downloadCollObj = null;
            object? downloaderObj = null;
            object? downloadResultObj = null;
            object? installCollObj = null;
            object? installerObj = null;
            object? installResultObj = null;
            bool rebootRequired = false;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                onProgressText?.Invoke(L.T("Güncelleme doğrulanıyor...", "Verifying update..."));
                onLogLine?.Invoke(L.T($"    [WUA] Güncelleme oturumu açılıyor: {targetUpdate.Title}", $"    [WUA] Opening update session: {targetUpdate.Title}"));

                sessionObj = CreateComInstance("Microsoft.Update.Session");
                dynamic session = sessionObj;
                session.ClientApplicationID = "SistemKontrolMerkezi";

                searcherObj = session.CreateUpdateSearcher();
                dynamic searcher = searcherObj;
                // Kurulumda önce yerel WUA önbelleğini ara; bulunamazsa çevrimiçi aramaya düş.
                bool foundInCache = false;
                searcher.Online = false;
                searchResultObj = searcher.Search(SearchCriteria);
                cancellationToken.ThrowIfCancellationRequested();
                dynamic searchResult = searchResultObj;
                int searchResultCode = Convert.ToInt32(searchResult.ResultCode);
                if (searchResultCode is ResultCodeSucceeded or ResultCodeSucceededWithErrors)
                {
                    updatesObj = searchResult.Updates;
                    matchedUpdateObj = FindMatchingUpdate(updatesObj, targetUpdate.UpdateId, out _, cancellationToken);
                    foundInCache = matchedUpdateObj is not null;
                }

                if (matchedUpdateObj is null)
                {
                    ReleaseComSafe(updatesObj);
                    ReleaseComSafe(searchResultObj);
                    updatesObj = null;
                    searchResultObj = null;

                    searcher.Online = true;
                    searchResultObj = searcher.Search(SearchCriteria);
                    cancellationToken.ThrowIfCancellationRequested();
                    searchResult = searchResultObj;
                    EnsureSearchSucceeded(Convert.ToInt32(searchResult.ResultCode), onLogLine);
                    updatesObj = searchResult.Updates;
                    matchedUpdateObj = FindMatchingUpdate(updatesObj, targetUpdate.UpdateId, out bool unknownUpdateId, cancellationToken);

                    if (matchedUpdateObj is null)
                    {
                        if (unknownUpdateId)
                        {
                            return new QueueJobOutcome(false, L.T(
                                "Bazı güncelleme kimlikleri okunamadı. Seçilen güncellemenin durumu doğrulanamadı.",
                                "Some update IDs could not be read. The selected update's status could not be verified."));
                        }

                        onLogLine?.Invoke(L.T($"    [WUA] Güncelleme artık kullanılabilir güncellemeler listesinde yok: {targetUpdate.Title}", $"    [WUA] Update is no longer in the list of available updates: {targetUpdate.Title}"));
                        return new QueueJobOutcome(true, L.T("Güncelleme artık kullanılabilir güncellemeler listesinde yok.", "Update is no longer in the list of available updates."));
                    }
                }
                else if (foundInCache)
                {
                    onLogLine?.Invoke(L.T("    [WUA] Güncelleme yerel önbellekten bulundu.", "    [WUA] Update resolved from local WUA cache."));
                }

                dynamic matchedUpdate = matchedUpdateObj;

                AcceptEulaIncludingBundled(matchedUpdate, onLogLine);

                // 1) İndirme adımı (henüz indirilmediyse)
                if (!SafeToBool(matchedUpdate.IsDownloaded))
                {
                    onProgressText?.Invoke(L.T($"İndiriliyor ({targetUpdate.FormattedSize})...", $"Downloading ({targetUpdate.FormattedSize})..."));
                    onLogLine?.Invoke(L.T($"    [WUA] İndirme başlatılıyor ({targetUpdate.FormattedSize}): {targetUpdate.Title}", $"    [WUA] Starting download ({targetUpdate.FormattedSize}): {targetUpdate.Title}"));

                    downloadCollObj = CreateComInstance("Microsoft.Update.UpdateColl");
                    dynamic downloadColl = downloadCollObj;
                    downloadColl.Add(matchedUpdate);

                    downloaderObj = session.CreateUpdateDownloader();
                    dynamic downloader = downloaderObj;
                    downloader.Updates = downloadColl;
                    downloadResultObj = downloader.Download();
                    var downloadOutcome = ReadUpdateOutcome(downloadResultObj, isInstall: false);
                    onLogLine?.Invoke($"    [WUA] {downloadOutcome.Summary}");
                    if (!downloadOutcome.Succeeded)
                    {
                        return downloadOutcome;
                    }
                }
                else
                {
                    onLogLine?.Invoke(L.T("    [WUA] Güncelleme paketi önbellekte hazır, kuruluma geçiliyor.", "    [WUA] Package already cached, proceeding to install."));
                }

                // 2) Kurulum adımı (sistem asla otomatik yeniden başlatılmaz)
                cancellationToken.ThrowIfCancellationRequested();
                onProgressText?.Invoke(L.T("Kuruluyor...", "Installing..."));
                onLogLine?.Invoke(L.T($"    [WUA] Kurulum başlatılıyor: {targetUpdate.Title}", $"    [WUA] Starting installation: {targetUpdate.Title}"));

                installCollObj = CreateComInstance("Microsoft.Update.UpdateColl");
                dynamic installColl = installCollObj;
                installColl.Add(matchedUpdate);

                installerObj = session.CreateUpdateInstaller();
                dynamic installer = installerObj;
                installer.ForceQuiet = true;
                installer.AllowSourcePrompts = false;

                if (SafeToBool(installer.IsBusy))
                {
                    return new QueueJobOutcome(false, L.T(
                        "Windows Update Installer şu an başka bir kurulum yürütüyor; lütfen bitmesini bekleyin.",
                        "Windows Update Installer is currently busy with another installation; please wait."));
                }

                if (SafeToBool(installer.RebootRequiredBeforeInstallation))
                {
                    return new QueueJobOutcome(false, L.T(
                        "Bu güncellemeyi kurmak için önce bekleyen Windows yeniden başlatmasını tamamlayın.",
                        "Complete the pending Windows restart before installing this update."), RebootRequired: true);
                }

                installer.Updates = installColl;
                installResultObj = installer.Install();
                dynamic installResult = installResultObj;

                rebootRequired = SafeToBool(installResult.RebootRequired) || CheckSystemRebootRequired();
                var installOutcome = ReadUpdateOutcome(installResultObj, isInstall: true, rebootRequired);
                onLogLine?.Invoke($"    [WUA] {installOutcome.Summary}");
                return installOutcome;
            }
            catch (COMException comEx)
            {
                string err = L.T($"WUA COM hatası (0x{comEx.HResult:X8}): {comEx.Message}", $"WUA COM error (0x{comEx.HResult:X8}): {comEx.Message}");
                onLogLine?.Invoke(L.T($"    [Hata] {err}", $"    [Error] {err}"));
                return new QueueJobOutcome(false, err, RebootRequired: rebootRequired);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                string err = L.T($"WUA beklenmeyen hata ({ex.GetType().Name}): {ex.Message}", $"WUA unexpected error ({ex.GetType().Name}): {ex.Message}");
                onLogLine?.Invoke(L.T($"    [Hata] {err}", $"    [Error] {err}"));
                return new QueueJobOutcome(false, err, RebootRequired: rebootRequired);
            }
            finally
            {
                ReleaseComSafe(installResultObj);
                ReleaseComSafe(installerObj);
                ReleaseComSafe(installCollObj);
                ReleaseComSafe(downloadResultObj);
                ReleaseComSafe(downloaderObj);
                ReleaseComSafe(downloadCollObj);
                ReleaseComSafe(matchedUpdateObj);
                ReleaseComSafe(updatesObj);
                ReleaseComSafe(searchResultObj);
                ReleaseComSafe(searcherObj);
                ReleaseComSafe(sessionObj);
            }
        });
    }

    public bool OpenWindowsUpdateSettings()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("ms-settings:windowsupdate")
            {
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// WUA COM nesnelerini WinForms STA iş parçacığından tamamen izole, özel bir arka plan MTA
    /// iş parçacığında yürütür (arayüz donmasını ve COM apartman çakışmasını önler).
    /// </summary>
    private static Task<T> RunOnMtaThreadAsync<T>(Func<T> action)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                T result = action();
                tcs.TrySetResult(result);
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetCanceled();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "WuaComWorker"
        };

        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        return tcs.Task;
    }

    private static object CreateComInstance(string progId)
    {
        Type? comType = Type.GetTypeFromProgID(progId);
        if (comType is null)
        {
            throw new InvalidOperationException(L.T($"Windows Update COM bileşeni bulunamadı: {progId}", $"Windows Update COM component not found: {progId}"));
        }

        object? instance = Activator.CreateInstance(comType);
        return instance ?? throw new InvalidOperationException(L.T($"Windows Update COM oturumu oluşturulamadı: {progId}", $"Could not create Windows Update COM session: {progId}"));
    }

    private static string ExtractUpdateId(dynamic update)
    {
        object? identityObj = null;
        try
        {
            identityObj = update.Identity;
            dynamic identity = identityObj;
            return Convert.ToString(identity.UpdateID) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            ReleaseComSafe(identityObj);
        }
    }

    private static string ExtractKbArticles(dynamic update)
    {
        object? kbsObj = null;
        try
        {
            kbsObj = update.KBArticleIDs;
            dynamic kbs = kbsObj;
            int count = Convert.ToInt32(kbs.Count);
            if (count <= 0)
            {
                return "-";
            }

            var list = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                string? raw = Convert.ToString(kbs.Item(i));
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    list.Add(raw.StartsWith("KB", StringComparison.OrdinalIgnoreCase) ? raw : $"KB{raw}");
                }
            }

            return list.Count > 0 ? string.Join(", ", list) : "-";
        }
        catch
        {
            return "-";
        }
        finally
        {
            ReleaseComSafe(kbsObj);
        }
    }

    private static long SafeToInt64(object? value)
    {
        try
        {
            return value is null ? 0L : Convert.ToInt64(value);
        }
        catch
        {
            return 0L;
        }
    }

    private static bool SafeToBool(object? value)
    {
        try
        {
            return value is not null && Convert.ToBoolean(value);
        }
        catch
        {
            return false;
        }
    }

    private static object? FindMatchingUpdate(
        dynamic updates,
        string targetUpdateId,
        out bool unknownUpdateId,
        CancellationToken cancellationToken)
    {
        unknownUpdateId = false;
        int count = Convert.ToInt32(updates.Count);
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            object? candidateObj = updates.Item(i);
            dynamic candidate = candidateObj;
            string candidateId = ExtractUpdateId(candidate);
            unknownUpdateId |= string.IsNullOrWhiteSpace(candidateId);
            if (string.Equals(candidateId, targetUpdateId, StringComparison.OrdinalIgnoreCase))
            {
                return candidateObj;
            }
            ReleaseComSafe(candidateObj);
        }

        return null;
    }

    private static void AcceptEulaIncludingBundled(dynamic update, Action<string>? onLogLine)
    {
        bool acceptedAny = false;
        if (!SafeToBool(update.EulaAccepted))
        {
            update.AcceptEula();
            acceptedAny = true;
        }

        object? bundledObj = null;
        try
        {
            bundledObj = update.BundledUpdates;
            if (bundledObj is not null)
            {
                dynamic bundled = bundledObj;
                int count = Convert.ToInt32(bundled.Count);
                for (int i = 0; i < count; i++)
                {
                    object? childObj = null;
                    try
                    {
                        childObj = bundled.Item(i);
                        dynamic child = childObj;
                        if (!SafeToBool(child.EulaAccepted))
                        {
                            child.AcceptEula();
                            acceptedAny = true;
                        }
                    }
                    finally
                    {
                        ReleaseComSafe(childObj);
                    }
                }
            }
        }
        catch
        {
            // Alt paketler EULA içermiyorsa sessizce geç.
        }
        finally
        {
            ReleaseComSafe(bundledObj);
        }

        if (acceptedAny)
        {
            onLogLine?.Invoke(L.T("    [WUA] Güncelleme lisans koşulları (EULA) onaylandı.", "    [WUA] Update license terms (EULA) accepted."));
        }
    }

    private static bool CheckSystemRebootRequired()
    {
        object? sysInfoObj = null;
        try
        {
            sysInfoObj = CreateComInstance("Microsoft.Update.SystemInfo");
            dynamic sysInfo = sysInfoObj;
            return SafeToBool(sysInfo.RebootRequired);
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseComSafe(sysInfoObj);
        }
    }

    private static void EnsureSearchSucceeded(int resultCode, Action<string>? onLogLine)
    {
        if (resultCode == ResultCodeSucceeded)
        {
            return;
        }

        if (resultCode == ResultCodeSucceededWithErrors)
        {
            onLogLine?.Invoke(L.T(
                "[Windows Update] Uyarı: WUA taraması kısmi hatalarla tamamlandı; bulunan güncellemeler listeleniyor.",
                "[Windows Update] Warning: WUA scan completed with partial errors; listing found updates."));
            return;
        }

        throw new InvalidOperationException(L.T(
            $"Windows Update taraması tamamlanamadı ({FormatResultCode(resultCode)}).",
            $"Windows Update scan did not complete successfully ({FormatResultCode(resultCode)})."));
    }

    private static QueueJobOutcome ReadUpdateOutcome(object operation, bool isInstall, bool rebootRequired = false)
    {
        dynamic result = operation;
        int overallCode = Convert.ToInt32(result.ResultCode);
        int overallHResult = unchecked((int)Convert.ToInt64(result.HResult));
        string action = isInstall ? L.T("Kurulum", "Installation") : L.T("İndirme", "Download");

        object? updateResultObj = null;
        try
        {
            try
            {
                updateResultObj = result.GetUpdateResult(0);
            }
            catch (COMException)
            {
                bool overallOk = overallCode == ResultCodeSucceeded && overallHResult >= 0;
                string fallbackMsg = overallOk
                    ? L.T($"{action} tamamlandı.", $"{action} completed.")
                    : L.T($"{action} sonucu: {FormatResultCode(overallCode)} (0x{overallHResult:X8}).", $"{action} result: {FormatResultCode(overallCode)} (0x{overallHResult:X8}).");
                return new QueueJobOutcome(overallOk, fallbackMsg, RebootRequired: rebootRequired);
            }

            dynamic updateResult = updateResultObj;
            int updateCode = Convert.ToInt32(updateResult.ResultCode);
            int updateHResult = unchecked((int)Convert.ToInt64(updateResult.HResult));
            if (isInstall)
            {
                rebootRequired |= SafeToBool(updateResult.RebootRequired);
            }

            bool succeeded = overallCode is ResultCodeSucceeded or ResultCodeSucceededWithErrors
                && overallHResult >= 0 && updateCode == ResultCodeSucceeded && updateHResult >= 0;
            string summary = succeeded && overallCode == ResultCodeSucceeded
                ? L.T($"{action} tamamlandı.", $"{action} completed.")
                : L.T(
                    $"{action} sonucu: işlem {FormatResultCode(overallCode)} (0x{overallHResult:X8}), güncelleme {FormatResultCode(updateCode)} (0x{updateHResult:X8}).",
                    $"{action} result: operation {FormatResultCode(overallCode)} (0x{overallHResult:X8}), update {FormatResultCode(updateCode)} (0x{updateHResult:X8}).");
            if (rebootRequired)
            {
                summary += L.T(" Yeniden başlatma gerekli.", " Restart required.");
            }

            return new QueueJobOutcome(succeeded, summary, RebootRequired: rebootRequired);
        }
        finally
        {
            ReleaseComSafe(updateResultObj);
        }
    }

    private static string FormatResultCode(int code) => code switch
    {
        ResultCodeSucceeded => L.T("Başarılı", "Succeeded"),
        ResultCodeSucceededWithErrors => L.T("Kısmi Başarılı", "Succeeded with Errors"),
        ResultCodeFailed => L.T("Başarısız", "Failed"),
        ResultCodeAborted => L.T("İptal Edildi", "Aborted"),
        _ => L.T($"Kod: {code}", $"Code: {code}")
    };

    private static void ReleaseComSafe(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            try
            {
                Marshal.ReleaseComObject(comObject);
            }
            catch
            {
                // Serbest bırakma sırasında oluşan hata yoksayılır.
            }
        }
    }
}
