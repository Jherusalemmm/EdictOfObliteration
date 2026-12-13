using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;

internal static class FileChecks
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "EdictChecks-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(sandbox, "Downloads");
        Directory.CreateDirectory(root);
        DownloadFileItem Create(string name, string content)
        {
            string path = Path.Combine(root, name);
            File.WriteAllText(path, content);
            var info = new FileInfo(path);
            return new(info.Name, info.FullName, info.Extension, DownloadFileCategory.Document,
                info.Length, info.LastWriteTime);
        }
        try
        {
            check(!DownloadTransferService.ValidName("CON.txt") && !DownloadTransferService.ValidName("../x")
                && !DownloadTransferService.ValidName("file.") && DownloadTransferService.ValidName("report.txt"),
                "File names reject reserved names and traversal");

            var source = Create("source.txt", "original");
            var existing = Create("existing.txt", "keep");
            var collision = DownloadTransferService.Preview(root, TransferKind.Rename, [source], existing.FileName);
            check(collision.ReadyCount == 0 && File.ReadAllText(existing.FullPath) == "keep", "Rename rejects existing target");

            var plan = DownloadTransferService.Preview(root, TransferKind.Rename, [source], "renamed.txt");
            File.AppendAllText(source.FullPath, " changed");
            var changed = DownloadTransferService.Execute(plan, _ => { }, _ => { }, default);
            check(!changed.Succeeded && File.Exists(source.FullPath) && !File.Exists(Path.Combine(root, "renamed.txt")),
                "Transfer rechecks files changed after preview");

            var movable = Create("move.txt", "move me");
            var moved = DownloadTransferService.Execute(
                DownloadTransferService.Preview(root, TransferKind.Rename, [movable], "moved.txt"),
                _ => { }, _ => { }, default);
            check(moved.Succeeded && !File.Exists(movable.FullPath)
                && File.ReadAllText(Path.Combine(root, "moved.txt")) == "move me", "Rename preserves file contents");

            var outside = Create("outside.txt", "outside");
            string outsidePath = Path.Combine(sandbox, outside.FileName);
            File.Move(outside.FullPath, outsidePath);
            outside = outside with { FullPath = outsidePath };
            var rejected = DownloadDeletionService.ProcessFiles(root, [outside], true, _ => throw new Exception(), null, null, default);
            check(!rejected.Succeeded && File.Exists(outsidePath), "Deletion rejects files outside root");

            var protectedFile = Create("readonly.txt", "protected");
            File.SetAttributes(protectedFile.FullPath, FileAttributes.ReadOnly);
            try
            {
                var protectedResult = DownloadDeletionService.ProcessFiles(root, [protectedFile], true, _ => { }, null, null, default);
                check(!protectedResult.Succeeded && File.Exists(protectedFile.FullPath), "Deletion preserves read-only files");
            }
            finally { File.SetAttributes(protectedFile.FullPath, FileAttributes.Normal); }

            var deletable = Create("delete.txt", "temporary");
            var cancelled = DownloadDeletionService.ProcessFiles(root, [deletable], true, _ => { }, null, null, new(true));
            check(!cancelled.Succeeded && File.Exists(deletable.FullPath), "Cancelled deletion preserves files");
            var deleted = DownloadDeletionService.ProcessFiles(root, [deletable], true, _ => { }, null, null, default);
            check(deleted.Succeeded && !File.Exists(deletable.FullPath), "Deletion removes selected test file");

            var first = Create("copy1.txt", "identical");
            var second = Create("copy2.txt", "identical");
            var different = Create("different.txt", "different");
            var duplicates = await DownloadDuplicateService.FindAsync(root, [first, second, different],
                new Progress<DuplicateProgress>(), default);
            check(duplicates.ByPath.Count == 2, "Duplicates compare contents, not only size");
        }
        finally
        {
            // Only this test's uniquely created directory is removed.
            Directory.Delete(sandbox, recursive: true);
        }
    }
}
