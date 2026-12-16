using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Yeni sürüm bulunduğunda sürüm notlarını, dosya boyutunu ve SHA-256 doğrulamalı
/// canlı indirme ilerlemesini gösteren 4 temaya uyumlu güncelleme penceresi.
/// </summary>
internal sealed class ApplicationUpdateDialog : Form
{
    private readonly ApplicationRelease _release;
    private readonly ApplicationUpdateService _service;
    private readonly CancellationToken _token;
    private readonly ProgressBar _progressBar;
    private readonly Label _stageLabel;
    private readonly CogitatorButton _downloadButton;
    private readonly CogitatorButton _closeButton;
    private CancellationTokenSource? _downloadCts;
    private bool _downloading;
    private bool _inDownloadProgressStage;

    public ApplicationUpdateDialog(
        IWin32Window owner,
        CogitatorTheme theme,
        ApplicationRelease release,
        ApplicationUpdateService service,
        CancellationToken token)
    {
        _release = release;
        _service = service;
        _token = token;

        AutoScaleMode = AutoScaleMode.None;
        Text = L.T("Uygulama Güncellemesi", "Application Update");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;
        if (theme.AppIcon is not null) Icon = theme.AppIcon;

        Rectangle area = owner is Control ownerCtrl
            ? Screen.FromControl(ownerCtrl).WorkingArea
            : (Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768));
        int unit = Math.Max(14, theme.BodyFont.Height);
        int w = Math.Min(area.Width - 40, Math.Max(560, unit * 38));
        int h = Math.Min(area.Height - 40, Math.Max(420, unit * 27));
        ClientSize = new Size(w, h);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(16, 14, 16, 14),
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(26, unit + 12)));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        double sizeMb = release.Size / (1024d * 1024d);
        string currentVer = ApplicationUpdateService.CurrentVersion.ToString(3);
        string newVer = release.Version.ToString(3);

        var header = new Label
        {
            Text = L.T(
                $"Yeni sürüm hazır: v{currentVer} → v{newVer}  ({sizeMb:0.0} MB  |  HTTPS + SHA-256)",
                $"New release available: v{currentVer} → v{newVer}  ({sizeMb:0.0} MB  |  HTTPS + SHA-256)"),
            AutoSize = true,
            MaximumSize = new Size(ClientSize.Width - 36, 0),
            Font = theme.BodyBoldFont,
            ForeColor = theme.AmberAlert,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 10)
        };

        var notesFrame = new CogitatorCrtPanel(theme, enableVignette: false, borderColor: theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            BackColor = theme.InputSurface,
            Padding = new Padding(8),
            Margin = new Padding(0, 0, 0, 10)
        };
        var notesBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = theme.InputSurface,
            ForeColor = theme.PhosphorPrimary,
            Font = theme.SmallMonoFont,
            Text = string.IsNullOrWhiteSpace(release.ReleaseNotes)
                ? L.T("Bu sürüm için sürüm notu girilmemiş.", "No release notes provided for this version.")
                : release.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", Environment.NewLine)
        };
        notesFrame.Controls.Add(notesBox);

        _stageLabel = new Label
        {
            Text = L.T("İndirme ayrı geçici dosyada tamamlanır; boyut ve SHA-256 doğrulandıktan sonra seçtiğiniz konuma kaydedilir.",
                "Download completes in a temporary file and moves to your chosen path only after size and SHA-256 verification."),
            AutoSize = true,
            MaximumSize = new Size(ClientSize.Width - 36, 0),
            Font = theme.SmallMonoFont,
            ForeColor = theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 6)
        };

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Style = ProgressBarStyle.Continuous,
            Margin = new Padding(0, 0, 0, 10)
        };

        int btnHeight = Math.Max(30, unit + 12);
        var btnRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = btnHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 6, 0, 0)
        };
        btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        btnRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _closeButton = new CogitatorButton(theme, L.T("Kapat", "Close"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = btnHeight,
            MinimumSize = new Size(96, btnHeight),
            Margin = new Padding(0, 0, 8, 0)
        };
        _closeButton.Click += (_, _) =>
        {
            if (_downloading)
            {
                _closeButton.Enabled = false;
                try { _downloadCts?.Cancel(); } catch (ObjectDisposedException) { }
            }
            else
            {
                Close();
            }
        };

        _downloadButton = new CogitatorButton(theme, L.T("İndir ve Doğrula", "Download & Verify"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = btnHeight,
            MinimumSize = new Size(148, btnHeight),
            IsActiveHighlight = true,
            IsPrimaryAction = true,
            Margin = Padding.Empty
        };
        _downloadButton.Click += async (_, _) => await StartDownloadAsync();

        btnRow.Controls.Add(_closeButton, 1, 0);
        btnRow.Controls.Add(_downloadButton, 2, 0);

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(notesFrame, 0, 1);
        root.Controls.Add(_stageLabel, 0, 2);
        root.Controls.Add(_progressBar, 0, 3);
        root.Controls.Add(btnRow, 0, 4);
        Controls.Add(root);
    }

    private async Task StartDownloadAsync()
    {
        if (_downloading) return;

        using var save = new SaveFileDialog
        {
            Filter = L.T("Uygulama (*.exe)|*.exe", "Application (*.exe)|*.exe"),
            FileName = $"EdictOfObliteration-{_release.Version.ToString(3)}.exe",
            OverwritePrompt = true
        };
        if (save.ShowDialog(this) != DialogResult.OK) return;

        _downloading = true;
        _inDownloadProgressStage = false;
        _downloadButton.Enabled = false;
        _closeButton.ButtonText = L.T("İptal", "Cancel");
        _closeButton.Enabled = true;
        _progressBar.Value = 0;

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_token);
        _downloadCts = linkedCts;

        var progress = new Progress<double>(ratio =>
        {
            if (!IsDisposed && _downloading && _inDownloadProgressStage)
            {
                int pct = Math.Clamp((int)Math.Round(ratio * 100), 0, 100);
                _progressBar.Value = pct;
                _stageLabel.Text = L.T($"İndiriliyor… %{pct}", $"Downloading… {pct}%");
            }
        });

        try
        {
            await _service.DownloadAsync(_release, save.FileName, linkedCts.Token, progress, stage =>
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(() =>
                        {
                            if (!IsDisposed && _downloading)
                            {
                                _inDownloadProgressStage = stage.Contains("indiriliyor", StringComparison.OrdinalIgnoreCase)
                                    || stage.Contains("Downloading", StringComparison.OrdinalIgnoreCase);
                                _stageLabel.Text = stage;
                            }
                        });
                    }
                    catch
                    {
                    }
                }
            });

            if (!IsDisposed && !linkedCts.IsCancellationRequested)
            {
                _inDownloadProgressStage = false;
                _progressBar.Value = 100;
                _stageLabel.Text = L.T("İndirme ve SHA-256 doğrulaması tamamlandı.", "Download and SHA-256 verification completed.");
                _downloading = false;
                MessageBox.Show(this,
                    L.T("İndirme doğrulandı. Devam eden işlemler tamamlandıktan sonra uygulamayı kapatıp yeni EXE'yi açabilirsiniz.",
                        "Download verified. After ongoing tasks finish, close this application and open the new EXE."),
                    L.T("Uygulama Güncellemesi", "Application Update"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) _stageLabel.Text = L.T("İndirme iptal edildi veya zaman aşımına uğradı.", "Download cancelled or timed out.");
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _stageLabel.Text = L.T($"Hata: {ex.Message}", $"Error: {ex.Message}");
                MessageBox.Show(this, ex.Message, L.T("Güncelleme İndirme Hatası", "Update Download Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _downloading = false;
            _inDownloadProgressStage = false;
            _downloadCts = null;
            if (!IsDisposed)
            {
                _downloadButton.Enabled = true;
                _closeButton.ButtonText = L.T("Kapat", "Close");
                _closeButton.Enabled = true;
            }
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_downloading && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && !_downloading)
        {
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
