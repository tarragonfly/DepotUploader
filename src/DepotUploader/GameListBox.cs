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

    private Point? _buttonDownPointUntilDragged;

    public int RowUnderPointerAtButtonDown { get; private set; } = NoMatches;

    public void ShowNewItemText(int row)
    {
        int topRow = TopIndex;
        BeginUpdate();
        Items[row] = Items[row];
        TopIndex = topRow;
        EndUpdate();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg is LeftButtonDown or LeftButtonDoubleClick)
        {
            _buttonDownPointUntilDragged = PointerPosition(message);
            RowUnderPointerAtButtonDown = IndexFromPoint(PointerPosition(message));
        }
        else if (message.Msg == MouseMoved && (message.WParam.ToInt64() & LeftButtonHeld) != 0
            && IsSmallMoveDuringClick(PointerPosition(message)))
        {
            return;
        }
        else if (message.Msg == NotificationSentBackToList && message.WParam.ToInt64() >> 16 == ClickCanceled)
        {
            message.WParam = new IntPtr((SelectionChanged << 16) | (message.WParam.ToInt64() & 0xFFFF));
        }

        base.WndProc(ref message);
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
