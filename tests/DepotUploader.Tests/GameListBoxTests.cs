using System.Runtime.InteropServices;
using System.Text;

namespace DepotUploader.Tests;

[Apartment(ApartmentState.STA)]
public class GameListBoxTests
{
    private const int SelectRow = 0x0186;
    private const int ReadRowText = 0x0189;
    private const int NotificationToParent = 0x0111;
    private const int MouseMoved = 0x0200;
    private const int LeftButtonDown = 0x0201;
    private const int LeftButtonUp = 0x0202;
    private const int LeftButtonHeld = 0x0001;
    private const int SelectionChanged = 1 << 16;
    private const int ClickCanceled = 3 << 16;
    private const int RowHeight = 20;
    private const int HalfVisibleRow = 3;

    private Panel _parent = null!;
    private GameListBox _list = null!;

    [SetUp]
    public void ShowThreeAndAHalfRows()
    {
        _parent = new Panel();
        _list = new GameListBox
        {
            IntegralHeight = false,
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = RowHeight,
            Size = new Size(200, HalfVisibleRow * RowHeight + RowHeight / 2),
        };
        for (int row = 0; row < 12; row++)
        {
            _list.Items.Add(new StringBuilder($"Game {row}"));
        }

        _parent.Controls.Add(_list);
        _ = _parent.Handle;
        _ = _list.Handle;
    }

    [TearDown]
    public void DisposeList()
    {
        _parent.Dispose();
    }

    [TestCase(SelectionChanged)]
    [TestCase(ClickCanceled)]
    public void SelectedIndexChanged_IsRaisedWithTheNewRowWhenAClickEndsOrIsCanceled(int notification)
    {
        _list.SelectedIndex = 0;
        List<string?> reportedItems = new List<string?>();
        _list.SelectedIndexChanged += (_, _) => reportedItems.Add(_list.SelectedItem.ToString());

        SendMessage(_list.Handle, SelectRow, new IntPtr(2), IntPtr.Zero);
        SendMessage(_parent.Handle, NotificationToParent, new IntPtr(notification), _list.Handle);

        Assert.That(reportedItems, Is.EqualTo(new[] { "Game 2" }));
    }

    [Test]
    public void ShowNewItemText_KeepsTheScrollPositionWhenTheSelectedRowIsOutOfView()
    {
        _list.SelectedIndex = 0;
        _list.TopIndex = 6;
        ((StringBuilder)_list.Items[0]).Append(" renamed");

        _list.ShowNewItemText(0);

        StringBuilder textInList = new StringBuilder(100);
        SendMessage(_list.Handle, ReadRowText, IntPtr.Zero, textInList);
        Assert.That(textInList.ToString(), Is.EqualTo("Game 0 renamed"));
        Assert.That(_list.TopIndex, Is.EqualTo(6));
        Assert.That(_list.SelectedIndex, Is.EqualTo(0));
    }

    [Test]
    public void RowUnderPointerAtButtonDown_IsTheHalfVisibleRowThatTheClickScrollsIntoView()
    {
        int rowSeenByMouseDown = ListBox.NoMatches;
        _list.MouseDown += (_, _) => rowSeenByMouseDown = _list.RowUnderPointerAtButtonDown;
        IntPtr onTheHalfVisibleRow = Position(50, HalfVisibleRow * RowHeight + 3);

        SendMessage(_list.Handle, LeftButtonDown, new IntPtr(LeftButtonHeld), onTheHalfVisibleRow);
        SendMessage(_list.Handle, LeftButtonUp, IntPtr.Zero, onTheHalfVisibleRow);

        Assert.That(_list.TopIndex, Is.EqualTo(1));
        Assert.That(rowSeenByMouseDown, Is.EqualTo(HalfVisibleRow));
    }

    [Test]
    public void Click_KeepsTheClickedRowSelectedWhenTheMouseMovesAPixelAfterTheListScrolled()
    {
        int y = HalfVisibleRow * RowHeight + 3;

        SendMessage(_list.Handle, LeftButtonDown, new IntPtr(LeftButtonHeld), Position(50, y));
        SendMessage(_list.Handle, MouseMoved, new IntPtr(LeftButtonHeld), Position(51, y));
        SendMessage(_list.Handle, LeftButtonUp, IntPtr.Zero, Position(51, y));

        Assert.That(_list.SelectedIndex, Is.EqualTo(HalfVisibleRow));
    }

    [Test]
    public void Drag_StillMovesTheSelectionWithThePointer()
    {
        SendMessage(_list.Handle, LeftButtonDown, new IntPtr(LeftButtonHeld), Position(50, 5));
        SendMessage(_list.Handle, MouseMoved, new IntPtr(LeftButtonHeld), Position(50, 2 * RowHeight + 5));
        SendMessage(_list.Handle, MouseMoved, new IntPtr(LeftButtonHeld), Position(50, 6));
        SendMessage(_list.Handle, MouseMoved, new IntPtr(LeftButtonHeld), Position(50, RowHeight + 5));
        SendMessage(_list.Handle, LeftButtonUp, IntPtr.Zero, Position(50, RowHeight + 5));

        Assert.That(_list.SelectedIndex, Is.EqualTo(1));
    }

    private static IntPtr Position(int x, int y)
    {
        return new IntPtr((y << 16) | x);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, StringBuilder text);
}
