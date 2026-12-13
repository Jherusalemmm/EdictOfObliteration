using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;

namespace SistemKontrolMerkezi.UI.Controls;

public sealed partial class DownloadsCleanerPanel
{
    private readonly ToolStripMenuItem _move = new(L.T("Taşı…", "Move…"));
    private readonly ToolStripMenuItem _organize = new(L.T("Türe göre düzenle…", "Organize by type…"));
    private readonly ToolStripMenuItem _rename = new(L.T("Yeniden adlandır…", "Rename…"));
    private readonly ToolStripMenuItem _details = new(L.T("Dosya ayrıntıları…", "File details…"));
    private readonly ToolStripMenuItem _verifySignature = new(L.T("SHA-256 ve imzayı doğrula…", "Verify SHA-256 & signature…"));
    private readonly ToolStripMenuItem _reveal = new(L.T("Klasörde göster", "Show in folder"));
    private readonly ToolStripMenuItem _recycle = new(L.T("Geri Dönüşüm Kutusu’na taşı…", "Move to Recycle Bin…"));
    private bool _preparing;
    private bool _rescanPending;

    private void ConfigureActions()
    {
        _actions.Items.AddRange(new ToolStripItem[]
        {
            _details, _verifySignature, _reveal, new ToolStripSeparator(), _move, _organize, _rename, new ToolStripSeparator(),
            _recycle
        });
        _recycle.ShortcutKeyDisplayString = "Del";
        _recycle.Click += (_, _) => EnqueueDeletion();
        _fileList.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Delete && _recycle.Enabled)
            {
                e.SuppressKeyPress = true;
                EnqueueDeletion();
            }
        };
        _move.Click += async (_, _) => await PrepareTransferAsync(TransferKind.Move);
        _rename.Click += async (_, _) => await PrepareTransferAsync(TransferKind.Rename);
        _organize.Click += async (_, _) => await PrepareTransferAsync(TransferKind.Organize);
        _details.Click += async (_, _) => await ShowFileDetailsAsync(SingleSelectedFile());
        _verifySignature.Click += (_, _) =>
        {
            if (SingleSelectedFile() is { } file)
                SystemInspectionPanel.OpenFile(this, _theme, file.FullPath);
        };
        _reveal.Click += (_, _) =>
        {
            if (SingleSelectedFile() is { } file)
                OnRowDoubleClicked(file);
        };
        _fileList.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || _preparing || _isScanning
                || _fileList.RowAt(e.Location) is not { } row)
                return;
            if (row.Retained)
            {
                ShowRetainedMenu(row.File, e.Location);
                return;
            }
            if (!_selectedPaths.Contains(row.File.FullPath))
            {
                _selectedPaths.Clear();
                _selectedPaths.Add(row.File.FullPath);
                RefreshListView();
            }
            _actions.Show(_fileList, e.Location);
        };
    }

    private void ShowRetainedMenu(DownloadFileItem file, Point location)
    {
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false, Font = Font, Renderer = _actions.Renderer,
            BackColor = _actions.BackColor, ForeColor = _actions.ForeColor
        };
        menu.Items.Add(_details.Text, null, async (_, _) => await ShowFileDetailsAsync(file));
        menu.Items.Add(_verifySignature.Text, null, (_, _) => SystemInspectionPanel.OpenFile(this, _theme, file.FullPath));
        menu.Items.Add(_reveal.Text, null, (_, _) => OnRowDoubleClicked(file));
        menu.Closed += (_, _) =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(menu.Dispose);
            else
                menu.Dispose();
        };
        menu.Show(_fileList, location);
    }

    private DownloadFileItem? SingleSelectedFile() => _selectedPaths.Count == 1
        ? _allFiles.FirstOrDefault(f => _selectedPaths.Contains(f.FullPath)) : null;

    private async Task ShowFileDetailsAsync(DownloadFileItem? file)
    {
        if (file == null || IsDisposed)
            return;
        var info = await Task.Run(() =>
        {
            if (!FileOperationPaths.Unchanged(file))
                return null;
            var item = new FileInfo(file.FullPath);
            return item.Exists ? item : null;
        });
        if (IsDisposed)
            return;
        if (info != null)
            DownloadFileDialog.ShowDetails(this, _theme, file, info);
        else
            StatusMessageChanged?.Invoke(L.T("Dosya değişti veya erişilemiyor. Yeniden tarayın.",
                "File changed or is unavailable. Scan again."));
    }

    private async Task PrepareTransferAsync(TransferKind kind)
    {
        if (_preparing || _isScanning || !_move.Enabled
            || (kind == TransferKind.Rename && !_rename.Enabled)
            || (kind == TransferKind.Organize && !_organize.Enabled))
            return;
        var chosen = _allFiles.Where(f => _selectedPaths.Contains(f.FullPath)).ToArray();
        if (chosen.Length == 0)
            return;
        string root = _downloadsDirectory;
        _preparing = true;
        _scanButton.Enabled = _scope.Enabled = _fileList.Enabled = false;
        _searchBox.Enabled = _category.Enabled = _largeBtn.Enabled = false;
        UpdateSelectionButtons();
        try
        {
            string? input = null;
            if (kind == TransferKind.Move)
            {
                using var picker = new FolderBrowserDialog
                {
                    Description = L.T("Hedef klasörü seçin", "Choose a destination folder"),
                    InitialDirectory = root, UseDescriptionForTitle = true, ShowNewFolderButton = true
                };
                if (picker.ShowDialog(this) != DialogResult.OK)
                    return;
                input = picker.SelectedPath;
            }
            else if (kind == TransferKind.Rename)
            {
                input = DownloadFileDialog.AskName(this, _theme, chosen[0]);
                if (input == null)
                    return;
            }

            var plan = await Task.Run(() => DownloadTransferService.Preview(root, kind, chosen, input));
            if (IsDisposed || _rescanPending || !DownloadFileDialog.Confirm(this, _theme, plan) || _rescanPending)
                return;

            string title = kind switch
            {
                TransferKind.Rename => L.T("Yeniden adlandır", "Rename"),
                TransferKind.Organize => L.T("Türe göre düzenle", "Organize by type"),
                _ => L.T("Dosya taşı", "Move files")
            };
            var queued = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = "cleanup:downloads-files",
                JobType = QueueJobType.FileTransfer,
                DisplayName = $"{title} ({plan.ReadyCount})",
                ExecuteAsync = async (log, progress, token) =>
                {
                    try
                    {
                        return await Task.Run(() => DownloadTransferService.Execute(plan, log, progress, token), token)
                            .ConfigureAwait(false);
                    }
                    finally
                    {
                        RescanAfterOperationSafe();
                    }
                }
            });
            if (queued.WasEnqueued)
            {
                _selectedPaths.ExceptWith(plan.Entries.Where(e => e.SkipReason == null).Select(e => e.Source.FullPath));
                RefreshListView();
            }
            StatusMessageChanged?.Invoke(queued.WasEnqueued
                ? L.T($"{title} kuyruğa eklendi.", $"{title} queued.")
                : L.T("Dosya işlemi kuyruğa eklenemedi. Kuyruğu kontrol edin.", "Could not queue the operation. Check the queue."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (!IsDisposed)
                MessageBox.Show(this, ex.Message, L.T("Dosya işlemi", "File operation"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _preparing = false;
            if (!IsDisposed)
            {
                _scanButton.Enabled = _scope.Enabled = _fileList.Enabled = true;
                _searchBox.Enabled = _category.Enabled = _largeBtn.Enabled = true;
                UpdateSelectionButtons();
                ResumePendingScan();
            }
        }
    }

    private void ResumePendingScan()
    {
        if (!_rescanPending || _preparing || _isScanning || IsDisposed)
            return;
        _rescanPending = false;
        _ = ScanDownloadsAsync();
    }
}
