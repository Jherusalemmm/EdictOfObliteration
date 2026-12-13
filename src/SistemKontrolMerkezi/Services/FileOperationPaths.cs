using System.Runtime.InteropServices;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

internal static class FileOperationPaths
{
    private static readonly Guid FolderIdDownloads = new("374DE290-123F-4565-9164-39C4925E467B");

    [DllImport("shell32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHGetKnownFolderPath(in Guid folderId, uint flags, IntPtr token, out IntPtr path);

    // İndirme eksik hedefi oluşturabilir. Temizlik yalnızca var olan yönlendirmeyi kullanır.
    public static string ResolveDownloadsDirectory(bool requireExistingKnownFolder)
    {
        IntPtr path = IntPtr.Zero;
        try
        {
            if (SHGetKnownFolderPath(in FolderIdDownloads, 0, IntPtr.Zero, out path) == 0 && path != IntPtr.Zero)
            {
                string? known = Marshal.PtrToStringUni(path);
                if (!string.IsNullOrWhiteSpace(known) && (!requireExistingKnownFolder || Directory.Exists(known)))
                {
                    return requireExistingKnownFolder
                        ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(known))
                        : known;
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException
            or BadImageFormatException or ArgumentException or IOException or NotSupportedException)
        {
            // Windows klasör bilgisi okunamıyorsa kullanıcı profilini kullan.
        }
        finally
        {
            if (path != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(path);
            }
        }

        string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return requireExistingKnownFolder ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(fallback)) : fallback;
    }

    public static void EnsureRegularDirectory(string path, bool allowVolumeRoot = false)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            throw new IOException(L.T("Klasör yolu tam olmalıdır.", "The directory path must be fully qualified."));
        }

        var directory = new DirectoryInfo(path);
        if (!allowVolumeRoot && directory.Parent is null)
        {
            throw new IOException(L.T("Sürücü kökü işlem için uygun değil.", "The drive root cannot be used for this operation."));
        }

        for (DirectoryInfo? current = directory; current is not null; current = current.Parent)
        {
            FileAttributes attributes = File.GetAttributes(current.FullName);
            if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException(L.T(
                    $"Klasör veya üst dizini bir bağlantı ya da geçersiz: {current.FullName}",
                    $"Directory or ancestor is a link or invalid: {current.FullName}"));
            }
        }
    }

    internal static bool Unchanged(DownloadFileItem item)
    {
        try
        {
            var file = new FileInfo(item.FullPath);
            FileOperationPaths.EnsureRegularDirectory(file.DirectoryName!);
            const FileAttributes excluded = FileAttributes.Hidden | FileAttributes.System
                | FileAttributes.ReparsePoint | FileAttributes.Offline;
            return file.Exists && (file.Attributes & excluded) == 0
                && file.Length == item.SizeBytes && file.LastWriteTime == item.LastModifiedLocal;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void DeleteFile(string path, FileAttributes additionalBlockedAttributes = 0)
    {
        FileAttributes blocked = FileAttributes.Directory | FileAttributes.ReparsePoint | additionalBlockedAttributes;
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & blocked) != 0)
        {
            throw new IOException(L.T("Dosya temizliğe uygun değil.", "This file cannot be cleaned."));
        }

        bool readOnly = (attributes & FileAttributes.ReadOnly) != 0;
        if (readOnly)
        {
            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (readOnly && (ex is IOException or UnauthorizedAccessException))
        {
            try
            {
                File.SetAttributes(path, attributes);
            }
            catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine(restoreError.Message);
            }
            throw;
        }
    }
}
