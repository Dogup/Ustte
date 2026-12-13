using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

sealed class PickIdentity
{
    internal readonly IntPtr Handle;
    internal readonly uint Pid, Tid;
    internal bool Invalidated;
    internal PickIdentity(IntPtr h, uint pid, uint tid) { Handle = h; Pid = pid; Tid = tid; }
    internal static PickIdentity Read(IntPtr h)
    {
        uint pid; uint tid = Native.GetWindowThreadProcessId(h, out pid);
        if (tid == 0) throw Native.Error("Seçim kimliği okunamadı");
        return new PickIdentity(h, pid, tid);
    }
    internal bool Matches()
    {
        uint pid;
        return !Invalidated && Native.IsWindow(Handle) && Tid != 0
            && Native.GetWindowThreadProcessId(Handle, out pid) == Tid && pid == Pid;
    }
}

static class InteractionNative
{
    internal delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder text, int count);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, uint attribute, out int value, int size);
    [DllImport("gdi32.dll", SetLastError = true)] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr h, IntPtr region);
    [DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr region, int x, int y);
    [DllImport("gdi32.dll", SetLastError = true)] static extern bool DeleteObject(IntPtr value);
    [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr h, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] internal static extern IntPtr GetCapture();
    static readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
    internal static bool Allowed(Manager manager, IntPtr h)
    {
        uint pid;
        if (h == IntPtr.Zero || Native.GetWindowThreadProcessId(h, out pid) == 0 || pid == ownPid) return false;
        if (!manager.Eligible(h) || Native.IsIconic(h)) return false;
        StringBuilder name = new StringBuilder(128);
        if (GetClassName(h, name, name.Capacity) == 0) return false;
        string c = name.ToString();
        if (c == "#32768" || c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;
        try { int cloaked; if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false; }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        return true;
    }
    static bool Contains(IntPtr h, Point point)
    {
        Rectangle bounds = Native.Bounds(h);
        if (!bounds.Contains(point)) return false;
        IntPtr region = CreateRectRgn(0, 0, 0, 0);
        if (region == IntPtr.Zero) throw Native.Error("Seçim bölgesi oluşturulamadı");
        try {
            int kind = GetWindowRgn(h, region);
            return kind == 0 || PtInRegion(region, point.X - bounds.Left, point.Y - bounds.Top);
        }
        finally { if (!DeleteObject(region)) throw Native.Error("Seçim bölgesi bırakılamadı"); }
    }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    static bool VisibleSurface(IntPtr h)
    {
        if (!IsWindowVisible(h) || Native.IsIconic(h)) return false;
        try {
            int cloaked;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false;
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        return true;
    }
    internal static IntPtr Candidate(Manager manager, Point point, params IntPtr[] ignored)
    {
        HashSet<IntPtr> seen = new HashSet<IntPtr>();
        for (IntPtr h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero && seen.Add(h); h = Native.GetWindow(h, 2)) {
            bool skip = false;
            for (int i = 0; i < ignored.Length; i++) if (h == ignored[i]) { skip = true; break; }
            if (skip || !VisibleSurface(h)) continue;
            try {
                if (!Contains(h, point)) continue;
                // The first actual surface blocks everything beneath it, including
                // when it belongs to this process or is otherwise ineligible.
                return Allowed(manager, h) ? h : IntPtr.Zero;
            }
            catch (System.ComponentModel.Win32Exception) { if (Native.IsWindow(h)) throw; }
        }
        return IntPtr.Zero;
    }
}

sealed class PickerButton : Button
{
    bool hot, keyPressed;
    readonly Action<bool> begin;
    Point origin;
    bool transferred, queued;
    internal PickerButton(Action<bool> begin)
    {
        this.begin = begin; Text = AccessibleName = "Pencere seç";
        AccessibleDescription = "Sürükleyerek seçin veya Enter ve ardından hedef pencereye tıklayın. Esc iptal.";
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
        BackColor = UiTheme.Surface; ForeColor = UiTheme.Text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Space) { keyPressed = true; Invalidate(); } };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Color foreground = Enabled ? UiTheme.Background : UiTheme.Disabled;
        Color fill = !Enabled ? UiTheme.Surface : Capture || keyPressed ? UiTheme.AccentPressed : hot ? UiTheme.AccentHover : UiTheme.Accent;
        UiTheme.Fill(e.Graphics, fill, ClientRectangle);
        int x = UiTheme.Unit(this, 24), y = Height / 2, r = UiTheme.Unit(this, 5);
        int tick = UiTheme.Unit(this, 3);
        using (Pen p = new Pen(foreground)) {
            e.Graphics.DrawRectangle(p, x - r, y - r, r * 2, r * 2);
            e.Graphics.DrawLine(p, x - r - tick, y, x + r + tick, y);
            e.Graphics.DrawLine(p, x, y - r - tick, x, y + r + tick);
        }
        UiTheme.TextIn(e.Graphics, Text, Font, foreground,
            new Rectangle(x * 2 - UiTheme.Unit(this, 4), 0, Math.Max(0, Width - x * 2 - UiTheme.Unit(this, 8)), Height),
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && Enabled) {
            Rectangle focus = ClientRectangle; focus.Inflate(-UiTheme.Unit(this, 4), -UiTheme.Unit(this, 4));
            UiTheme.Outline(e.Graphics, UiTheme.Background, focus, false);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { keyPressed = false; base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { keyPressed = false; base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnKeyUp(KeyEventArgs e) { keyPressed = false; base.OnKeyUp(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { transferred = false; origin = e.Location; base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Size d = SystemInformation.DragSize;
        if (Capture && !transferred && e.Button == MouseButtons.Left
            && (Math.Abs(e.X - origin.X) >= d.Width / 2 || Math.Abs(e.Y - origin.Y) >= d.Height / 2)) {
            // Keep button capture until the deferred handoff actually runs.
            transferred = true; QueueBegin(true);
        }
    }
    protected override void OnClick(EventArgs e) { if (!transferred) { base.OnClick(e); QueueBegin(false); } }
    void QueueBegin(bool drag)
    {
        if (queued || IsDisposed || !IsHandleCreated) return;
        queued = true;
        // Button/Control finish their mouse-up capture cleanup AFTER OnClick.
        // Transfer capture only after that native message has unwound.
        BeginInvoke(new MethodInvoker(delegate {
            queued = false;
            if (IsDisposed || !IsHandleCreated || !Enabled || !Visible) return;
            Form owner = FindForm();
            // A queued click must not reclaim focus after the user switched away.
            if (owner == null || owner.IsDisposed || !owner.IsHandleCreated
                || Native.GetForegroundWindow() != owner.Handle) return;
            if (Capture) Capture = false;
            // A release before dispatch safely falls back to click-to-select.
            begin(drag && (Control.MouseButtons & MouseButtons.Left) != 0);
        }));
    }
    protected override void OnKeyDown(KeyEventArgs e) { transferred = false; base.OnKeyDown(e); }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Enter) { transferred = false; OnClick(EventArgs.Empty); return true; }
        return base.ProcessDialogKey(keyData);
    }
}

sealed class PickAdornment : Form
{
    readonly Font helpFont = new Font("Segoe UI", 10F);
    bool outlined;
    internal PickAdornment(bool border)
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; BackColor = border ? UiTheme.Accent : UiTheme.Surface;
        if (!border) Controls.Add(new UiLabel {
            Text = "Seç: tıkla / bırak   ·   Esc: iptal", Dock = DockStyle.Fill,
            ForeColor = UiTheme.Text, BackColor = UiTheme.Surface, TextAlign = ContentAlignment.MiddleCenter,
            Font = helpFont, UseMnemonic = false
        });
    }
    protected override void Dispose(bool disposing)
    { base.Dispose(disposing); if (disposing) helpFont.Dispose(); }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x080000A0; return p; }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
        if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }
        base.WndProc(ref m);
    }
    internal void ClearOutline()
    {
        if (!outlined && Region != null) return;
        Region empty = new Region(); empty.MakeEmpty();
        Region old = Region; Region = empty; outlined = false;
        if (old != null) old.Dispose();
    }
    internal void Outline(Rectangle bounds)
    {
        if (outlined && Bounds == bounds && Region != null) return;
        Bounds = bounds;
        Region ring = new Region(new Rectangle(Point.Empty, bounds.Size));
        if (bounds.Width > 4 && bounds.Height > 4) ring.Exclude(new Rectangle(2, 2, bounds.Width - 4, bounds.Height - 4));
        Region old = Region; Region = ring; outlined = true;
        if (old != null) old.Dispose();
    }
}

sealed class InteractionPicker : Form
{
    readonly Manager manager;
    readonly Action<PickIdentity> picked;
    readonly Action<string> report;
    readonly Action ended;
    readonly Timer pulse = new Timer { Interval = 40 };
    readonly PickAdornment frame = new PickAdornment(true), help = new PickAdornment(false);
    readonly Dictionary<IntPtr, PickIdentity> identities = new Dictionary<IntPtr, PickIdentity>();
    readonly HashSet<IntPtr> destroyed = new HashSet<IntPtr>();
    readonly InteractionNative.WinEventProc lifetime;
    // A failed native unhook must retain its callback until process exit.
    // Disposed callbacks immediately return because cleaned is already true.
    static readonly Dictionary<IntPtr, InteractionNative.WinEventProc> retainedHooks = new Dictionary<IntPtr, InteractionNative.WinEventProc>();
    IntPtr hook;
    PickIdentity hover;
    DateTime deadline;
    bool started, finishing, cleaned, pressed, checkQueued;
    readonly Action<string> diagnostic;
    string cleanupError;
    internal bool Cleaned { get { return cleaned && hook == IntPtr.Zero && frame.IsDisposed && help.IsDisposed && !Capture; } }
    internal string CancellationReason { get; private set; }
    internal InteractionPicker(Manager manager, Action<PickIdentity> picked, Action<string> report, Action ended, Action<string> diagnostic = null)
    {
        this.manager = manager; this.picked = picked; this.report = report; this.ended = ended;
        this.diagnostic = diagnostic;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; Bounds = SystemInformation.VirtualScreen;
        BackColor = Color.Black; Opacity = 1.0 / 255.0; Cursor = Cursors.Cross; KeyPreview = true;
        lifetime = delegate(IntPtr source, uint ev, IntPtr h, int obj, int child, uint thread, uint time) {
            if (cleaned || obj != 0 || child != 0 || h == IntPtr.Zero) return;
            destroyed.Add(h); PickIdentity identity;
            if (identities.TryGetValue(h, out identity)) identity.Invalidated = true;
        };
        pulse.Tick += delegate {
            try {
                if (ValidateInteraction()) UpdatePoint(Native.Cursor());
            }
            catch (Exception error) { Complete(null, error.Message); }
        };
    }
    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80; return p; }
    }
    internal void Start(bool drag)
    {
        if (started || finishing || cleaned) throw new InvalidOperationException("Bu seçim oturumu yeniden başlatılamaz.");
        pressed = drag; deadline = DateTime.UtcNow.AddSeconds(30);
        try {
            // Destruction notifications only; no mouse or keyboard hooks.
            hook = InteractionNative.SetWinEventHook(0x8001, 0x8001, IntPtr.Zero, lifetime, 0, 0, 0);
            if (hook == IntPtr.Zero) throw Native.Error("Seçim kimlik izleyicisi başlatılamadı");
            Show();
            Rectangle area = Screen.FromPoint(Native.Cursor()).WorkingArea;
            help.Bounds = MiniBar.Constrain(new Rectangle(area.Left + (area.Width - 360) / 2, area.Top + 16, 360, 28), area, false);
            frame.ClearOutline();
            // Create/show all owned HWNDs before establishing the input session.
            // Hover only changes the existing frame's bounds/region afterwards.
            help.Show(this); frame.Show(this);
            Activate();
            if (Native.GetForegroundWindow() != Handle) Native.SetForegroundWindow(Handle);
            if (Native.GetForegroundWindow() != Handle)
                throw new InvalidOperationException("Seçim odağı alınamadı; yeniden deneyin.");
            Capture = true;
            if (InteractionNative.GetCapture() != Handle)
                throw new InvalidOperationException("Seçim için fare yakalanamadı.");
            started = true;
            Trace(drag ? "start-drag" : "start-click");
            UpdatePoint(Native.Cursor());
            if (ValidateInteraction()) pulse.Start();
        }
        catch { Dispose(); throw; }
    }
    void Trace(string state)
    {
        // Opt-in state tokens only: no titles, HWNDs, coordinates or desktop data.
        if (diagnostic == null) return;
        try { diagnostic(state); } catch (Exception) { }
    }
    bool ValidateInteraction()
    {
        if (!started || finishing || cleaned || !IsHandleCreated) return false;
        if (DateTime.UtcNow >= deadline) {
            Trace("timeout"); LostInteraction("Pencere seçimi zaman aşımına uğradı."); return false;
        }
        if (Native.GetForegroundWindow() != Handle) {
            Trace("focus-lost"); LostInteraction("Odak değiştiği için pencere seçimi iptal edildi."); return false;
        }
        if (InteractionNative.GetCapture() != Handle) {
            Trace("capture-lost"); LostInteraction("Fare yakalaması bırakıldığı için pencere seçimi iptal edildi."); return false;
        }
        return true;
    }
    void QueueInteractionCheck()
    {
        if (!started || finishing || cleaned || checkQueued || !IsHandleCreated) return;
        checkQueued = true;
        try {
            BeginInvoke(new MethodInvoker(delegate {
                checkQueued = false;
                ValidateInteraction();
            }));
        }
        catch (InvalidOperationException) {
            checkQueued = false;
            LostInteraction("Pencere seçimi oturumu kapandı.");
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg >= 0x200 && m.Msg <= 0x20E) {
            // Control/Form mouse dispatch can manage capture around callbacks.
            // This session owns capture continuously until Complete/Dispose.
            m.Result = IntPtr.Zero;
            if (!ValidateInteraction()) return;
            try {
                long packed = m.LParam.ToInt64();
                Point point = new Point(unchecked((short)(packed & 0xffff)), unchecked((short)((packed >> 16) & 0xffff)));
                if (m.Msg == 0x200) UpdatePoint(PointToScreen(point));
                else if (m.Msg == 0x201 || m.Msg == 0x203)
                    OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0));
                else if (m.Msg == 0x202 || m.Msg == 0x205)
                    OnMouseUp(new MouseEventArgs(m.Msg == 0x202 ? MouseButtons.Left : MouseButtons.Right, 1, point.X, point.Y, 0));
            }
            catch (Exception error) { Complete(null, error.Message); }
            return;
        }
        if (m.Msg == 0x1F && started && !finishing) {
            Trace("cancel-mode");
            LostInteraction("Windows pencere seçimini iptal etti.");
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }
    void UpdatePoint(Point point)
    {
        IntPtr h = InteractionNative.Candidate(manager, point, Handle,
            frame.IsHandleCreated ? frame.Handle : IntPtr.Zero,
            help.IsHandleCreated ? help.Handle : IntPtr.Zero); hover = null;
        if (h != IntPtr.Zero && !destroyed.Contains(h)) {
            PickIdentity identity;
            if (!identities.TryGetValue(h, out identity)) { identity = PickIdentity.Read(h); identities.Add(h, identity); }
            if (identity.Matches()) hover = identity;
        }
        if (hover == null) { frame.ClearOutline(); return; }
        frame.Outline(Native.Bounds(hover.Handle));
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !ValidateInteraction()) return;
        Trace("left-down"); pressed = true;
        UpdatePoint(PointToScreen(e.Location));
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!ValidateInteraction()) return;
        if (e.Button == MouseButtons.Right) { Trace("right-up"); Cancel(); return; }
        if (e.Button != MouseButtons.Left || !pressed) return;
        Trace("left-up"); pressed = false;
        try {
            UpdatePoint(PointToScreen(e.Location));
            if (!ValidateInteraction()) return;
            Complete(hover, hover == null ? "Burada seçilebilir bir harici pencere yok." : null);
        }
        catch (Exception error) { Complete(null, error.Message); }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Escape) { Trace("escape"); Cancel(); }
        else if (keyData == (Keys.Alt | Keys.F4)) { Trace("alt-f4"); Cancel(); }
        return true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = e.SuppressKeyPress = true;
        if (e.KeyCode == Keys.Escape) { Trace("escape"); Cancel(); }
    }
    protected override void OnKeyPress(KeyPressEventArgs e) { e.Handled = true; }
    void LostInteraction(string reason)
    {
        if (!started || finishing) return;
        CancellationReason = reason;
        Cancel();
    }
    protected override void OnDeactivate(EventArgs e)
    { base.OnDeactivate(e); Trace("deactivate"); QueueInteractionCheck(); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    { base.OnMouseCaptureChanged(e); Trace("capture-changed"); QueueInteractionCheck(); }
    internal void Cancel() { Complete(null, null); }
    void Complete(PickIdentity chosen, string error)
    {
        if (finishing) return;
        finishing = true;
        if (chosen != null && !chosen.Matches()) { chosen = null; error = "Hedef kimliği değişti; seçim iptal edildi."; }
        Trace(chosen == null ? "complete-cancel" : "complete-pick");
        Dispose(); ended();
        if (cleanupError != null) { report(cleanupError); return; }
        if (error != null) { report(error); return; }
        if (chosen != null) picked(chosen);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !cleaned) {
            finishing = cleaned = true; pulse.Stop(); pulse.Dispose();
            if (IsHandleCreated && InteractionNative.GetCapture() == Handle) Capture = false;
            if (hook != IntPtr.Zero) {
                // Root before attempting unhook, and release only on confirmed success.
                retainedHooks[hook] = lifetime;
                if (InteractionNative.UnhookWinEvent(hook)) {
                    retainedHooks.Remove(hook); hook = IntPtr.Zero;
                }
                else cleanupError = Native.Error("Seçim kimlik izleyicisi kapatılamadı").Message;
            }
            frame.Dispose(); help.Dispose();
        }
        base.Dispose(disposing);
        GC.KeepAlive(lifetime);
    }
}

sealed class MiniBar : Form
{
    readonly Manager manager;
    readonly Action<bool> changed;
    readonly Action<Target> panel;
    readonly Action<string, bool> notify;
    readonly Label title, number, state, throughMode;
    readonly UiButton release;
    readonly ToolTip tips = new ToolTip();
    readonly Font ownFont = new Font("Segoe UI", 10F);
    readonly Font titleFont = new Font("Segoe UI Semibold", 11F);
    readonly Font numberFont = new Font("Segoe UI Semibold", 12F);
    internal readonly UiSlider Slider;
    internal readonly UiToggle Through;
    Target current;
    bool syncing, positioned, dragging;
    Point grab;
    string lastError;
    internal Target Current { get { return current; } }
    internal MiniBar(Manager manager, Action<bool> changed, Action<Target> panel, Action<string, bool> notify)
    {
        this.manager = manager; this.changed = changed; this.panel = panel; this.notify = notify;
        Font = ownFont; BackColor = UiTheme.Background; ForeColor = UiTheme.Text;
        Text = AccessibleName = "Üstte mini çubuk"; FormBorderStyle = FormBorderStyle.None;
        Icon = AppVisuals.Icon;
        ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        AutoScaleDimensions = new SizeF(7F, 17F); AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(528, 128); Padding = new Padding(1); DoubleBuffered = true;
        TableLayoutPanel root = UiTheme.Grid(-100);
        root.Padding = new Padding(11);
        root.RowCount = 3; root.RowStyles.Clear();
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        TableLayoutPanel header = UiTheme.Grid(-100, 64, 32);
        header.TabIndex = 0;
        title = TextLabel(""); title.Font = titleFont; title.Margin = new Padding(0, 0, 8, 0);
        title.AccessibleName = "Mini çubuğun bağlı olduğu pencere";
        UiButton open = AddButton("Panel", delegate { Run(delegate(Target t) { panel(t); }, false); }, true);
        open.TabIndex = 0; open.AccessibleName = "Bağlı pencereyi tam panelde aç";
        UiButton hide = AddButton("−", delegate { Hide(); }, true);
        hide.TabIndex = 1; hide.AccessibleName = "Mini çubuğu gizle";
        header.Controls.Add(title, 0, 0); header.Controls.Add(open, 1, 0); header.Controls.Add(hide, 2, 0);
        root.Controls.Add(header, 0, 0);

        TableLayoutPanel controls = UiTheme.Grid(-100, 16, 132, 16, 124);
        controls.TabIndex = 1;
        TableLayoutPanel adjustment = UiTheme.Grid(-100);
        adjustment.TabIndex = 0; adjustment.RowCount = 2; adjustment.RowStyles.Clear();
        adjustment.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        adjustment.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        TableLayoutPanel readout = UiTheme.Grid(-100, 60);
        Label opacityLabel = TextLabel("Görünürlük"); opacityLabel.ForeColor = UiTheme.Muted;
        number = TextLabel("—"); number.Font = numberFont; number.TextAlign = ContentAlignment.MiddleRight;
        readout.Controls.Add(opacityLabel, 0, 0); readout.Controls.Add(number, 1, 0);
        Slider = new UiSlider {
            Name = "MiniOpacity", Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font, TabIndex = 0,
            AccessibleName = "Mini görünürlük", AccessibleDescription = "Yüzde 20 ile 100. Oklar bir, Page Up ve Page Down on adım; Home 20, End 100."
        };
        adjustment.Controls.Add(readout, 0, 0); adjustment.Controls.Add(Slider, 0, 1);
        controls.Controls.Add(adjustment, 0, 0);

        TableLayoutPanel mouse = UiTheme.Grid(-100);
        mouse.TabIndex = 1; mouse.RowCount = 2; mouse.RowStyles.Clear();
        mouse.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        mouse.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Label mouseLabel = TextLabel("Tıklama geçişi"); mouseLabel.ForeColor = UiTheme.Muted;
        mouse.Controls.Add(mouseLabel, 0, 0);
        TableLayoutPanel mode = UiTheme.Grid(-100, 52);
        throughMode = TextLabel("Kapalı");
        Through = new UiToggle {
            Name = "MiniThrough", Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font, TabIndex = 0,
            AccessibleName = "Mini tıklama geçişi", AccessibleDescription = "Yalnız mini çubuğun bağlı olduğu pencere. Açıkken tıklamalar alttaki pencereye gider."
        };
        mode.Controls.Add(throughMode, 0, 0); mode.Controls.Add(Through, 1, 0);
        mouse.Controls.Add(mode, 0, 1);
        controls.Controls.Add(mouse, 2, 0);
        release = AddButton("Serbest bırak", ReleaseTarget, false);
        release.TabIndex = 2; release.Margin = new Padding(0, 6, 0, 6);
        controls.Controls.Add(release, 4, 0);
        root.Controls.Add(controls, 0, 1);
        state = TextLabel(""); state.ForeColor = UiTheme.Muted;
        root.Controls.Add(state, 0, 2);
        tips.SetToolTip(open, "Bağlı pencereyi tam panelde aç. Diğer hedefler değişmez.");
        tips.SetToolTip(hide, "Yalnız mini çubuğu gizle; pencere sabit kalır.");
        tips.SetToolTip(release, "Bağlı pencerenin önceki ayarlarını geri yükle.");
        tips.SetToolTip(Through, "Açık: tıklamalar alttaki pencereye gider. Kapalı: pencereyle normal etkileşim.");
        tips.SetToolTip(Slider, "Görünürlük: %20–100. Ok tuşlarıyla da ayarlayabilirsiniz.");
        Slider.ValueChanged += delegate { if (!syncing) Apply(); };
        Through.CheckedChanged += delegate { if (!syncing) Apply(); };
        AttachDrag(this); AttachDrag(root); AttachDrag(header); AttachDrag(controls);
        AttachDrag(title); AttachDrag(state); SetEnabled(false);
    }
    Label TextLabel(string text)
    {
        return new UiLabel { Text = text, Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font,
            ForeColor = UiTheme.Text, BackColor = UiTheme.Background, AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft };
    }
    UiButton AddButton(string text, Action action, bool quiet)
    {
        UiButton b = new UiButton {
            Text = text, AccessibleName = text, Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font, Quiet = quiet
        };
        b.Click += delegate { action(); }; return b;
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000080; return p; }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) {
            try { Native.SetExStyle(Handle, Native.ExStyle(Handle) & ~0x08000000U); m.Result = new IntPtr(1); }
            catch (Exception error) { m.Result = new IntPtr(3); notify(error.Message, false); }
            return;
        }
        base.WndProc(ref m);
    }
    void SetEnabled(bool enabled) { Slider.Enabled = Through.Enabled = release.Enabled = enabled; }
    internal void Track(Target t) { current = t; ShowTracked(); }
    internal void ShowTracked()
    {
        Sync(); if (current == null) return;
        if (!positioned) {
            Rectangle a = Screen.FromHandle(current.Handle).WorkingArea;
            Bounds = Constrain(new Rectangle(a.Left + (a.Width - Width) / 2, a.Bottom - Height - 16, Width, Height), a, false);
            positioned = true;
        }
        Show();
    }
    internal void Sync()
    {
        if (IsDisposed) return;
        if (!manager.IsCurrent(current) || current.Releasing) {
            current = null; SetEnabled(false); title.Text = ""; number.Text = "—"; throughMode.Text = "—"; state.Text = ""; Hide(); return;
        }
        syncing = true;
        try {
            uint ex = Native.ExStyle(current.Handle), color, flags; byte alpha = 255;
            if ((ex & Native.Layered) != 0 && !Native.GetLayeredWindowAttributes(current.Handle, out color, out alpha, out flags))
                throw Native.Error("Mini çubuk saydamlığı okunamadı");
            if (!manager.IsCurrent(current)) { current = null; SetEnabled(false); Hide(); return; }
            int actual = (alpha * 100 + 127) / 255;
            Slider.Value = Math.Max(20, Math.Min(100, actual)); number.Text = "%" + actual;
            Through.Checked = (ex & (Native.Layered | Native.Transparent)) == (Native.Layered | Native.Transparent);
            throughMode.Text = Through.Checked ? "Açık" : "Kapalı";
            throughMode.ForeColor = Through.Checked ? UiTheme.Accent : UiTheme.Text;
            title.Text = Native.Title(current.Handle); tips.SetToolTip(title, title.Text);
            List<string> facts = new List<string>();
            facts.Add((ex & Native.Topmost) != 0 ? "Sabit" : "Üstte değil");
            if (manager.OledEnabled) facts.Add("OLED açık");
            state.Text = String.Join(" · ", facts.ToArray());
            state.ForeColor = (ex & Native.Topmost) != 0 ? UiTheme.Accent : UiTheme.Muted;
            SetEnabled(true); lastError = null;
        }
        catch (Exception error) {
            SetEnabled(false); Hide();
            if (lastError != error.Message) { lastError = error.Message; notify(error.Message, false); }
        }
        finally { syncing = false; }
    }
    void Run(Action<Target> action, bool refresh)
    {
        try {
            Target t = current;
            if (!manager.IsCurrent(t) || t.Releasing) throw new InvalidOperationException("Mini çubuk hedefi kapandı veya kimliği değişti.");
            action(t);
        }
        catch (Exception error) { notify(error.Message, true); }
        finally { Sync(); changed(refresh); }
    }
    void Apply() { Run(delegate(Target t) { manager.Pin(t.Handle, Slider.Value, Through.Checked); }, false); }
    internal void ReleaseTarget()
    {
        Run(delegate(Target t) { string error = manager.Restore(t.Handle); if (error != null) throw new InvalidOperationException(error); }, true);
    }
    void AttachDrag(Control c)
    {
        c.MouseDown += delegate(object sender, MouseEventArgs e) {
            if (e.Button != MouseButtons.Left) return;
            grab = new Point(Control.MousePosition.X - Left, Control.MousePosition.Y - Top); dragging = true; c.Capture = true;
        };
        c.MouseMove += delegate {
            if (!dragging || !c.Capture) return;
            Point p = Control.MousePosition;
            Bounds = Constrain(new Rectangle(p.X - grab.X, p.Y - grab.Y, Width, Height), Screen.FromPoint(p).WorkingArea, false);
        };
        c.MouseUp += delegate(object sender, MouseEventArgs e) {
            if (!dragging || e.Button != MouseButtons.Left) return;
            dragging = false; Bounds = Constrain(Bounds, Screen.FromRectangle(Bounds).WorkingArea, true); c.Capture = false;
        };
        c.MouseCaptureChanged += delegate { if (!c.Capture) dragging = false; };
    }
    internal static Rectangle Constrain(Rectangle r, Rectangle area, bool snap)
    {
        int maxX = Math.Max(area.Left, area.Right - r.Width), maxY = Math.Max(area.Top, area.Bottom - r.Height);
        int x = Math.Max(area.Left, Math.Min(maxX, r.X)), y = Math.Max(area.Top, Math.Min(maxY, r.Y));
        if (snap) {
            int edgeX = Math.Abs(x - area.Left) <= Math.Abs(maxX - x) ? area.Left : maxX;
            int edgeY = Math.Abs(y - area.Top) <= Math.Abs(maxY - y) ? area.Top : maxY;
            if (Math.Abs(x - edgeX) <= 12) x = edgeX;
            if (Math.Abs(y - edgeY) <= 12) y = edgeY;
        }
        return new Rectangle(x, y, r.Width, r.Height);
    }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); UiTheme.Outline(e.Graphics, UiTheme.LineColor, ClientRectangle, false); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose(); base.Dispose(disposing);
        if (disposing) { ownFont.Dispose(); titleFont.Dispose(); numberFont.Dispose(); }
    }
}

#if SELF_TESTS
static class InteractionTests
{
    const uint FixtureWake = 0x8021;
    [DllImport("user32.dll")] static extern IntPtr GetCapture();
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    internal sealed class FixtureState
    {
        internal IntPtr Handle;
        internal Rectangle Bounds;
        internal int Down, Up, Click, Key, Serial;
        internal string Error;
    }
    sealed class FixtureForm : Form
    {
        readonly string path;
        readonly uint parent;
        readonly Timer writer = new Timer { Interval = 50 };
        int down, up, click, key, serial;
        string error = "";
        internal FixtureForm(string path, uint parent)
        {
            this.path = path; this.parent = parent;
            Text = "Üstte external interaction fixture";
            StartPosition = FormStartPosition.Manual;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(area.Left + 90, area.Top + 120,
                Math.Min(360, area.Width), Math.Min(220, area.Height));
            TopMost = true;
            MouseClick += delegate { click++; };
            Shown += delegate { Foreground(); Save(); writer.Start(); };
            writer.Tick += delegate {
                try {
                    using (Process p = Process.GetProcessById((int)parent)) {
                        if (p.HasExited) { Close(); return; }
                    }
                }
                catch (ArgumentException) { Close(); return; }
                Save();
            };
        }
        void Foreground()
        {
            error = "";
            Show(); Activate();
            if (!SetForegroundWindow(Handle) || Native.GetForegroundWindow() != Handle)
                error = "Fixture foreground permission could not be established.";
            else if (!Native.AllowSetForegroundWindow(parent))
                error = "Fixture could not grant foreground permission to its parent.";
        }
        void Save()
        {
            Rectangle r = Native.Bounds(Handle);
            string text = String.Join("\n", new string[] {
                Handle.ToInt64().ToString(), r.X.ToString(), r.Y.ToString(), r.Width.ToString(), r.Height.ToString(),
                down.ToString(), up.ToString(), click.ToString(), key.ToString(), (++serial).ToString(), error
            });
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == FixtureWake) { Foreground(); Save(); return; }
            if (m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 0x207) down++;
            if (m.Msg == 0x202 || m.Msg == 0x205 || m.Msg == 0x208) up++;
            if (m.Msg == 0x100 || m.Msg == 0x101 || m.Msg == 0x102
                || m.Msg == 0x104 || m.Msg == 0x105 || m.Msg == 0x106) key++;
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { writer.Stop(); writer.Dispose(); }
            base.Dispose(disposing);
        }
    }
    internal static int Fixture(string path, uint parentPid)
    {
        path = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(path);
        string name = Path.GetFileName(directory);
        Guid id;
        if (Path.GetFileName(path) != "fixture.state" || !name.StartsWith("interaction-", StringComparison.Ordinal)
            || !Guid.TryParseExact(name.Substring(12), "N", out id) || !Directory.Exists(directory)) return 2;
        if (parentPid == 0 || parentPid == (uint)Process.GetCurrentProcess().Id) return 2;
        using (Process parent = Process.GetProcessById((int)parentPid)) {
            if (!String.Equals(parent.MainModule.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) return 2;
        }
        using (FixtureForm form = new FixtureForm(path, parentPid)) Application.Run(form);
        return 0;
    }
    static void WaitFor(Func<bool> condition, string name)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 5000) {
            Application.DoEvents();
            if (condition()) return;
            System.Threading.Thread.Sleep(10);
        }
        throw new InvalidOperationException("Timed out: " + name);
    }
    internal static FixtureState ReadState(string path)
    {
        try {
            string[] s = File.ReadAllLines(path);
            if (s.Length < 10) return null;
            return new FixtureState {
                Handle = new IntPtr(Int64.Parse(s[0])),
                Bounds = new Rectangle(Int32.Parse(s[1]), Int32.Parse(s[2]), Int32.Parse(s[3]), Int32.Parse(s[4])),
                Down = Int32.Parse(s[5]), Up = Int32.Parse(s[6]), Click = Int32.Parse(s[7]),
                Key = Int32.Parse(s[8]), Serial = Int32.Parse(s[9]), Error = s.Length > 10 ? s[10] : ""
            };
        }
        catch (IOException) { return null; }
    }
    internal static FixtureState StateAfter(string path, int serial)
    {
        FixtureState state = null;
        WaitFor(delegate { state = ReadState(path); return state != null && state.Serial > serial; }, "fixture state");
        return state;
    }
    internal static void RequireFixture(IntPtr h, Process process)
    {
        uint pid;
        if (h == IntPtr.Zero || !Native.IsWindow(h) || Native.GetWindowThreadProcessId(h, out pid) == 0
            || pid != (uint)process.Id || process.HasExited)
            throw new InvalidOperationException("External fixture HWND/PID no longer matches.");
    }
    internal static FixtureState ForegroundFixture(string path, FixtureState state, Process process)
    {
        RequireFixture(state.Handle, process);
        // Let the verified child take back focus between independent test cases.
        Native.AllowSetForegroundWindow((uint)process.Id);
        if (!Native.PostMessage(state.Handle, FixtureWake, IntPtr.Zero, IntPtr.Zero))
            throw Native.Error("Fixture foreground request failed");
        WaitFor(delegate { return Native.GetForegroundWindow() == state.Handle; }, "fixture foreground");
        // One additional published state ensures its foreground grant has run.
        FixtureState fresh = StateAfter(path, state.Serial);
        fresh = StateAfter(path, fresh.Serial);
        if (fresh.Error.Length != 0) throw new InvalidOperationException(fresh.Error);
        return fresh;
    }
    static IntPtr Coordinates(InteractionPicker picker, Point point)
    {
        Point p = picker.PointToClient(point);
        if (p.X < Int16.MinValue || p.X > Int16.MaxValue || p.Y < Int16.MinValue || p.Y > Int16.MaxValue)
            throw new InvalidOperationException("Fixture coordinates exceed WM mouse coordinate range.");
        return new IntPtr(unchecked((p.Y << 16) | (p.X & 0xffff)));
    }
    static void Pair(InteractionPicker picker, Point point)
    {
        IntPtr h = picker.Handle, position = Coordinates(picker, point);
        InteractionNative.SendMessage(h, 0x201, new IntPtr(1), position);
        InteractionNative.SendMessage(h, 0x202, IntPtr.Zero, position);
        Application.DoEvents();
    }
    static void SameCounts(FixtureState before, FixtureState after, string name, List<string> log)
    {
        Check(before.Down == after.Down && before.Up == after.Up && before.Click == after.Click && before.Key == after.Key,
            name, log);
    }
    static void External(string logPath, List<string> log)
    {
        string directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(logPath)), "interaction-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "fixture.state");
        Process child = null;
        Manager manager = null;
        InteractionPicker picker = null;
        IntPtr fixtureHandle = IntPtr.Zero;
        List<string> errors = new List<string>();
        int commits = 0, ended = 0;
        PickIdentity chosen = null;
        bool pin = true;
        Action<string> report = delegate(string error) { errors.Add(error); };
        try {
            ProcessStartInfo start = new ProcessStartInfo(Application.ExecutablePath,
                "--interaction-self-test \"" + path + "\" --interaction-fixture " + Process.GetCurrentProcess().Id);
            start.UseShellExecute = false; start.WorkingDirectory = directory;
            child = Process.Start(start);
            if (child == null) throw new InvalidOperationException("Fixture process did not start.");
            FixtureState state = StateAfter(path, 0);
            fixtureHandle = state.Handle; RequireFixture(fixtureHandle, child);
            manager = new Manager(IntPtr.Zero);
            Check(InteractionNative.Allowed(manager, fixtureHandle), "external fixture is eligible under normal manager rules", log);
            Check(PickIdentity.Read(fixtureHandle).Matches(), "external fixture has a live HWND/PID/TID identity", log);
            if (state.Error.Length != 0) state = ForegroundFixture(path, state, child);
            Point center = new Point(state.Bounds.Left + state.Bounds.Width / 2, state.Bounds.Top + state.Bounds.Height / 2);
            using (Form blocker = new Form {
                Text = "Scoped own-process blocker", StartPosition = FormStartPosition.Manual,
                Bounds = state.Bounds, TopMost = true
            }) {
                blocker.Show(); blocker.Activate(); Application.DoEvents();
                Check(Native.GetTopWindow(IntPtr.Zero) == blocker.Handle
                    || Native.GetForegroundWindow() == blocker.Handle, "scoped blocker is above fixture", log);
                Check(InteractionNative.Candidate(manager, center) == IntPtr.Zero,
                    "own-process foreground surface blocks the external window beneath it", log);
            }
            Action<PickIdentity> picked = delegate(PickIdentity identity) {
                commits++; chosen = identity;
                if (identity.Handle != fixtureHandle || !identity.Matches()) { errors.Add("Committed identity no longer matches the scoped fixture."); return; }
                RequireFixture(identity.Handle, child);
                if (pin) manager.Pin(identity.Handle, 73, false);
            };
            Action finish = delegate { ended++; };
            state = ForegroundFixture(path, state, child);
            FixtureState baseline = state;
            uint originalStyle = Native.ExStyle(fixtureHandle);
            Rectangle originalBounds = Native.Bounds(fixtureHandle);
            picker = new InteractionPicker(manager, picked, report, finish);
            picker.Start(false);
            Check(GetCapture() == picker.Handle, "successful selection owns native capture", log);
            // Update the hovered point directly, without moving the physical cursor.
            typeof(InteractionPicker).GetMethod("UpdatePoint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(picker, new object[] { center });
            Check(Native.ExStyle(fixtureHandle) == originalStyle && Native.Bounds(fixtureHandle) == originalBounds && manager.Count == 0,
                "hover leaves external window styles, bounds and ownership untouched", log);
            InteractionNative.SendMessage(picker.Handle, 0x100, new IntPtr((int)Keys.A), IntPtr.Zero);
            InteractionNative.SendMessage(picker.Handle, 0x102, new IntPtr('a'), IntPtr.Zero);
            InteractionNative.SendMessage(picker.Handle, 0x101, new IntPtr((int)Keys.A), IntPtr.Zero);
            Pair(picker, center);
            Check(commits == 1 && ended == 1 && errors.Count == 0 && chosen != null && chosen.Matches()
                && chosen.Handle == fixtureHandle && picker.Cleaned && GetCapture() == IntPtr.Zero,
                "external down/up commits exactly once and fully cleans capture, timer, hook and adornments", log);
            Target controlled = manager.Find(fixtureHandle);
            Check(manager.IsCurrent(controlled) && controlled.Percent == 73 && !controlled.Through,
                "successful picker callback pins only the matching external identity at 73 percent", log);
            state = StateAfter(path, baseline.Serial);
            state = StateAfter(path, state.Serial);
            SameCounts(baseline, state, "selection forwards no down, up, click or keyboard event to the external fixture", log);
            picker.Dispose(); picker = null;

            manager.Pin(fixtureHandle, 73, true);
            controlled = manager.Find(fixtureHandle);
            Check(controlled.Through && (Native.ExStyle(fixtureHandle) & Native.Transparent) != 0,
                "repick fixture begins controlled and click-through", log);
            state = ForegroundFixture(path, state, child); baseline = state;
            originalStyle = Native.ExStyle(fixtureHandle); originalBounds = Native.Bounds(fixtureHandle);
            picker = new InteractionPicker(manager, picked, report, finish); picker.Start(false);
            typeof(InteractionPicker).GetMethod("UpdatePoint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(picker, new object[] { center });
            Check(Native.ExStyle(fixtureHandle) == originalStyle && Native.Bounds(fixtureHandle) == originalBounds,
                "hover does not alter an already controlled click-through fixture", log);
            Pair(picker, center);
            Check(commits == 2 && ended == 2 && errors.Count == 0 && picker.Cleaned && GetCapture() == IntPtr.Zero
                && manager.Find(fixtureHandle) == controlled && manager.IsCurrent(controlled)
                && controlled.Percent == 73 && !controlled.Through && (Native.ExStyle(fixtureHandle) & Native.Transparent) == 0,
                "click-through fixture can be repicked without losing its pin and returns to normal interaction", log);
            state = StateAfter(path, baseline.Serial); state = StateAfter(path, state.Serial);
            SameCounts(baseline, state, "repick consumes both mouse messages without forwarding fixture input", log);
            picker.Dispose(); picker = null;

            string restore = manager.RestoreAll();
            Check(restore == null && manager.Count == 0, "external fixture restores before cancellation cases", log);
            pin = false;
            string[] cases = { "Escape", "right click", "capture loss", "activation loss", "timeout" };
            for (int i = 0; i < cases.Length; i++) {
                state = ForegroundFixture(path, state, child); baseline = state;
                int previousEnded = ended;
                picker = new InteractionPicker(manager, picked, report, finish); picker.Start(false);
                IntPtr own = picker.Handle;
                Check(GetCapture() == own, cases[i] + " starts with native capture", log);
                if (i == 0) InteractionNative.SendMessage(own, 0x100, new IntPtr((int)Keys.Escape), IntPtr.Zero);
                else if (i == 1) {
                    IntPtr position = Coordinates(picker, center);
                    InteractionNative.SendMessage(own, 0x204, new IntPtr(2), position);
                    InteractionNative.SendMessage(own, 0x205, IntPtr.Zero, position);
                }
                else if (i == 2) {
                    if (!ReleaseCapture()) throw Native.Error("Scoped picker capture release failed");
                }
                else if (i == 3) {
                    RequireFixture(fixtureHandle, child);
                    Native.AllowSetForegroundWindow((uint)child.Id);
                    if (!Native.PostMessage(fixtureHandle, FixtureWake, IntPtr.Zero, IntPtr.Zero))
                        throw Native.Error("Fixture activation request failed");
                }
                else {
                    typeof(InteractionPicker).GetField("deadline", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                        .SetValue(picker, DateTime.UtcNow.AddSeconds(-1));
                }
                WaitFor(delegate { return picker.Cleaned; }, cases[i] + " cleanup");
                Check(commits == 2 && ended == previousEnded + 1 && errors.Count == 0 && manager.Count == 0
                    && GetCapture() == IntPtr.Zero, cases[i] + " cancels exactly once without committing or retaining capture", log);
                state = StateAfter(path, baseline.Serial); state = StateAfter(path, state.Serial);
                SameCounts(baseline, state, cases[i] + " forwards no fixture input", log);
                picker.Dispose(); picker = null;
            }

            state = ForegroundFixture(path, state, child);
            picker = new InteractionPicker(manager, picked, report, finish); picker.Start(false);
            typeof(InteractionPicker).GetMethod("UpdatePoint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(picker, new object[] { center });
            PickIdentity closing = PickIdentity.Read(fixtureHandle);
            RequireFixture(fixtureHandle, child);
            if (!Native.PostMessage(fixtureHandle, 0x10, IntPtr.Zero, IntPtr.Zero)) throw Native.Error("Fixture close failed");
            WaitFor(delegate { return child.HasExited; }, "scoped fixture exit");
            Application.DoEvents();
            Check(!closing.Matches(), "external fixture closure rejects its saved HWND/PID/TID identity", log);
            if (!picker.IsDisposed) picker.Cancel();
            Check(picker.Cleaned && GetCapture() == IntPtr.Zero && commits == 2 && errors.Count == 0,
                "closing a hovered fixture cleans without a stale selection commit", log);
            Check(child.ExitCode == 0, "external fixture exits normally", log);
            fixtureHandle = IntPtr.Zero;
        }
        catch (InvalidOperationException error) {
            if (error.Message != "Seçim odağı alınamadı; yeniden deneyin."
                && error.Message != "Fixture foreground permission could not be established."
                && error.Message != "Fixture could not grant foreground permission to its parent."
                && error.Message != "Timed out: fixture foreground") throw;
            log.Add("SKIP: foregroundactivationintegration: " + error.Message);
        }
        finally {
            if (picker != null) picker.Dispose();
            string restoreError = manager == null ? null : manager.RestoreAll();
            bool exited = true;
            try {
                if (child != null && !child.HasExited) {
                    exited = false;
                    FixtureState last = ReadState(path);
                    IntPtr h = fixtureHandle != IntPtr.Zero ? fixtureHandle : last == null ? IntPtr.Zero : last.Handle;
                    uint pid;
                    if (h != IntPtr.Zero && Native.IsWindow(h) && Native.GetWindowThreadProcessId(h, out pid) != 0
                        && pid == (uint)child.Id) {
                        if (!Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero)) throw Native.Error("Fixture cleanup close failed");
                    }
                    exited = child.WaitForExit(5000);
                }
            }
            finally {
                if (child != null) child.Dispose();
                if (exited && Directory.Exists(directory)) {
                    File.Delete(path);
                    File.Delete(path + ".tmp");
                    Directory.Delete(directory, false);
                }
            }
            if (!exited) throw new InvalidOperationException("Scoped fixture did not exit; no process was killed. Work directory retained: " + directory);
            if (restoreError != null) throw new InvalidOperationException("External fixture restore failed: " + restoreError);
        }
    }
    // Legacy direct-message checks still require a real active session.
    // Never manufacture a hidden session after foreground acquisition fails.
    static InteractionPicker StartOwn(Manager manager, Form fixture, Action<PickIdentity> picked,
        Action<string> report, bool drag, ref bool messageMode, List<string> log)
    {
        uint pid;
        if (fixture.IsDisposed || !Native.IsWindow(fixture.Handle)
            || Native.GetWindowThreadProcessId(fixture.Handle, out pid) == 0
            || pid != (uint)Process.GetCurrentProcess().Id)
            throw new InvalidOperationException("Own fixture identity no longer matches.");
        messageMode = false;
        InteractionPicker picker = new InteractionPicker(manager, picked, report, delegate { });
        try { picker.Start(drag); return picker; }
        catch { picker.Dispose(); throw; }
    }
    static void Check(bool ok, string name, List<string> log)
    {
        if (!ok) throw new InvalidOperationException(name); log.Add("PASS: " + name);
    }
    internal static int Run(string path)
    {
        // Reuse the existing pre-mutex self-test entry point; no guessed Main patch.
        string[] launch = Environment.GetCommandLineArgs();
        if (launch.Length == 5 && launch[1] == "--interaction-self-test" && launch[3] == "--interaction-fixture")
            return Fixture(path, UInt32.Parse(launch[4]));
        List<string> log = new List<string>(); int result = 0, commits = 0, fixtureClicks = 0;
        bool messageMode = false;
        Form target = new Form { Text = "Mini sınama · uzun güvenli pencere başlığı — 1234567890",
            StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(Screen.PrimaryScreen.WorkingArea.Left + 70, Screen.PrimaryScreen.WorkingArea.Top + 90, 300, 160) };
        Manager manager = null; MiniBar bar = null; InteractionPicker picker = null;
        try {
            // Try the external fixture's legitimate foreground grant before own-picker phases.
            External(path, log);
            target.TopMost = true;
            target.MouseDown += delegate { fixtureClicks++; }; target.Show(); Application.DoEvents();
            IntPtr h = target.Handle; manager = new Manager(h);
            Native.SetExStyle(h, Native.ExStyle(h) | Native.Layered); Native.Layer(h, 0, 173, Native.AlphaFlag);
            Target original = manager.Read(h); Rectangle baseline = Native.Bounds(h);
            PickIdentity identity = PickIdentity.Read(h);
            Check(identity.Matches() && !new PickIdentity(h, identity.Pid, 0).Matches(), "snapshot accepts live identity and rejects changed TID", log);
            Check(!InteractionNative.Allowed(manager, h) && !InteractionNative.Allowed(manager, Native.GetShellWindow())
                && !InteractionNative.Allowed(manager, Native.GetDesktopWindow()), "candidate excludes own fixture and shell/desktop", log);
            Action<string> fail = delegate(string error) { throw new InvalidOperationException(error); };
            picker = StartOwn(manager, target, delegate { commits++; }, fail, false, ref messageMode, log);
            Point p = picker.PointToClient(new Point(baseline.Left + 30, baseline.Top + 40));
            IntPtr packed = new IntPtr(unchecked((p.Y << 16) | (p.X & 0xffff))); IntPtr capture = picker.Handle;
            InteractionNative.SendMessage(capture, 0x201, new IntPtr(1), packed);
            // An own-process hit is intentionally rejected; do not display the expected rejection dialog.
            picker.Cancel();
            Check(commits == 0 && fixtureClicks == 0 && manager.Count == 0 && picker.Cleaned,
                (messageMode ? "message-mode" : "native setup/direct-message") + " down is not forwarded; cancel disposes timer, hook and adornments without pin", log);
            picker = StartOwn(manager, target, delegate { commits++; }, fail, true, ref messageMode, log); picker.Cancel(); picker.Cancel();
            Check(commits == 0 && picker.Cleaned, "drag cancellation is idempotent and never commits", log);
            picker = StartOwn(manager, target, delegate { commits++; }, fail, false, ref messageMode, log); picker.Dispose();
            Check(picker.Cleaned && commits == 0, "owner disposal cleans active selection", log);
            int rejections = 0;
            picker = StartOwn(manager, target, delegate { commits++; }, delegate(string error) {
                if (error != "Burada seçilebilir bir harici pencere yok.") throw new InvalidOperationException(error);
                rejections++;
            }, false, ref messageMode, log);
            Point ownPoint = new Point(baseline.Left + 30, baseline.Top + 40);
            Check(InteractionNative.Candidate(manager, ownPoint, picker.Handle) == IntPtr.Zero,
                "own fixture point rejects external selection before message completion", log);
            IntPtr ownPosition = Coordinates(picker, ownPoint);
            InteractionNative.SendMessage(picker.Handle, 0x202, IntPtr.Zero, ownPosition);
            Check(!picker.IsDisposed && rejections == 0 && commits == 0,
                "direct mouse-up without mouse-down does not complete selection", log);
            Pair(picker, ownPoint);
            Check(picker.Cleaned && rejections == 1 && commits == 0 && manager.Count == 0 && fixtureClicks == 0,
                "direct down/up completes own-fixture rejection once and cleans without pin or forwarded click", log);
            manager.Pin(h, 85, false); Target first = manager.Find(h);
            bar = new MiniBar(manager, delegate { }, delegate { }, delegate(string error, bool user) { throw new InvalidOperationException(error); });
            bar.Track(first); bar.Slider.Value = 61; bar.Through.Checked = true;
            uint color, flags; byte alpha;
            Check(manager.Find(h).Percent == 61 && manager.Find(h).Through
                && Native.GetLayeredWindowAttributes(h, out color, out alpha, out flags) && alpha == 156,
                "mini slider and toggle modify only scoped sacrificial target", log);
            Check(manager.Step(DateTime.UtcNow.AddMinutes(2), true) == null, "fixture-only OLED step", log);
            bar.ReleaseTarget();
            Check(manager.Count == 0 && bar.Current == null && !bar.Visible && !bar.Slider.Enabled
                && Native.ExStyle(h) == original.Ex && Native.Bounds(h) == baseline
                && Native.GetLayeredWindowAttributes(h, out color, out alpha, out flags) && alpha == original.Alpha && flags == original.Flags,
                "release restores styles, alpha and base position; mini clears", log);
            manager.Pin(h, 85, false); bar.Track(first);
            Check(bar.Current == null && manager.Find(h) != first && manager.Find(h).Percent == 85,
                "stale Target reference cannot bind a replacement control record", log);
            bar.Track(manager.Find(h)); target.Close(); Application.DoEvents(); manager.Sweep(); bar.Sync();
            Check(!identity.Matches() && manager.Count == 0 && bar.Current == null && !bar.Visible, "closed identity is rejected and bar clears", log);
            Rectangle area = new Rectangle(-1920, -200, 1920, 1080);
            Check(MiniBar.Constrain(new Rectangle(-1915, -195, 448, 90), area, true).Location == area.Location,
                "negative-coordinate edges snap within twelve pixels", log);
            Check(area.Contains(MiniBar.Constrain(new Rectangle(200, 1100, 448, 90), area, false)), "negative working-area bounds clamp", log);
            Check(MiniBar.Constrain(new Rectangle(-1600, 100, 448, 90), area, true).Location == new Point(-1600, 100), "distant edges do not snap", log);
        }
        catch (Exception error) { result = 1; log.Add("FAIL: " + error); }
        finally {
            if (picker != null) picker.Dispose(); if (bar != null) bar.Dispose();
            if (manager != null) { string error = manager.RestoreAll(); if (error != null) { result = 1; log.Add("FAIL cleanup: " + error); } }
            target.Dispose();
        }
        log.Add("NOTE: Direct-message input checks do not verify physical input routing or game integration.");
        if (result == 0 && log.Exists(delegate(string line) {
            return line.StartsWith("SKIP: foregroundactivationintegration:", StringComparison.Ordinal);
        })) result = 2;
        log.Add(result == 0 ? "PASS: legacy direct-message checks only; physical routing was not tested."
            : result == 2 ? "INCOMPLETE: required foreground integration unavailable." : "FAIL");
        try { File.WriteAllLines(path, log.ToArray(), new UTF8Encoding(false)); } catch { result = 1; }
        return result;
    }
}
#endif
