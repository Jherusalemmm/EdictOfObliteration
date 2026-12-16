using System.Drawing.Drawing2D;
using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Merkezi TaskQueueService içindeki sıradaki, aktif ve tamamlanan görevleri özel koyu kaydırma çubuğuyla
/// gösteren, bekleyen görevler için satır içi [×] çıkarma butonu sunan Cogitator kuyruk görünümü.
/// </summary>
public sealed class CogitatorQueueView : UserControl
{
    private const int ScrollBarWidth = 12;
    private const int RowGap = 2;

    private readonly CogitatorTheme _theme;
    private readonly HoverToolTip _toolTip;
    private readonly List<QueueJobSnapshot> _items = [];
    private readonly int _rowHeight;

    private int _scrollY;
    private int _hoveredIndex = -1;
    private int _hoveredRemoveIndex = -1;
    private int _lastTooltipIndex = -1;

    private bool _isDraggingThumb;
    private int _dragStartY;
    private int _dragStartScrollY;
    private bool _isScrollHovered;

    public event Action<Guid>? RemoveQueuedJobRequested;

    public CogitatorQueueView(CogitatorTheme theme)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw,
            true);

        DoubleBuffered = true;
        BackColor = _theme.InputSurface;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.SmallMonoFont;

        _rowHeight = Math.Max(24, Math.Max(_theme.BodyBoldFont.Height, _theme.SmallMonoFont.Height) + 8);
    }

    public void SetItems(IReadOnlyList<QueueJobSnapshot> snapshot)
    {
        _toolTip.ClearHover();
        _items.Clear();
        _items.AddRange(snapshot);
        _hoveredIndex = -1;
        _hoveredRemoveIndex = -1;
        _lastTooltipIndex = -1;
        ClampScroll();
        Invalidate();
    }

    private int TotalContentHeight => _items.Count == 0
        ? 0
        : 4 + (_items.Count * _rowHeight) + (Math.Max(0, _items.Count - 1) * RowGap) + 4;

    private bool NeedsScroll => TotalContentHeight > (Height - 2);

    private int MaxScrollY => Math.Max(0, TotalContentHeight - (Height - 2));

    private void ClampScroll() => _scrollY = Math.Clamp(_scrollY, 0, MaxScrollY);

    private Rectangle GetScrollTrackRect() =>
        new(Width - ScrollBarWidth - 1, 1, ScrollBarWidth, Math.Max(1, Height - 2));

    private Rectangle GetScrollThumbRect()
    {
        if (!NeedsScroll || TotalContentHeight <= 0)
        {
            return Rectangle.Empty;
        }

        var track = GetScrollTrackRect();
        int viewH = Math.Max(1, Height - 2);
        int thumbH = Math.Clamp((int)Math.Round(track.Height * ((double)viewH / TotalContentHeight)), Math.Min(20, track.Height), track.Height);
        int travel = track.Height - thumbH;
        int thumbY = track.Top + (int)Math.Round(travel * ((double)_scrollY / Math.Max(1, MaxScrollY)));
        return new Rectangle(track.Left + 2, thumbY, track.Width - 4, thumbH);
    }

    private Rectangle GetRowRect(int index, bool hasScroll)
    {
        int contentW = hasScroll ? (Width - ScrollBarWidth - 4) : (Width - 4);
        int y = 3 + (index * (_rowHeight + RowGap)) - _scrollY;
        return new Rectangle(2, y, Math.Max(20, contentW), _rowHeight);
    }

    private Rectangle GetRemoveButtonRect(Rectangle rowRect)
    {
        int btnW = Math.Max(20, _theme.SmallMonoFont.Height + 6);
        return new Rectangle(rowRect.Right - btnW - 3, rowRect.Top + 2, btnW, rowRect.Height - 4);
    }

    private (int RowIndex, bool OnRemoveBtn) HitTest(Point p)
    {
        bool hasScroll = NeedsScroll;
        if (hasScroll && p.X >= Width - ScrollBarWidth - 2)
        {
            return (-1, false);
        }

        for (int i = 0; i < _items.Count; i++)
        {
            var rowRect = GetRowRect(i, hasScroll);
            if (rowRect.Bottom < 0 || rowRect.Top > Height)
            {
                continue;
            }

            if (rowRect.Contains(p))
            {
                bool onRemove = _items[i].Status == QueueJobStatus.Queued && GetRemoveButtonRect(rowRect).Contains(p);
                return (i, onRemove);
            }
        }

        return (-1, false);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ClampScroll();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _toolTip.ClearHover();
        if (NeedsScroll)
        {
            int step = _rowHeight + RowGap;
            int next = Math.Clamp(_scrollY + (e.Delta > 0 ? -step : step), 0, MaxScrollY);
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
        if (e.Button != MouseButtons.Left)
        {
            base.OnMouseDown(e);
            return;
        }

        if (NeedsScroll)
        {
            var track = GetScrollTrackRect();
            if (track.Contains(e.Location))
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
                    int page = Math.Max(_rowHeight, Height - _rowHeight);
                    _scrollY = Math.Clamp(_scrollY + (e.Y < thumb.Top ? -page : page), 0, MaxScrollY);
                    Invalidate();
                }
                base.OnMouseDown(e);
                return;
            }
        }

        var (rowIdx, onRemove) = HitTest(e.Location);
        if (rowIdx >= 0 && onRemove && _items[rowIdx].Status == QueueJobStatus.Queued)
        {
            RemoveQueuedJobRequested?.Invoke(_items[rowIdx].Id);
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
            int next = Math.Clamp(_dragStartScrollY + (int)Math.Round(deltaY * ((double)MaxScrollY / travel)), 0, MaxScrollY);
            if (next != _scrollY)
            {
                _scrollY = next;
                Invalidate();
            }
            base.OnMouseMove(e);
            return;
        }

        bool overScroll = NeedsScroll && GetScrollTrackRect().Contains(e.Location);
        if (overScroll != _isScrollHovered)
        {
            _isScrollHovered = overScroll;
            Invalidate();
        }

        var (rowIdx, onRemove) = HitTest(e.Location);
        int removeIdx = onRemove ? rowIdx : -1;
        if (rowIdx != _hoveredIndex || removeIdx != _hoveredRemoveIndex)
        {
            _hoveredIndex = rowIdx;
            _hoveredRemoveIndex = removeIdx;
            Cursor = onRemove ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        if (rowIdx != _lastTooltipIndex || (rowIdx >= 0 && !_toolTip.HasHover))
        {
            _lastTooltipIndex = rowIdx;
            if (rowIdx >= 0 && rowIdx < _items.Count)
            {
                var job = _items[rowIdx];
                _toolTip.SetHoveredText(this, L.T(
                    $"{job.DisplayName}\nTür: {FormatType(job.JobType)} • Durum: {job.StatusDetail}",
                    $"{job.DisplayName}\nType: {FormatType(job.JobType)} • Status: {job.StatusDetail}"));
            }
            else
            {
                _toolTip.ClearHover();
            }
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
        _hoveredIndex = -1;
        _hoveredRemoveIndex = -1;
        _isScrollHovered = false;
        _lastTooltipIndex = -1;
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var bounds = ClientRectangle;
        if (bounds.Width < 30 || bounds.Height < 20)
        {
            return;
        }

        using (var bg = new SolidBrush(_theme.InputSurface))
        {
            g.FillRectangle(bg, bounds);
        }

        bool hasScroll = NeedsScroll;

        if (_items.Count == 0)
        {
            TextRenderer.DrawText(
                g,
                L.T("İşlem kuyruğu boş (aynı anda tek iş çalışır).", "Task queue is empty (serial lock: 1 job at a time)."),
                _theme.SmallMonoFont,
                Rectangle.Inflate(bounds, -6, -4),
                _theme.PhosphorReadableMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        else
        {
            GraphicsState clipState = g.Save();
            int clipW = hasScroll ? (bounds.Width - ScrollBarWidth - 2) : (bounds.Width - 2);
            g.SetClip(new Rectangle(1, 1, Math.Max(1, clipW), Math.Max(1, bounds.Height - 2)));

            for (int i = 0; i < _items.Count; i++)
            {
                var rowRect = GetRowRect(i, hasScroll);
                if (rowRect.Bottom < 0 || rowRect.Top > bounds.Height)
                {
                    continue;
                }

                DrawRow(g, _items[i], rowRect, isHovered: i == _hoveredIndex, removeHovered: i == _hoveredRemoveIndex);
            }

            g.Restore(clipState);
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
            CogitatorPainter.DrawPhosphorFrame(g, bounds, _theme.BrassDark);
        }
    }

    private void DrawRow(Graphics g, QueueJobSnapshot job, Rectangle rect, bool isHovered, bool removeHovered)
    {
        Color rowFill = job.Status == QueueJobStatus.Running
            ? _theme.ActiveRowFill
            : (isHovered ? _theme.HoverRowFill : _theme.InputSurface);

        using (var bg = new SolidBrush(rowFill))
        {
            g.FillRectangle(bg, rect);
        }

        if (job.Status == QueueJobStatus.Running)
        {
            using var bar = new SolidBrush(_theme.PhosphorPrimary);
            g.FillRectangle(bar, rect.Left, rect.Top, 3, rect.Height);
        }

        string statusBadge = job.Status switch
        {
            QueueJobStatus.Queued => L.T("[Sırada]", "[Queued]"),
            QueueJobStatus.Running => L.T("[İşleniyor]", "[Running]"),
            QueueJobStatus.Completed => job.RebootRequired ? L.T("[Yen. Başlat]", "[Restart]") : L.T("[Tamamlandı]", "[Done]"),
            QueueJobStatus.Failed => L.T("[Hata]", "[Error]"),
            QueueJobStatus.Cancelled => L.T("[İptal]", "[Cancel]"),
            _ => "[?]"
        };

        Color badgeColor = job.Status switch
        {
            QueueJobStatus.Queued => _theme.AmberAlert,
            QueueJobStatus.Running => _theme.PhosphorPrimary,
            QueueJobStatus.Completed => job.RebootRequired ? _theme.AmberAlert : _theme.PhosphorSecondary,
            QueueJobStatus.Failed => _theme.CrimsonBright,
            _ => _theme.PhosphorReadableMuted
        };

        int badgeW = Math.Max(88, new[]
        {
            L.T("[Tamamlandı]", "[Done]"),
            L.T("[Yen. Başlat]", "[Restart]"),
            L.T("[İşleniyor]", "[Running]"),
            L.T("[Sırada]", "[Queued]")
        }.Max(s => TextRenderer.MeasureText(s, _theme.SmallMonoFont).Width) + 6);
        var remRect = GetRemoveButtonRect(rect);
        int rightLimit = job.Status == QueueJobStatus.Queued ? (remRect.Left - 4) : (rect.Right - 4);

        var badgeRect = new Rectangle(rect.Left + 5, rect.Top, badgeW, rect.Height);
        int titleX = badgeRect.Right + 4;
        var titleRect = new Rectangle(titleX, rect.Top, Math.Max(8, rightLimit - titleX), rect.Height);

        TextRenderer.DrawText(
            g,
            statusBadge,
            _theme.SmallMonoFont,
            badgeRect,
            badgeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

        string label = $"({FormatType(job.JobType)}) {job.DisplayName}";
        Color textColor = job.Status == QueueJobStatus.Running
            ? _theme.PhosphorPrimary
            : (job.Status == QueueJobStatus.Cancelled ? _theme.PhosphorReadableMuted : _theme.PhosphorSecondary);

        TextRenderer.DrawText(
            g,
            label,
            job.Status == QueueJobStatus.Running ? _theme.BodyBoldFont : _theme.SmallMonoFont,
            titleRect,
            textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

        if (job.Status == QueueJobStatus.Queued)
        {
            using (var remBg = new SolidBrush(removeHovered ? _theme.CrimsonAlert : _theme.CrtScreenBack))
            {
                g.FillRectangle(remBg, remRect);
            }
            using (var remPen = new Pen(removeHovered ? _theme.CrimsonBright : _theme.BrassDark, 1f))
            {
                g.DrawRectangle(remPen, remRect.X, remRect.Y, remRect.Width - 1, remRect.Height - 1);
            }
            TextRenderer.DrawText(
                g,
                "×",
                _theme.SmallMonoFont,
                remRect,
                removeHovered ? Color.White : _theme.AmberAlert,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
        }
    }

    private static string FormatType(QueueJobType type) => type switch
    {
        QueueJobType.WingetInstall => "Winget",
        QueueJobType.WingetUpgrade => L.T("Winget Güncelleme", "Winget Upd."),
        QueueJobType.WingetUninstall => L.T("Kaldırma", "Uninstall"),
        QueueJobType.MsStoreInstall => "Store",
        QueueJobType.MsStoreUpdate => L.T("Store Güncelleme", "Store Upd."),
        QueueJobType.WindowsUpdate => "WinUpdate",
        QueueJobType.SystemRepair => L.T("Onarım", "Repair"),
        QueueJobType.SystemHealthCheck => L.T("Sağlık", "Health"),
        QueueJobType.FileTransfer => L.T("Dosya", "File"),
        QueueJobType.DiskCleanup => L.T("Temizlik", "Cleanup"),
        _ => L.T("İş", "Job")
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
