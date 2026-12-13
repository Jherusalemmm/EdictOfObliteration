using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

public sealed partial class DownloadsCleanerPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IDownloadsCleanerService _downloadsService;
    private readonly ITaskQueueService _taskQueue;

    private readonly HoverToolTip _toolTip;

    private IReadOnlyList<DownloadFileItem> _allFiles = [];
    private readonly HashSet<string> _selectedPaths = new(StringComparer.Ordinal);

    private static readonly DownloadFileCategory[] Categories = Enum.GetValues<DownloadFileCategory>();
    private int _visibleCount;
    private int _selectableCount;
    private int _visibleChecked;
    private long _selectedBytes;
    private long _totalBytes;
    private string? _scanError;
    private SortColumn _sortColumn = SortColumn.Size;
    private bool _sortDescending = true;
    private string _downloadsDirectory = string.Empty;
    private CancellationTokenSource? _scanCancellation;
    private bool _isScanning => _scanCancellation != null;
    private bool _scanSubfolders;
    private bool _hasScannedOnce;

    public event Action<string>? StatusMessageChanged;
    public event Action<long>? TotalSizeChanged;

    public async Task EnsureInitialScanAsync()
    {
        if (!_hasScannedOnce && !_isScanning && !IsDisposed)
        {
            await ScanDownloadsAsync();
        }
    }

    private void ToggleFilter(CogitatorButton button)
    {
        button.IsActiveHighlight = !button.IsActiveHighlight;
        RefreshListView();
    }

    private async Task ScanDownloadsAsync(bool? includeSubfolders = null)
    {
        if (_isScanning || IsDisposed)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        _scanSubfolders = includeSubfolders ?? _scope.IsActiveHighlight;
        _scope.Enabled = false;
        _scanButton.ButtonText = L.T("İptal", "Stop");
        UpdateSelectionButtons();

        try
        {
            var result = await _downloadsService.ScanDownloadsAsync(cancellation.Token, _scanSubfolders);
            if (IsDisposed || cancellation.IsCancellationRequested)
            {
                return;
            }

            ExitDuplicates();
            if (_scope.IsActiveHighlight != _scanSubfolders || _downloadsDirectory != result.DownloadsDirectory)
                _selectedPaths.Clear();
            else if (_selectedPaths.Count > 0)
            {
                // Aynı yoldaki dosyanın boyutu veya değişiklik tarihi farklıysa eski seçimi taşıma.
                var previous = _allFiles.Where(f => _selectedPaths.Contains(f.FullPath)).ToHashSet();
                _selectedPaths.IntersectWith(result.Files.Where(previous.Contains).Select(f => f.FullPath));
            }
            _scanError = null;
            _downloadsDirectory = result.DownloadsDirectory;
            _allFiles = result.Files;
            _hasScannedOnce = true;
            _scope.IsActiveHighlight = _scanSubfolders;

            long totalBytes = _totalBytes = _allFiles.Sum(f => f.SizeBytes);
            UpdateCategories();
            _toolTip.SetToolTip(_total, _downloadsDirectory);
            RefreshListView();
            TotalSizeChanged?.Invoke(totalBytes);

            _taskQueue.PublishLog(L.T(
                $"[İndirilenler] Tarama tamamlandı ({_downloadsDirectory}): {_allFiles.Count} dosya ({DiskCleanupService.FormatSize(totalBytes)}).",
                $"[Downloads] Scan complete ({_downloadsDirectory}): {_allFiles.Count} file(s) ({DiskCleanupService.FormatSize(totalBytes)})."));
            if (result.SkippedEntries > 0)
                _taskQueue.PublishLog(L.T($"[İndirilenler] Erişilemeyen {result.SkippedEntries} öğe atlandı.",
                    $"[Downloads] Skipped {result.SkippedEntries} inaccessible entries."));
            StatusMessageChanged?.Invoke(L.T(
                $"İndirilenler tarandı: {_allFiles.Count} dosya ({DiskCleanupService.FormatSize(totalBytes)}).",
                $"Downloads scanned: {_allFiles.Count} file(s) ({DiskCleanupService.FormatSize(totalBytes)})."));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Yarım taramayı göstermeyin. Son tamamlanan taramanın kapsamı ve seçimi korunur.
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _scanError = L.T($"Tarama başarısız. {ex.Message}", $"Scan failed. {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] İndirilenler taraması: {ex.Message}", $"[Error] Downloads scan: {ex.Message}"));
            }
        }
        finally
        {
            _scanCancellation = null;
            if (!IsDisposed)
            {
                _scope.Enabled = true;
                _scanButton.ButtonText = L.T("Tara", "Scan");
                UpdateSelectionButtons();
                if (cancellation.IsCancellationRequested)
                    StatusMessageChanged?.Invoke(L.T("Tarama iptal edildi.", "Scan cancelled."));
                ResumePendingScan();
            }
        }
    }

    private IEnumerable<string> CategoryLabels()
    {
        var totals = _allFiles.AggregateBy(f => f.Category, (Count: 0, Bytes: 0L),
            (sum, file) => (sum.Count + 1, sum.Bytes + file.SizeBytes)).ToDictionary();
        yield return L.T("Tüm türler", "All types");
        foreach (var category in Categories)
        {
            var total = totals.GetValueOrDefault(category);
            yield return $"{DownloadsCleanerService.GetCategoryDisplayName(category)} ({total.Count} · {DiskCleanupService.FormatSize(total.Bytes)})";
        }
    }

    private void UpdateCategories() =>
        _category.SetItems(CategoryLabels(), Math.Max(0, _category.SelectedIndex));

    private IEnumerable<DownloadFileItem> GetFilteredAndSortedFiles()
    {
        string query = _searchBox.Text.Trim();
        IEnumerable<DownloadFileItem> filtered = _allFiles;
        if (_category.SelectedIndex > 0)
        {
            var category = Categories[_category.SelectedIndex - 1];
            filtered = filtered.Where(f => f.Category == category);
        }
        if (_largeBtn.IsActiveHighlight)
            filtered = filtered.Where(f => f.SizeBytes >= 100L * 1024 * 1024);
        if (!string.IsNullOrEmpty(query))
        {
            int start = _scope.IsActiveHighlight ? _downloadsDirectory.Length + 1 : 0;
            filtered = filtered.Where(f =>
                f.FileName.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || f.Extension.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (start > 0 && f.FullPath.Length > start && f.FullPath.AsSpan(start)
                    .Contains(query, StringComparison.CurrentCultureIgnoreCase)));
        }

        return (_sortColumn, _sortDescending) switch
        {
            (SortColumn.Name, false) => filtered.OrderBy(f => f.FileName, StringComparer.CurrentCultureIgnoreCase),
            (SortColumn.Name, true) => filtered.OrderByDescending(f => f.FileName, StringComparer.CurrentCultureIgnoreCase),
            (SortColumn.Category, false) => filtered.OrderBy(f => f.Category).ThenByDescending(f => f.SizeBytes),
            (SortColumn.Category, true) => filtered.OrderByDescending(f => f.Category).ThenByDescending(f => f.SizeBytes),
            (SortColumn.Date, false) => filtered.OrderBy(f => f.LastModifiedLocal),
            (SortColumn.Date, true) => filtered.OrderByDescending(f => f.LastModifiedLocal),
            (SortColumn.Size, false) => filtered.OrderBy(f => f.SizeBytes).ThenBy(f => f.FileName, StringComparer.CurrentCultureIgnoreCase),
            _ => filtered // Tarayıcı boyut ve değişiklik tarihine göre azalan sırada döndürür.
        };
    }

    private void OnSortColumnRequested(SortColumn column)
    {
        if (_sortColumn == column)
        {
            _sortDescending = !_sortDescending;
        }
        else
        {
            _sortColumn = column;
            _sortDescending = column is SortColumn.Size or SortColumn.Date;
        }

        RefreshListView();
    }

    private void OnRowCheckToggled(DownloadFileItem file, bool isChecked)
    {
        if (isChecked && _selectedPaths.Add(file.FullPath))
        {
            _visibleChecked++;
            _selectedBytes += file.SizeBytes;
        }
        else if (!isChecked && _selectedPaths.Remove(file.FullPath))
        {
            _visibleChecked--;
            _selectedBytes -= file.SizeBytes;
        }

        UpdateSelectionButtons();
    }

    private void OnRowDoubleClicked(DownloadFileItem file)
    {
        if (_downloadsService.RevealFileInExplorer(file.FullPath))
        {
            StatusMessageChanged?.Invoke(L.T($"Klasörde gösterildi: {file.FileName}", $"Revealed in folder: {file.FileName}"));
        }
        else
        {
            StatusMessageChanged?.Invoke(L.T($"Dosya bulunamadı: {file.FileName}", $"File not found: {file.FileName}"));
        }
    }

    private void SelectVisibleFiles()
    {
        _selectedPaths.UnionWith(_fileList.VisiblePaths);
        RefreshListView();
    }

    private void OpenDownloadsFolder()
    {
        if (_downloadsService.OpenDownloadsFolder())
        {
            StatusMessageChanged?.Invoke(L.T("İndirilenler klasörü açıldı.", "Opened Downloads folder."));
        }
        else
        {
            StatusMessageChanged?.Invoke(L.T("İndirilenler klasörü açılamadı.", "Could not open Downloads folder."));
        }
    }

    private void EnqueueDeletion(bool permanent = false)
    {
        var command = permanent ? _permanent : _recycle;
        if (!command.Enabled)
            return;

        var snapshot = _allFiles;
        var chosen = snapshot.Where(f => _selectedPaths.Contains(f.FullPath)).ToArray();
        if (chosen.Length == 0 || chosen.Length != _selectedPaths.Count)
            return;
        var retained = GetRetainedCopies(chosen);
        if (!DownloadFileDialog.ConfirmDeletion(this, _theme, chosen, permanent)
            || IsDisposed || !command.Enabled || snapshot != _allFiles
            || !_selectedPaths.SetEquals(chosen.Select(f => f.FullPath)))
            return;

        string title = permanent ? L.T("Kalıcı silme", "Permanent deletion")
            : L.T("Geri Dönüşüm Kutusu", "Recycle Bin");
        var queued = _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = "cleanup:downloads-files",
            DisplayName = $"{title} ({chosen.Length})",
            JobType = QueueJobType.DiskCleanup,
            ExecuteAsync = async (log, progress, ct) =>
            {
                try
                {
                    if (retained.Length > 0 && !await Task.Run(
                        () => retained.All(FileOperationPaths.Unchanged), ct).ConfigureAwait(false))
                        return new QueueJobOutcome(false, L.T(
                            "Korunacak kopya değişti veya erişilemiyor. Silme durduruldu.",
                            "A retained copy changed or is unavailable. Deletion stopped."));

                    return permanent
                        ? await _downloadsService.DeleteFilesPermanentlyAsync(chosen, log, progress, ct).ConfigureAwait(false)
                        : await _downloadsService.RecycleFilesAsync(chosen, log, progress, ct).ConfigureAwait(false);
                }
                finally
                {
                    RescanAfterOperationSafe();
                }
            }
        });
        if (queued.WasEnqueued)
        {
            _selectedPaths.Clear();
            RefreshListView();
        }
        StatusMessageChanged?.Invoke(queued.WasEnqueued
            ? L.T($"{title} işlemi kuyruğa eklendi ({chosen.Length} dosya).", $"{title} queued ({chosen.Length} files).")
            : L.T("İşlem eklenemedi. Kuyruğu kontrol edin.", "Could not add the operation. Check the queue."));
    }

    private void RescanAfterOperationSafe()
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(() =>
            {
                _rescanPending = true;
                ResumePendingScan();
            });
        }
        catch (InvalidOperationException)
        {
            // Pencere kapatılırken tanıtıcı kaldırılmış olabilir.
        }
    }

    private void RefreshListView()
    {
        var files = GetFilteredAndSortedFiles();
        if (_duplicates is { } result)
        {
            files = files.Where(f => result.ByPath.ContainsKey(f.FullPath))
                .GroupBy(f => result.ByPath[f.FullPath])
                .SelectMany(g => g.OrderByDescending(f => f.FullPath == g.Key.RetainedPath));
        }
        var rows = files.Select(file =>
        {
            Color typeColor = file.Category switch
            {
                DownloadFileCategory.Installer => _theme.BrassBright,
                DownloadFileCategory.Video => _theme.AmberAlert,
                DownloadFileCategory.Image => _theme.PhosphorSecondary,
                _ => _theme.PhosphorReadableMuted
            };
            return new DownloadListRow(file, _selectedPaths.Contains(file.FullPath), typeColor)
            {
                Group = _duplicates?.ByPath[file.FullPath]
            };
        }).ToList();

        _fileList.RelativeStart = _scope.IsActiveHighlight ? _downloadsDirectory.Length + 1 : 0;
        _fileList.SetRows(rows, _sortColumn, _sortDescending);
        _visibleCount = rows.Count;
        _visibleChecked = rows.Count(r => r.IsChecked);
        _selectedBytes = _selectedPaths.Count == 0 ? 0
            : _allFiles.Where(f => _selectedPaths.Contains(f.FullPath)).Sum(f => f.SizeBytes);
        _selectableCount = _duplicates == null ? _visibleCount : rows.Count(r => !r.Retained);
        _total.Text = MetricText(L.T("Toplam", "Total"), _allFiles.Count, _totalBytes);
        _visible.Text = MetricText(L.T("Görünen", "Shown"), _visibleCount, rows.Sum(r => r.File.SizeBytes));
        UpdateSelectionButtons();
    }

    private static string MetricText(string title, int count, long bytes) =>
        $"{title} · {count}\n{DiskCleanupService.FormatSize(bytes)}";

    private void UpdateSelectionButtons()
    {
        int count = _selectedPaths.Count;
        int hidden = count - _visibleChecked;
        _selected.Text = MetricText(L.T("Seçili", "Selected"), count, _selectedBytes);
        _duplicatesBtn.Enabled = !_preparing && !_isScanning && (_duplicates != null || (_hasScannedOnce && _scanError == null && _allFiles.Count > 0));
        _resetBtn.Enabled = !_preparing && (_duplicates != null || _category.SelectedIndex > 0
            || _largeBtn.IsActiveHighlight || _searchBox.TextLength > 0);
        _selectAllBtn.Enabled = !_preparing && _selectableCount > _visibleChecked;
        _clearSelBtn.Enabled = !_preparing && count > 0;
        _detailsBtn.Enabled = !_preparing && count == 1 && hidden == 0 && !_isScanning;
        bool canAct = count > 0 && hidden == 0 && !_isScanning && !_preparing && _scanError == null;
        _details.Enabled = _reveal.Enabled = canAct && count == 1;
        _move.Enabled = canAct;
        _rename.Enabled = canAct && count == 1;
        _organize.Enabled = canAct && !_scope.IsActiveHighlight;
        _recycle.Enabled = canAct;
        _permanent.Enabled = canAct && !_scope.IsActiveHighlight;

        _infoLabel.ForeColor = _scanError != null ? _theme.CrimsonBright : _theme.PhosphorSecondary;
        string? message = _scanError;
        if (_preparing)
            message = L.T("İşlem önizlemesi hazırlanıyor…", "Preparing the preview…");
        else if (_duplicateProgress != null)
            message = _duplicateProgress;
        else if (_isScanning)
            message = _scanSubfolders
                ? L.T("Ana klasör ve alt klasörler taranıyor…", "Scanning Downloads and subfolders…")
                : L.T("Ana klasör taranıyor…", "Scanning the main folder…");
        else if (_scanError == null && hidden > 0)
            message = L.T($"{hidden} seçili dosya filtre dışında. Tümünü görmek için filtreleri sıfırlayın.",
                $"{hidden} selected files are hidden. Reset filters to show them.");
        else if (_scanError == null && _detailsBtn.Enabled && _detailsBtn.IsActiveHighlight)
        {
            var file = _allFiles.First(f => _selectedPaths.Contains(f.FullPath));
            message = $"{DownloadsCleanerService.GetCategoryDisplayName(file.Category)} · {file.SizeBytes:N0} B · {file.LastModifiedLocal:g}\n{file.FullPath}";
        }
        else if (_scanError == null && _duplicates != null)
            message = DuplicateSummary();

        _infoLabel.Text = message ?? string.Empty;
        _infoLabel.Visible = message != null;
        _toolTip.SetToolTip(_infoLabel, _infoLabel.Text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _scanCancellation?.Cancel();
            _actions.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private enum SortColumn
    {
        Name,
        Category,
        Size,
        Date
    }

    private sealed record DownloadListRow(DownloadFileItem File, bool IsChecked, Color CategoryColor)
    {
        public DuplicateGroup? Group { get; init; }
        public bool Retained => Group?.RetainedPath == File.FullPath;
        public string DisplayName(int relativeStart)
        {
            string name = relativeStart > 0 && relativeStart < File.FullPath.Length
                ? File.FullPath[relativeStart..] : File.FileName;
            return Group == null ? name : $"#{Group.Number}  {name}";
        }
        public string CategoryText => DownloadsCleanerService.GetCategoryDisplayName(File.Category);
        public string SizeText => DiskCleanupService.FormatSize(File.SizeBytes);
        public string DateText => File.LastModifiedLocal.ToString(L.IsEnglish ? "yyyy-MM-dd HH:mm" : "dd.MM.yyyy HH:mm");
    }

    /// <summary>
    /// Sütun başlığından sıralanabilir, özel çizimli kaydırma çubuklu İndirilenler dosya listesi
    /// (g.Save/g.Restore ile sıfır GDI+ sızıntısı, Cogitator + Retro Classic 98 çift tema).
    /// </summary>
    private sealed class CogitatorDownloadsList : CogitatorRowList<DownloadListRow>
    {
        private SortColumn _sortColumn = SortColumn.Size;
        private bool _sortDescending = true;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int RelativeStart { get; set; }
        public DownloadListRow? RowAt(Point point)
        {
            int index = HitTestRow(point);
            return index >= 0 ? _rows[index] : null;
        }
        public IEnumerable<string> VisiblePaths => _rows.Where(r => !r.Retained).Select(r => r.File.FullPath);

        public event Action<DownloadFileItem, bool>? RowCheckToggled;
        public event Action<DownloadFileItem>? RowDoubleClicked;
        public event Action<SortColumn>? SortColumnRequested;

        public CogitatorDownloadsList(CogitatorTheme theme) : base(theme)
        {
        }

        public void SetRows(IReadOnlyList<DownloadListRow> rows, SortColumn sortColumn, bool sortDescending)
        {
            _sortColumn = sortColumn;
            _sortDescending = sortDescending;
            base.SetRows(rows);
        }

        private (int XCheck, int CheckW, int XName, int NameW, int XType, int TypeW, int XSize, int SizeW, int XDate, int DateW) ComputeColumns(int contentW)
        {
            int checkW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 8);
            int unit = _theme.SmallMonoFont.Height;
            int typeW = Math.Max(unit * 7, (int)(contentW * 0.15));
            int sizeW = Math.Max(unit * 6, (int)(contentW * 0.14));
            int dateW = Math.Max(unit * 9, (int)(contentW * 0.19));
            int xCheck = 6;
            int available = Math.Max(4, contentW - checkW - 22);
            if (available < typeW + sizeW + dateW + 7 * unit)
            {
                typeW = available / 4;
                sizeW = available / 5;
                dateW = available / 4;
            }
            int nameW = available - typeW - sizeW - dateW;

            int xName = xCheck + checkW;
            int xType = xName + nameW + 4;
            int xSize = xType + typeW + 4;
            int xDate = xSize + sizeW + 4;
            dateW = Math.Max(50, contentW - xDate - 2);
            return (xCheck, checkW, xName, nameW, xType, typeW, xSize, sizeW, xDate, dateW);
        }

        private SortColumn? HitTestHeaderSortColumn(Point p)
        {
            if (p.Y < 1 || p.Y > 1 + _headerHeight)
            {
                return null;
            }

            int contentW = NeedsScroll ? (Width - ScrollBarWidth - 2) : (Width - 2);
            var cols = ComputeColumns(contentW);

            if (p.X >= cols.XName && p.X < cols.XType)
            {
                return SortColumn.Name;
            }
            if (p.X >= cols.XType && p.X < cols.XSize)
            {
                return SortColumn.Category;
            }
            if (p.X >= cols.XSize && p.X < cols.XDate)
            {
                return SortColumn.Size;
            }
            if (p.X >= cols.XDate && p.X <= contentW)
            {
                return SortColumn.Date;
            }

            return null;
        }

        protected override bool TryClickHeader(Point location)
        {
            if (HitTestHeaderSortColumn(location) is not { } column)
            {
                return false;
            }
            SortColumnRequested?.Invoke(column);
            return true;
        }

        protected override string? GetHeaderToolTip(Point location) =>
            HitTestHeaderSortColumn(location).HasValue
                ? L.T("Sıralamak için sütun başlığına tıklayın", "Click a column header to sort")
                : null;

        private string FormatHeader(string baseTitle, SortColumn col)
        {
            if (_sortColumn != col)
            {
                return baseTitle;
            }
            return _sortDescending ? $"{baseTitle} ↓" : $"{baseTitle} ↑";
        }

        protected override void OnRowClick(int index, DownloadListRow row, int clicks)
        {
            if (row.Retained)
            {
                if (clicks >= 2)
                    RowDoubleClicked?.Invoke(row.File);
                return;
            }
            bool nextChecked = !row.IsChecked;
            _rows[index] = row with { IsChecked = nextChecked };
            Invalidate();
            RowCheckToggled?.Invoke(row.File, nextChecked);
            if (clicks >= 2)
            {
                // İkinci tıklama ilk seçimi geri alır.
                RowDoubleClicked?.Invoke(row.File);
            }
        }

        protected override string GetRowToolTip(DownloadListRow row) =>
            row.Retained ? row.File.FullPath + Environment.NewLine + L.T(
                "Bu kopya korunur. Klasörde göstermek için çift tıklayın.",
                "This copy is kept. Double-click to reveal it in its folder.") :
            L.T(
                $"{row.File.FullPath}\nTür: {row.CategoryText} • Boyut: {row.SizeText} • Tarih: {row.DateText}\nTıkla: Seç/Kaldır • Çift Tıkla: Klasörde Göster",
                $"{row.File.FullPath}\nType: {row.CategoryText} • Size: {row.SizeText} • Date: {row.DateText}\nClick: Toggle Select • Double-Click: Reveal in Folder");

        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            var cols = ComputeColumns(contentW);

            // Başlık şeridi
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            var hdrFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, L.T("Seç", "Sel"), _theme.SmallMonoFont, new Rectangle(cols.XCheck, 1, cols.CheckW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, FormatHeader(L.T("Dosya Adı", "File Name"), SortColumn.Name), _theme.SmallMonoFont, new Rectangle(cols.XName, 1, cols.NameW, _headerHeight), _sortColumn == SortColumn.Name ? _theme.PhosphorPrimary : _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, FormatHeader(L.T("Tür", "Type"), SortColumn.Category), _theme.SmallMonoFont, new Rectangle(cols.XType, 1, cols.TypeW, _headerHeight), _sortColumn == SortColumn.Category ? _theme.PhosphorPrimary : _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, FormatHeader(L.T("Boyut", "Size"), SortColumn.Size), _theme.SmallMonoFont, new Rectangle(cols.XSize, 1, cols.SizeW, _headerHeight), _sortColumn == SortColumn.Size ? _theme.PhosphorPrimary : _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, FormatHeader(L.T("Tarih", "Date"), SortColumn.Date), _theme.SmallMonoFont, new Rectangle(cols.XDate, 1, cols.DateW, _headerHeight), _sortColumn == SortColumn.Date ? _theme.PhosphorPrimary : _theme.BrassBright, hdrFlags);

            using (var sep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(sep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    L.T("Bu filtrede listelenecek dosya bulunamadı.", "No files match the current filter."),
                    _theme.SmallMonoFont,
                    new Rectangle(10, 1 + _headerHeight, Math.Max(10, bounds.Width - 20), Math.Max(20, bounds.Height - _headerHeight - 4)),
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                ClipRows(g, contentW);

                const TextFormatFlags cellFlags = RowTextFlags;

                for (int i = FirstVisibleRow; i <= LastVisibleRow; i++)
                {
                    var row = _rows[i];
                    int y = 1 + _headerHeight + (i * _rowHeight) - _scrollY;
                    var rowRect = new Rectangle(1, y, contentW, _rowHeight);

                    Color bgColor = row.IsChecked
                        ? _theme.ActiveRowFill
                        : (i == _hoveredIndex ? _theme.HoverRowFill : _theme.InputSurface);

                    using (var rowBg = new SolidBrush(bgColor))
                    {
                        g.FillRectangle(rowBg, rowRect);
                    }

                    TextRenderer.DrawText(
                        g,
                        row.Retained ? "[★]" : row.IsChecked ? "[✓]" : "[ ]",
                        _theme.SmallMonoFont,
                        new Rectangle(cols.XCheck, y, cols.CheckW, _rowHeight),
                        row.Retained ? _theme.BrassBright : row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.DisplayName(RelativeStart),
                        _theme.BodyFont,
                        new Rectangle(cols.XName, y, cols.NameW, _rowHeight),
                        row.IsChecked || i == _hoveredIndex ? _theme.PhosphorPrimary : _theme.PhosphorSecondary,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.CategoryText,
                        _theme.SmallMonoFont,
                        new Rectangle(cols.XType, y, cols.TypeW, _rowHeight),
                        row.CategoryColor,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.SizeText,
                        _theme.SmallMonoFont,
                        new Rectangle(cols.XSize, y, cols.SizeW, _rowHeight),
                        _theme.BrassBright,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        cols.DateW < _theme.SmallMonoFont.Height * 9
                            ? row.File.LastModifiedLocal.ToString(L.IsEnglish ? "yyyy-MM-dd" : "dd.MM.yyyy")
                            : row.DateText,
                        _theme.SmallMonoFont,
                        new Rectangle(cols.XDate, y, cols.DateW, _rowHeight),
                        _theme.PhosphorReadableMuted,
                        cellFlags);

                    using var div = new Pen(Color.FromArgb(65, _theme.PhosphorDim), 1f);
                    g.DrawLine(div, 1, y + _rowHeight - 1, contentW, y + _rowHeight - 1);
                }
            }
        }
    }
}
