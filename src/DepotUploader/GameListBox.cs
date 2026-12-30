using System.Windows.Forms.VisualStyles;

namespace DepotUploader;

internal sealed class GameListBox : ListBox
{
    private const int MouseMoved = 0x0200;
    private const int LeftButtonDown = 0x0201;
    private const int LeftButtonDoubleClick = 0x0203;
    private const int LeftButtonHeld = 0x0001;
    private const int NotificationSentBackToList = 0x2111;
    private const int SelectionChanged = 1;
    private const int ClickCanceled = 3;
    private const int IconMargin = 3;

    private readonly HashSet<string> _scriptPathsOfTickedGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<AppBuildScript> _gamesWithWarning = new HashSet<AppBuildScript>();
    private readonly Bitmap _warningMark = EmbeddedIcon.StatusMark("warning", ThemeColors.WarningFill);

    private Point? _buttonDownPointUntilDragged;

    public GameListBox()
    {
        IntegralHeight = false;
        FormattingEnabled = true;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = WindowTheme.ControlHeight;
    }

    public event Action? TickedGamesChanged;

    public int RowUnderPointerAtButtonDown { get; private set; } = NoMatches;

    public bool IsTicked(AppBuildScript game)
    {
        return _scriptPathsOfTickedGames.Contains(game.FullFilePath);
    }

    public void UntickGamesNotIn(IEnumerable<AppBuildScript> games)
    {
        _scriptPathsOfTickedGames.IntersectWith(games.Select(game => game.FullFilePath));
    }

    public void ShowWarningOn(IEnumerable<AppBuildScript> games)
    {
        _gamesWithWarning.Clear();
        _gamesWithWarning.UnionWith(games);
        Invalidate();
    }

    public void ShowNewItemText(int row)
    {
        int topRow = TopIndex;
        BeginUpdate();
#pragma warning disable TF2004 // Setting the same item makes the list reread its text.
        Items[row] = Items[row];
#pragma warning restore TF2004
        TopIndex = topRow;
        EndUpdate();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is LeftButtonDown or LeftButtonDoubleClick)
        {
            _buttonDownPointUntilDragged = PointerPosition(m);
            RowUnderPointerAtButtonDown = IndexFromPoint(PointerPosition(m));
        }
        else if (m.Msg == MouseMoved && (m.WParam.ToInt64() & LeftButtonHeld) != 0
            && IsSmallMoveDuringClick(PointerPosition(m)))
        {
            return;
        }
        else if (m.Msg == NotificationSentBackToList && m.WParam.ToInt64() >> 16 == ClickCanceled)
        {
            m.WParam = new IntPtr((SelectionChanged << 16) | (m.WParam.ToInt64() & 0xFFFF));
        }

        base.WndProc(ref m);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int row = RowUnderPointerAtButtonDown;
        if (e.Button != MouseButtons.Left || row < 0 || row >= Items.Count)
        {
            return;
        }

        using Graphics graphics = CreateGraphics();
        if (e.X <= CheckBoxBounds(graphics, GetItemRectangle(row)).Right + IconMargin)
        {
            TickOrUntick((AppBuildScript)Items[row]);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Space && SelectedItem is AppBuildScript game)
        {
            TickOrUntick(game);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        base.OnDrawItem(e);
        if (e.Index < 0)
        {
            return;
        }

        AppBuildScript game = (AppBuildScript)Items[e.Index];
        Rectangle checkBoxBounds = CheckBoxBounds(e.Graphics, e.Bounds);
        Color textColor = WindowTheme.DrawsControls
            ? DrawRowInThemeAndGetTextColor(e, checkBoxBounds, IsTicked(game))
            : DrawRowLikeWindowsAndGetTextColor(e, checkBoxBounds, IsTicked(game));
        Rectangle textBounds = Rectangle.FromLTRB(checkBoxBounds.Right + IconMargin, e.Bounds.Top, e.Bounds.Right,
            e.Bounds.Bottom);
        if (_gamesWithWarning.Contains(game))
        {
            textBounds.Width -= _warningMark.Width + 2 * IconMargin;
            e.Graphics.DrawImage(_warningMark, new Rectangle(textBounds.Right + IconMargin,
                e.Bounds.Top + (e.Bounds.Height - _warningMark.Height) / 2, _warningMark.Width,
                _warningMark.Height));
        }

        TextRenderer.DrawText(e.Graphics, GetItemText(game), e.Font, textBounds, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix);
        if (!WindowTheme.DrawsControls)
        {
            e.DrawFocusRectangle();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _warningMark.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Rectangle CheckBoxBounds(Graphics graphics, Rectangle rowBounds)
    {
        Size checkBoxSize = CheckBoxRenderer.GetGlyphSize(graphics, CheckBoxState.UncheckedNormal);

        return new Rectangle(rowBounds.Left + IconMargin,
            rowBounds.Top + (rowBounds.Height - checkBoxSize.Height) / 2, checkBoxSize.Width, checkBoxSize.Height);
    }

    private static Color DrawRowInThemeAndGetTextColor(DrawItemEventArgs row, Rectangle checkBoxBounds, bool isTicked)
    {
        ThemeColors colors = WindowTheme.Colors;
        bool isSelected = (row.State & DrawItemState.Selected) != 0;
        using (SolidBrush listFill = new SolidBrush(colors.ListFill))
        {
            row.Graphics.FillRectangle(listFill, row.Bounds);
        }

        if (isSelected)
        {
            bool showsKeyboardFocus = (row.State & DrawItemState.Focus) != 0
                && (row.State & DrawItemState.NoFocusRect) == 0;
            RoundedBox.Draw(row.Graphics, row.Bounds, WindowTheme.CornerRadius, colors.SelectedFill,
                showsKeyboardFocus ? colors.SelectedText : colors.SelectedFill);
        }

        ThemeCheckBox.DrawBox(row.Graphics, checkBoxBounds, isTicked, mouseIsOver: false, enabled: true,
            colors.ListFill);

        return isSelected ? colors.SelectedText : colors.ListItemText;
    }

    private Color DrawRowLikeWindowsAndGetTextColor(DrawItemEventArgs row, Rectangle checkBoxBounds, bool isTicked)
    {
        row.DrawBackground();
        using (SolidBrush listBackground = new SolidBrush(BackColor))
        {
            row.Graphics.FillRectangle(listBackground, Rectangle.Inflate(checkBoxBounds, 1, 1));
        }

        CheckBoxRenderer.DrawCheckBox(row.Graphics, checkBoxBounds.Location,
            isTicked ? CheckBoxState.CheckedNormal : CheckBoxState.UncheckedNormal);

        return row.ForeColor;
    }

    private void TickOrUntick(AppBuildScript game)
    {
        if (!_scriptPathsOfTickedGames.Remove(game.FullFilePath))
        {
            _scriptPathsOfTickedGames.Add(game.FullFilePath);
        }

        Invalidate();
        TickedGamesChanged?.Invoke();
    }

    private bool IsSmallMoveDuringClick(Point pointer)
    {
        if (_buttonDownPointUntilDragged is not Point buttonDownPoint)
        {
            return false;
        }

        if (Math.Abs(pointer.X - buttonDownPoint.X) <= SystemInformation.DragSize.Width
            && Math.Abs(pointer.Y - buttonDownPoint.Y) <= SystemInformation.DragSize.Height)
        {
            return true;
        }

        _buttonDownPointUntilDragged = null;

        return false;
    }

    private static Point PointerPosition(Message mouseMessage)
    {
        long position = mouseMessage.LParam.ToInt64();

        return new Point(unchecked((short)position), unchecked((short)(position >> 16)));
    }
}
