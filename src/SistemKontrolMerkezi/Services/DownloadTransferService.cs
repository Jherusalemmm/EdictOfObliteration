using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

internal static class DownloadTransferService
{
    private static readonly string[] ProtectedFolders =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
    ];

    internal static bool ValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name != name.Trim()
            || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;

        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$")
            && !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal)
                || stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[3]));
    }

    private static void CheckFolder(string folder)
    {
        FileOperationPaths.EnsureRegularDirectory(folder);
        if (folder.StartsWith(@"\\", StringComparison.Ordinal)
            || ProtectedFolders.Any(p => p.Length > 0 &&
                (folder.Equals(p, StringComparison.OrdinalIgnoreCase)
                || folder.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            || (File.GetAttributes(folder) & FileAttributes.System) != 0)
            throw new IOException(L.T("Yerel bir kullanıcı klasörü seçin.", "Choose a local user folder."));
    }

    internal static TransferPlan Preview(string root, TransferKind kind,
        IReadOnlyList<DownloadFileItem> files, string? input = null)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        FileOperationPaths.EnsureRegularDirectory(root);
        if (kind == TransferKind.Rename && (files.Count != 1 || !ValidName(input ?? "")))
            throw new IOException(L.T("Geçerli bir dosya adı girin.", "Enter a valid file name."));

        string destination = root;
        if (kind == TransferKind.Move)
        {
            if (input == null || !Path.IsPathFullyQualified(input))
                throw new IOException(L.T("Hedef klasör geçersiz.", "Invalid destination folder."));
            destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(input));
            CheckFolder(destination);
        }

        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<TransferEntry>(files.Count);
        foreach (var file in files)
        {
            string target = kind switch
            {
                TransferKind.Rename => Path.Combine(Path.GetDirectoryName(file.FullPath)!, input!),
                TransferKind.Organize => Path.Combine(root, DownloadsCleanerService.GetCategoryDisplayName(file.Category), file.FileName),
                _ => Path.Combine(destination, file.FileName)
            };
            string? reason = null;
            try
            {
                Validate(root, kind, file, target);
                if (!targets.Add(target))
                    reason = L.T("Aynı hedef başka bir dosya için seçildi.", "Another file has the same destination.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                reason = ex.Message;
            }
            entries.Add(new TransferEntry(file, target, reason));
        }
        return new TransferPlan(root, kind, entries);
    }

    private static void Validate(string root, TransferKind kind, DownloadFileItem file, string target)
    {
        string source = Path.GetFullPath(file.FullPath);
        string parent = Path.GetDirectoryName(source)!;
        string folder = Path.GetDirectoryName(target)!;
        if (!source.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(source, file.FullPath, StringComparison.OrdinalIgnoreCase) || !string.Equals(file.FileName, Path.GetFileName(source), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFullPath(target), target, StringComparison.OrdinalIgnoreCase) || !ValidName(Path.GetFileName(target))
            || (kind == TransferKind.Rename && !string.Equals(parent, folder, StringComparison.OrdinalIgnoreCase))
            || (kind == TransferKind.Organize && (!string.Equals(parent, root, StringComparison.OrdinalIgnoreCase) || !string.Equals(Path.GetDirectoryName(folder), root, StringComparison.OrdinalIgnoreCase))))
            throw new IOException(L.T("Dosya işlem kapsamı dışında.", "File outside the operation scope."));

        if (!FileOperationPaths.Unchanged(file))
            throw new IOException(L.T("Dosya değişti veya erişilemiyor.", "File changed or is unavailable."));
        if (kind == TransferKind.Organize && !Directory.Exists(folder))
        {
            CheckFolder(root);
            if (File.Exists(folder))
                throw new IOException(L.T("Kategori klasörüyle aynı adlı dosya var.", "A file blocks the category folder."));
        }
        else
            CheckFolder(folder);

        if (File.Exists(target) || Directory.Exists(target))
            throw new IOException(L.T("Hedefte aynı ad var. Üzerine yazılmayacak.", "Name already exists. Nothing will be overwritten."));
    }

    internal static QueueJobOutcome Execute(TransferPlan plan, Action<string> log,
        Action<string> progress, CancellationToken token)
    {
        int moved = 0;
        for (int i = 0; i < plan.Entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = plan.Entries[i];
            var file = entry.Source;
            if (entry.SkipReason != null)
            {
                log($"{file.FileName} — {entry.SkipReason}");
                continue;
            }

            progress($"{i + 1}/{plan.Entries.Count} — {file.FileName}");
            try
            {
                Validate(plan.Root, plan.Kind, file, entry.Target);
                if (plan.Kind == TransferKind.Organize)
                {
                    string folder = Path.GetDirectoryName(entry.Target)!;
                    Directory.CreateDirectory(folder);
                    CheckFolder(folder);
                }
                File.Move(file.FullPath, entry.Target, overwrite: false);
                moved++;
                log($"{file.FullPath} → {entry.Target}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log(L.T($"[Atlandı] {file.FileName} — {ex.Message}", $"[Skipped] {file.FileName} — {ex.Message}"));
            }
        }
        int skipped = plan.Entries.Count - moved;
        return new QueueJobOutcome(moved == plan.ReadyCount && moved > 0,
            L.T($"{moved} dosya işlendi, {skipped} atlandı.", $"Processed {moved} files, skipped {skipped}."));
    }
}
