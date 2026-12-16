using System.Net;
using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sol Birleşik Panel — Bölüm 4: Aktif ağ bağdaştırıcısına netsh ile tek tıkla DNS profili atar.
/// </summary>
public sealed class DnsPanel : UserControl, IBusyModule
{
    private const string NetworkResetJobKey = "repair:network-reset";

    private readonly CogitatorTheme _theme;
    private readonly IDnsService _dnsService;
    private readonly IMaintenanceService? _maintenanceService;
    private readonly ITaskQueueService? _taskQueue;

    private readonly CogitatorSelectBox _adapterSelect;
    private readonly CogitatorButton _benchmarkButton;
    private readonly CogitatorButton _resetNetworkButton;
    private readonly CogitatorButton _refreshButton;
    private readonly TableLayoutPanel _buttonsGrid;
    private readonly TableLayoutPanel _connectionRow;
    private readonly List<(DnsPreset Preset, CogitatorButton Button)> _presetButtons = [];
    private readonly HashSet<string> _knownDhcpAdapters = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _partiallyAppliedAdapters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Label _statusLabel;
    private readonly Label _dnsSummaryLabel;
    private readonly HoverToolTip _toolTip;

    private CancellationTokenSource? _benchmarkCts;
    private bool _hasBenchmarkStatus;
    private bool _isBusy;
    private bool _isApplyingPreset;
    private bool _initialLoaded;

    public event Action<string>? StatusMessageChanged;
    public bool IsBusy => _isApplyingPreset;
    public string BusyWarningMessage => L.T("DNS profili uygulanıyor.", "A DNS profile is being applied.");

    private bool HasPendingNetworkReset => _taskQueue?.GetSnapshot().Any(job =>
        job.DedupeKey == NetworkResetJobKey && job.Status is QueueJobStatus.Queued or QueueJobStatus.Running) == true;

    private NetworkAdapterInfo? SelectedAdapter =>
        (_adapterSelect.SelectedItem as DnsConnection)?.Adapter;

    private sealed record DnsConnection(NetworkAdapterInfo Adapter, int Number)
    {
        public override string ToString() => L.T($"Bağlantı {Number}", $"Connection {Number}");
    }

    public DnsPanel(
        CogitatorTheme theme,
        IDnsService dnsService,
        IMaintenanceService? maintenanceService = null,
        ITaskQueueService? taskQueue = null)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _dnsService = dnsService;
        _maintenanceService = maintenanceService;
        _taskQueue = taskQueue;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Bölüm başlığı + Yenile
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Hız Testi + Ağ Sıfırla
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Bağdaştırıcı seçici
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // 2x2 Hazır DNS butonları
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // DNS sağlayıcısı ve adresleri
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // İşlem durumu

        // Satır 0: Bölüm başlığı + Yenile
        var headerRow = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        headerRow.Controls.Add(new Label
        {
            Text = L.T("DNS Seçenekleri", "DNS Options"),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        }, 0, 0);

        _refreshButton = new CogitatorButton(_theme, "↻")
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(28, 0),
            Margin = Padding.Empty
        };
        _refreshButton.Click += async (_, _) => await LoadAdaptersAsync(preserveSelection: true);
        _toolTip.SetToolTip(_refreshButton, L.T("Ağ bağdaştırıcılarını ve DNS profillerini yenile", "Refresh network adapters and DNS presets"));
        headerRow.Controls.Add(_refreshButton, 1, 0);

        // Satır 1: Hız Testi + Ağ Sıfırla (50/50 ferah düğmeler)
        int actionH = Math.Max(24, _theme.BodyFont.Height + 9);
        var actionsRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = actionH,
            MinimumSize = new Size(0, actionH),
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        actionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        actionsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        actionsRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _benchmarkButton = new CogitatorButton(_theme, L.T("Hız Testi", "DNS Speed"))
        {
            Dock = DockStyle.Fill,
            Height = actionH,
            BorderColorOverride = _theme.BrassBright,
            Margin = new Padding(0, 0, 3, 0)
        };
        _benchmarkButton.Click += async (_, _) => await RunDnsBenchmarkAsync();
        actionsRow.Controls.Add(_benchmarkButton, 0, 0);

        _resetNetworkButton = new CogitatorButton(_theme, L.T("Ağ Sıfırla", "Reset Net"))
        {
            Dock = DockStyle.Fill,
            Height = actionH,
            BorderColorOverride = _theme.AmberAlert,
            HoverFillOverride = _theme.AmberAlert,
            HoverTextOverride = _theme.ButtonHoverText,
            ForeColor = _theme.AmberAlert,
            Enabled = _maintenanceService is not null && _taskQueue is not null,
            Margin = new Padding(3, 0, 0, 0)
        };
        _resetNetworkButton.Click += (_, _) => RequestNetworkReset();
        _toolTip.SetToolTip(_resetNetworkButton, L.T(
            "Winsock, TCP/IP yığınını ve DNS önbelleğini sıfırlar (onay gerektirir)",
            "Resets Winsock, TCP/IP stack, and DNS cache (confirmation required)"));
        actionsRow.Controls.Add(_resetNetworkButton, 1, 0);

        // Satır 1: Ağ bağdaştırıcısı seçici
        _connectionRow = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5),
            Visible = false
        };
        _connectionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _connectionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _connectionRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _connectionRow.Controls.Add(new Label
        {
            Text = L.T("DNS bağlantısı", "DNS connection"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyFont,
            ForeColor = _theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 6, 0)
        }, 0, 0);

        _adapterSelect = new CogitatorSelectBox(_theme)
        {
            Dock = DockStyle.Fill,
            AccessibleName = L.T("DNS bağlantısı", "DNS connection"),
            Margin = Padding.Empty
        };
        _adapterSelect.SelectedIndexChanged += (_, _) =>
        {
            ResetBenchmark();
            UpdateSelectedAdapterView();
        };
        _connectionRow.Controls.Add(_adapterSelect, 1, 0);

        // Satır 2: Hazır DNS butonları (Data\dns.json üzerinden dinamik)
        _buttonsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 1, 0, 4)
        };
        _buttonsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        RenderPresetButtons(DnsPreset.DefaultPresets);

        _dnsSummaryLabel = new Label
        {
            Text = "--",
            AutoSize = false,
            Height = _theme.SmallMonoFont.Height + 3,
            Dock = DockStyle.Fill,
            ForeColor = _theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            Font = _theme.SmallMonoFont,
            Margin = new Padding(0, 1, 0, 0)
        };
        _dnsSummaryLabel.Click += (_, _) => CopyPrimaryDnsToClipboard();

        _statusLabel = new Label
        {
            AutoSize = false,
            Height = _theme.SmallMonoFont.Height + 3,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            Font = _theme.SmallMonoFont,
            AutoEllipsis = true,
            Visible = false,
            Margin = new Padding(0, 1, 0, 0)
        };
        _statusLabel.TextChanged += (_, _) => _statusLabel.Visible = _statusLabel.Text.Length > 0;

        root.Controls.Add(headerRow, 0, 0);
        root.Controls.Add(actionsRow, 0, 1);
        root.Controls.Add(_connectionRow, 0, 2);
        root.Controls.Add(_buttonsGrid, 0, 3);
        root.Controls.Add(_dnsSummaryLabel, 0, 4);
        root.Controls.Add(_statusLabel, 0, 5);
        Controls.Add(root);

        _connectionRow.VisibleChanged += (_, _) => UpdateMinimumHeight();
        _statusLabel.VisibleChanged += (_, _) => UpdateMinimumHeight();
        UpdateMinimumHeight();

        HandleCreated += async (_, _) =>
        {
            if (_initialLoaded)
            {
                return;
            }
            _initialLoaded = true;
            await LoadAdaptersAsync(preserveSelection: false);
        };
    }

    private async Task LoadAdaptersAsync(bool preserveSelection)
    {
        if (_isBusy || IsDisposed || HasPendingNetworkReset)
        {
            return;
        }

        string? previousName = preserveSelection ? SelectedAdapter?.Name : null;

        ResetBenchmark();
        SetBusyState(true);
        _statusLabel.ForeColor = _theme.PhosphorReadableMuted;
        _statusLabel.Text = L.T("DNS bilgileri okunuyor...", "Reading DNS information...");

        try
        {
            var presetsTask = _dnsService.LoadPresetsAsync();
            var adaptersTask = _dnsService.GetActiveAdaptersAsync();
            await Task.WhenAll(presetsTask, adaptersTask);

            if (IsDisposed)
            {
                return;
            }

            RenderPresetButtons(await presetsTask);
            var adapters = await adaptersTask;

            SyncRefreshedAdapters(adapters, previousName);
            _statusLabel.Text = string.Empty;
        }
        catch (Exception)
        {
            if (!IsDisposed)
            {
                _statusLabel.ForeColor = _theme.CrimsonBright;
                if (SelectedAdapter is null)
                {
                    UpdateSelectedAdapterView();
                }
                _statusLabel.Text = L.T("DNS bilgileri okunamadı.", "Could not read DNS information.");
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusyState(false);
            }
        }
    }

    private async Task ApplyPresetAsync(DnsPreset preset)
    {
        if (_isBusy || IsDisposed || HasPendingNetworkReset || SelectedAdapter is not { } adapter)
        {
            return;
        }

        _isApplyingPreset = true;
        ResetBenchmark();
        SetBusyState(true);
        _statusLabel.ForeColor = _theme.AmberAlert;
        string displayPreset = preset.IsDhcp ? L.T(preset.DisplayName, "Automatic (DHCP)") : preset.DisplayName;
        _statusLabel.Text = L.T($"{displayPreset} uygulanıyor...", $"Applying {displayPreset}...");

        try
        {
            var result = await _dnsService.ApplyDnsPresetAsync(adapter, preset);
            if (IsDisposed)
            {
                return;
            }

            if (result.SettingsApplied)
            {
                _partiallyAppliedAdapters.Remove(adapter.Name);
                if (preset.IsDhcp)
                {
                    _knownDhcpAdapters.Add(adapter.Name);
                }
                else
                {
                    _knownDhcpAdapters.Remove(adapter.Name);
                }
            }
            else if (result.AnySettingApplied || result.FailedSetting?.Result.IsCancelled == true)
            {
                _knownDhcpAdapters.Remove(adapter.Name);
                _partiallyAppliedAdapters.Add(adapter.Name);
            }

            string? refreshWarning = null;
            if (result.Settings.Count > 0)
            {
                HighlightMatchingPreset(adapter);
                try
                {
                    if (result.AnySettingApplied)
                    {
                        await Task.Delay(150);
                    }

                    var refreshed = await _dnsService.GetActiveAdaptersAsync();
                    if (IsDisposed)
                    {
                        return;
                    }

                    if (!SyncRefreshedAdapters(refreshed, adapter.Name))
                    {
                        refreshWarning = L.T("Bağdaştırıcı artık etkin değil.", "The adapter is no longer active.");
                    }
                }
                catch (Exception)
                {
                    if (IsDisposed)
                    {
                        return;
                    }

                    UpdateSelectedAdapterView();
                    refreshWarning = L.T("DNS bilgileri yenilenemedi.", "Could not refresh DNS information.");
                }
            }

            if (!IsDisposed)
            {
                ShowApplyResult(result, displayPreset, refreshWarning);
            }
        }
        catch (Exception)
        {
            if (!IsDisposed)
            {
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T("DNS atanamadı (beklenmeyen hata).", "DNS update failed (unexpected error).");
                StatusMessageChanged?.Invoke(_statusLabel.Text);
            }
        }
        finally
        {
            _isApplyingPreset = false;
            if (!IsDisposed)
            {
                SetBusyState(false);
            }
        }
    }

    private void ShowApplyResult(DnsApplyResult result, string presetName, string? refreshWarning)
    {
        string summary;
        var details = new List<string>();
        Color color;
        if (result.FailedSetting is { } failed)
        {
            string failure = failed.Result.IsCancelled
                ? L.T($"{failed.Name} iptal edildi.", $"{failed.Name} was cancelled.")
                : L.T($"{failed.Name} başarısız (kod {failed.Result.ExitCode}).", $"{failed.Name} failed (code {failed.Result.ExitCode}).");
            summary = result.AnySettingApplied
                ? L.T($"DNS kısmen uygulandı. {failure}", $"DNS partially applied. {failure}")
                : failure;
            color = result.AnySettingApplied ? _theme.AmberAlert : _theme.CrimsonBright;
            if (result.AnySettingApplied)
            {
                string completed = string.Join(", ", result.Settings.Where(step => step.Result.IsSuccess).Select(step => step.Name));
                details.Add(L.T($"Tamamlanan adımlar: {completed}.", $"Completed steps: {completed}."));
            }

        }
        else if (result.SettingsApplied)
        {
            summary = L.T($"Uygulandı: {presetName}", $"Applied: {presetName}");
            color = _theme.PhosphorPrimary;
        }
        else
        {
            summary = result.ValidationError ?? L.T("DNS atanamadı.", "DNS update failed.");
            color = _theme.CrimsonBright;
        }

        if (result.CacheFlush is { IsSuccess: false } flush)
        {
            string warning = flush.IsCancelled
                ? L.T("DNS önbelleği temizleme işlemi iptal edildi.", "Flushing the DNS cache was cancelled.")
                : L.T($"DNS önbelleği temizlenemedi (kod {flush.ExitCode}).", $"Could not flush the DNS cache (code {flush.ExitCode}).");
            if (result.SettingsApplied)
            {
                summary = $"{summary}. {warning}";
                color = _theme.AmberAlert;
            }
            else
            {
                details.Add(warning);
            }
        }

        if (refreshWarning is not null)
        {
            details.Add(refreshWarning);
            if (result.SettingsApplied)
            {
                color = _theme.AmberAlert;
            }
        }

        _statusLabel.ForeColor = color;
        _statusLabel.Text = summary;
        _toolTip.SetToolTip(_statusLabel, string.Join(Environment.NewLine, details.Prepend(summary)));
        StatusMessageChanged?.Invoke(string.Join(" ", details.Prepend(summary)));
    }

    private bool SyncRefreshedAdapters(IReadOnlyList<NetworkAdapterInfo> adapters, string? targetName)
    {
        int idx = adapters.ToList().FindIndex(a => string.Equals(a.Name, targetName, StringComparison.OrdinalIgnoreCase));
        int finalIdx = idx >= 0 ? idx : (adapters.Count > 0 ? 0 : -1);
        _adapterSelect.SetItems(adapters.Select((adapter, index) => new DnsConnection(adapter, index + 1)), finalIdx);
        _connectionRow.Visible = adapters.Count > 1;
        UpdateSelectedAdapterView();
        return idx >= 0;
    }

    private void UpdateSelectedAdapterView()
    {
        var adapter = SelectedAdapter;
        HighlightMatchingPreset(adapter);
        string? primary = adapter?.CurrentIpv4Dns.FirstOrDefault();
        bool available = !string.IsNullOrWhiteSpace(primary);
        _dnsSummaryLabel.Text = available ? primary : "--";
        _dnsSummaryLabel.Cursor = available ? Cursors.Hand : Cursors.Default;
        _toolTip.SetToolTip(_dnsSummaryLabel, available
            ? L.T("Birincil DNS adresini kopyalamak için tıklayın.", "Click to copy the primary DNS address.")
            : string.Empty);
    }

    private void ResetBenchmark()
    {
        _benchmarkCts?.Cancel();
        _toolTip.SetToolTip(_statusLabel, string.Empty);
        if (!_hasBenchmarkStatus)
        {
            return;
        }

        _hasBenchmarkStatus = false;
        ApplyBenchmarkLabelsToButtons([], null);
        _statusLabel.Text = string.Empty;
        StatusMessageChanged?.Invoke(L.T("DNS hız testi sonuçları temizlendi.", "DNS benchmark results cleared."));
    }

    private static string FormatPresetNames(IEnumerable<DnsPreset> presets) =>
        string.Join(", ", presets.Select(p => p.IsDhcp ? L.T(p.DisplayName, "Automatic (DHCP)") : p.DisplayName));

    private async Task RunDnsBenchmarkAsync()
    {
        if (_isBusy || IsDisposed || HasPendingNetworkReset || _presetButtons.Count == 0)
        {
            return;
        }

        var adapter = SelectedAdapter;
        var presets = _presetButtons.Select(x => x.Preset).ToList();

        ResetBenchmark();
        using var benchmark = new CancellationTokenSource();
        _benchmarkCts = benchmark;
        CancellationToken ct = benchmark.Token;

        SetBusyState(true);
        _hasBenchmarkStatus = true;
        _benchmarkButton.ButtonText = "...";
        _statusLabel.ForeColor = _theme.AmberAlert;
        _statusLabel.Text = L.T("DNS hız testi çalışıyor (UDP:53 / ICMP)...", "Running DNS speed test (UDP:53 / ICMP)...");
        string names = FormatPresetNames(presets);
        _taskQueue?.PublishLog(L.T(
            $"[DNS Testi] Gecikme ölçümü başladı (3 örnek, UDP:53 + ICMP yedeği) — {names}",
            $"[DNS Test] Latency benchmark started (3 samples, UDP:53 + ICMP fallback) — {names}"));

        try
        {
            var results = await _dnsService.BenchmarkPresetsAsync(adapter, presets, ct);
            ct.ThrowIfCancellationRequested();
            if (IsDisposed)
            {
                return;
            }

            // Öneride erişilebilen statik DNS profillerine öncelik ver.
            var fastestPublic = results
                .Where(r => r.Reachable && presets.Any(p => !p.IsDhcp && string.Equals(p.Id, r.PresetId, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(r => r.AverageMs)
                .ThenBy(r => r.MinMs)
                .FirstOrDefault();

            var fastestAny = fastestPublic ?? results
                .Where(r => r.Reachable)
                .OrderBy(r => r.AverageMs)
                .ThenBy(r => r.MinMs)
                .FirstOrDefault();

            ApplyBenchmarkLabelsToButtons(results, fastestAny?.PresetId);

            // Detaylı tabloyu Canlı Log Ekranı'na yaz
            foreach (var r in results)
            {
                bool isFastest = string.Equals(r.PresetId, fastestAny?.PresetId, StringComparison.OrdinalIgnoreCase);
                string star = isFastest ? " ★" : string.Empty;
                string line = r.Reachable
                    ? L.T(
                        $"    {r.DisplayName,-16} → Ort. {r.AverageMs,3} ms | En iyi {r.MinMs,3} ms ({r.SuccessfulSamples}/{r.TotalSamples}, {r.Method}){star}",
                        $"    {r.DisplayName,-16} → Avg. {r.AverageMs,3} ms | Min. {r.MinMs,3} ms ({r.SuccessfulSamples}/{r.TotalSamples}, {r.Method}){star}")
                    : L.T(
                        $"    {r.DisplayName,-16} → Erişilemedi",
                        $"    {r.DisplayName,-16} → Unreachable");
                _taskQueue?.PublishLog(line);
            }

            if (fastestAny is not null)
            {
                _statusLabel.ForeColor = _theme.PhosphorPrimary;
                _statusLabel.Text = L.T(
                    $"★ En hızlı: {fastestAny.DisplayName} ({fastestAny.AverageMs} ms)",
                    $"★ Fastest: {fastestAny.DisplayName} ({fastestAny.AverageMs} ms)");

                _taskQueue?.PublishLog(L.T(
                    $"[DNS Testi] Önerilen en hızlı DNS: {fastestAny.DisplayName} ({fastestAny.AverageMs} ms) — uygulamak için düğmesine tıklayın.",
                    $"[DNS Test] Recommended fastest DNS: {fastestAny.DisplayName} ({fastestAny.AverageMs} ms) — click its button to apply."));
                StatusMessageChanged?.Invoke(L.T(
                    $"DNS testi tamamlandı — en hızlı: {fastestAny.DisplayName} ({fastestAny.AverageMs} ms).",
                    $"DNS speed test finished — fastest: {fastestAny.DisplayName} ({fastestAny.AverageMs} ms)."));
            }
            else
            {
                _statusLabel.ForeColor = _theme.AmberAlert;
                _statusLabel.Text = L.T("DNS sunucularına erişilemedi (internet bağlantısını kontrol edin).", "Could not reach DNS servers (check internet connection).");
                StatusMessageChanged?.Invoke(_statusLabel.Text);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Panel kapandı veya ölçümün ait olduğu bağlantı değişti.
        }
        catch (Exception)
        {
            if (!IsDisposed && !ct.IsCancellationRequested)
            {
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T("DNS hız testi başarısız.", "DNS speed test failed.");
                _taskQueue?.PublishLog(_statusLabel.Text);
            }
        }
        finally
        {
            _benchmarkCts = null;
            if (!IsDisposed)
            {
                _benchmarkButton.ButtonText = L.T("Hız Testi", "DNS Speed");
                SetBusyState(false);
            }
        }
    }

    private void ApplyBenchmarkLabelsToButtons(IReadOnlyList<DnsBenchmarkResult> results, string? fastestPresetId)
    {
        foreach (var (preset, btn) in _presetButtons)
        {
            var bench = results.FirstOrDefault(r => string.Equals(r.PresetId, preset.Id, StringComparison.OrdinalIgnoreCase));
            if (bench is null)
            {
                btn.ButtonText = FormatDefaultPresetLabel(preset);
                btn.BorderColorOverride = null;
                _toolTip.SetToolTip(btn, BuildPresetTooltip(preset, null));
                continue;
            }

            bool isFastest = bench.Reachable
                && string.Equals(preset.Id, fastestPresetId, StringComparison.OrdinalIgnoreCase);

            string shortName = preset.IsDhcp
                ? "DHCP"
                : preset.DisplayName;

            if (bench.Reachable)
            {
                btn.ButtonText = isFastest
                    ? $"{shortName} ★\n{bench.AverageMs} ms"
                    : $"{shortName}\n{bench.AverageMs} ms";
                btn.BorderColorOverride = isFastest ? _theme.BrassBright : null;
            }
            else
            {
                btn.ButtonText = preset.IsDhcp
                    ? FormatDefaultPresetLabel(preset)
                    : $"{shortName}\n-- ms";
                btn.BorderColorOverride = null;
            }

            _toolTip.SetToolTip(btn, BuildPresetTooltip(preset, bench));
        }
    }

    private static string FormatDefaultPresetLabel(DnsPreset preset)
    {
        return preset.IsDhcp
            ? L.T(string.IsNullOrWhiteSpace(preset.ShortLabel) ? preset.DisplayName : preset.ShortLabel, "Auto\nDHCP")
            : (string.IsNullOrWhiteSpace(preset.ShortLabel) ? preset.DisplayName : preset.ShortLabel);
    }

    private static string BuildPresetTooltip(DnsPreset preset, DnsBenchmarkResult? bench)
    {
        string header = preset.IsDhcp
            ? L.T("Otomatik (DHCP)", "Automatic (DHCP)")
            : $"{preset.DisplayName} ({preset.PrimaryIpv4}" + (string.IsNullOrWhiteSpace(preset.SecondaryIpv4) ? ")" : $" / {preset.SecondaryIpv4})");

        if (bench is null)
        {
            return L.T($"{header}\nUygulamak için tıklayın", $"{header}\nClick to apply");
        }

        if (!bench.Reachable)
        {
            return L.T($"{header}\nSon test: Erişilemedi\nUygulamak için tıklayın", $"{header}\nLast test: Unreachable\nClick to apply");
        }

        return L.T(
            $"{header}\nOrtalama: {bench.AverageMs} ms • En İyi: {bench.MinMs} ms ({bench.SuccessfulSamples}/{bench.TotalSamples}, {bench.Method})\nUygulamak için tıklayın",
            $"{header}\nAvg: {bench.AverageMs} ms • Min: {bench.MinMs} ms ({bench.SuccessfulSamples}/{bench.TotalSamples}, {bench.Method})\nClick to apply");
    }

    private void CopyPrimaryDnsToClipboard()
    {
        string? primary = SelectedAdapter?.CurrentIpv4Dns.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(primary))
        {
            return;
        }

        try
        {
            Clipboard.SetText(primary);
            StatusMessageChanged?.Invoke(L.T("Birincil DNS adresi kopyalandı.", "Primary DNS address copied."));
        }
        catch
        {
            StatusMessageChanged?.Invoke(L.T("Birincil DNS adresi kopyalanamadı.", "Could not copy the primary DNS address."));
        }
    }

    private void HighlightMatchingPreset(NetworkAdapterInfo? adapter)
    {
        if (adapter is null || _partiallyAppliedAdapters.Contains(adapter.Name))
        {
            foreach (var (_, btn) in _presetButtons)
            {
                btn.IsActiveHighlight = false;
            }
            return;
        }

        string? primary = adapter.CurrentIpv4Dns.FirstOrDefault();
        bool forceDhcpHighlight = _knownDhcpAdapters.Contains(adapter.Name);

        DnsPreset? matchedStatic = FindMatchingStaticPreset(adapter);

        bool highlightDhcp = matchedStatic is null
            && (forceDhcpHighlight || string.IsNullOrWhiteSpace(primary) || IsPrivateLanAddress(primary));

        foreach (var (preset, button) in _presetButtons)
        {
            if (preset.IsDhcp)
            {
                button.IsActiveHighlight = highlightDhcp;
            }
            else
            {
                button.IsActiveHighlight = matchedStatic is not null
                    && string.Equals(preset.Id, matchedStatic.Id, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private DnsPreset? FindMatchingStaticPreset(NetworkAdapterInfo adapter)
    {
        if (_knownDhcpAdapters.Contains(adapter.Name) || _partiallyAppliedAdapters.Contains(adapter.Name))
        {
            return null;
        }

        return _presetButtons.Select(x => x.Preset).FirstOrDefault(p => !p.IsDhcp
            && MatchesDnsServers(adapter.CurrentIpv4Dns, p.PrimaryIpv4, p.SecondaryIpv4)
            && (!adapter.SupportsIpv6 || string.IsNullOrWhiteSpace(p.PrimaryIpv6)
                || MatchesDnsServers(adapter.CurrentIpv6Dns, p.PrimaryIpv6, p.SecondaryIpv6)));
    }

    private static bool MatchesDnsServers(IReadOnlyList<string> addresses, string? primary, string? secondary)
    {
        return addresses.Count == (string.IsNullOrWhiteSpace(secondary) ? 1 : 2)
            && SameAddress(addresses[0], primary)
            && (addresses.Count == 1 || SameAddress(addresses[1], secondary));

        static bool SameAddress(string actual, string? expected) =>
            IPAddress.TryParse(actual, out var actualAddress)
            && IPAddress.TryParse(expected, out var expectedAddress)
            && actualAddress.Equals(expectedAddress);
    }

    private static bool IsPrivateLanAddress(string ipString)
    {
        if (!IPAddress.TryParse(ipString, out var ip))
        {
            return false;
        }

        byte[] bytes = ip.GetAddressBytes();
        if (bytes.Length != 4)
        {
            return false;
        }

        return bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }

    private void RenderPresetButtons(IReadOnlyList<DnsPreset> presets)
    {
        _buttonsGrid.SuspendLayout();
        UiTextHelpers.DisposeChildren(_buttonsGrid);
        _buttonsGrid.ColumnStyles.Clear();
        _buttonsGrid.RowStyles.Clear();
        _presetButtons.Clear();

        int count = Math.Max(1, presets.Count);
        int cols = count == 1 ? 1 : 2;
        int rows = (int)Math.Ceiling(count / (double)cols);
        int btnHeight = Math.Max(40, (_theme.BodyBoldFont.Height * 2) + 12);

        _buttonsGrid.ColumnCount = cols;
        _buttonsGrid.RowCount = rows;
        for (int c = 0; c < cols; c++)
        {
            _buttonsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
        }
        for (int r = 0; r < rows; r++)
        {
            _buttonsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, btnHeight + (r == rows - 1 ? 0 : 4)));
        }

        for (int i = 0; i < presets.Count; i++)
        {
            var preset = presets[i];
            int col = i % cols;
            int row = i / cols;

            var btn = new CogitatorButton(_theme, FormatDefaultPresetLabel(preset))
            {
                Dock = DockStyle.Fill,
                Height = btnHeight,
                MinimumSize = new Size(0, btnHeight),
                Margin = new Padding(col == 0 ? 0 : 3, 0, col == cols - 1 ? 0 : 3, row == rows - 1 ? 0 : 4)
            };
            btn.Click += async (_, _) => await ApplyPresetAsync(preset);
            _toolTip.SetToolTip(btn, BuildPresetTooltip(preset, null));

            _presetButtons.Add((preset, btn));
            _buttonsGrid.Controls.Add(btn, col, row);
        }

        int gridHeight = (rows * btnHeight) + (Math.Max(0, rows - 1) * 4);
        _buttonsGrid.MinimumSize = new Size(0, gridHeight);

        string names = FormatPresetNames(presets);
        _toolTip.SetToolTip(_benchmarkButton, L.T(
            $"DNS gecikmesini ölçer ve en hızlı profili önerir (UDP:53 / ICMP).\n{names}",
            $"Measures DNS latency and recommends the fastest preset (UDP:53 / ICMP).\n{names}"));

        _buttonsGrid.ResumeLayout();
        UpdateMinimumHeight();
    }

    private void UpdateMinimumHeight()
    {
        int headerH = Math.Max(26, _theme.BodyFont.Height + 10);
        int actionH = Math.Max(24, _theme.BodyFont.Height + 9);
        int connH = (_connectionRow?.Visible ?? true) ? Math.Max(28, _theme.BodyFont.Height + 14) : 0;
        int gridH = Math.Max(44, _buttonsGrid.MinimumSize.Height);
        int summaryH = Math.Max(18, _theme.SmallMonoFont.Height + 4);
        int statusH = (_statusLabel?.Visible ?? false) ? Math.Max(18, _theme.SmallMonoFont.Height + 4) : 0;

        int minTotal = headerH + actionH + connH + gridH + summaryH + statusH + 20;
        if (MinimumSize.Height != minTotal)
        {
            MinimumSize = new Size(0, minTotal);
        }
    }

    private void RequestNetworkReset()
    {
        if (_isBusy || IsDisposed || HasPendingNetworkReset || _maintenanceService is null || _taskQueue is null)
        {
            return;
        }

        var answer = MessageBox.Show(
            this,
            L.T(
                "Windows ağ yığını resmi araçlarla sıfırlanacak:\n" +
                "• netsh winsock reset\n" +
                "• netsh int ip reset\n" +
                "• ipconfig /flushdns\n\n" +
                "İşlem sonrasında ayarların tam uygulanması için bilgisayarı yeniden başlatmanız önerilir.\n\n" +
                "Devam etmek istiyor musunuz?",
                "The Windows network stack will be reset using official tools:\n" +
                "• netsh winsock reset\n" +
                "• netsh int ip reset\n" +
                "• ipconfig /flushdns\n\n" +
                "A restart is recommended afterward so all changes take full effect.\n\n" +
                "Do you want to continue?"),
            L.T("Ağ Sıfırlama Onayı", "Confirm Network Reset"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (answer != DialogResult.Yes || IsDisposed || _isBusy)
        {
            return;
        }

        var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = NetworkResetJobKey,
            DisplayName = L.T("Ağ Yığını Sıfırlama (Winsock + TCP/IP)", "Network Stack Reset (Winsock + TCP/IP)"),
            JobType = QueueJobType.SystemRepair,
            ExecuteAsync = (_, _, ct) => _maintenanceService.ResetNetworkStackAsync(cancellationToken: ct),
            OnStatusChanged = (status, detail, reboot) => UpdateNetworkResetStatusSafe(status, detail, reboot)
        });

        if (enqueueResult.WasEnqueued)
        {
            SetBusyState(_isBusy);
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T("Ağ sıfırlama işlem kuyruğuna eklendi.", "Network reset added to the queue.");
            StatusMessageChanged?.Invoke(L.T("Ağ sıfırlama görevi merkezi sıraya eklendi.", "Network reset task queued."));
        }
        else if (enqueueResult.Status == QueueEnqueueStatus.DuplicateRejected)
        {
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T("Ağ sıfırlama görevi zaten kuyrukta.", "Network reset is already queued.");
            StatusMessageChanged?.Invoke(L.T("Ağ sıfırlama görevi zaten kuyrukta bekliyor.", "Network reset task is already waiting in the queue."));
        }
    }

    private void UpdateNetworkResetStatusSafe(QueueJobStatus status, string detail, bool rebootRequired)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateNetworkResetStatusSafe(status, detail, rebootRequired));
            }
            catch
            {
                // Form kapanıyorsa sessizce geçilir.
            }
            return;
        }

        SetBusyState(_isBusy);
        switch (status)
        {
            case QueueJobStatus.Queued:
                _statusLabel.ForeColor = _theme.AmberAlert;
                _statusLabel.Text = L.T("Ağ sıfırlama sırada bekliyor...", "Network reset waiting in queue...");
                break;
            case QueueJobStatus.Running:
                ResetBenchmark();
                _statusLabel.ForeColor = _theme.PhosphorPrimary;
                _statusLabel.Text = L.T("Ağ yığını sıfırlanıyor...", "Resetting network stack...");
                break;
            case QueueJobStatus.Completed:
                _statusLabel.ForeColor = rebootRequired ? _theme.AmberAlert : _theme.PhosphorPrimary;
                _statusLabel.Text = rebootRequired
                    ? L.T("Ağ sıfırlandı (yeniden başlatma önerilir).", "Network reset complete (restart recommended).")
                    : L.T("Ağ yığını sıfırlandı.", "Network stack reset complete.");
                StatusMessageChanged?.Invoke(_statusLabel.Text);
                break;
            case QueueJobStatus.Failed:
                _statusLabel.ForeColor = rebootRequired ? _theme.AmberAlert : _theme.CrimsonBright;
                string failure = string.IsNullOrWhiteSpace(detail) ? L.T("Ağ sıfırlama başarısız.", "Network reset failed.") : detail;
                if (rebootRequired)
                {
                    failure += L.T(" Yeniden başlatma gerekli.", " Restart required.");
                }
                _statusLabel.Text = failure;
                _toolTip.SetToolTip(_statusLabel, failure);
                StatusMessageChanged?.Invoke(failure);
                break;
            case QueueJobStatus.Cancelled:
                _statusLabel.ForeColor = _theme.PhosphorReadableMuted;
                _statusLabel.Text = L.T("Ağ sıfırlama iptal edildi.", "Network reset cancelled.");
                break;
        }
    }

    private void SetBusyState(bool busy)
    {
        _isBusy = busy;
        bool enabled = !busy && !HasPendingNetworkReset;
        _adapterSelect.Enabled = enabled;
        _benchmarkButton.Enabled = enabled && _presetButtons.Count > 0;
        _refreshButton.Enabled = enabled;
        _resetNetworkButton.Enabled = enabled && _maintenanceService is not null && _taskQueue is not null;

        bool hasAdapter = SelectedAdapter is not null;
        foreach (var (_, btn) in _presetButtons)
        {
            btn.Enabled = enabled && hasAdapter;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _benchmarkCts?.Cancel();
            _benchmarkCts = null;
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
