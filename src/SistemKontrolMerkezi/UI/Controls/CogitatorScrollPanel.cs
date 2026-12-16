using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

internal sealed class CogitatorScrollPanel : Panel
{
    private readonly CogitatorTheme _theme;
    private Control? _content;
    private int _offset;
    private int? _thumbGrab;

    public CogitatorScrollPanel(CogitatorTheme theme)
    {
        _theme = theme;
        Font = theme.BodyFont;
        BackColor = theme.CrtScreenBack;
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    private int MaximumOffset => Math.Max(0, (_content?.MinimumSize.Height ?? 0) - ClientSize.Height);
    private int TrackWidth => Math.Min(ClientSize.Width, Math.Max(12, Font.Height));
    private Rectangle Track => new(ClientSize.Width - TrackWidth, 0, TrackWidth, ClientSize.Height);
    private Rectangle Thumb
    {
        get
        {
            var track = Track;
            if (MaximumOffset == 0 || track.Height == 0)
            {
                return Rectangle.Empty;
            }

            int height = Math.Min(track.Height, Math.Max(Font.Height,
                (int)Math.Round((double)track.Height * track.Height / (track.Height + MaximumOffset))));
            int top = (int)Math.Round((double)_offset * (track.Height - height) / MaximumOffset);
            return new Rectangle(track.X + 1, top, Math.Max(1, track.Width - 2), height);
        }
    }

    public void SetContent(Control content)
    {
        _content = content;
        content.Dock = DockStyle.None;
        TrackChild(content, subscribe: true);
        Controls.Add(content);
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        LayoutContent();
    }

    private void LayoutContent()
    {
        if (_content is null)
        {
            return;
        }

        _offset = Math.Clamp(_offset, 0, MaximumOffset);
        int width = ClientSize.Width - (MaximumOffset > 0 ? TrackWidth : 0);
        int height = Math.Max(ClientSize.Height, _content.MinimumSize.Height);
        _content.SetBounds(0, -_offset, width, height);

        // SetBounds sonrası alt içerik MinimumSize.Height güncellediyse tek geçişte senkronize et
        int nextWidth = ClientSize.Width - (MaximumOffset > 0 ? TrackWidth : 0);
        int nextHeight = Math.Max(ClientSize.Height, _content.MinimumSize.Height);
        if (nextWidth != width || nextHeight != height)
        {
            _offset = Math.Clamp(_offset, 0, MaximumOffset);
            _content.SetBounds(0, -_offset, nextWidth, nextHeight);
        }
        Invalidate();
    }

    private void ScrollTo(int offset)
    {
        int next = Math.Clamp(offset, 0, MaximumOffset);
        if (next != _offset)
        {
            _offset = next;
            LayoutContent();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (MaximumOffset == 0 || SystemInformation.MouseWheelScrollLines == 0)
        {
            base.OnMouseWheel(e);
            return;
        }

        int step = SystemInformation.MouseWheelScrollLines < 0
            ? ClientSize.Height : Font.Height * SystemInformation.MouseWheelScrollLines;
        ScrollTo(_offset - (int)Math.Round(step * (double)e.Delta / SystemInformation.MouseWheelScrollDelta));
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || MaximumOffset == 0 || !Track.Contains(e.Location))
        {
            return;
        }

        var thumb = Thumb;
        if (!thumb.Contains(e.Location))
        {
            ScrollTo(_offset + (e.Y < thumb.Top ? -ClientSize.Height : ClientSize.Height));
            return;
        }

        _thumbGrab = e.Y - thumb.Top;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int travel = Track.Height - Thumb.Height;
        if (_thumbGrab is { } grab && travel > 0)
        {
            ScrollTo((int)Math.Round((double)(e.Y - grab) * MaximumOffset / travel));
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_thumbGrab.HasValue)
        {
            Capture = false;
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _thumbGrab = null;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (MaximumOffset > 0)
        {
            using var track = new SolidBrush(_theme.ScrollbarTrack);
            using var thumb = new SolidBrush(_thumbGrab.HasValue ? _theme.ScrollbarThumbActive : _theme.ScrollbarThumb);
            e.Graphics.FillRectangle(track, Track);
            e.Graphics.FillRectangle(thumb, Thumb);
        }
    }

    private void TrackChild(Control control, bool subscribe)
    {
        if (subscribe)
        {
            control.Enter += RevealChild;
            control.ControlAdded += ChildAdded;
            control.ControlRemoved += ChildRemoved;
        }
        else
        {
            control.Enter -= RevealChild;
            control.ControlAdded -= ChildAdded;
            control.ControlRemoved -= ChildRemoved;
        }

        foreach (Control child in control.Controls)
        {
            TrackChild(child, subscribe);
        }
    }

    private void ChildAdded(object? sender, ControlEventArgs e) => TrackChild(e.Control!, subscribe: true);
    private void ChildRemoved(object? sender, ControlEventArgs e) => TrackChild(e.Control!, subscribe: false);

    private void RevealChild(object? sender, EventArgs e)
    {
        if (MaximumOffset == 0 || sender is not Control { TabStop: true } child || !IsHandleCreated)
        {
            return;
        }

        var bounds = RectangleToClient(child.RectangleToScreen(child.ClientRectangle));
        if (bounds.Top < 0)
        {
            ScrollTo(_offset + bounds.Top);
        }
        else if (bounds.Bottom > ClientSize.Height)
        {
            ScrollTo(_offset + bounds.Bottom - ClientSize.Height);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _content is not null)
        {
            TrackChild(_content, subscribe: false);
            _content = null;
        }
        base.Dispose(disposing);
    }
}
