namespace SistemKontrolMerkezi.UI.Themes;

internal sealed class CogitatorMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly CogitatorTheme _theme;

    public CogitatorMenuRenderer(CogitatorTheme theme)
    {
        _theme = theme;
        RoundedEdges = false;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var background = new SolidBrush(_theme.InputSurface);
        e.Graphics.FillRectangle(background, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(_theme.BrassBright, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var bounds = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
        bool selected = e.Item.Selected && e.Item.Enabled;

        using var background = new SolidBrush(selected ? _theme.ButtonHoverFill : _theme.InputSurface);
        e.Graphics.FillRectangle(background, bounds);
        e.Item.ForeColor = selected ? _theme.ButtonHoverText : _theme.PhosphorPrimary;
    }
}
