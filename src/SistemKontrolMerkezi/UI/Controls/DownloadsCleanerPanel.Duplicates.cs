using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

public sealed partial class DownloadsCleanerPanel
{
    private readonly CogitatorButton _duplicatesBtn;
    private DuplicateResult? _duplicates;
    private string? _duplicateProgress;
    private HashSet<string>? _regularSelection;

    private async Task ToggleDuplicatesAsync()
    {
        if (_isScanning || IsDisposed)
            return;
        if (_duplicates != null)
        {
            ExitDuplicates();
            RefreshListView();
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        _duplicateProgress = L.T("Aynı boyuttaki dosyalar aranıyor…", "Finding files of equal size…");
        _scanButton.ButtonText = L.T("İptal", "Stop");
        _scope.Enabled = false;
        UpdateSelectionButtons();
        var progress = new Progress<DuplicateProgress>(p =>
        {
            if (IsDisposed || _scanCancellation != cancellation || cancellation.IsCancellationRequested)
                return;
            _duplicateProgress = $"SHA-256   {p.Percent}%   ·   {p.Completed}/{p.Candidates} " + L.T("dosya", "files");
            _infoLabel.Text = _duplicateProgress;
        });

        try
        {
            var result = await DownloadDuplicateService.FindAsync(_downloadsDirectory, _allFiles, progress, cancellation.Token);
            if (IsDisposed || cancellation.IsCancellationRequested)
                return;

            _duplicates = result;
            _duplicatesBtn.IsActiveHighlight = true;
            _regularSelection = new HashSet<string>(_selectedPaths, StringComparer.Ordinal);
            _selectedPaths.Clear();
            _detailsBtn.IsActiveHighlight = false;
            _selectAllBtn.ButtonText = L.T("Fazlaları seç", "Select copies");
            _toolTip.SetToolTip(_selectAllBtn, L.T("Görünen her grupta en eski dosyayı koru ve diğerlerini seç.",
                "Keep the oldest file in each visible group and select the others."));
            RefreshListView();
            _taskQueue.PublishLog(L.T("[İndirilenler] ", "[Downloads] ") + DuplicateSummary());
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Önceki dosya listesi ve seçim değişmeden kalır.
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                string error = L.T($"Kopyalar karşılaştırılamadı. {ex.Message}", $"Could not compare files. {ex.Message}");
                StatusMessageChanged?.Invoke(error);
                _taskQueue.PublishLog(error);
            }
        }
        finally
        {
            _scanCancellation = null;
            _duplicateProgress = null;
            if (!IsDisposed)
            {
                _scope.Enabled = true;
                _scanButton.ButtonText = L.T("Tara", "Scan");
                UpdateSelectionButtons();
                if (cancellation.IsCancellationRequested)
                    StatusMessageChanged?.Invoke(L.T("Karşılaştırma iptal edildi.", "Comparison cancelled."));
                ResumePendingScan();
            }
        }
    }

    private void ExitDuplicates()
    {
        if (_duplicates == null)
            return;
        _duplicates = null;
        _duplicatesBtn.IsActiveHighlight = false;
        _selectedPaths.Clear();
        if (_regularSelection != null)
            _selectedPaths.UnionWith(_regularSelection);
        _regularSelection = null;
        _selectAllBtn.ButtonText = L.T("Tümünü seç", "Select all");
        _toolTip.SetToolTip(_selectAllBtn, L.T("Görünen dosyaları seç", "Select visible files"));
    }

    private DownloadFileItem[] GetRetainedCopies(IEnumerable<DownloadFileItem> chosen)
    {
        if (_duplicates is not { } result)
            return [];

        var paths = chosen.Select(file => result.ByPath[file.FullPath].RetainedPath)
            .ToHashSet(StringComparer.Ordinal);
        return _allFiles.Where(file => paths.Contains(file.FullPath)).ToArray();
    }

    private string DuplicateSummary()
    {
        if (_duplicates is not { } result)
            return string.Empty;
        string size = DiskCleanupService.FormatSize(result.PotentialBytes);
        string summary = result.GroupCount == 0
            ? L.T("Yinelenen dosya bulunamadı.", "No duplicates found.")
            : L.T($"Toplam {result.GroupCount} grup · Tahmini kazanç {size}",
                $"{result.GroupCount} groups in total · Potential savings {size}");
        if (result.Skipped > 0)
            summary += L.T($" · {result.Skipped} atlandı", $" · {result.Skipped} skipped");
        if (result.GroupCount > 0)
            summary += L.T("\nHer grupta son değiştirilme tarihi en eski dosya korunur.",
                "\nThe oldest modified file in each group is kept.");
        return summary;
    }
}
