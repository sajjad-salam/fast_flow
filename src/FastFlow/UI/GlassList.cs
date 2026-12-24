using System.Collections;
using System.Drawing.Drawing2D;

namespace FastFlow.UI;

/// <summary>
/// A list drawn straight on the glass behind it. The selection is a drop of glass that flows from item to item, and
/// scrolling is springy. Items are drawn by the owner.
/// </summary>
internal sealed class GlassList : Control
{
    private readonly Func<float, bool> _step;
    private readonly Spring _leading = new(0.26f, 0.12f, 0.2f);
    private readonly Spring _trailing = new(0.44f, 0.2f, 0.2f);
    private Spring _top = new(0.3f, 0.2f, 0.2f);
    private Spring _bottom = new(0.3f, 0.2f, 0.2f);
    private Spring _scroll = new(0.4f, 0.1f, 0.2f);
    private Spring _press = new(0.35f, 0.45f);
    private Spring _bar = new(0.5f, 0);
    private Surface? _surface;
    private IList _items = Array.Empty<object>();
    private object? _selectedItem;
    private int _selected = -1;
    private int _itemHeight = 64;

    public GlassList()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        _step = Step;
    }

    public event EventHandler? SelectedIndexChanged;
    public event Action<object>? ItemClick;
    public event Action<object>? ItemDoubleClick;

    /// <summary>Draws one item's contents in the given row; the background is already there.</summary>
    public Action<Graphics, Rectangle, object>? DrawItem { get; set; }

    /// <summary>Selects the item under the pointer without a click, as in a menu.</summary>
    public bool HoverSelects { get; init; }

    public IList Items
    {
        get => _items;
        set
        {
            _items = value;
            _scroll.Snap(0);
            ItemsChanged();
        }
    }

    /// <summary>Height of a row in device pixels.</summary>
    public int ItemHeight
    {
        get => _itemHeight;
        set
        {
            _itemHeight = Math.Max(1, value);
            SnapSelection();
        }
    }

    public int SelectedIndex
    {
        get => _selected;
        set => Select(value, animate: true);
    }

    public object? SelectedItem
    {
        get => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;
        set => Select(value == null ? -1 : _items.IndexOf(value), animate: true);
    }

    /// <summary>Call after items were added, removed or replaced.</summary>
    public void ItemsChanged()
    {
        var index = _items.Count == 0 ? -1 : Math.Clamp(_selected, 0, _items.Count - 1);
        Select(index, animate: false);
        ScrollTo(_scroll.Target);
        Invalidate();
    }

    private float ScrollOffset => _scroll.Value;

    private float MaxScroll => Math.Max(0, _items.Count * _itemHeight - Height);

    private float Px(float value) => value * DeviceDpi / 96f;

    private void Select(int index, bool animate)
    {
        if (index < -1 || index >= _items.Count)
            return;
        var wasEmpty = _selected < 0;
        var moved = index != _selected;
        _selected = index;
        if (moved && index >= 0)
        {
            if (animate && !wasEmpty)
            {
                // The edge in the direction of travel runs ahead and the other one follows: a drop being pulled along.
                var down = index * _itemHeight > _top.Target;
                _top = (down ? _trailing : _leading).From(_top);
                _bottom = (down ? _leading : _trailing).From(_bottom);
                _top.Target = index * _itemHeight;
                _bottom.Target = (index + 1) * _itemHeight;
            }
            else
            {
                SnapSelection();
            }
            Reveal(index);
            Animator.Start(_step);
        }

        var item = SelectedItem;
        if (!ReferenceEquals(item, _selectedItem) || moved)
        {
            _selectedItem = item;
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            if (moved && index >= 0 && IsHandleCreated)
                AccessibilityNotifyClients(AccessibleEvents.Selection, index);
        }
        Invalidate();
    }

    private void SnapSelection()
    {
        _top.Snap(Math.Max(0, _selected) * _itemHeight);
        _bottom.Snap((Math.Max(0, _selected) + 1) * _itemHeight);
        Invalidate();
    }

    private void Reveal(int index)
    {
        if (Height < _itemHeight)
            return; // not laid out yet
        var top = index * _itemHeight;
        if (top < _scroll.Target)
            ScrollTo(top);
        else if (top + _itemHeight > _scroll.Target + Height)
            ScrollTo(top + _itemHeight - Height);
    }

    private void ScrollTo(float offset)
    {
        var target = Math.Clamp(offset, 0, MaxScroll);
        if (Math.Abs(target - _scroll.Target) < 0.5f)
            return;
        _scroll.Target = target;
        _bar.Snap(1);
        Animator.Start(_step);
    }

    private bool Step(float dt)
    {
        if (IsDisposed)
            return false;
        var scrolling = _scroll.Step(dt);
        _bar.Target = scrolling ? 1 : 0;
        var moving = _top.Step(dt) | _bottom.Step(dt) | _press.Step(dt) | _bar.Step(dt) | scrolling;
        Invalidate();
        return moving;
    }

    private int IndexAt(int y)
    {
        var index = (int)Math.Floor((y + _scroll.Value) / _itemHeight);
        return index >= 0 && index < _items.Count ? index : -1;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs handled)
            handled.Handled = true;
        if (MaxScroll <= 0)
            return;
        var wanted = _scroll.Target - e.Delta / 120f * _itemHeight * 1.5f;
        // Pulling past either end stretches a little and springs back.
        if (wanted < 0 || wanted > MaxScroll)
            _scroll.Kick(Math.Sign(wanted - _scroll.Target) * Px(260));
        ScrollTo(wanted);
        Animator.Start(_step);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (CanFocus && TabStop)
            Focus();
        if (e.Button != MouseButtons.Left || IndexAt(e.Y) is not (>= 0 and var index))
            return;
        _press.Target = 1;
        Animator.Start(_step);
        SelectedIndex = index;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _press.Target = 0;
        Animator.Start(_step);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (HoverSelects && IndexAt(e.Y) is >= 0 and var index)
            SelectedIndex = index;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && IndexAt(e.Y) is >= 0 and var index)
            ItemClick?.Invoke(_items[index]!);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && IndexAt(e.Y) is >= 0 and var index)
            ItemDoubleClick?.Invoke(_items[index]!);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0)
            return;
        var page = Math.Max(1, Height / _itemHeight);
        int? index = e.KeyCode switch
        {
            Keys.Up => _selected - 1,
            Keys.Down => _selected + 1,
            Keys.PageUp => _selected - page,
            Keys.PageDown => _selected + page,
            Keys.Home => 0,
            Keys.End => _items.Count - 1,
            _ => null,
        };
        if (index is not { } wanted)
            return;
        SelectedIndex = Math.Clamp(wanted, 0, _items.Count - 1);
        e.Handled = true;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        // Typing a letter goes to the next item that starts with it.
        for (var i = 1; i <= _items.Count && !char.IsControl(e.KeyChar); i++)
        {
            var index = (_selected + i) % _items.Count;
            if (_items[index]?.ToString()?.StartsWith(e.KeyChar.ToString(), StringComparison.CurrentCultureIgnoreCase) != true)
                continue;
            SelectedIndex = index;
            e.Handled = true;
            return;
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _scroll.Snap(Math.Clamp(_scroll.Target, 0, MaxScroll));
        if (_selected >= 0)
            Reveal(_selected);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = Theme.Current;
        var scroll = _scroll.Value;
        if (_selected >= 0)
        {
            var inset = Px(4 - 2 * _press.Value);
            var drop = RectangleF.FromLTRB(inset, _top.Value - scroll + inset, Width - inset, _bottom.Value - scroll - inset);
            Glass.Paint(g, this, ref _surface, drop, Px(18), new GlassStyle(
                palette.Dark ? Theme.Mix(Color.White, palette.Accent, 0.55f) : Color.White, palette.Dark ? 0.2f : 0.72f)
            {
                Bezel = Px(9), Refraction = Px(14), Rim = palette.Dark ? 0.45f : 1,
                Shadow = palette.Dark ? 0.35f : 0.16f, ShadowSize = Px(4),
            });
            if (Focused && ShowFocusCues)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = Theme.RoundedRect(RectangleF.Inflate(drop, -Px(1.5f), -Px(1.5f)), Px(16.5f));
                using var pen = new Pen(palette.Muted, Px(1.5f));
                g.DrawPath(pen, path);
            }
        }
        else
        {
            Glass.PaintBehind(g, this);
        }

        for (var i = Math.Max(0, (int)(scroll / _itemHeight)); i < _items.Count; i++)
        {
            var row = new Rectangle(0, (int)MathF.Round(i * _itemHeight - scroll), Width, _itemHeight);
            if (row.Top >= Height)
                break;
            DrawItem?.Invoke(g, row, _items[i]!);
        }

        if (_bar.Value > 0.01f && MaxScroll > 0)
        {
            var length = Math.Max(Px(28), Height * Height / (float)(_items.Count * _itemHeight));
            var top = (Height - length) * Math.Clamp(scroll / MaxScroll, 0, 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.FillRounded(g, Color.FromArgb((int)(130 * Math.Clamp(_bar.Value, 0, 1)), palette.Muted),
                new RectangleF(Width - Px(5), top, Px(3), length), Px(1.5f));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _surface?.Dispose();
        base.Dispose(disposing);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ListAccessibility(this);

    /// <summary>Tells screen readers about the items, which are only painted.</summary>
    private sealed class ListAccessibility(GlassList list) : ControlAccessibleObject(list)
    {
        public override int GetChildCount() => list._items.Count;
        public override AccessibleObject? GetChild(int index) =>
            index >= 0 && index < list._items.Count ? new ItemAccessibility(list, this, index) : null;
        public override AccessibleObject? GetSelected() => GetChild(list._selected);
        public override AccessibleObject? GetFocused() => list.Focused ? GetSelected() : null;
    }

    private sealed class ItemAccessibility(GlassList list, AccessibleObject parent, int index) : AccessibleObject
    {
        public override AccessibleObject Parent => parent;
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override string? Name
        {
            get => index < list._items.Count ? list._items[index]?.ToString() : null;
            set { }
        }

        public override AccessibleStates State =>
            AccessibleStates.Selectable | AccessibleStates.Focusable
            | (index == list._selected ? AccessibleStates.Selected | (list.Focused ? AccessibleStates.Focused : 0) : 0);

        public override Rectangle Bounds => list.RectangleToScreen(
            new Rectangle(0, (int)(index * list._itemHeight - list.ScrollOffset), list.Width, list._itemHeight));

        public override void Select(AccessibleSelection flags) => list.SelectedIndex = index;
        public override void DoDefaultAction() => list.SelectedIndex = index;
    }
}
