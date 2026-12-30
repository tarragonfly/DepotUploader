using System.Drawing.Drawing2D;

namespace DepotUploader;

internal sealed class IconDropDownList : ComboBox
{
    private const int HeightAComboBoxAddsToItsItems = 6;

    private readonly Bitmap _icon;

    public IconDropDownList(string iconName)
    {
        _icon = EmbeddedIcon.LargestThatFits(iconName, WindowTheme.LineHeight);
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = WindowTheme.ControlHeight - HeightAComboBoxAddsToItsItems;
        if (WindowTheme.DrawsControls)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ThemeColors colors = WindowTheme.Colors;
        Color background = Parent?.BackColor ?? colors.WindowFill;
        Color fill = DroppedDown ? colors.OpenDropDownFill : colors.DropDownFill;
        Color outline = Focused && ShowFocusCues ? colors.DropDownText : colors.Outline;
        if (!DroppedDown && ClientRectangle.Contains(PointToClient(MousePosition)))
        {
            fill = ThemeColors.FillUnderMouse(fill, colors.DropDownText);
        }

        Graphics graphics = e.Graphics;
        graphics.Clear(background);
        RoundedBox.Draw(graphics, ClientRectangle, WindowTheme.CornerRadius, fill, outline);
        int space = WindowTheme.SpaceInsideOutline;
        EmbeddedIcon.Draw(graphics, _icon, new Point(space, (ClientSize.Height - _icon.Height) / 2),
            colors.DropDownText);
        int arrowWidth = WindowTheme.LineHeight / 2;
        Rectangle textBounds = Rectangle.FromLTRB(2 * space + _icon.Width, 0,
            ClientSize.Width - 2 * space - arrowWidth, ClientSize.Height);
        TextRenderer.DrawText(graphics, GetItemText(SelectedItem), Font, textBounds, colors.DropDownText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix);
        DrawArrow(graphics, DroppedDown ? colors.DropDownText : colors.DropDownArrow,
            ClientSize.Width - space - arrowWidth, arrowWidth);
    }

    private void DrawArrow(Graphics graphics, Color color, int left, int width)
    {
        float middle = (ClientSize.Height - 1) / 2f;
        float height = width / 2f;
        SmoothingMode smoothingModeBefore = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen arrowPen = new Pen(color, Math.Max(1.5f, WindowTheme.LineHeight / 10f))
               {
                   StartCap = LineCap.Round,
                   EndCap = LineCap.Round,
                   LineJoin = LineJoin.Round,
               })
        {
            graphics.DrawLines(arrowPen, new[]
            {
                new PointF(left, middle - height / 2),
                new PointF(left + width / 2f, middle + height / 2),
                new PointF(left + width, middle - height / 2),
            });
        }

        graphics.SmoothingMode = smoothingModeBefore;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0)
        {
            return;
        }

        bool isSelected = (e.State & DrawItemState.Selected) != 0;
        Color fill = e.BackColor;
        Color textColor = e.ForeColor;
        if (WindowTheme.DrawsControls)
        {
            fill = isSelected ? WindowTheme.Colors.SelectedFill : WindowTheme.Colors.DropDownItemFill;
            textColor = isSelected ? WindowTheme.Colors.SelectedText : WindowTheme.Colors.DropDownItemText;
        }

        using (SolidBrush fillBrush = new SolidBrush(fill))
        {
            e.Graphics.FillRectangle(fillBrush, e.Bounds);
        }

        int left = e.Bounds.Left + WindowTheme.SpaceInsideOutline;
        if ((e.State & DrawItemState.ComboBoxEdit) != 0)
        {
            EmbeddedIcon.Draw(e.Graphics, _icon,
                new Point(left, e.Bounds.Top + (e.Bounds.Height - _icon.Height) / 2), textColor);
            left += _icon.Width + WindowTheme.SpaceInsideOutline;
        }

        TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), e.Font,
            Rectangle.FromLTRB(left, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom), textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (!WindowTheme.DrawsControls)
        {
            e.DrawFocusRectangle();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Invalidate();
    }

    protected override void OnDropDown(EventArgs e)
    {
        base.OnDropDown(e);
        Invalidate();
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        base.OnDropDownClosed(e);
        Invalidate();
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _icon.Dispose();
        }

        base.Dispose(disposing);
    }
}
