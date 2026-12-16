using System.Drawing.Drawing2D;
using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// 4 sütunlu kategori panosunda gösterilen tek bir uygulama kartının görsel verisini taşır.
/// </summary>
public sealed class CogitatorAppCardItem
{
    public WingetAppItem App { get; }
    public bool IsValid { get; }
    public bool IsChecked { get; set; }
    public string SubtitleText { get; set; }
    public Color SubtitleColor { get; set; }
    public string TooltipText { get; }

    public CogitatorAppCardItem(
        WingetAppItem app,
        bool isValid,
        bool isChecked,
        string subtitleText,
        Color subtitleColor,
        string tooltipText)
    {
        App = app;
        IsValid = isValid;
        IsChecked = isChecked;
        SubtitleText = subtitleText;
        SubtitleColor = subtitleColor;
        TooltipText = tooltipText;
    }
}

/// <summary>
/// Şemaya birebir uygun 4 sütunlu kategori panosu (Tarayıcılar | Araçlar | Oyun Başlatıcıları | Uygulamalar):
/// Her sütun kendi başlığı altında temaya uyumlu monokrom logolu kompakt uygulama kartlarını dikey listeler.
/// Çift tamponlu, önbellekli CRT vignette/scanline ve özel koyu kaydırma çubukludur.
/// </summary>
public sealed class CogitatorAppCardGrid : UserControl
{
    private static readonly string[] PreferredCategoryOrder =
    [
        "Tarayıcılar",
        "Araçlar",
        "Oyun Başlatıcıları",
        "Uygulamalar"
    ];

    private sealed class CategoryColumn(string title)
    {
        public string Title { get; } = title;
        public List<CogitatorAppCardItem> Items { get; } = [];
    }

    private readonly CogitatorTheme _theme;
    private readonly CogitatorAppIconRenderer _iconRenderer;
    private readonly HoverToolTip _toolTip;

    private readonly List<CogitatorAppCardItem> _allItems = [];
    private readonly List<CategoryColumn> _columns = [];


    private readonly int _headerHeight;
    private readonly int _cardHeight;
    private readonly int _iconSize;
    private const int CardGapY = 5;
    private const int ColPadX = 6;
    private const int TopPadY = 6;
    private const int ScrollBarWidth = 14;

    private int _scrollY;
    private CogitatorAppCardItem? _hoveredItem;
    private CogitatorAppCardItem? _focusedItem;
    private CogitatorAppCardItem? _lastTooltipItem;

    private bool _isDraggingThumb;
    private int _thumbDragStartY;
    private int _thumbDragStartScrollY;
    private bool _isScrollHovered;

    public event Action<WingetAppItem, bool>? CardCheckToggled;

    public IReadOnlyList<CogitatorAppCardItem> Items => _allItems;

    public int VisibleCheckedCount => _allItems.Count(i => i.IsChecked);

    public CogitatorAppCardGrid(CogitatorTheme theme)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _iconRenderer = new CogitatorAppIconRenderer(theme);

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable,
            true);

        DoubleBuffered = true;
        TabStop = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        _headerHeight = Math.Max(28, _theme.BodyBoldFont.Height + 12);
        _iconSize = Math.Clamp(_theme.BodyFont.Height + 15, 28, 36);
        _cardHeight = Math.Max(48, Math.Max(_iconSize + 14, _theme.BodyBoldFont.Height + _theme.SmallMonoFont.Height + 16));

        RebuildColumns();
    }

    public void ReloadIcons()
    {
        _iconRenderer.ClearCache();
        Invalidate();
    }

    public void SetItems(IReadOnlyList<CogitatorAppCardItem> items)
    {
        _toolTip.ClearHover();
        _allItems.Clear();
        _allItems.AddRange(items);
        _hoveredItem = null;
        _lastTooltipItem = null;

        RebuildColumns();

        if (_focusedItem is not null && !_allItems.Contains(_focusedItem))
        {
            _focusedItem = null;
        }

        ClampScroll();
        Invalidate();
    }

    public void UpdateCardSubtitle(string appId, string subtitleText, Color subtitleColor)
    {
        var item = _allItems.FirstOrDefault(i => string.Equals(i.App.Id, appId, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            return;
        }

        item.SubtitleText = subtitleText;
        item.SubtitleColor = subtitleColor;
        Invalidate();
    }

    public void SetAllVisibleChecked(bool isChecked)
    {
        foreach (var item in _allItems)
        {
            item.IsChecked = isChecked && item.IsValid;
        }
        Invalidate();
    }

    private void RebuildColumns()
    {
        _columns.Clear();

        var columnMap = new Dictionary<string, CategoryColumn>(StringComparer.CurrentCultureIgnoreCase);
        foreach (string title in PreferredCategoryOrder)
        {
            var col = new CategoryColumn(title);
            _columns.Add(col);
            columnMap[title] = col;
        }

        foreach (var item in _allItems
            .OrderBy(item => item.App.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.App.Id, StringComparer.OrdinalIgnoreCase))
        {
            string cat = string.IsNullOrWhiteSpace(item.App.Category) ? "Uygulamalar" : item.App.Category.Trim();
            if (!columnMap.TryGetValue(cat, out var col))
            {
                col = new CategoryColumn(cat);
                _columns.Add(col);
                columnMap[cat] = col;
            }
            col.Items.Add(item);
        }
    }

    private (int ColCount, int ColWidth, int TotalContentHeight, bool NeedsScroll) ComputeLayoutMetrics()
    {
        int rawW = Math.Max(120, Width - 2);
        int colCount = Math.Max(1, _columns.Count);
        int maxRows = _columns.Count > 0 ? _columns.Max(c => c.Items.Count) : 0;
        int totalH = (TopPadY * 2) + (maxRows * _cardHeight) + (Math.Max(0, maxRows - 1) * CardGapY);
        int viewH = Math.Max(1, Height - _headerHeight - 2);
        bool needsScroll = totalH > viewH;

        int usableW = needsScroll ? (rawW - ScrollBarWidth - 1) : rawW;
        int colW = Math.Max(40, usableW / colCount);

        return (colCount, colW, totalH, needsScroll);
    }

    private int MaxScrollY
    {
        get
        {
            var (_, _, totalH, _) = ComputeLayoutMetrics();
            int viewH = Math.Max(1, Height - _headerHeight - 2);
            return Math.Max(0, totalH - viewH);
        }
    }

    private void ClampScroll()
    {
        _scrollY = Math.Clamp(_scrollY, 0, MaxScrollY);
    }

    private Rectangle GetColumnBounds(int colIndex, int colCount, int colWidth, bool needsScroll)
    {
        int x = 1 + (colIndex * colWidth);
        int rightLimit = needsScroll ? (Width - ScrollBarWidth - 2) : (Width - 1);
        int w = colIndex == colCount - 1 ? Math.Max(colWidth, rightLimit - x) : colWidth;
        return new Rectangle(x, 1, w, Math.Max(1, Height - 2));
    }

    private Rectangle GetCardRect(int colIndex, int rowIndex, int colCount, int colWidth, bool needsScroll)
    {
        var colBounds = GetColumnBounds(colIndex, colCount, colWidth, needsScroll);
        int x = colBounds.Left + ColPadX;
        int w = Math.Max(40, colBounds.Width - (ColPadX * 2));
        int y = 1 + _headerHeight + TopPadY + (rowIndex * (_cardHeight + CardGapY)) - _scrollY;
        return new Rectangle(x, y, w, _cardHeight);
    }

    private Rectangle GetScrollTrackRect()
    {
        return new Rectangle(Width - ScrollBarWidth - 1, 1 + _headerHeight, ScrollBarWidth, Math.Max(1, Height - _headerHeight - 2));
    }

    private Rectangle GetScrollThumbRect()
    {
        var (_, _, totalH, needsScroll) = ComputeLayoutMetrics();
        if (!needsScroll || totalH <= 0)
        {
            return Rectangle.Empty;
        }

        var track = GetScrollTrackRect();
        int viewH = Math.Max(1, Height - _headerHeight - 2);
        int thumbH = Math.Clamp((int)Math.Round(track.Height * ((double)viewH / totalH)), Math.Min(24, track.Height), track.Height);
        int travel = track.Height - thumbH;
        int thumbY = track.Top + (int)Math.Round(travel * ((double)_scrollY / Math.Max(1, MaxScrollY)));
        return new Rectangle(track.Left + 2, thumbY, track.Width - 4, thumbH);
    }

    private CogitatorAppCardItem? HitTestCard(Point p)
    {
        if (p.Y <= 1 + _headerHeight)
        {
            return null;
        }

        var (colCount, colWidth, _, needsScroll) = ComputeLayoutMetrics();
        if (needsScroll && p.X >= Width - ScrollBarWidth - 2)
        {
            return null;
        }

        for (int c = 0; c < _columns.Count; c++)
        {
            var col = _columns[c];
            for (int r = 0; r < col.Items.Count; r++)
            {
                var rect = GetCardRect(c, r, colCount, colWidth, needsScroll);
                if (rect.Bottom < _headerHeight || rect.Top > Height)
                {
                    continue;
                }

                if (rect.Contains(p))
                {
                    return col.Items[r];
                }
            }
        }

        return null;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ClampScroll();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _toolTip.ClearHover();
        int max = MaxScrollY;
        if (max > 0)
        {
            int step = _cardHeight + CardGapY;
            int next = Math.Clamp(_scrollY + (e.Delta > 0 ? -step : step), 0, max);
            if (next != _scrollY)
            {
                _scrollY = next;
                Invalidate();
            }
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _toolTip.ClearHover();
        Focus();
        if (e.Button != MouseButtons.Left)
        {
            base.OnMouseDown(e);
            return;
        }

        var (_, _, _, needsScroll) = ComputeLayoutMetrics();
        if (needsScroll)
        {
            var track = GetScrollTrackRect();
            if (track.Contains(e.Location))
            {
                var thumb = GetScrollThumbRect();
                if (thumb.Contains(e.Location))
                {
                    _isDraggingThumb = true;
                    _thumbDragStartY = e.Y;
                    _thumbDragStartScrollY = _scrollY;
                }
                else
                {
                    int page = Math.Max(_cardHeight, Height - _headerHeight - _cardHeight);
                    _scrollY = Math.Clamp(_scrollY + (e.Y < thumb.Top ? -page : page), 0, MaxScrollY);
                    Invalidate();
                }
                base.OnMouseDown(e);
                return;
            }
        }

        var hit = HitTestCard(e.Location);
        if (hit is not null)
        {
            _focusedItem = hit;
            ToggleCard(hit);
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_isDraggingThumb)
        {
            if (e.Button != MouseButtons.Left)
            {
                _isDraggingThumb = false;
                base.OnMouseMove(e);
                return;
            }

            var track = GetScrollTrackRect();
            var thumb = GetScrollThumbRect();
            int travel = Math.Max(1, track.Height - thumb.Height);
            int deltaY = e.Y - _thumbDragStartY;
            int next = Math.Clamp(_thumbDragStartScrollY + (int)Math.Round(deltaY * ((double)MaxScrollY / travel)), 0, MaxScrollY);
            if (next != _scrollY)
            {
                _scrollY = next;
                Invalidate();
            }
            base.OnMouseMove(e);
            return;
        }

        var (_, _, _, needsScroll) = ComputeLayoutMetrics();
        bool overScroll = needsScroll && GetScrollTrackRect().Contains(e.Location);
        if (overScroll != _isScrollHovered)
        {
            _isScrollHovered = overScroll;
            Invalidate();
        }

        var hit = HitTestCard(e.Location);
        if (!ReferenceEquals(hit, _hoveredItem))
        {
            _hoveredItem = hit;
            Cursor = hit is not null ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        if (!ReferenceEquals(hit, _lastTooltipItem) || (hit is not null && !_toolTip.HasHover))
        {
            _lastTooltipItem = hit;
            _toolTip.SetHoveredText(this, hit is not null ? hit.TooltipText : string.Empty);
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _isDraggingThumb = false;
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoveredItem = null;
        _isScrollHovered = false;
        _lastTooltipItem = null;
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right || base.IsInputKey(keyData);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        _toolTip.ClearHover();
        if (_allItems.Count == 0)
        {
            base.OnKeyDown(e);
            return;
        }

        if (e.KeyCode == Keys.Space && _focusedItem is not null)
        {
            ToggleCard(_focusedItem);
            e.Handled = true;
            return;
        }

        if (e.KeyCode is Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            var (curCol, curRow) = FindCardCoordinates(_focusedItem);
            if (curCol < 0)
            {
                SelectFirstAvailableCard();
                e.Handled = true;
                return;
            }

            int nextCol = curCol;
            int nextRow = curRow;

            if (e.KeyCode == Keys.Down)
            {
                nextRow = Math.Min(_columns[curCol].Items.Count - 1, curRow + 1);
            }
            else if (e.KeyCode == Keys.Up)
            {
                nextRow = Math.Max(0, curRow - 1);
            }
            else if (e.KeyCode == Keys.Right)
            {
                for (int c = curCol + 1; c < _columns.Count; c++)
                {
                    if (_columns[c].Items.Count > 0)
                    {
                        nextCol = c;
                        nextRow = Math.Min(curRow, _columns[c].Items.Count - 1);
                        break;
                    }
                }
            }
            else if (e.KeyCode == Keys.Left)
            {
                for (int c = curCol - 1; c >= 0; c--)
                {
                    if (_columns[c].Items.Count > 0)
                    {
                        nextCol = c;
                        nextRow = Math.Min(curRow, _columns[c].Items.Count - 1);
                        break;
                    }
                }
            }

            if (nextCol != curCol || nextRow != curRow)
            {
                _focusedItem = _columns[nextCol].Items[nextRow];
                EnsureCardVisible(nextCol, nextRow);
                Invalidate();
                e.Handled = true;
            }
        }

        base.OnKeyDown(e);
    }

    private (int Col, int Row) FindCardCoordinates(CogitatorAppCardItem? target)
    {
        if (target is null)
        {
            return (-1, -1);
        }

        for (int c = 0; c < _columns.Count; c++)
        {
            int r = _columns[c].Items.IndexOf(target);
            if (r >= 0)
            {
                return (c, r);
            }
        }

        return (-1, -1);
    }

    private void SelectFirstAvailableCard()
    {
        for (int c = 0; c < _columns.Count; c++)
        {
            if (_columns[c].Items.Count > 0)
            {
                _focusedItem = _columns[c].Items[0];
                EnsureCardVisible(c, 0);
                Invalidate();
                return;
            }
        }
    }

    private void EnsureCardVisible(int colIndex, int rowIndex)
    {
        var (colCount, colWidth, _, needsScroll) = ComputeLayoutMetrics();
        var rect = GetCardRect(colIndex, rowIndex, colCount, colWidth, needsScroll);
        int topBound = 1 + _headerHeight + TopPadY;
        int bottomBound = Height - TopPadY;

        if (rect.Top < topBound)
        {
            _scrollY = Math.Max(0, _scrollY - (topBound - rect.Top));
        }
        else if (rect.Bottom > bottomBound)
        {
            _scrollY = Math.Min(MaxScrollY, _scrollY + (rect.Bottom - bottomBound));
        }
    }

    private void ToggleCard(CogitatorAppCardItem item)
    {
        if (!item.IsValid)
        {
            CardCheckToggled?.Invoke(item.App, false);
            return;
        }

        item.IsChecked = !item.IsChecked;
        Invalidate();
        CardCheckToggled?.Invoke(item.App, item.IsChecked);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var bounds = ClientRectangle;
        if (bounds.Width < 60 || bounds.Height < 40)
        {
            return;
        }

        using (var bg = new SolidBrush(_theme.CrtScreenBack))
        {
            g.FillRectangle(bg, bounds);
        }

        var (colCount, colWidth, _, needsScroll) = ComputeLayoutMetrics();

        // Sabit kategori başlık şeridi
        var headerStrip = new Rectangle(1, 1, bounds.Width - 2, _headerHeight);
        using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
        {
            g.FillRectangle(hdrBg, headerStrip);
        }

        for (int c = 0; c < _columns.Count; c++)
        {
            var col = _columns[c];
            var colRect = GetColumnBounds(c, colCount, colWidth, needsScroll);
            var hdrRect = new Rectangle(colRect.Left + ColPadX, 1, Math.Max(20, colRect.Width - (ColPadX * 2)), _headerHeight);

            TextRenderer.DrawText(
                g,
                $"{L.Category(col.Title)} ({col.Items.Count})",
                _theme.BodyBoldFont,
                hdrRect,
                _theme.BrassBright,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (c > 0)
            {
                using var vDiv = new Pen(Color.FromArgb(140, _theme.BrassDark), 1f);
                g.DrawLine(vDiv, colRect.Left, 1, colRect.Left, bounds.Height - 2);
            }
        }

        using (var hdrSep = new Pen(_theme.BrassDark, 1f))
        {
            g.DrawLine(hdrSep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
        }

        // Kart gövdesi (başlık şeridinin altında kırpılır — g.Save/Restore ile GDI+ Region sızıntısı önlenir)
        GraphicsState clipState = g.Save();
        int clipW = needsScroll ? (bounds.Width - ScrollBarWidth - 2) : (bounds.Width - 2);
        g.SetClip(new Rectangle(1, 2 + _headerHeight, Math.Max(0, clipW), Math.Max(0, bounds.Height - _headerHeight - 3)), CombineMode.Intersect);

        for (int c = 0; c < _columns.Count; c++)
        {
            var col = _columns[c];
            if (col.Items.Count == 0)
            {
                var emptyRect = GetCardRect(c, 0, colCount, colWidth, needsScroll);
                TextRenderer.DrawText(
                    g,
                    "—",
                    _theme.SmallMonoFont,
                    emptyRect,
                    _theme.PhosphorDim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping);
                continue;
            }

            for (int r = 0; r < col.Items.Count; r++)
            {
                var item = col.Items[r];
                var cardRect = GetCardRect(c, r, colCount, colWidth, needsScroll);
                if (cardRect.Bottom < _headerHeight || cardRect.Top > bounds.Height)
                {
                    continue;
                }

                DrawCard(
                    g,
                    item,
                    cardRect,
                    isHovered: ReferenceEquals(item, _hoveredItem),
                    isFocused: ReferenceEquals(item, _focusedItem) && Focused);
            }
        }

        g.Restore(clipState);

        // Özel koyu kaydırma çubuğu
        if (needsScroll)
        {
            var track = GetScrollTrackRect();
            using (var trackBg = new SolidBrush(_theme.ScrollbarTrack))
            {
                g.FillRectangle(trackBg, track);
            }
            using (var sep = new Pen(_theme.PhosphorDim, 1f))
            {
                g.DrawLine(sep, track.Left, track.Top, track.Left, track.Bottom);
            }

            var thumb = GetScrollThumbRect();
            if (thumb.Height > 0)
            {
                using var thumbBrush = new SolidBrush(_isDraggingThumb || _isScrollHovered ? _theme.ScrollbarThumbActive : _theme.ScrollbarThumb);
                g.FillRectangle(thumbBrush, thumb);
            }
        }

        _theme.DrawVignette(g, bounds, edgeAlpha: 72);

        CogitatorPainter.DrawScanlines(g, bounds, _theme);
        if (_theme.IsClassicRetro)
        {
            CogitatorPainter.DrawClassic3DBevel(g, bounds, sunken: true);
        }
        else
        {
            CogitatorPainter.DrawPhosphorFrame(g, bounds, _theme.BrassDark, _theme.BrassBright);
        }
    }

    private void DrawCard(Graphics g, CogitatorAppCardItem item, Rectangle rect, bool isHovered, bool isFocused)
    {
        bool activeGlow = item.IsValid && (item.IsChecked || isHovered);

        Color fill = !item.IsValid
            ? _theme.DisabledCardFill
            : (item.IsChecked
                ? _theme.ActiveRowFill
                : (isHovered ? _theme.HoverRowFill : _theme.CrtPanelBack));

        Color border = !item.IsValid
            ? _theme.CrimsonAlert
            : (item.IsChecked
                ? _theme.PhosphorSecondary
                : (isHovered ? _theme.PhosphorSecondary : _theme.PhosphorDim));

        using (var bgBrush = new SolidBrush(fill))
        {
            g.FillRectangle(bgBrush, rect);
        }

        if (item.IsChecked && item.IsValid)
        {
            using var accentBar = new SolidBrush(_theme.IsClassicRetro ? _theme.PhosphorSecondary : _theme.PhosphorPrimary);
            g.FillRectangle(accentBar, rect.Left + 1, rect.Top + 1, 3, rect.Height - 2);
        }

        if (_theme.IsClassicRetro)
        {
            CogitatorPainter.DrawClassic3DBevel(g, rect, sunken: item.IsChecked);
        }
        else
        {
            CogitatorPainter.DrawPhosphorFrame(
                g,
                rect,
                border,
                activeGlow ? _theme.PhosphorPrimary : (Color?)null);
        }

        if (isFocused)
        {
            using var focusPen = new Pen(_theme.BrassBright, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            g.DrawRectangle(focusPen, rect.X + 2, rect.Y + 2, rect.Width - 5, rect.Height - 5);
        }

        // Sol: temaya uyumlu 26x26 monokrom logo
        int iconX = rect.Left + 6;
        int iconY = rect.Top + ((rect.Height - _iconSize) / 2);
        Bitmap iconBmp = _iconRenderer.GetIcon(item.App, _iconSize, activeGlow);
        g.DrawImage(iconBmp, iconX, iconY, _iconSize, _iconSize);

        // Sağ: kompakt [✓] / [ ] rozeti
        int badgeW = Math.Max(22, TextRenderer.MeasureText("[✓]", _theme.SmallMonoFont).Width + 2);
        int textLeft = iconX + _iconSize + 6;
        int textRight = rect.Right - 4;
        int titleW = Math.Max(16, textRight - textLeft - badgeW - 2);

        bool hasSubtitle = !string.IsNullOrWhiteSpace(item.SubtitleText);
        var badgeRect = new Rectangle(textRight - badgeW, rect.Top + 2, badgeW, rect.Height - 4);

        Color titleColor = !item.IsValid
            ? _theme.CrimsonBright
            : (activeGlow ? _theme.PhosphorPrimary : _theme.PhosphorSecondary);

        if (hasSubtitle)
        {
            int titleH = Math.Max(_theme.BodyBoldFont.Height, (rect.Height - 10) * 52 / 100);
            var titleRect = new Rectangle(textLeft, rect.Top + 4, titleW, titleH);
            int subTop = titleRect.Bottom + 2;
            var subRect = new Rectangle(textLeft, subTop, titleW, Math.Max(10, rect.Bottom - subTop - 3));

            TextRenderer.DrawText(
                g,
                item.App.Name,
                _theme.BodyBoldFont,
                titleRect,
                titleColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

            TextRenderer.DrawText(
                g,
                item.SubtitleText,
                _theme.SmallMonoFont,
                subRect,
                item.SubtitleColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
        }
        else
        {
            var titleRect = new Rectangle(textLeft, rect.Top + 2, titleW, rect.Height - 4);
            TextRenderer.DrawText(
                g,
                item.App.Name,
                _theme.BodyBoldFont,
                titleRect,
                titleColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
        }

        string badgeGlyph = !item.IsValid ? "[!]" : (item.IsChecked ? "[✓]" : "[ ]");
        Color badgeColor = !item.IsValid
            ? _theme.CrimsonBright
            : (item.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim);

        TextRenderer.DrawText(
            g,
            badgeGlyph,
            _theme.SmallMonoFont,
            badgeRect,
            badgeColor,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconRenderer.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
