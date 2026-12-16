using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

internal sealed class SystemInspectionPanel : UserControl
{
    internal enum Feature { Security, Processes, VerifyFile }
    private readonly CogitatorTheme _theme;
    private readonly SystemInspectionService _service = new();
    private readonly InspectionList _list;
    private readonly Label _status;
    private readonly string? _initialFilePath;
    private CancellationTokenSource? _scan;
    private bool _initialLoadStarted;

    public SystemInspectionPanel(CogitatorTheme theme, params Feature[] selectedFeatures)
        : this(theme, inline: false, selectedFeatures)
    {
    }

    internal SystemInspectionPanel(CogitatorTheme theme, bool inline, params Feature[] selectedFeatures)
    {
        _theme = theme; BackColor = theme.CrtScreenBack; Font = theme.BodyFont;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, inline
            ? Math.Max(34, theme.BodyFont.Height + 12)
            : Math.Max(54, theme.BodyFont.Height * 2 + 16)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(28, theme.BodyFont.Height + 10)));
        (Feature Feature, string Name, Func<CancellationToken, Task<IReadOnlyList<SystemInspectionItem>>> Run)[] actions =
        [
            (Feature.Security, L.T("Güvenlik", "Security"), _service.SecurityAsync),
            (Feature.Processes, L.T("İşlemler", "Processes"), _service.ProcessesAsync),
            (Feature.VerifyFile, L.T("Dosya Doğrula", "Verify File"), VerifyFileAsync)
        ];
        var visibleActions = selectedFeatures.Length == 0 ? actions : actions.Where(a => selectedFeatures.Contains(a.Feature)).ToArray();
        if (inline)
        {
            if (visibleActions.Length != 1)
                throw new ArgumentException("Satır içi inceleme paneli tek bir özellik almalıdır.", nameof(selectedFeatures));
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            var title = new Label
            {
                Text = L.T("Güvenlik Özeti", "Security Summary"), AutoSize = false, Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, Font = theme.BodyBoldFont, ForeColor = theme.BrassBright,
                BackColor = Color.Transparent, Margin = Padding.Empty
            };
            var refresh = new CogitatorButton(theme, L.T("Yenile", "Refresh"))
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Height = Math.Max(30, theme.BodyFont.Height + 10), Margin = new Padding(4, 1, 0, 1)
            };
            refresh.Click += async (_, _) => await RunAsync(visibleActions[0].Name, visibleActions[0].Run);
            header.Controls.Add(title, 0, 0);
            header.Controls.Add(refresh, 1, 0);
            root.Controls.Add(header, 0, 0);
            HandleCreated += async (_, _) =>
            {
                if (_initialLoadStarted || IsDisposed) return;
                _initialLoadStarted = true;
                await RunAsync(visibleActions[0].Name, visibleActions[0].Run);
            };
        }
        else
        {
            var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, BackColor = Color.Transparent };
            buttons.ColumnCount = Math.Min(4, Math.Max(1, visibleActions.Length));
            buttons.RowCount = Math.Max(1, (visibleActions.Length + buttons.ColumnCount - 1) / buttons.ColumnCount);
            for (int c = 0; c < buttons.ColumnCount; c++) buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / buttons.ColumnCount));
            for (int r = 0; r < buttons.RowCount; r++) buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / buttons.RowCount));
            for (int i = 0; i < visibleActions.Length; i++)
            {
                var action = visibleActions[i]; var button = new CogitatorButton(theme, action.Name) { Dock = DockStyle.Fill, Margin = new Padding(2) };
                button.Click += async (_, _) => await RunAsync(action.Name, action.Run);
                buttons.Controls.Add(button, i % buttons.ColumnCount, i / buttons.ColumnCount);
            }
            root.Controls.Add(buttons, 0, 0);
        }
        _list = new InspectionList(theme) { Dock = DockStyle.Fill };
        _status = new Label { Dock = DockStyle.Fill, ForeColor = theme.PhosphorReadableMuted, Text = L.T("Yalnızca okuma ve inceleme işlemleri.", "Read-only inspection tools."), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        if (inline)
            _status.Text = L.T("Güvenlik bilgileri salt okunur olarak yükleniyor…", "Loading read-only security information…");
        root.Controls.Add(_list, 0, 1); root.Controls.Add(_status, 0, 2); Controls.Add(root);
    }

    internal static void OpenFeature(Control owner, CogitatorTheme theme, Feature feature)
        => OpenFeatures(owner, theme, feature);

    internal static void OpenFeatures(Control owner, CogitatorTheme theme, params Feature[] features)
    {
        Size available = GetAvailableSize(owner);
        var form = new Form
        {
            Text = L.T("Sistem İncelemesi", "System Review"), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable, BackColor = theme.CrtScreenBack, ForeColor = theme.PhosphorPrimary,
            Font = theme.BodyFont, MinimizeBox = false, MinimumSize = new Size(Math.Min(520, available.Width), Math.Min(360, available.Height)),
            Size = new Size(Math.Min(920, available.Width), Math.Min(620, available.Height))
        };
        form.Controls.Add(new SystemInspectionPanel(theme, features) { Dock = DockStyle.Fill });
        form.Show(owner.FindForm());
    }

    internal static void OpenFile(Control owner, CogitatorTheme theme, string path)
    {
        Size available = GetAvailableSize(owner);
        var form = new Form
        {
            Text = L.T("Dosya Doğrulama", "File Verification"), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable, BackColor = theme.CrtScreenBack, ForeColor = theme.PhosphorPrimary,
            Font = theme.BodyFont, MinimizeBox = false, MinimumSize = new Size(Math.Min(520, available.Width), Math.Min(360, available.Height)),
            Size = new Size(Math.Min(920, available.Width), Math.Min(620, available.Height))
        };
        form.Controls.Add(new SystemInspectionPanel(theme, path) { Dock = DockStyle.Fill });
        form.Show(owner.FindForm());
    }

    private static Size GetAvailableSize(Control owner)
    {
        Rectangle area = Screen.FromControl(owner).WorkingArea;
        return new Size(Math.Max(1, area.Width - 40), Math.Max(1, area.Height - 60));
    }

    private SystemInspectionPanel(CogitatorTheme theme, string initialFilePath) : this(theme, Feature.VerifyFile)
        => _initialFilePath = initialFilePath;

    private async Task RunAsync(string name, Func<CancellationToken, Task<IReadOnlyList<SystemInspectionItem>>> action)
    {
        if (_scan is not null) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        _scan = cts;
        _status.Text = L.T($"{name} okunuyor...", $"Reading {name}...");
        try { var rows = await action(cts.Token); if (!IsDisposed) { _list.SetRows(rows); _status.Text = L.T($"{rows.Count} kayıt.", $"{rows.Count} records."); } }
        catch (OperationCanceledException) { if (!IsDisposed) _status.Text = L.T("İşlem iptal edildi veya zaman aşımına uğradı.", "Operation cancelled or timed out."); }
        catch (Exception ex) { if (!IsDisposed) _status.Text = L.T($"Okunamadı: {ex.Message}", $"Could not read: {ex.Message}"); }
        finally { if (ReferenceEquals(_scan, cts)) _scan = null; }
    }

    private async Task<IReadOnlyList<SystemInspectionItem>> VerifyFileAsync(CancellationToken ct)
    {
        string path = _initialFilePath ?? string.Empty;
        if (path.Length == 0)
        {
            using var picker = new OpenFileDialog { CheckFileExists = true, Multiselect = false, Title = L.T("Dosya Seç", "Select file") };
            if (picker.ShowDialog(this) != DialogResult.OK) return [];
            path = picker.FileName;
        }
        string? expected = AskExpectedHash();
        if (expected is null) return [];
        return await _service.VerifyFileAsync(path, expected, ct);
    }

    private string? AskExpectedHash()
    {
        using var dialog = new Form
        {
            Text = L.T("Dosya Doğrulama", "File verification"), FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, MaximizeBox = false, MinimizeBox = false,
            BackColor = _theme.CrtScreenBack, ForeColor = _theme.PhosphorPrimary, Font = _theme.BodyFont,
            Padding = new Padding(12),
            ClientSize = new Size(Math.Max(400, Font.Height * 30), Math.Max(150, Font.Height * 9))
        };
        var prompt = new Label { Text = L.T("Karşılaştırılacak SHA-256 (boş bırakılabilir):", "Expected SHA-256 (optional):"), ForeColor = _theme.BrassBright, AutoSize = false, Dock = DockStyle.Top, Height = Font.Height * 2, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        var input = new TextBox { Dock = DockStyle.Top, BackColor = _theme.InputSurface, ForeColor = _theme.PhosphorPrimary, BorderStyle = BorderStyle.FixedSingle, MaxLength = 128 };
        var ok = new CogitatorButton(_theme, L.T("Doğrula", "Verify")) { Dock = DockStyle.Right, Width = Font.Height * 8, Margin = Padding.Empty };
        var cancel = new CogitatorButton(_theme, L.T("Vazgeç", "Cancel")) { Dock = DockStyle.Right, Width = Font.Height * 8, Margin = new Padding(8, 0, 0, 0) };
        ok.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => dialog.DialogResult = DialogResult.Cancel;
        var buttons = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = Math.Max(36, Font.Height * 2 + 8), ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        buttons.Controls.Add(ok, 1, 0);
        buttons.Controls.Add(cancel, 2, 0);
        dialog.Controls.Add(buttons); dialog.Controls.Add(input); dialog.Controls.Add(prompt);
        return dialog.ShowDialog(this) == DialogResult.OK ? input.Text : null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var scan = _scan;
            _scan = null;
            try { scan?.Cancel(); } catch (ObjectDisposedException) { }
        }
        base.Dispose(disposing);
    }

    private sealed class InspectionList(CogitatorTheme theme) : CogitatorRowList<SystemInspectionItem>(theme)
    {
        protected override string GetRowToolTip(SystemInspectionItem row) => row.Detail;
        protected override void OnRowClick(int index, SystemInspectionItem row, int clicks) { }
        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            var cols = Compute2Columns(contentW);
            DrawCellText(g, L.T("Bileşen", "Item"), new Rectangle(cols.X0, 1, cols.W0, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Durum", "Detail"), new Rectangle(cols.X1, 1, cols.W1, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            using (var sep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(sep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            ClipRows(g, contentW);
            for (int i = FirstVisibleRow; i <= LastVisibleRow; i++)
            {
                if (i < 0 || i >= _rows.Count) continue;
                int y = 1 + _headerHeight + i * _rowHeight - _scrollY;
                var row = _rows[i];
                DrawCellText(g, row.Name, new Rectangle(cols.X0, y, cols.W0, _rowHeight), _theme.PhosphorPrimary, _theme.BodyFont);
                DrawCellText(g, row.Detail, new Rectangle(cols.X1, y, cols.W1, _rowHeight), _theme.PhosphorSecondary, _theme.SmallMonoFont);
                using var pen = new Pen(_theme.BrassDark); g.DrawLine(pen, 2, y + _rowHeight - 1, contentW, y + _rowHeight - 1);
            }
        }
    }
}
