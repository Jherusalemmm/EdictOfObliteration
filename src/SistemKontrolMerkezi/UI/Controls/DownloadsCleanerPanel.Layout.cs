using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

public sealed partial class DownloadsCleanerPanel
{
    private readonly CogitatorButton _scanButton;
    private readonly CogitatorButton _scope;
    private readonly CogitatorButton _selectAllBtn;
    private readonly CogitatorButton _clearSelBtn;
    private readonly CogitatorButton _detailsBtn;
    private readonly CogitatorButton _largeBtn;
    private readonly CogitatorButton _resetBtn;
    private readonly CogitatorSelectBox _category;
    private readonly TextBox _searchBox;
    private readonly Label _infoLabel;
    private readonly Label _total;
    private readonly Label _visible;
    private readonly Label _selected;
    private readonly ContextMenuStrip _actions;
    private readonly ToolStripMenuItem _permanent;
    private readonly CogitatorDownloadsList _fileList;

    public DownloadsCleanerPanel(
        CogitatorTheme theme,
        IDownloadsCleanerService downloadsService,
        ITaskQueueService taskQueue)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _downloadsService = downloadsService;
        _taskQueue = taskQueue;
        DoubleBuffered = true;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;

        int bar = Math.Max(28, Font.Height + 13);
        int gap = Math.Max(4, Font.Height / 3);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6,
            BackColor = BackColor, Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, bar + gap));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, bar + gap));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 2 * theme.SmallMonoFont.Height + 10 + gap));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, bar));

        _scanButton = Button(L.T("Tara", "Scan"));
        _scanButton.BorderColorOverride = theme.BrassBright;
        _scanButton.Click += async (_, _) =>
        {
            if (_scanCancellation != null)
                _scanCancellation.Cancel();
            else
                await ScanDownloadsAsync();
        };
        _scope = Button(L.T("Alt klasörler", "Subfolders"), L.T(
            "Alt klasörleri taramaya dahil et veya çıkar. Bu görünümde kalıcı silme kapalıdır.",
            "Include or exclude subfolders. Permanent deletion is disabled in the recursive view."));
        _scope.Click += async (_, _) => await ScanDownloadsAsync(!_scope.IsActiveHighlight);
        var folder = Button(L.T("Klasörü aç", "Open folder"), L.T("İndirilenler klasörünü aç", "Open Downloads"));
        folder.Click += (_, _) => OpenDownloadsFolder();

        var frame = new CogitatorCrtPanel(theme, enableVignette: false, borderColor: theme.PhosphorSecondary)
        {
            BackColor = theme.InputSurface, Padding = new Padding(6, Math.Max(1, (bar - Font.Height) / 2), 6, 1)
        };
        _searchBox = new TextBox
        {
            Dock = DockStyle.Fill, BackColor = theme.InputSurface, ForeColor = theme.PhosphorPrimary,
            Font = Font, BorderStyle = BorderStyle.None,
            PlaceholderText = L.T("Ad veya uzantı ara", "Find name or extension"),
            AccessibleName = L.T("Dosya ara", "Search files")
        };
        frame.SizeChanged += (_, _) =>
        {
            int vPad = Math.Max(1, (frame.ClientSize.Height - _searchBox.PreferredHeight) / 2);
            frame.Padding = new Padding(6, vPad, 6, 1);
        };
        _searchBox.TextChanged += (_, _) => RefreshListView();
        frame.Controls.Add(_searchBox);
        var searchLabel = new Label
        {
            Text = L.T("Ara", "Find"), TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = theme.BrassBright, Font = theme.BodyBoldFont
        };
        root.Controls.Add(Strip(3, _scanButton, _scope, searchLabel, frame, folder), 0, 0);

        _category = new CogitatorSelectBox(theme) { AccessibleName = L.T("Dosya türü", "File type") };
        _toolTip.SetToolTip(_category, L.T(
            "Dosya türüne göre filtrele. Sayı ve boyut taramanın tamamını kapsar.",
            "Filter by file type. Counts and sizes cover the entire scan."));
        UpdateCategories();
        _category.SelectedIndexChanged += (_, _) => RefreshListView();
        _largeBtn = Button(L.T("Büyük", "Large"), L.T("En az 100 MB", "At least 100 MB"));
        _largeBtn.Click += (_, _) => ToggleFilter(_largeBtn);
        _duplicatesBtn = Button(L.T("Yinelenen", "Duplicates"), L.T(
            "Taranan tüm dosyaları SHA-256 ile karşılaştır. Önceki seçime dönmek için tekrar tıkla.",
            "Compare all scanned files using SHA-256. Click again to restore the previous selection."));
        _duplicatesBtn.Click += async (_, _) => await ToggleDuplicatesAsync();
        _resetBtn = Button(L.T("Sıfırla", "Reset"), L.T("Aramayı ve filtreleri temizle", "Clear search and filters"));
        _resetBtn.Click += (_, _) =>
        {
            ExitDuplicates();
            _largeBtn.IsActiveHighlight = false;
            _category.SetItems(CategoryLabels(), 0);
            if (_searchBox.TextLength == 0)
                RefreshListView();
            else
                _searchBox.Clear();
        };
        root.Controls.Add(Strip(0, _category, _largeBtn, _duplicatesBtn, _resetBtn), 0, 1);

        _total = Metric(theme.PhosphorSecondary);
        _visible = Metric(theme.PhosphorPrimary);
        _selected = Metric(theme.BrassBright);
        root.Controls.Add(Strip(-1, _total, _visible, _selected), 0, 2);
        _fileList = new CogitatorDownloadsList(theme)
        {
            Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, gap)
        };
        _fileList.RowCheckToggled += OnRowCheckToggled;
        _fileList.RowDoubleClicked += OnRowDoubleClicked;
        _fileList.SortColumnRequested += OnSortColumnRequested;
        root.Controls.Add(_fileList, 0, 3);

        _infoLabel = new Label
        {
            AutoSize = false, Height = theme.SmallMonoFont.Height * 2 + 6, Dock = DockStyle.Fill,
            Font = theme.SmallMonoFont, UseMnemonic = false, AutoEllipsis = true,
            ForeColor = theme.PhosphorSecondary, Margin = new Padding(2, 0, 2, gap), Visible = false
        };
        root.Controls.Add(_infoLabel, 0, 4);
        _selectAllBtn = Button(L.T("Tümünü seç", "Select all"), L.T("Görünen dosyaları seç", "Select visible files"));
        _selectAllBtn.Click += (_, _) => SelectVisibleFiles();
        _clearSelBtn = Button(L.T("Seçimi kaldır", "Deselect all"));
        _clearSelBtn.Click += (_, _) => { _selectedPaths.Clear(); RefreshListView(); };
        _detailsBtn = Button(L.T("Ayrıntılar", "Details"));
        _detailsBtn.Click += (_, _) =>
        {
            _detailsBtn.IsActiveHighlight = !_detailsBtn.IsActiveHighlight;
            UpdateSelectionButtons();
        };

        var actions = Button(L.T("İşlemler ▾", "Actions ▾"));
        actions.BorderColorOverride = theme.BrassBright;
        _actions = new ContextMenuStrip
        {
            ShowImageMargin = false, Font = Font, Renderer = new CogitatorMenuRenderer(theme),
            BackColor = theme.InputSurface, ForeColor = theme.PhosphorPrimary
        };
        ConfigureActions();
        _actions.Items.Add(new ToolStripSeparator());
        _permanent = new ToolStripMenuItem(L.T("Kalıcı olarak sil…", "Delete permanently…"));
        _permanent.Click += (_, _) => EnqueueDeletion(permanent: true);
        _actions.Items.Add(_permanent);
        actions.Click += (_, _) => _actions.Show(actions, new Point(actions.Width, 0), ToolStripDropDownDirection.AboveLeft);
        var bottom = Strip(-1, _selectAllBtn, _clearSelBtn, _detailsBtn, actions);
        bottom.Margin = Padding.Empty;
        root.Controls.Add(bottom, 0, 5);
        Controls.Add(root);
        RefreshListView();

        CogitatorButton Button(string text, string? hint = null)
        {
            var button = new CogitatorButton(theme, text) { AccessibleName = text };
            if (hint != null)
                _toolTip.SetToolTip(button, hint);
            return button;
        }

        Label Metric(Color color) => new()
        {
            TextAlign = ContentAlignment.MiddleCenter, Font = theme.SmallMonoFont,
            BackColor = theme.CrtPanelBack, ForeColor = color, UseMnemonic = false, AutoEllipsis = true
        };

        TableLayoutPanel Strip(int flexible, params Control[] items)
        {
            var strip = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, RowCount = 1, ColumnCount = items.Length,
                Margin = new Padding(0, 0, 0, gap)
            };
            strip.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                item.Dock = DockStyle.Fill;
                item.Margin = new Padding(i == 0 ? 0 : gap, 0, 0, 0);
                if (flexible >= 0 && i != flexible && (item is CogitatorButton || item is Label))
                {
                    item.AutoSize = true;
                    item.MinimumSize = new Size(0, bar);
                }
                strip.ColumnStyles.Add(flexible < 0 || i == flexible
                    ? new ColumnStyle(SizeType.Percent, 1)
                    : new ColumnStyle(SizeType.AutoSize));
                strip.Controls.Add(item, i, 0);
            }
            return strip;
        }
    }
}
