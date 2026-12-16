using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sabit başlıklı listelerde kaydırma, satır seçimi ve çizim alanını yönetir.
/// </summary>
internal abstract class CogitatorRowList<TRow> : Control
{
    protected const int ScrollBarWidth = 12;
    // TextRenderer, bu bayrak olmadan satırların çizim sınırını yok sayar.
    protected const TextFormatFlags RowTextFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter
        | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
        | TextFormatFlags.PreserveGraphicsClipping;

    protected static void DrawCellText(Graphics g, string text, Rectangle rect, Color color, Font font) =>
        TextRenderer.DrawText(g, text, font, rect, color, RowTextFlags);

    /// <summary>
    /// 5 sütunlu tablo listelerinde sütun başlangıç ve genişliklerini contentW içinde taşmasız,
    /// negatif genişlik olmadan ve her sütun arasında 6 px boşlukla hesaplar.
    /// </summary>
    internal static (int X0, int W0, int X1, int W1, int X2, int W2, int X3, int W3, int X4, int W4) Compute5Columns(
        int contentW,
        int checkW,
        int prefCol2W,
        int prefCol3W,
        int prefCol4W)
    {
        const int leftPad = 6;
        const int rightPad = 4;
        const int gap = 6;
        int totalUsable = Math.Max(40, contentW - leftPad - rightPad - (gap * 4));

        int w0 = Math.Min(checkW, Math.Max(24, totalUsable / 6));
        int rem = Math.Max(16, totalUsable - w0);

        int minCol1 = Math.Max(48, rem / 5);
        int tailAvail = Math.Max(12, rem - minCol1);
        int tailPrefSum = Math.Max(1, prefCol2W + prefCol3W + prefCol4W);

        int w2 = prefCol2W;
        int w3 = prefCol3W;
        int w4 = prefCol4W;
        if (tailPrefSum > tailAvail)
        {
            double scale = (double)tailAvail / tailPrefSum;
            w2 = Math.Max(12, (int)Math.Floor(prefCol2W * scale));
            w3 = Math.Max(12, (int)Math.Floor(prefCol3W * scale));
            w4 = Math.Max(12, tailAvail - w2 - w3);
        }

        int w1 = Math.Max(12, rem - w2 - w3 - w4);
        int x0 = leftPad;
        int x1 = x0 + w0 + gap;
        int x2 = x1 + w1 + gap;
        int x3 = x2 + w2 + gap;
        int x4 = x3 + w3 + gap;
        int clampedW4 = Math.Max(12, contentW - rightPad - x4);
        return (x0, w0, x1, w1, x2, w2, x3, w3, x4, clampedW4);
    }

    internal static (int X0, int W0, int X1, int W1) Compute2Columns(int contentW)
    {
        const int leftPad = 6;
        const int rightPad = 4;
        const int gap = 6;
        int usable = Math.Max(24, contentW - leftPad - rightPad - gap);
        int w0 = Math.Clamp((int)(usable * 0.42), 24, Math.Max(24, usable - 24));
        int w1 = Math.Max(16, usable - w0);
        return (leftPad, w0, leftPad + w0 + gap, w1);
    }

    protected readonly CogitatorTheme _theme;
    private readonly HoverToolTip _rowToolTip;
    protected readonly List<TRow> _rows = [];
    protected readonly int _headerHeight;
    protected readonly int _rowHeight;

    protected int _scrollY;
    protected int _hoveredIndex = -1;
    private int _lastTooltipIndex = -1;
    private bool _isDraggingThumb;
    private int _dragStartY;
    private int _dragStartScrollY;
    private bool _isScrollHovered;

    protected CogitatorRowList(CogitatorTheme theme)
    {
        _theme = theme;
        _rowToolTip = new HoverToolTip(theme);
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw,
            true);

        DoubleBuffered = true;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;

        _headerHeight = Math.Max(24, theme.SmallMonoFont.Height + 10);
        _rowHeight = Math.Max(26, theme.BodyFont.Height + 10);
    }

    protected abstract string GetRowToolTip(TRow row);
    protected abstract void OnRowClick(int index, TRow row, int clicks);
    protected abstract void DrawContent(Graphics g, Rectangle bounds, int contentW);
    protected virtual string? GetHeaderToolTip(Point location) => null;
    protected virtual bool TryClickHeader(Point location) => false;

    public void SetRows(IReadOnlyList<TRow> rows)
    {
        _rowToolTip.ClearHover();
        _rows.Clear();
        _rows.AddRange(rows);
        _hoveredIndex = -1;
        _lastTooltipIndex = -1;
        Cursor = Cursors.Default;
        ClampScroll();
        Invalidate();
    }

    protected int FirstVisibleRow => _scrollY / _rowHeight;
    protected int LastVisibleRow => Math.Min(_rows.Count - 1, (_scrollY + ViewHeight) / _rowHeight + 1);

    protected void ClipRows(Graphics g, int contentWidth)
    {
        g.IntersectClip(new Rectangle(1, 2 + _headerHeight, contentWidth, Math.Max(1, ViewHeight - 1)));
    }

    private int TotalContentHeight => _rows.Count * _rowHeight;
    protected int ViewHeight => Math.Max(1, Height - _headerHeight - 2);
    protected bool NeedsScroll => TotalContentHeight > ViewHeight;
    private int MaxScrollY => Math.Max(0, TotalContentHeight - ViewHeight);
    private void ClampScroll() => _scrollY = Math.Clamp(_scrollY, 0, MaxScrollY);

    private Rectangle GetScrollTrackRect() =>
        new(Width - ScrollBarWidth - 1, 1 + _headerHeight, ScrollBarWidth, ViewHeight);

    private Rectangle GetScrollThumbRect()
    {
        if (!NeedsScroll || TotalContentHeight <= 0)
        {
            return Rectangle.Empty;
        }

        var track = GetScrollTrackRect();
        int thumbH = Math.Clamp((int)Math.Round(track.Height * ((double)ViewHeight / TotalContentHeight)), Math.Min(22, track.Height), track.Height);
        int travel = track.Height - thumbH;
        int thumbY = track.Top + (int)Math.Round(travel * ((double)_scrollY / Math.Max(1, MaxScrollY)));
        return new Rectangle(track.Left + 2, thumbY, track.Width - 4, thumbH);
    }

    protected int HitTestRow(Point p)
    {
        if (p.Y <= 1 + _headerHeight || (NeedsScroll && p.X >= Width - ScrollBarWidth - 2))
        {
            return -1;
        }

        int idx = (p.Y - 1 - _headerHeight + _scrollY) / _rowHeight;
        return idx >= 0 && idx < _rows.Count ? idx : -1;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ClampScroll();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _rowToolTip.ClearHover();
        if (NeedsScroll)
        {
            int next = Math.Clamp(_scrollY + (e.Delta > 0 ? -_rowHeight : _rowHeight), 0, MaxScrollY);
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
        _rowToolTip.ClearHover();
        if (e.Button != MouseButtons.Left || TryClickHeader(e.Location))
        {
            base.OnMouseDown(e);
            return;
        }

        if (NeedsScroll && GetScrollTrackRect().Contains(e.Location))
        {
            var thumb = GetScrollThumbRect();
            if (thumb.Contains(e.Location))
            {
                _isDraggingThumb = true;
                _dragStartY = e.Y;
                _dragStartScrollY = _scrollY;
            }
            else
            {
                _scrollY = Math.Clamp(_scrollY + (e.Y < thumb.Top ? -ViewHeight : ViewHeight), 0, MaxScrollY);
                Invalidate();
            }
            base.OnMouseDown(e);
            return;
        }

        int hit = HitTestRow(e.Location);
        if (hit >= 0)
        {
            OnRowClick(hit, _rows[hit], e.Clicks);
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
            int deltaY = e.Y - _dragStartY;
            _scrollY = Math.Clamp(_dragStartScrollY + (int)Math.Round(deltaY * ((double)MaxScrollY / travel)), 0, MaxScrollY);
            Invalidate();
            base.OnMouseMove(e);
            return;
        }

        bool overScroll = NeedsScroll && GetScrollTrackRect().Contains(e.Location);
        int hit = HitTestRow(e.Location);
        string? headerTip = GetHeaderToolTip(e.Location);
        if (hit != _hoveredIndex || overScroll != _isScrollHovered)
        {
            _hoveredIndex = hit;
            _isScrollHovered = overScroll;
            Invalidate();
        }

        int tooltipIndex = headerTip is null ? hit : -2;
        if (tooltipIndex != _lastTooltipIndex || (tooltipIndex != -1 && !_rowToolTip.HasHover))
        {
            _lastTooltipIndex = tooltipIndex;
            Cursor = hit >= 0 || headerTip is not null ? Cursors.Hand : Cursors.Default;
            _rowToolTip.SetHoveredText(this, hit >= 0 ? GetRowToolTip(_rows[hit]) : headerTip);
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
        _rowToolTip.ClearHover();
        _hoveredIndex = -1;
        _lastTooltipIndex = -1;
        _isScrollHovered = false;
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var bounds = ClientRectangle;
        if (bounds.Width < 50 || bounds.Height < 30)
        {
            return;
        }

        using (var bg = new SolidBrush(_theme.InputSurface))
        {
            g.FillRectangle(bg, bounds);
        }

        bool hasScroll = NeedsScroll;
        int contentW = hasScroll ? (bounds.Width - ScrollBarWidth - 2) : (bounds.Width - 2);

        var state = g.Save();
        try
        {
            DrawContent(g, bounds, contentW);
        }
        finally
        {
            g.Restore(state);
        }

        if (hasScroll)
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _rowToolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
