using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static class UiTheme
{
    public static readonly Color Background = Color.FromArgb(27, 29, 28);
    public static readonly Color Surface = Color.FromArgb(35, 38, 36);
    public static readonly Color LineColor = Color.FromArgb(60, 64, 57);
    public static readonly Color Text = Color.FromArgb(240, 238, 230);
    public static readonly Color Muted = Color.FromArgb(172, 177, 167);
    public static readonly Color Accent = Color.FromArgb(196, 217, 145);
    public static readonly Color Hover = Color.FromArgb(46, 50, 45);
    public static readonly Color Selected = Color.FromArgb(48, 56, 41);
    public static readonly Color Disabled = Color.FromArgb(119, 125, 115);
    public static readonly Color AccentHover = Color.FromArgb(211, 227, 171);
    public static readonly Color AccentPressed = Color.FromArgb(175, 196, 125);

    public static int Unit(Control c, int value)
    {
        Form form = c.FindForm();
        Font font = form == null ? c.Font : form.Font;
        return Math.Max(1, (int)Math.Round(value * font.Height / 17F));
    }
    public static void Fill(Graphics g, Color color, Rectangle bounds)
    {
        using (Brush b = new SolidBrush(color)) g.FillRectangle(b, bounds);
    }
    public static void Line(Graphics g, Color color, int x1, int y1, int x2, int y2)
    {
        using (Pen p = new Pen(color)) g.DrawLine(p, x1, y1, x2, y2);
    }
    public static void Outline(Graphics g, Color color, Rectangle bounds, bool dotted)
    {
        if (bounds.Width <= 1 || bounds.Height <= 1) return;
        bounds.Width--;
        bounds.Height--;
        using (Pen p = new Pen(color)) {
            if (dotted) p.DashStyle = DashStyle.Dot;
            g.DrawRectangle(p, bounds);
        }
    }
    public static void TextIn(Graphics g, string text, Font font, Color color, Rectangle bounds, TextFormatFlags flags)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        TextRenderer.DrawText(g, text, font, bounds, color, flags | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
    public static string Ellipsis(Graphics g, string text, Font font, int width)
    {
        if (String.IsNullOrEmpty(text) || width <= 0) return "";
        TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        Size limit = new Size(Int32.MaxValue, Int32.MaxValue);
        if (TextRenderer.MeasureText(g, text, font, limit, flags).Width <= width) return text;
        if (TextRenderer.MeasureText(g, "…", font, limit, flags).Width > width) return "";
        int low = 0, high = text.Length;
        while (low < high) {
            int middle = (low + high + 1) / 2;
            if (TextRenderer.MeasureText(g, text.Substring(0, middle) + "…", font, limit, flags).Width <= width) low = middle;
            else high = middle - 1;
        }
        if (low > 0 && Char.IsHighSurrogate(text[low - 1])) low--;
        return text.Substring(0, low).TrimEnd() + "…";
    }
    public static void Pill(Graphics g, Color color, Rectangle bounds)
    {
        if (bounds.Width < 2 || bounds.Height < 2) return;
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = new GraphicsPath()) {
            int d = Math.Min(bounds.Width, bounds.Height) - 1;
            if (bounds.Width >= bounds.Height) {
                path.AddArc(bounds.X, bounds.Y, d, d, 90, 180);
                path.AddArc(bounds.Right - d - 1, bounds.Y, d, d, 270, 180);
            }
            else {
                path.AddArc(bounds.X, bounds.Y, d, d, 180, 180);
                path.AddArc(bounds.X, bounds.Bottom - d - 1, d, d, 0, 180);
            }
            path.CloseFigure();
            using (Brush brush = new SolidBrush(color)) g.FillPath(brush, path);
        }
        g.SmoothingMode = old;
    }
    public static TableLayoutPanel Grid(params float[] widths)
    {
        TableLayoutPanel grid = new TableLayoutPanel {
            Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Background,
            ColumnCount = widths.Length, RowCount = 1, TabStop = false
        };
        foreach (float width in widths)
            grid.ColumnStyles.Add(new ColumnStyle(width < 0 ? SizeType.Percent : SizeType.Absolute, Math.Abs(width)));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return grid;
    }
}

// Single-line labels reserve their own bounds, including when a title is very long.
sealed class UiLabel : Label
{
    public bool Wrap { get; set; }
    public UiLabel() { AutoSize = false; UseMnemonic = false; TabStop = false; }
    protected override void OnPaint(PaintEventArgs e)
    {
        TextFormatFlags flags = TextFormatFlags.EndEllipsis;
        flags |= Wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine;
        if (TextAlign == ContentAlignment.MiddleLeft || TextAlign == ContentAlignment.MiddleRight || TextAlign == ContentAlignment.MiddleCenter)
            flags |= TextFormatFlags.VerticalCenter;
        if (TextAlign == ContentAlignment.MiddleRight || TextAlign == ContentAlignment.TopRight) flags |= TextFormatFlags.Right;
        if (TextAlign == ContentAlignment.MiddleCenter || TextAlign == ContentAlignment.TopCenter) flags |= TextFormatFlags.HorizontalCenter;
        Rectangle bounds = ClientRectangle;
        bounds.Width = Math.Max(0, bounds.Width - UiTheme.Unit(this, 2));
        string text = Wrap ? Text : UiTheme.Ellipsis(e.Graphics, Text, Font, bounds.Width);
        UiTheme.TextIn(e.Graphics, text, Font, Enabled ? ForeColor : UiTheme.Disabled, bounds, flags);
    }
}

sealed class UiMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return UiTheme.Surface; } }
    public override Color MenuBorder { get { return UiTheme.LineColor; } }
    public override Color MenuItemBorder { get { return UiTheme.LineColor; } }
    public override Color MenuItemSelected { get { return UiTheme.Hover; } }
    public override Color MenuItemSelectedGradientBegin { get { return UiTheme.Hover; } }
    public override Color MenuItemSelectedGradientEnd { get { return UiTheme.Hover; } }
    public override Color ImageMarginGradientBegin { get { return UiTheme.Surface; } }
    public override Color ImageMarginGradientMiddle { get { return UiTheme.Surface; } }
    public override Color ImageMarginGradientEnd { get { return UiTheme.Surface; } }
}

sealed class UiTitle : Control
{
    readonly Font body;
    public UiTitle(Font body)
    {
        this.body = body;
        TabStop = false;
        BackColor = UiTheme.Background;
        AccessibleName = "Üstte, pencere kontrolü";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        int mark = UiTheme.Unit(this, 24);
        int wordLeft = mark + UiTheme.Unit(this, 8);
        int wordWidth = UiTheme.Unit(this, 104);
        int subtitleLeft = wordLeft + wordWidth;
        TextFormatFlags f = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        e.Graphics.DrawImage(AppVisuals.Mark, new Rectangle(0, (Height - mark) / 2, mark, mark));
        UiTheme.TextIn(e.Graphics, "ÜSTTE", Font, UiTheme.Text, new Rectangle(wordLeft, 0, wordWidth, Height), f);
        UiTheme.TextIn(e.Graphics, "Pencere kontrolü", body, UiTheme.Muted,
            new Rectangle(subtitleLeft, 0, Math.Max(0, Width - subtitleLeft), Height), f | TextFormatFlags.EndEllipsis);
    }
}

sealed class UiButton : Button
{
    bool hot, down;
    public bool Filled { get; set; }
    public bool Quiet { get; set; }
    public UiButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        AutoSize = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Color bg = Quiet ? UiTheme.Background : UiTheme.Surface;
        Color fg = Enabled ? UiTheme.Text : UiTheme.Disabled;
        if (Enabled) {
            if (Filled) {
                bg = down ? UiTheme.AccentPressed : hot ? UiTheme.AccentHover : UiTheme.Accent;
                fg = UiTheme.Background;
            }
            else if (down) bg = UiTheme.LineColor;
            else if (hot) bg = UiTheme.Hover;
        }
        UiTheme.Fill(e.Graphics, bg, ClientRectangle);
        if (!Quiet && !Filled) UiTheme.Outline(e.Graphics, UiTheme.LineColor, ClientRectangle, false);
        Rectangle text = ClientRectangle;
        text.Inflate(-UiTheme.Unit(this, 8), 0);
        UiTheme.TextIn(e.Graphics, Text, Font, fg, text,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && Enabled) {
            Rectangle focus = ClientRectangle;
            focus.Inflate(-UiTheme.Unit(this, 3), -UiTheme.Unit(this, 3));
            UiTheme.Outline(e.Graphics, Filled ? UiTheme.Background : UiTheme.Accent, focus, false);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) down = false; base.OnMouseCaptureChanged(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) down = true; base.OnKeyDown(e); Invalidate(); }
    protected override void OnKeyUp(KeyEventArgs e) { down = false; Invalidate(); base.OnKeyUp(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { down = false; base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { down = false; base.OnEnabledChanged(e); Invalidate(); }
}

sealed class UiToggle : CheckBox
{
    bool hot, down;
    public UiToggle()
    {
        AutoSize = false;
        AutoCheck = true;
        FlatStyle = FlatStyle.Flat;
        BackColor = UiTheme.Background;
        AccessibleRole = AccessibleRole.CheckButton;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        UiTheme.Fill(e.Graphics, BackColor, ClientRectangle);
        int w = UiTheme.Unit(this, 36), h = UiTheme.Unit(this, 20);
        Rectangle track = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
        Color fill = Enabled && Checked ? UiTheme.Accent : hot && Enabled ? UiTheme.Disabled : UiTheme.LineColor;
        if (down && Enabled) fill = Checked ? UiTheme.AccentPressed : UiTheme.Muted;
        UiTheme.Pill(e.Graphics, fill, track);
        int inset = UiTheme.Unit(this, 3), thumb = h - 2 * inset;
        UiTheme.Pill(e.Graphics, !Enabled ? UiTheme.Disabled : Checked ? UiTheme.Background : UiTheme.Text,
            new Rectangle(Checked ? track.Right - inset - thumb : track.Left + inset, track.Top + inset, thumb, thumb));
        if (Focused && Enabled) {
            Rectangle focus = track;
            focus.Inflate(UiTheme.Unit(this, 4), UiTheme.Unit(this, 4));
            UiTheme.Outline(e.Graphics, UiTheme.Accent, focus, false);
        }
    }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) down = false; base.OnMouseCaptureChanged(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) down = true; base.OnKeyDown(e); Invalidate(); }
    protected override void OnKeyUp(KeyEventArgs e) { down = false; Invalidate(); base.OnKeyUp(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { down = false; base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { down = false; base.OnEnabledChanged(e); Invalidate(); }
}

sealed class UiWindowList : Control
{
    public sealed class ItemCollection : System.Collections.ObjectModel.Collection<Item>
    {
        readonly UiWindowList owner;
        internal ItemCollection(UiWindowList owner) { this.owner = owner; }
        protected override void InsertItem(int index, Item item)
        {
            if (item == null) throw new ArgumentNullException("item");
            owner.ChangeItems(delegate { base.InsertItem(index, item); });
        }
        protected override void SetItem(int index, Item item)
        {
            if (item == null) throw new ArgumentNullException("item");
            owner.ChangeItems(delegate { base.SetItem(index, item); });
        }
        protected override void RemoveItem(int index)
        { owner.ChangeItems(delegate { base.RemoveItem(index); }); }
        protected override void ClearItems()
        { owner.ChangeItems(delegate { base.ClearItems(); }); }
    }
    public ItemCollection Items { get; private set; }
    public Func<IntPtr, bool> IsPinned { get; set; }
    public event EventHandler SelectedIndexChanged;
    int selected = -1, offset, updates, savedIndex, wheelRemainder, dragY, dragOffset;
    Item savedItem;
    bool dragging, barHot;
    int hovered = -1;
    int RowHeight { get { return UiTheme.Unit(this, 48); } }
    int MaximumOffset { get { return (int)Math.Min(int.MaxValue, Math.Max(0L, (long)Items.Count * RowHeight - ClientSize.Height)); } }
    int BarWidth { get { return MaximumOffset > 0 ? UiTheme.Unit(this, 16) : 0; } }
    Rectangle Track { get { return new Rectangle(ClientSize.Width - BarWidth, 0, BarWidth, ClientSize.Height); } }
    Rectangle Thumb
    {
        get
        {
            Rectangle track = Track;
            if (track.Width <= 0 || track.Height <= 0) return Rectangle.Empty;
            int h = Math.Min(track.Height, Math.Max(UiTheme.Unit(this, 24),
                (int)((long)track.Height * track.Height / ((long)Items.Count * RowHeight))));
            int y = (int)((long)offset * (track.Height - h) / MaximumOffset);
            int w = Math.Min(track.Width, UiTheme.Unit(this, 6));
            return new Rectangle(track.Left + (track.Width - w) / 2, y, w, h);
        }
    }
    public Item SelectedItem { get { return Items != null && selected >= 0 && selected < Items.Count ? Items[selected] : null; } }
    public int SelectedIndex
    {
        get { return selected; }
        set
        {
            if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException("value");
            if (selected == value) return;
            Item old = SelectedItem; int oldIndex = selected;
            selected = value; EnsureVisible(); Repaint(); Notify(old, oldIndex);
        }
    }
    public UiWindowList()
    {
        Items = new ItemCollection(this);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true; BackColor = UiTheme.Surface; ForeColor = UiTheme.Text;
        AccessibleRole = AccessibleRole.List;
    }
    public void BeginUpdate()
    {
        if (updates++ == 0) { savedItem = SelectedItem; savedIndex = selected; }
    }
    public void EndUpdate()
    {
        if (updates == 0 || --updates != 0) return;
        Item old = savedItem; int oldIndex = savedIndex; savedItem = null;
        SetOffset(offset); EnsureVisible(); Invalidate(); Notify(old, oldIndex);
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }
    void Notify(Item old, int oldIndex)
    {
        if (updates != 0 || (oldIndex == selected && Object.ReferenceEquals(old, SelectedItem))) return;
        EventHandler handler = SelectedIndexChanged;
        if (handler != null) handler(this, EventArgs.Empty);
        if (IsHandleCreated) {
            AccessibilityNotifyClients(AccessibleEvents.Selection, selected);
            AccessibilityNotifyClients(AccessibleEvents.Focus, selected);
        }
    }
    void ChangeItems(Action change)
    {
        Item old = SelectedItem; int oldIndex = selected;
        change();
        hovered = -1;
        selected = old == null ? -1 : Items.IndexOf(old);
        if (old != null && selected < 0) selected = Math.Min(oldIndex, Items.Count - 1);
        SetOffset(offset); Repaint(); Notify(old, oldIndex);
        if (IsHandleCreated && updates == 0) AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }
    void Repaint() { if (updates == 0) Invalidate(); }
    void SetOffset(long value)
    {
        int next = (int)Math.Max(0L, Math.Min((long)MaximumOffset, value));
        if (offset == next) return;
        offset = next; hovered = -1; Repaint();
    }
    void EnsureVisible()
    {
        if (selected < 0) return;
        long top = (long)selected * RowHeight, bottom = top + RowHeight;
        if (top < offset) SetOffset(top);
        else if (bottom > (long)offset + ClientSize.Height)
            SetOffset(ClientSize.Height < RowHeight ? top : bottom - ClientSize.Height);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        UiTheme.Fill(e.Graphics, UiTheme.Surface, ClientRectangle);
        int h = RowHeight, width = Math.Max(0, ClientSize.Width - BarWidth);
        TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping;
        if (Items.Count == 0)
        {
            int line = UiTheme.Unit(this, 24), y = Math.Max(0, (ClientSize.Height - line * 3) / 2);
            TextFormatFlags centered = flags | TextFormatFlags.HorizontalCenter;
            UiTheme.TextIn(e.Graphics, "Henüz pencere yok", Font, UiTheme.Text, new Rectangle(0, y, width, line), centered);
            UiTheme.TextIn(e.Graphics, "Bir pencere açın,", Font, UiTheme.Muted, new Rectangle(0, y + line, width, line), centered);
            UiTheme.TextIn(e.Graphics, "ardından Yenile'yi seçin.", Font, UiTheme.Muted, new Rectangle(0, y + line * 2, width, line), centered);
        }
        int first = offset / h;
        for (int i = first, y = -(offset % h); i < Items.Count && y < ClientSize.Height; i++, y += h)
        {
            Rectangle row = new Rectangle(0, y, width, h);
            Rectangle clip = Rectangle.Intersect(row, ClientRectangle);
            if (clip.Width <= 0 || clip.Height <= 0) continue;
            GraphicsState state = e.Graphics.Save();
            e.Graphics.SetClip(clip, CombineMode.Intersect);
            Item item = Items[i]; bool chosen = i == selected;
            bool pinned = IsPinned != null && IsPinned(item.Handle);
            UiTheme.Fill(e.Graphics, chosen ? UiTheme.Selected : Enabled && i == hovered ? UiTheme.Hover : UiTheme.Surface, row);
            if (chosen) UiTheme.Fill(e.Graphics, Enabled ? UiTheme.Accent : UiTheme.Disabled,
                new Rectangle(0, y + UiTheme.Unit(this, 12), UiTheme.Unit(this, 3), h - UiTheme.Unit(this, 24)));
            int inset = UiTheme.Unit(this, 14), badge = pinned ? UiTheme.Unit(this, 58) : 0;
            Rectangle text = new Rectangle(inset, y, Math.Max(0, width - inset * 2 - badge), h);
            if (text.Width > 0) UiTheme.TextIn(e.Graphics, item.Name ?? "", Font, Enabled ? UiTheme.Text : UiTheme.Disabled, text, flags);
            if (pinned && width > inset * 2 + badge)
                UiTheme.TextIn(e.Graphics, "Sabit", Font, Enabled ? UiTheme.Accent : UiTheme.Disabled,
                    new Rectangle(width - badge - inset, y, badge, h), flags | TextFormatFlags.Right);
            if (Focused && chosen)
            {
                Rectangle focus = row; focus.Inflate(-UiTheme.Unit(this, 5), -UiTheme.Unit(this, 4));
                UiTheme.Outline(e.Graphics, UiTheme.Accent, focus, false);
            }
            e.Graphics.Restore(state);
        }
        if (BarWidth > 0)
        {
            UiTheme.Fill(e.Graphics, UiTheme.Surface, Track);
            UiTheme.Pill(e.Graphics, dragging ? UiTheme.Accent : barHot ? UiTheme.Text : UiTheme.Disabled, Thumb);
        }
        if (Focused && selected < 0) UiTheme.Outline(e.Graphics, UiTheme.Accent, ClientRectangle, false);
        base.OnPaint(e);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !ClientRectangle.Contains(e.Location)) return;
        Focus();
        if (BarWidth > 0 && Track.Contains(e.Location))
        {
            Rectangle thumb = Thumb;
            if (e.Y >= thumb.Top && e.Y < thumb.Bottom)
            { dragging = true; dragY = e.Y; dragOffset = offset; Capture = true; Invalidate(); }
            else SetOffset((long)offset + (e.Y < thumb.Top ? -1L : 1L) * Math.Max(1, ClientSize.Height));
            return;
        }
        int index = (int)(((long)e.Y + offset) / RowHeight);
        if (index >= 0 && index < Items.Count) SelectedIndex = index;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int travel = Track.Height - Thumb.Height;
        if (dragging && travel > 0) SetOffset(dragOffset + ((long)e.Y - dragY) * MaximumOffset / travel);
        bool overBar = BarWidth > 0 && Track.Contains(e.Location);
        int next = !overBar && ClientRectangle.Contains(e.Location) ? (e.Y + offset) / RowHeight : -1;
        if (next >= Items.Count) next = -1;
        if (hovered != next || barHot != overBar) { hovered = next; barHot = overBar; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e)
    { base.OnMouseLeave(e); hovered = -1; barHot = false; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && dragging) { dragging = false; Capture = false; Invalidate(); }
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    { base.OnMouseCaptureChanged(e); if (!Capture) { dragging = false; Invalidate(); } }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        wheelRemainder += e.Delta; int steps = wheelRemainder / 120; wheelRemainder %= 120;
        int lines = SystemInformation.MouseWheelScrollLines;
        long distance = lines < 0 ? Math.Max(1, ClientSize.Height) : (long)lines * RowHeight;
        SetOffset((long)offset - steps * distance);
    }
    protected override bool IsInputKey(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        return key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End ||
            key == Keys.PageUp || key == Keys.PageDown || base.IsInputKey(keyData);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (e.Handled || Items.Count == 0) return;
        int next = selected, page = Math.Max(1, ClientSize.Height / RowHeight);
        switch (e.KeyCode)
        {
            case Keys.Up: next = selected < 0 ? Items.Count - 1 : selected - 1; break;
            case Keys.Down: next = selected < 0 ? 0 : selected + 1; break;
            case Keys.Home: next = 0; break;
            case Keys.End: next = Items.Count - 1; break;
            case Keys.PageUp: next = selected < 0 ? 0 : selected - page; break;
            case Keys.PageDown: next = selected < 0 ? 0 : selected + page; break;
            default: return;
        }
        SelectedIndex = Math.Max(0, Math.Min(Items.Count - 1, next)); EnsureVisible();
        e.Handled = true; e.SuppressKeyPress = true;
    }
    protected override void OnResize(EventArgs e)
    { base.OnResize(e); if (Items != null) { SetOffset(offset); Repaint(); } }
    protected override void OnFontChanged(EventArgs e)
    { base.OnFontChanged(e); if (Items != null) { SetOffset(offset); EnsureVisible(); Repaint(); } }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnChangeUICues(UICuesEventArgs e) { base.OnChangeUICues(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override AccessibleObject CreateAccessibilityInstance() { return new ListAccess(this); }
    sealed class ListAccess : ControlAccessibleObject
    {
        readonly UiWindowList list;
        internal ListAccess(UiWindowList list) : base(list) { this.list = list; }
        public override int GetChildCount() { return list.Items.Count; }
        public override AccessibleObject GetChild(int index)
        { return index >= 0 && index < list.Items.Count ? new RowAccess(list, list.Items[index]) : null; }
        public override AccessibleObject GetSelected() { return GetChild(list.SelectedIndex); }
        public override AccessibleObject GetFocused() { return list.Focused ? GetSelected() : null; }
    }
    sealed class RowAccess : AccessibleObject
    {
        readonly UiWindowList list;
        readonly Item item;
        // Resolve the exact Item each time. A retained object must never select a replacement row.
        internal RowAccess(UiWindowList list, Item item) { this.list = list; this.item = item; }
        int Index { get { return list.IsDisposed ? -1 : list.Items.IndexOf(item); } }
        public override AccessibleObject Parent { get { return list.AccessibilityObject; } }
        public override AccessibleRole Role { get { return AccessibleRole.ListItem; } }
        public override string Name { get { return item.Name ?? ""; } set { } }
        public override string Description { get { return list.IsPinned != null && list.IsPinned(item.Handle) ? "Sabit pencere" : "Pencere"; } }
        public override string DefaultAction { get { return "Seç"; } }
        public override Rectangle Bounds
        {
            get {
                int index = Index;
                if (index < 0 || !list.IsHandleCreated) return Rectangle.Empty;
                Rectangle row = new Rectangle(0, index * list.RowHeight - list.offset, list.Width - list.BarWidth, list.RowHeight);
                Rectangle visible = Rectangle.Intersect(list.ClientRectangle, row);
                return visible.IsEmpty ? Rectangle.Empty : list.RectangleToScreen(visible);
            }
        }
        public override AccessibleStates State
        {
            get {
                int index = Index;
                if (index < 0) return AccessibleStates.Unavailable | AccessibleStates.Offscreen;
                AccessibleStates state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (!list.Enabled) state |= AccessibleStates.Unavailable;
                if (Bounds.IsEmpty || !list.Visible) state |= AccessibleStates.Offscreen;
                if (index == list.SelectedIndex) state |= AccessibleStates.Selected | (list.Focused ? AccessibleStates.Focused : AccessibleStates.None);
                return state;
            }
        }
        public override void DoDefaultAction() { Select(AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection); }
        public override void Select(AccessibleSelection flags)
        {
            int index = Index;
            if (index < 0 || !list.Enabled) return;
            if ((flags & AccessibleSelection.TakeFocus) != 0) list.Focus();
            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0) list.SelectedIndex = index;
        }
    }
}

sealed class UiSlider : Control
{
    int value = 85;
    bool dragging, hot;
    public event EventHandler ValueChanged;
    public int Value
    {
        get { return value; }
        set {
            if (value < 20 || value > 100) throw new ArgumentOutOfRangeException("value");
            if (this.value == value) return;
            this.value = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            EventHandler handler = ValueChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
    public UiSlider()
    {
        TabStop = true;
        BackColor = UiTheme.Background;
        AccessibleRole = AccessibleRole.Slider;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        UiTheme.Fill(e.Graphics, BackColor, ClientRectangle);
        int inset = UiTheme.Unit(this, 10), length = Math.Max(1, Width - inset * 2);
        int x = inset + (int)Math.Round(length * (Value - 20) / 80.0), y = Height / 2;
        int thickness = UiTheme.Unit(this, 3);
        UiTheme.Fill(e.Graphics, UiTheme.LineColor, new Rectangle(inset, y - thickness / 2, length, thickness));
        UiTheme.Fill(e.Graphics, Enabled ? UiTheme.Accent : UiTheme.Disabled,
            new Rectangle(inset, y - thickness / 2, Math.Max(0, x - inset), thickness));
        int w = UiTheme.Unit(this, 6), h = UiTheme.Unit(this, 18);
        Color thumb = !Enabled ? UiTheme.Disabled : dragging || hot ? UiTheme.Text : UiTheme.Accent;
        UiTheme.Fill(e.Graphics, thumb, new Rectangle(x - w / 2, y - h / 2, w, h));
        if (Focused && Enabled) {
            Rectangle focus = ClientRectangle;
            focus.Inflate(-UiTheme.Unit(this, 2), -UiTheme.Unit(this, 2));
            UiTheme.Outline(e.Graphics, UiTheme.Accent, focus, false);
        }
    }
    void FromMouse(int x)
    {
        int inset = UiTheme.Unit(this, 10), length = Math.Max(1, Width - 2 * inset);
        double position = Math.Max(0.0, Math.Min(1.0, (x - inset) / (double)length));
        Value = 20 + (int)Math.Round(80 * position);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();
        dragging = true;
        Capture = true;
        FromMouse(e.X);
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging && Capture) FromMouse(e.X); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging && e.Button == MouseButtons.Left) {
            FromMouse(e.X);
            dragging = false;
            Capture = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) dragging = false; base.OnMouseCaptureChanged(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode) {
            case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
            case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: return true;
        }
        return base.IsInputKey(keyData);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        int next = Value;
        switch (e.KeyCode) {
            case Keys.Left: case Keys.Down: next--; break;
            case Keys.Right: case Keys.Up: next++; break;
            case Keys.Home: next = 20; break;
            case Keys.End: next = 100; break;
            case Keys.PageUp: next += 10; break;
            case Keys.PageDown: next -= 10; break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
        e.SuppressKeyPress = true;
        Value = Math.Max(20, Math.Min(100, next));
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) Capture = false; base.OnEnabledChanged(e); Invalidate(); }
    protected override AccessibleObject CreateAccessibilityInstance() { return new SliderAccess(this); }
    sealed class SliderAccess : ControlAccessibleObject
    {
        readonly UiSlider slider;
        public SliderAccess(UiSlider slider) : base(slider) { this.slider = slider; }
        public override AccessibleRole Role { get { return AccessibleRole.Slider; } }
        public override string Value
        {
            get { return slider.Value + "%"; }
            set {
                int parsed;
                if (slider.Enabled && value != null && Int32.TryParse(value.Trim().TrimEnd('%'), out parsed))
                    slider.Value = Math.Max(20, Math.Min(100, parsed));
            }
        }
    }
}
