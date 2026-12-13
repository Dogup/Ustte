using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static class CaptureGeometry
{
    internal static bool Valid(Rectangle r, Rectangle desktop)
    {
        return r.Width >= 2 && r.Height >= 2 && r.Width <= 16384 && r.Height <= 16384
            && (long)r.Width * r.Height <= 16777216
            && r.Left >= desktop.Left && r.Top >= desktop.Top
            && (long)r.Left + r.Width <= (long)desktop.Left + desktop.Width
            && (long)r.Top + r.Height <= (long)desktop.Top + desktop.Height;
    }
    internal static void Require(Rectangle r)
    {
        if (!Valid(r, SystemInformation.VirtualScreen))
            throw new InvalidOperationException("Yakalama alanı ekran dışında veya çok büyük. En az 2 × 2, en çok 16 milyon piksel seçin.");
        foreach (Screen screen in Screen.AllScreens) {
            Rectangle intersection = Rectangle.Intersect(r, screen.Bounds);
            if (intersection.Width > 0 && intersection.Height > 0) return;
        }
        throw new InvalidOperationException("Seçilen alan bir ekranın üzerinde değil.");
    }
    internal static Rectangle Selection(Point a, Point b, Rectangle desktop)
    {
        // Mouse coordinates address pixels. Rectangle.Right and Bottom are exclusive.
        if (desktop.Width <= 0 || desktop.Height <= 0) return Rectangle.Empty;
        a.X = Math.Max(desktop.Left, Math.Min(desktop.Right - 1, a.X));
        a.Y = Math.Max(desktop.Top, Math.Min(desktop.Bottom - 1, a.Y));
        b.X = Math.Max(desktop.Left, Math.Min(desktop.Right - 1, b.X));
        b.Y = Math.Max(desktop.Top, Math.Min(desktop.Bottom - 1, b.Y));
        return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
    }
    internal static Rectangle Placement(Rectangle saved, Size image, Rectangle work)
    {
        if (work.Width < 2 || work.Height < 2 || image.Width <= 0 || image.Height <= 0)
            throw new ArgumentException("Görüntü veya ekran boyutu geçersiz.");
        if (saved == Rectangle.Empty) {
            int marginX = Math.Min(16, (work.Width - 2) / 2);
            int marginY = Math.Min(16, (work.Height - 2) / 2);
            int availableWidth = work.Width - 2 * marginX;
            int availableHeight = work.Height - 2 * marginY;
            double scale = 2.0 * Math.Min(1.0,
                Math.Min(Math.Min(480, Math.Max(160, work.Width / 3)) / (double)image.Width,
                    Math.Max(96, work.Height * 0.65) / image.Height));
            scale = Math.Min(scale, Math.Min(availableWidth / (double)image.Width,
                availableHeight / (double)image.Height));
            int width = Math.Max(2, Math.Min(availableWidth, (int)Math.Round(image.Width * scale)));
            int height = Math.Max(2, Math.Min(availableHeight, (int)Math.Round(image.Height * scale)));
            return new Rectangle(work.Left + marginX, work.Top + (work.Height - height) / 2, width, height);
        }
        double shrink = Math.Min(1.0, Math.Min(work.Width / (double)Math.Max(2, saved.Width),
            work.Height / (double)Math.Max(2, saved.Height)));
        int w = Math.Max(2, Math.Min(work.Width, (int)Math.Round(Math.Max(2, saved.Width) * shrink)));
        int h = Math.Max(2, Math.Min(work.Height, (int)Math.Round(Math.Max(2, saved.Height) * shrink)));
        return new Rectangle(Math.Max(work.Left, Math.Min(work.Right - w, saved.X)),
            Math.Max(work.Top, Math.Min(work.Bottom - h, saved.Y)), w, h);
    }
}

internal static class CaptureVisibility
{
    internal static bool ShouldRestore(bool success, bool previouslyVisible, bool disposed)
    {
        return !success && previouslyVisible && !disposed;
    }
}

internal sealed class CaptureShortcutDraft
{
    const string Invalid = "Ctrl, Alt veya Shift ile harf, rakam, Space ya da F tuşu kullanın. F12 ve Üstte kısayolları ayrılmıştır.";
    uint previousModifiers, previousKey;
    internal uint Modifiers { get; private set; }
    internal uint Key { get; private set; }
    internal bool Listening { get; private set; }
    internal bool HasInput { get; private set; }
    internal string Error { get; private set; }

    internal CaptureShortcutDraft(uint modifiers, uint key) { SetCandidate(modifiers, key); }
    internal void SetCandidate(uint modifiers, uint key)
    {
        if (Listening) throw new InvalidOperationException("Önce tuş kaydını bitirin.");
        Modifiers = modifiers; Key = key; HasInput = false;
        Error = CapturePreferences.ValidHotkey(modifiers, key) ? null : Invalid;
    }
    internal void Begin()
    {
        if (Listening) return;
        previousModifiers = Modifiers; previousKey = Key;
        Listening = true; HasInput = false; Error = null;
    }
    internal void Cancel()
    {
        if (!Listening) return;
        Listening = false;
        SetCandidate(previousModifiers, previousKey);
    }
    internal bool Record(Keys keyData, bool windowsKey)
    {
        uint modifiers = ((keyData & Keys.Control) != 0 ? 2U : 0U)
            | ((keyData & Keys.Alt) != 0 ? 1U : 0U)
            | ((keyData & Keys.Shift) != 0 ? 4U : 0U) | (windowsKey ? 8U : 0U);
        return Record(modifiers, (uint)(keyData & Keys.KeyCode));
    }
    internal bool Record(uint modifiers, uint key)
    {
        if (!Listening) return false;
        if (key == (uint)Keys.Escape) { Cancel(); return true; }
        if (key == (uint)Keys.ControlKey || key == (uint)Keys.LControlKey || key == (uint)Keys.RControlKey
            || key == (uint)Keys.ShiftKey || key == (uint)Keys.LShiftKey || key == (uint)Keys.RShiftKey
            || key == (uint)Keys.Menu || key == (uint)Keys.LMenu || key == (uint)Keys.RMenu
            || key == (uint)Keys.LWin || key == (uint)Keys.RWin) return true;
        HasInput = true;
        if (!CapturePreferences.ValidHotkey(modifiers, key)) { Error = Invalid; return true; }
        Modifiers = modifiers; Key = key; Error = null;
        return true;
    }
    internal bool RecordHotkey(IntPtr packed)
    {
        if (!Listening) return false;
        long value = packed.ToInt64();
        return Record((uint)(value & 0xffff) & ~0x4000U, (uint)((value >> 16) & 0xffff));
    }
    internal bool TrySave(Func<uint, uint, bool> commit)
    {
        if (Listening && !HasInput) { Error = "Önce istediğiniz birleşime basın; Esc ile iptal edebilirsiniz."; return false; }
        if (Error != null || !CapturePreferences.ValidHotkey(Modifiers, Key)) {
            if (Error == null) Error = Invalid;
            return false;
        }
        if (!commit(Modifiers, Key)) return false;
        Listening = false; HasInput = false; Error = null;
        return true;
    }
}

internal sealed class CaptureHotkey : IDisposable
{
    readonly IntPtr window;
    readonly HashSet<int> held = new HashSet<int>();
    internal int ActiveId { get; private set; }
    internal uint Modifiers { get; private set; }
    internal uint Key { get; private set; }
    internal CaptureHotkey(IntPtr window) { this.window = window; ActiveId = -1; }
    internal bool Matches(int id, IntPtr packed)
    {
        return id == ActiveId && held.Contains(id) && MatchesKeys(packed, Modifiers, Key);
    }
    internal static bool MatchesKeys(IntPtr packed, uint modifiers, uint key)
    {
        long value = packed.ToInt64();
        return (value & ~0x4000L) == ((long)key << 16 | modifiers);
    }
    internal void Assign(uint modifiers, uint key)
    {
        if (!CapturePreferences.ValidHotkey(modifiers, key))
            throw new ArgumentException("Bu birleşim kullanılamaz. Bir değiştirici ve farklı bir tuş seçin.");
        if (ActiveId >= 0 && Modifiers == modifiers && Key == key) return;
        int next = !held.Contains(140) ? 140 : !held.Contains(141) ? 141 : -1;
        if (next < 0) throw new InvalidOperationException("Önceki kısayol kaydı bırakılamadı; Üstte'yi yeniden açın.");
        if (!Native.RegisterHotKey(window, next, modifiers | 0x4000U, key)) {
            int code = Marshal.GetLastWin32Error();
            throw new InvalidOperationException(code == 1409
                ? "Bu kısayol başka bir uygulama tarafından kullanılıyor. Önceki kısayol korunuyor."
                : "Kısayol kaydedilemedi. Farklı bir birleşim seçin; önceki kayıt korunuyor.");
        }
        held.Add(next);
        if (ActiveId >= 0 && !Native.UnregisterHotKey(window, ActiveId)) {
            bool reverted = Native.UnregisterHotKey(window, next);
            if (reverted) held.Remove(next);
            throw new InvalidOperationException("Kısayol değiştirilemedi; önceki kısayol korunuyor."
                + (reverted ? "" : " Yeni kayıt pencere kapanınca bırakılacak; Üstte'yi yeniden açın."));
        }
        if (ActiveId >= 0) held.Remove(ActiveId);
        ActiveId = next; Modifiers = modifiers; Key = key;
    }
    internal string Clear()
    {
        foreach (int id in new List<int>(held))
            if (Native.UnregisterHotKey(window, id)) held.Remove(id);
        if (!held.Contains(ActiveId)) ActiveId = -1;
        return held.Count == 0 ? null : "Bazı kısayol kayıtları pencere kapanınca bırakılacak.";
    }
    public void Dispose() { Clear(); }
}

internal static class CaptureNative
{
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] static extern bool BitBlt(IntPtr destination, int x, int y, int width, int height, IntPtr source, int sx, int sy, uint operation);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
    internal static void Settle()
    {
        try {
            if (DwmFlush() < 0) throw new InvalidOperationException("Masaüstü görüntüsü hazırlanamadı; yeniden deneyin.");
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }
    internal static Bitmap Grab(Rectangle bounds)
    {
        CaptureGeometry.Require(bounds);
        Bitmap image = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        try {
            using (Graphics graphics = Graphics.FromImage(image)) {
                IntPtr screen = GetDC(IntPtr.Zero);
                if (screen == IntPtr.Zero) throw new InvalidOperationException("Ekran görüntüsü okunamadı.");
                try {
                    IntPtr destination = graphics.GetHdc();
                    try {
                        if (!BitBlt(destination, 0, 0, bounds.Width, bounds.Height, screen, bounds.Left, bounds.Top, 0x40CC0020U))
                            throw new InvalidOperationException("Ekran görüntüsü alınamadı. Pencere modunda yeniden deneyin.");
                    }
                    finally { graphics.ReleaseHdc(destination); }
                }
                finally { ReleaseDC(IntPtr.Zero, screen); }
            }
            return image;
        }
        catch { image.Dispose(); throw; }
    }
}

internal sealed class ReferenceOverlay : Form
{
    const uint NoActivate = 0x08000000;
    readonly Action<Rectangle> placed;
    readonly Action<string> notify;
    readonly System.Windows.Forms.Panel bar;
    readonly Font ownFont = new Font("Segoe UI", 10F);
    Bitmap image;
    bool editing;
    int percent = 85;
    internal bool Editing { get { return editing; } }
    internal bool HasImage { get { return image != null; } }
    internal Bitmap CurrentImage { get { return image; } }
    internal ReferenceOverlay(Action<Rectangle> placed, Action<string> notify)
    {
        this.placed = placed; this.notify = notify;
        Text = AccessibleName = "Üstte referans görüntüsü";
        Icon = AppVisuals.Icon;
        Font = ownFont; AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; MinimumSize = new Size(2, 2);
        BackColor = Color.Black; DoubleBuffered = true; ResizeRedraw = true; KeyPreview = true;
        bar = new System.Windows.Forms.Panel { Dock = DockStyle.Top, Height = UiTheme.Unit(this, 34), BackColor = UiTheme.Surface, Visible = false };
        UiButton done = new UiButton { Text = "Kilitle", AccessibleName = "Görüntüyü kilitle ve tıklama geçişini aç", Dock = DockStyle.Right, Width = UiTheme.Unit(this, 80), Font = Font };
        UiLabel help = new UiLabel { Text = "Taşı / boyutlandır", Dock = DockStyle.Fill, ForeColor = UiTheme.Text,
            BackColor = UiTheme.Surface, Font = Font, TextAlign = ContentAlignment.MiddleCenter };
        done.Click += delegate { TryLock(); };
        bar.Controls.Add(help); bar.Controls.Add(done); Controls.Add(bar);
        bar.MouseDown += Drag; help.MouseDown += Drag;
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get {
            CreateParams p = base.CreateParams;
            p.ExStyle |= unchecked((int)(Native.Layered | Native.Topmost | 0x80U));
            if (!editing) p.ExStyle |= unchecked((int)(NoActivate | Native.Transparent));
            return p;
        }
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyNative(); }
    void ApplyNative()
    {
        if (!IsHandleCreated || IsDisposed) return;
        uint ex = Native.ExStyle(Handle) | Native.Layered | Native.Topmost | 0x80U;
        ex = editing ? ex & ~(NoActivate | Native.Transparent) : ex | NoActivate | Native.Transparent;
        Native.SetExStyle(Handle, ex);
        Native.Layer(Handle, 0, (byte)((percent * 255 + 50) / 100), Native.AlphaFlag);
        Native.ZOrder(Handle, true);
    }
    internal void SetPercent(int value)
    {
        if (value < 20 || value > 100) throw new ArgumentOutOfRangeException("value");
        int previous = percent; percent = value;
        try { ApplyNative(); }
        catch {
            percent = previous;
            try { ApplyNative(); } catch (Exception) { Hide(); }
            throw;
        }
    }
    internal void Replace(Bitmap next, Rectangle bounds)
    {
        if (next == null || Object.ReferenceEquals(next, image)) throw new ArgumentException("Yeni görüntü geçersiz.");
        if (next.Width < 2 || next.Height < 2 || (long)next.Width * next.Height > 16777216)
            throw new ArgumentException("Yeni görüntünün boyutu geçersiz.");
        if (editing) throw new InvalidOperationException("Önce görüntüyü kilitleyin.");
        Bitmap previous = image;
        Rectangle previousBounds = Bounds;
        bool wasVisible = Visible;
        try {
            Bounds = bounds; image = next;
            ApplyNative();
            Show();
            Native.ZOrder(Handle, true);
            Invalidate();
            Update();
        }
        catch {
            image = previous;
            try { Bounds = previousBounds; if (!wasVisible) Hide(); Invalidate(); }
            catch (Exception) { }
            throw;
        }
        if (previous != null) previous.Dispose();
    }
    internal void BeginEdit()
    {
        if (!HasImage) return;
        editing = true; bar.Visible = true;
        try { ApplyNative(); Show(); Activate(); Invalidate(); }
        catch { TryLock(); throw; }
    }
    internal void Lock()
    {
        bool changed = editing;
        editing = false; bar.Visible = false;
        ApplyNative(); Invalidate();
        if (changed && image != null) placed(Bounds);
    }
    void TryLock()
    {
        try { Lock(); }
        catch (Exception error) { Hide(); notify(error.Message); }
    }
    internal void ClearImage()
    {
        Lock(); Hide();
        Bitmap previous = image; image = null;
        if (previous != null) previous.Dispose();
        Invalidate();
    }
    void Drag(object sender, MouseEventArgs e)
    {
        if (!editing || e.Button != MouseButtons.Left) return;
        CaptureNative.ReleaseCapture();
        InteractionNative.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Drag(this, e); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (editing) TryLock(); }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); if (editing && image != null) placed(Bounds); }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (editing && (keyData == Keys.Escape || keyData == Keys.Enter)) { TryLock(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    protected override void WndProc(ref Message m)
    {
        if (!editing && m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
        if (!editing && m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }
        base.WndProc(ref m);
        if (editing && m.Msg == 0x84) {
            long packed = m.LParam.ToInt64();
            Point point = PointToClient(new Point(unchecked((short)(packed & 0xffff)), unchecked((short)((packed >> 16) & 0xffff))));
            int edge = UiTheme.Unit(this, 6);
            bool left = point.X < edge, right = point.X >= ClientSize.Width - edge;
            bool top = point.Y < edge, bottom = point.Y >= ClientSize.Height - edge;
            int hit = top ? (left ? 13 : right ? 14 : 12) : bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : right ? 11 : 0;
            if (hit != 0) m.Result = new IntPtr(hit);
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (image == null) return;
        Rectangle available = ClientRectangle;
        if (editing) { available.Y += bar.Height; available.Height -= bar.Height; }
        if (available.Width <= 0 || available.Height <= 0) return;
        double scale = Math.Min(available.Width / (double)image.Width, available.Height / (double)image.Height);
        int w = Math.Max(1, (int)Math.Round(image.Width * scale)), h = Math.Max(1, (int)Math.Round(image.Height * scale));
        Rectangle destination = new Rectangle(available.Left + (available.Width - w) / 2, available.Top + (available.Height - h) / 2, w, h);
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(image, destination, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
        if (editing) UiTheme.Outline(e.Graphics, UiTheme.Accent, ClientRectangle, false);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    { e.Cancel = true; TryLock(); Hide(); base.OnFormClosing(e); }
    protected override void Dispose(bool disposing)
    {
        if (disposing && image != null) { image.Dispose(); image = null; }
        base.Dispose(disposing);
        if (disposing) ownFont.Dispose();
    }
}

internal sealed class CaptureAreaPicker : Form
{
    readonly Action<Rectangle, string> completed;
    readonly Timer pulse = new Timer { Interval = 80 };
    readonly Font ownFont = new Font("Segoe UI", 12F);
    bool started, finishing, dragging;
    Point origin;
    Rectangle selection;
    DateTime deadline;
    internal CaptureAreaPicker(Action<Rectangle, string> completed)
    {
        this.completed = completed;
        Font = ownFont; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; Bounds = SystemInformation.VirtualScreen;
        BackColor = Color.Black; Opacity = 0.35; Cursor = Cursors.Cross; KeyPreview = true; DoubleBuffered = true;
        pulse.Tick += delegate {
            if (DateTime.UtcNow >= deadline) Finish(Rectangle.Empty, "Alan seçimi zaman aşımına uğradı.");
            else if (Native.GetForegroundWindow() != Handle || !Capture)
                Finish(Rectangle.Empty, "Odak veya fare yakalaması değişti; alan seçimi iptal edildi.");
        };
    }
    protected override CreateParams CreateParams
    { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80; return p; } }
    internal void Start()
    {
        if (finishing || started) throw new InvalidOperationException("Alan seçimi yeniden başlatılamaz.");
        deadline = DateTime.UtcNow.AddSeconds(60);
        Show();
        if (Native.GetForegroundWindow() != Handle) Native.SetForegroundWindow(Handle);
        if (Native.GetForegroundWindow() != Handle) throw new InvalidOperationException("Alan seçimi odağı alınamadı; yeniden deneyin.");
        Capture = true;
        if (!Capture) throw new InvalidOperationException("Alan seçimi için fare yakalanamadı.");
        started = true; pulse.Start();
    }
    internal void Cancel() { Finish(Rectangle.Empty, null); }
    void Finish(Rectangle chosen, string error)
    {
        if (finishing) return;
        finishing = true;
        pulse.Stop();
        Hide();
        if (IsHandleCreated) Capture = false;
        completed(chosen, error);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || finishing) return;
        dragging = true; origin = PointToScreen(e.Location); selection = Rectangle.Empty;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging || finishing) return;
        selection = CaptureGeometry.Selection(origin, PointToScreen(e.Location), Bounds); Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (finishing) return;
        if (e.Button == MouseButtons.Right) { Cancel(); return; }
        if (e.Button != MouseButtons.Left || !dragging) return;
        Rectangle chosen = CaptureGeometry.Selection(origin, PointToScreen(e.Location), Bounds);
        try { CaptureGeometry.Require(chosen); Finish(chosen, null); }
        catch (Exception error) { Finish(Rectangle.Empty, error.Message); }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Escape || keyData == (Keys.Alt | Keys.F4)) Cancel();
        return true;
    }
    protected override void OnKeyDown(KeyEventArgs e) { e.Handled = e.SuppressKeyPress = true; }
    protected override void OnKeyPress(KeyPressEventArgs e) { e.Handled = true; }
    protected override void OnDeactivate(EventArgs e)
    { base.OnDeactivate(e); if (started && !finishing) Finish(Rectangle.Empty, "Odak değişti; alan seçimi iptal edildi."); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    { base.OnMouseCaptureChanged(e); if (started && !finishing && !Capture) Finish(Rectangle.Empty, "Fare yakalaması bırakıldı; alan seçimi iptal edildi."); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Rectangle work = Screen.FromPoint(Control.MousePosition).WorkingArea;
        Point help = PointToClient(new Point(work.Left + 24, work.Top + 24));
        TextRenderer.DrawText(e.Graphics, "Alanı sürükleyin · Esc / sağ tık: iptal", Font, help, Color.White, Color.Black);
        if (selection.Width > 0 && selection.Height > 0) {
            Rectangle local = new Rectangle(PointToClient(selection.Location), selection.Size);
            using (Pen pen = new Pen(Color.White, 3)) e.Graphics.DrawRectangle(pen, local.X, local.Y, local.Width - 1, local.Height - 1);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed) {
            finishing = true; pulse.Stop(); pulse.Dispose();
            if (IsHandleCreated) Capture = false;
        }
        base.Dispose(disposing);
        if (disposing) ownFont.Dispose();
    }
}

internal sealed class CaptureController : IDisposable
{
    sealed class HiddenSurface
    {
        internal Form Form;
        internal bool Topmost;
    }
    readonly Panel panel;
    readonly MiniBar mini;
    readonly Manager manager;
    readonly Func<bool> selectionFree;
    readonly Action<string> notify;
    readonly ReferenceOverlay overlay;
    readonly List<HiddenSurface> hidden = new List<HiddenSurface>();
    CapturePreferences preferences;
    CaptureHotkey hotkey;
    CaptureSettings settings;
    CaptureAreaPicker areaPicker;
    readonly string path;
    string startupWarning;
    bool busy, disposed, pausedReference;
    int generation;
    Rectangle captureBounds;
    PickIdentity captureTarget;
    internal bool Busy { get { return busy || overlay.Editing; } }
    internal CapturePreferences Settings { get { return preferences.Copy(); } }
    internal string BindingText
    {
        get { return hotkey != null && hotkey.ActiveId >= 0
            ? "Etkin kısayol: " + CapturePreferences.HotkeyText(hotkey.Modifiers, hotkey.Key)
            : "Kısayol kayıtlı değil. Görüntü al düğmesini kullanabilirsiniz."; }
    }
    internal CaptureController(Panel panel, MiniBar mini, Manager manager, Func<bool> selectionFree, Action<string> notify)
    {
        this.panel = panel; this.mini = mini; this.manager = manager; this.selectionFree = selectionFree; this.notify = notify;
        try { path = CapturePreferences.DefaultPath; preferences = CapturePreferences.Load(path, out startupWarning); }
        catch (Exception) { preferences = new CapturePreferences(); startupWarning = "Görüntü ayarları bu oturumda saklanacak; yerel ayar klasörü kullanılamıyor."; }
        overlay = new ReferenceOverlay(delegate(Rectangle bounds) {
            preferences.Bounds = CaptureGeometry.Placement(bounds, bounds.Size, Screen.FromRectangle(bounds).WorkingArea);
            if (overlay.Bounds != preferences.Bounds) overlay.Bounds = preferences.Bounds;
            Save();
        }, notify);
        overlay.SetPercent(preferences.Opacity);
    }
    internal void Start()
    {
        if (disposed || hotkey != null) return;
        hotkey = new CaptureHotkey(panel.Handle);
        try { hotkey.Assign(preferences.Modifiers, preferences.Key); }
        catch (Exception error) { startupWarning = (startupWarning == null ? "" : startupWarning + "\n") + error.Message + "\n" + BindingText; }
        if (startupWarning != null) { notify(startupWarning); startupWarning = null; }
    }
    internal bool RecordHotkey(IntPtr packed)
    {
        return settings != null && !settings.IsDisposed && settings.RecordHotkey(packed);
    }
    internal bool MatchesHotkey(int id, IntPtr packed)
    {
        return hotkey != null && hotkey.Matches(id, packed);
    }
    internal void AddTray(ContextMenuStrip menu)
    {
        ToolStripMenuItem reference = new ToolStripMenuItem("Referans görüntü");
        reference.DropDownItems.Add("Görüntü al", null, delegate { Request(false); });
        reference.DropDownItems.Add("Görüntü ayarları", null, delegate { OpenSettings(); });
        reference.DropDownItems.Add("Alanı yeniden seç", null, delegate { Request(true); });
        reference.DropDownItems.Add("Göster / gizle", null, delegate { ToggleVisible(); });
        reference.DropDownItems.Add("Yerleştir / kilitle", null, delegate { TogglePlacement(); });
        reference.DropDownItems.Add("Görüntüyü kaldır", null, delegate { Clear(); });
        menu.Items.Add(reference);
    }
    internal void OpenSettings()
    {
        if (disposed || busy) return;
        if (settings == null || settings.IsDisposed) {
            settings = new CaptureSettings(this);
            settings.FormClosed += delegate { settings = null; };
            settings.Show(panel);
        }
        else settings.Show();
        settings.Activate();
    }
    internal bool Apply(CapturePreferences proposed, out string error)
    {
        error = null;
        if (disposed || busy) { error = "Önce yakalamayı bitirin."; return false; }
        int previousOpacity = preferences.Opacity;
        try {
            proposed.Validate();
            if (hotkey == null) throw new InvalidOperationException("Kısayol henüz hazır değil.");
            overlay.SetPercent(proposed.Opacity);
            try { hotkey.Assign(proposed.Modifiers, proposed.Key); }
            catch {
                try { overlay.SetPercent(previousOpacity); } catch (Exception) { overlay.Hide(); }
                throw;
            }
            preferences = proposed.Copy();
            error = Save();
            return true;
        }
        catch (Exception failure) { error = failure.Message; return false; }
    }
    string Save()
    {
        string error = preferences.Save(path);
        if (error != null) notify(error);
        return error;
    }
    internal void Request(bool reselect)
    {
        if (disposed || busy || !selectionFree()) return;
        if (overlay.Editing) { notify("Yeni görüntü almadan önce yerleştirmeyi Kilitle ile bitirin."); return; }
        try {
            CaptureSource source = reselect ? CaptureSource.Area : preferences.Source;
            Point pointer = Native.Cursor();
            PickIdentity target = null;
            if (source == CaptureSource.ForegroundWindow) {
                IntPtr h = Native.GetForegroundWindow();
                if (!InteractionNative.Allowed(manager, h))
                    throw new InvalidOperationException("Yakalamak istediğiniz harici pencereye geçip görüntü kısayolunu kullanın.");
                target = PickIdentity.Read(h);
                if (!target.Matches()) throw new InvalidOperationException("Öndeki pencere değişti; yeniden deneyin.");
            }
            busy = true;
            int request = ++generation;
            panel.BeginInvoke(new MethodInvoker(delegate {
                if (disposed || !busy || request != generation) return;
                BeginCapture(source, pointer, target, reselect);
            }));
        }
        catch (Exception error) { Finish(false, error.Message); }
    }
    void HideSurfaces()
    {
        // Snapshot owned windows before hiding their owner can hide them implicitly.
        foreach (Form form in new Form[] { panel, mini, settings, overlay }) {
            if (form != null && !form.IsDisposed && form.Visible)
                hidden.Add(new HiddenSurface { Form = form, Topmost = form.TopMost });
        }
        foreach (HiddenSurface entry in hidden) entry.Form.Hide();
    }
    void BeginCapture(CaptureSource source, Point pointer, PickIdentity target, bool reselect)
    {
        try {
            HideSurfaces();
            captureTarget = target;
            if (source == CaptureSource.Area) {
                bool valid = CaptureGeometry.Valid(preferences.Area, SystemInformation.VirtualScreen);
                if (valid) {
                    try { CaptureGeometry.Require(preferences.Area); }
                    catch (InvalidOperationException) { valid = false; }
                }
                if (reselect || !valid) {
                    areaPicker = new CaptureAreaPicker(delegate(Rectangle chosen, string error) {
                        if (disposed) return;
                        try {
                            int request = generation;
                            panel.BeginInvoke(new MethodInvoker(delegate {
                                if (disposed || !busy || request != generation) return;
                                try {
                                    CaptureAreaPicker completedPicker = areaPicker;
                                    areaPicker = null;
                                    if (completedPicker != null) completedPicker.Dispose();
                                    if (chosen == Rectangle.Empty || error != null) { Finish(false, error); return; }
                                    CaptureGeometry.Require(chosen);
                                    captureBounds = chosen; captureTarget = null;
                                    CompleteCapture(chosen);
                                }
                                catch (Exception failure) { Finish(false, failure.Message); }
                            }));
                        }
                        catch (Exception failure) { Finish(false, failure.Message); }
                    });
                    areaPicker.Start();
                    return;
                }
                captureBounds = preferences.Area;
            }
            else if (source == CaptureSource.PointerScreen) captureBounds = Screen.FromPoint(pointer).Bounds;
            else captureBounds = WindowBounds(target);
            CaptureGeometry.Require(captureBounds);
            CompleteCapture(Rectangle.Empty);
        }
        catch (Exception error) { Finish(false, error.Message); }
    }
    Rectangle WindowBounds(PickIdentity target)
    {
        if (target == null || !target.Matches() || Native.GetForegroundWindow() != target.Handle
            || !InteractionNative.Allowed(manager, target.Handle))
            throw new InvalidOperationException("Öndeki pencere değişti veya kapandı; önceki görüntü korundu.");
        Rectangle bounds = Rectangle.Intersect(Native.Bounds(target.Handle), SystemInformation.VirtualScreen);
        if (!target.Matches()) throw new InvalidOperationException("Pencere kimliği değişti; önceki görüntü korundu.");
        return bounds;
    }
    void CompleteCapture(Rectangle selectedArea)
    {
        if (disposed || !busy) return;
        Bitmap next = null;
        bool success = false;
        string error = null;
        try {
            CaptureNative.Settle();
            if (captureTarget != null) captureBounds = WindowBounds(captureTarget);
            CaptureGeometry.Require(captureBounds);
            next = CaptureNative.Grab(captureBounds);
            if (captureTarget != null && (!captureTarget.Matches() || Native.GetForegroundWindow() != captureTarget.Handle))
                throw new InvalidOperationException("Yakalama sırasında pencere değişti; önceki görüntü korundu.");
            Rectangle monitorReference = preferences.Bounds == Rectangle.Empty ? captureBounds : preferences.Bounds;
            Rectangle bounds = CaptureGeometry.Placement(preferences.Bounds, next.Size, Screen.FromRectangle(monitorReference).WorkingArea);
            overlay.Replace(next, bounds);
            next = null; success = true;
            preferences.Bounds = overlay.Bounds;
            if (selectedArea != Rectangle.Empty) {
                preferences.Area = selectedArea;
                preferences.Source = CaptureSource.Area;
                if (settings != null && !settings.IsDisposed) settings.AreaSelected();
            }
        }
        catch (Exception failure) { error = failure.Message; }
        finally {
            if (next != null) next.Dispose();
            Finish(success, error);
        }
        if (success && !disposed) Save();
    }
    void Finish(bool success, string error)
    {
        if (disposed) return;
        ++generation;
        if (areaPicker != null) { CaptureAreaPicker current = areaPicker; areaPicker = null; current.Dispose(); }
        busy = false; captureTarget = null;
        HiddenSurface[] restore = hidden.ToArray(); hidden.Clear();
        foreach (HiddenSurface entry in restore) {
            Form form = entry.Form;
            if (!CaptureVisibility.ShouldRestore(success, true, form.IsDisposed)) continue;
            try {
                form.TopMost = entry.Topmost;
                if (form == panel) panel.ShowPassive();
                else form.Show();
            }
            catch (Exception) { error = (error == null ? "" : error + "\n") + "Bir Üstte penceresi geri gösterilemedi; tepsi menüsünü kullanın."; }
        }
        if (error != null) notify(error);
    }
    internal void CancelPending()
    {
        if (!disposed && busy) Finish(false, null);
    }
    internal void PauseReference()
    {
        if (disposed) return;
        if (overlay.Editing) overlay.Lock();
        pausedReference = overlay.Visible;
        overlay.Hide();
    }
    internal void ResumeReference()
    {
        bool show = pausedReference; pausedReference = false;
        if (disposed || !show || !overlay.HasImage) return;
        try { overlay.Show(); }
        catch (Exception error) { notify(error.Message); }
    }
    internal void ToggleVisible()
    {
        if (disposed) return;
        CancelPending();
        if (!overlay.HasImage) { notify("Önce bir görüntü alın."); return; }
        try {
            if (overlay.Editing) overlay.Lock();
            if (overlay.Visible) overlay.Hide(); else overlay.Show();
        }
        catch (Exception error) { notify(error.Message); }
    }
    internal void TogglePlacement()
    {
        if (disposed || busy) return;
        if (!overlay.HasImage) { notify("Önce bir görüntü alın."); return; }
        try { if (overlay.Editing) overlay.Lock(); else overlay.BeginEdit(); }
        catch (Exception error) { notify(error.Message); }
    }
    internal void Clear()
    {
        if (disposed) return;
        CancelPending();
        try { overlay.ClearImage(); }
        catch (Exception error) { notify(error.Message); }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; ++generation;
        if (areaPicker != null) { areaPicker.Dispose(); areaPicker = null; }
        if (settings != null) { CaptureSettings current = settings; settings = null; current.Dispose(); }
        overlay.Dispose();
        if (hotkey != null) hotkey.Dispose();
        hidden.Clear();
    }
}

internal sealed class CaptureSettings : Form
{
    readonly CaptureController controller;
    readonly Font ownFont = new Font("Segoe UI", 10F);
    readonly ComboBox source, key;
    readonly CheckBox ctrl, alt, shift;
    readonly UiSlider opacity;
    readonly UiLabel number, binding, hint;
    readonly List<uint> keys = new List<uint>();
    readonly UiButton recordShortcut, cancelShortcut, save;
    readonly CaptureShortcutDraft draft;
    bool syncingShortcut;
    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    internal CaptureSettings(CaptureController controller)
    {
        this.controller = controller;
        CapturePreferences saved = controller.Settings;
        draft = new CaptureShortcutDraft(saved.Modifiers, saved.Key);
        Text = AccessibleName = "Referans görüntü ayarları";
        Icon = AppVisuals.Icon;
        Font = ownFont; BackColor = UiTheme.Background; ForeColor = UiTheme.Text; KeyPreview = true;
        AutoScaleDimensions = new SizeF(7F, 17F); AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.Sizable; MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 580);
        MinimumSize = SizeFromClientSize(new Size(500, 320));
        AutoScroll = true;
        TableLayoutPanel root = UiTheme.Grid(-100); root.Padding = new Padding(16);
        root.Dock = DockStyle.Top;
        root.AutoSize = true; root.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        root.RowCount = 12; root.RowStyles.Clear();
        foreach (int height in new int[] { 28, 34, 64, 30, 34, 30, 36, 38, 80, 38, 38, 46 })
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        Controls.Add(root);
        root.Controls.Add(TextLabel("Görüntü kaynağı", false), 0, 0);
        source = Choice("Görüntü kaynağı"); source.Items.AddRange(new object[] { "Seçilen alan", "İmlecin bulunduğu ekran", "Öndeki harici pencere" });
        source.SelectedIndex = (int)saved.Source; source.TabIndex = 0;
        root.Controls.Add(source, 0, 1);
        hint = TextLabel("", true); hint.ForeColor = UiTheme.Muted;
        root.Controls.Add(hint, 0, 2);
        source.SelectedIndexChanged += delegate { UpdateHint(); }; UpdateHint();
        TableLayoutPanel readout = UiTheme.Grid(-100, 64);
        readout.Controls.Add(TextLabel("Görüntü görünürlüğü", false), 0, 0);
        number = TextLabel("%" + saved.Opacity, false); number.TextAlign = ContentAlignment.MiddleRight;
        readout.Controls.Add(number, 1, 0); root.Controls.Add(readout, 0, 3);
        opacity = new UiSlider { Dock = DockStyle.Fill, Margin = Padding.Empty, Value = saved.Opacity, Font = Font,
            AccessibleName = "Referans görüntü görünürlüğü", AccessibleDescription = "Yüzde 20 ile 100. Sabit harici pencerelerin ayarından bağımsızdır.", TabIndex = 1 };
        opacity.ValueChanged += delegate { number.Text = "%" + opacity.Value; }; root.Controls.Add(opacity, 0, 4);
        root.Controls.Add(TextLabel("Görüntü alma kısayolu", false), 0, 5);
        TableLayoutPanel shortcut = UiTheme.Grid(80, 72, 84, -100); shortcut.TabIndex = 2;
        ctrl = Modifier("Ctrl", (saved.Modifiers & 2) != 0, 0);
        alt = Modifier("Alt", (saved.Modifiers & 1) != 0, 1);
        shift = Modifier("Shift", (saved.Modifiers & 4) != 0, 2);
        key = Choice("Kısayol tuşu"); key.TabIndex = 3;
        keys.Add(0x20);
        for (uint value = 0x30; value <= 0x39; value++) keys.Add(value);
        for (uint value = 0x41; value <= 0x5A; value++) keys.Add(value);
        for (uint value = 0x70; value <= 0x87; value++) if (value != 0x7B) keys.Add(value);
        foreach (uint value in keys) key.Items.Add(CapturePreferences.KeyText(value));
        key.SelectedIndex = keys.IndexOf(saved.Key);
        shortcut.Controls.Add(ctrl, 0, 0); shortcut.Controls.Add(alt, 1, 0); shortcut.Controls.Add(shift, 2, 0); shortcut.Controls.Add(key, 3, 0);
        root.Controls.Add(shortcut, 0, 6);
        TableLayoutPanel recording = UiTheme.Grid(-65, -35); recording.TabIndex = 3;
        recordShortcut = Button("Kısayol kaydet", BeginRecording, 0);
        recordShortcut.AccessibleDescription = "Birleşime basın. Kaydet veya Enter uygular; Esc iptal eder.";
        cancelShortcut = Button("Kaydı iptal", CancelRecording, 1);
        recording.Controls.Add(recordShortcut, 0, 0); recording.Controls.Add(cancelShortcut, 1, 0);
        root.Controls.Add(recording, 0, 7);
        binding = TextLabel(controller.BindingText, true); binding.ForeColor = UiTheme.Muted;
        root.Controls.Add(binding, 0, 8);
        TableLayoutPanel positioning = UiTheme.Grid(-50, -50); positioning.TabIndex = 4;
        positioning.Controls.Add(Button("Alanı yeniden seç", delegate { RunAction(delegate { controller.Request(true); }); }, 0), 0, 0);
        positioning.Controls.Add(Button("Yerleştir / kilitle", delegate { RunAction(controller.TogglePlacement); }, 1), 1, 0);
        root.Controls.Add(positioning, 0, 9);
        TableLayoutPanel visibility = UiTheme.Grid(-50, -50); visibility.TabIndex = 5;
        visibility.Controls.Add(Button("Göster / gizle", delegate { RunAction(controller.ToggleVisible); }, 0), 0, 0);
        visibility.Controls.Add(Button("Görüntüyü kaldır", delegate { RunAction(controller.Clear); }, 1), 1, 0);
        root.Controls.Add(visibility, 0, 10);
        TableLayoutPanel actions = UiTheme.Grid(-34, -33, -33); actions.TabIndex = 6;
        save = Button("Kaydet", SaveSettings, 0);
        save.AccessibleDescription = "Ayarları uygula, kısayolu Windows'a kaydet ve diske yaz.";
        actions.Controls.Add(save, 0, 0);
        actions.Controls.Add(Button("Görüntü al", delegate { RunAction(delegate { controller.Request(false); }); }, 1), 1, 0);
        actions.Controls.Add(Button("Kapat", Close, 2), 2, 0);
        root.Controls.Add(actions, 0, 11);
        AcceptButton = save;
        ctrl.CheckedChanged += delegate { ManualCandidate(); };
        alt.CheckedChanged += delegate { ManualCandidate(); };
        shift.CheckedChanged += delegate { ManualCandidate(); };
        key.SelectedIndexChanged += delegate { ManualCandidate(); };
        UpdateRecording(null);
    }
    internal void AreaSelected()
    {
        // Only commit the explicitly reselected source. Keep pending opacity and shortcut edits.
        source.SelectedIndex = (int)CaptureSource.Area;
    }
    void UpdateHint()
    {
        string explanation = source.SelectedIndex == 0 ? "Alanı bir kez seçin; kısayol aynı alanı yeniler."
            : source.SelectedIndex == 1 ? "Kısayola bastığınız anda imlecin bulunduğu ekran alınır."
            : "Harici pencereye geçip kısayola basın; görünen ekran bölgesi alınır.";
        hint.Text = explanation + " Korumalı veya özel tam ekran içerik boş çıkabilir.";
    }
    UiLabel TextLabel(string text, bool wrap)
    {
        return new UiLabel { Text = text, Wrap = wrap, Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font,
            BackColor = UiTheme.Background, ForeColor = UiTheme.Text, TextAlign = ContentAlignment.MiddleLeft };
    }
    ComboBox Choice(string name)
    {
        return new ComboBox { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2), DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text, Font = Font, AccessibleName = name };
    }
    CheckBox Modifier(string text, bool value, int tab)
    {
        return new CheckBox { Text = text, Checked = value, Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font,
            BackColor = UiTheme.Background, ForeColor = UiTheme.Text, FlatStyle = FlatStyle.Flat, TabIndex = tab, AccessibleName = text };
    }
    UiButton Button(string text, Action action, int tab)
    {
        UiButton button = new UiButton { Text = text, AccessibleName = text, Dock = DockStyle.Fill,
            Margin = new Padding(2, 3, 2, 3), Font = Font, TabIndex = tab };
        button.Click += delegate { action(); }; return button;
    }
    void ManualCandidate()
    {
        if (syncingShortcut || draft.Listening) return;
        draft.SetCandidate((ctrl.Checked ? 2U : 0U) | (alt.Checked ? 1U : 0U) | (shift.Checked ? 4U : 0U),
            key.SelectedIndex >= 0 ? keys[key.SelectedIndex] : 0);
        UpdateRecording(null);
    }
    void UpdateRecording(string message)
    {
        syncingShortcut = true;
        try {
            ctrl.Checked = (draft.Modifiers & 2) != 0;
            alt.Checked = (draft.Modifiers & 1) != 0;
            shift.Checked = (draft.Modifiers & 4) != 0;
            key.SelectedIndex = keys.IndexOf(draft.Key);
        }
        finally { syncingShortcut = false; }
        ctrl.Enabled = alt.Enabled = shift.Enabled = key.Enabled = !draft.Listening;
        recordShortcut.Text = recordShortcut.AccessibleName = draft.Listening ? "Tuşlara bas…" : "Kısayol kaydet";
        cancelShortcut.Enabled = draft.Listening;
        string candidate = CapturePreferences.ValidHotkey(draft.Modifiers, draft.Key)
            ? CapturePreferences.HotkeyText(draft.Modifiers, draft.Key) : "Geçersiz birleşim";
        string prompt = draft.Listening
            ? (draft.HasInput ? "Aday: " + candidate + " · Kaydet / Enter: uygula; Esc: iptal."
                : "Ctrl, Alt veya Shift ile tuşlara basın; Esc: iptal.")
            : "Aday: " + candidate + " · Değişiklikler Kaydet ile uygulanır. Diğer düğmeler kayıtlı ayarları kullanır.";
        binding.Text = controller.BindingText + "\n" + (message ?? draft.Error ?? prompt);
        binding.ForeColor = message != null || draft.Error != null ? UiTheme.Accent : UiTheme.Muted;
    }
    void BeginRecording()
    {
        draft.Begin(); UpdateRecording(null); recordShortcut.Focus();
    }
    void CancelRecording()
    {
        if (draft == null || !draft.Listening) return;
        draft.Cancel();
        UpdateRecording("Kısayol kaydı iptal edildi; etkin kısayol değişmedi.");
    }
    internal bool RecordHotkey(IntPtr packed)
    {
        if (!draft.RecordHotkey(packed)) return false;
        UpdateRecording(null);
        return true;
    }
    void SaveSettings()
    {
        CapturePreferences proposed = controller.Settings;
        proposed.Source = (CaptureSource)source.SelectedIndex; proposed.Opacity = opacity.Value;
        string error = null;
        bool applied = draft.TrySave(delegate(uint modifiers, uint selectedKey) {
            proposed.Modifiers = modifiers; proposed.Key = selectedKey;
            return controller.Apply(proposed, out error);
        });
        UpdateRecording(applied ? (error ?? "Kaydedildi.") : (error ?? draft.Error));
    }
    void RunAction(Action action)
    {
        CancelRecording();
        // Capture hides this form only after taking the visibility snapshot.
        action();
    }
    bool ProcessRecordingKey(Keys keyData)
    {
        if (!draft.Listening) return false;
        if (keyData == Keys.Tab || keyData == (Keys.Shift | Keys.Tab)) return false;
        if ((keyData == Keys.Enter || keyData == Keys.Space) && cancelShortcut.Focused) {
            CancelRecording(); return true;
        }
        if (keyData == Keys.Enter || (keyData == Keys.Space && save.Focused)) {
            SaveSettings(); return true;
        }
        bool windowsKey = (GetKeyState((int)Keys.LWin) & 0x8000) != 0
            || (GetKeyState((int)Keys.RWin) & 0x8000) != 0;
        draft.Record(keyData, windowsKey);
        UpdateRecording(null);
        return true;
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ProcessRecordingKey(keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (ProcessRecordingKey(e.KeyData)) { e.Handled = e.SuppressKeyPress = true; return; }
        base.OnKeyDown(e);
    }
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (draft.Listening) { e.Handled = true; return; }
        base.OnKeyPress(e);
    }
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e); CancelRecording();
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) CancelRecording();
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Escape) {
            if (draft.Listening) CancelRecording(); else Close();
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && draft != null) draft.Cancel();
        base.Dispose(disposing);
        if (disposing) ownFont.Dispose();
    }
}

#if SELF_TESTS
internal static class CaptureTests
{
    static void Check(bool condition, string name, List<string> log)
    {
        if (!condition) throw new InvalidOperationException(name);
        log.Add("PASS: " + name);
    }
    static bool BitmapDisposed(Bitmap bitmap)
    {
        try { bitmap.GetPixel(0, 0); return false; }
        catch (ArgumentException) { return true; }
        catch (ExternalException) { return true; }
    }
    sealed class HotkeyTestWindow : NativeWindow, IDisposable
    {
        internal HotkeyTestWindow()
        {
            CreateHandle(new CreateParams { Caption = "Ustte capture hotkey test", Parent = new IntPtr(-3) });
        }
        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
    }
    static void Hotkeys(List<string> log)
    {
        using (HotkeyTestWindow owner = new HotkeyTestWindow())
        using (HotkeyTestWindow blocker = new HotkeyTestWindow())
        using (CaptureHotkey binding = new CaptureHotkey(owner.Handle)) {
            uint blocked = 0, initial = 0;
            bool probe = false;
            try {
                for (uint key = 0x70; key <= 0x87; key++) {
                    if (!CapturePreferences.ValidHotkey(7, key)) continue;
                    if (Native.RegisterHotKey(blocker.Handle, 97, 0x4007, key)) { blocked = key; break; }
                }
                if (blocked == 0) { log.Add("SKIP: no free test hotkey for conflict fixture"); return; }
                for (uint key = 0x70; key <= 0x87; key++) {
                    if (key == blocked || !CapturePreferences.ValidHotkey(7, key)) continue;
                    try { binding.Assign(7, key); initial = key; break; }
                    catch (InvalidOperationException) { }
                }
                if (initial == 0) { log.Add("SKIP: no second free test hotkey"); return; }
                int originalId = binding.ActiveId;
                IntPtr registered = new IntPtr(((long)initial << 16) | 7L);
                Check(binding.Matches(originalId, registered)
                    && binding.Matches(originalId, new IntPtr(registered.ToInt64() | 0x4000L))
                    && !binding.Matches(originalId + 1, registered)
                    && !binding.Matches(originalId, new IntPtr((long)blocked << 16 | 7L))
                    && !binding.Matches(originalId, IntPtr.Zero), "only active shortcut and matching key data accepted", log);
                bool rejected = false;
                try { binding.Assign(7, blocked); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected && binding.ActiveId == originalId && binding.Key == initial && binding.Modifiers == 7,
                    "conflicting registration retains original binding", log);
                rejected = false;
                try { binding.Assign(3, (uint)Keys.F7); }
                catch (ArgumentException) { rejected = true; }
                Check(rejected && binding.ActiveId == originalId, "existing Ustte hotkey cannot be replaced", log);
                Check(binding.Clear() == null, "capture hotkey cleanup returned success", log);
                probe = Native.RegisterHotKey(blocker.Handle, 98, 0x4007, initial);
                Check(probe, "released binding can be registered again", log);
            }
            finally {
                if (probe) Native.UnregisterHotKey(blocker.Handle, 98);
                if (blocked != 0) Native.UnregisterHotKey(blocker.Handle, 97);
            }
        }
    }
    static void Policies(List<string> log)
    {
        bool successPolicy = true, restorePolicy = true;
        foreach (bool visible in new bool[] { false, true }) {
            foreach (bool disposed in new bool[] { false, true }) {
                successPolicy &= !CaptureVisibility.ShouldRestore(true, visible, disposed);
                restorePolicy &= CaptureVisibility.ShouldRestore(false, visible, disposed) == (visible && !disposed);
            }
        }
        Check(successPolicy, "successful capture never restores control surfaces, including repeated hidden captures (pure policy)", log);
        Check(restorePolicy, "failure or cancellation restores only previously visible surviving surfaces (pure policy)", log);

        uint activeModifiers = 3, activeKey = (uint)Keys.F6;
        int commits = 0;
        CaptureShortcutDraft draft = new CaptureShortcutDraft(activeModifiers, activeKey);
        Func<uint, uint, bool> commit = delegate(uint modifiers, uint key) {
            commits++; activeModifiers = modifiers; activeKey = key; return true;
        };
        draft.Begin();
        draft.Record(Keys.ControlKey, false);
        draft.Record(Keys.LShiftKey, false);
        Check(!draft.HasInput && draft.Modifiers == 3 && draft.Key == (uint)Keys.F6
            && !draft.TrySave(commit) && commits == 0, "modifier-only recording cannot commit", log);
        draft.Record(Keys.Control | Keys.Shift | Keys.G, false);
        Check(draft.Listening && draft.Modifiers == 6 && draft.Key == (uint)Keys.G
            && draft.Error == null && commits == 0 && activeKey == (uint)Keys.F6,
            "pressed combination normalizes to an unsaved candidate", log);
        draft.Record(Keys.Escape, false);
        Check(!draft.Listening && draft.Modifiers == 3 && draft.Key == (uint)Keys.F6 && commits == 0,
            "Escape cancels recording without changing candidate or binding", log);
        draft.SetCandidate(6, (uint)Keys.H);
        draft.Begin(); draft.Record(Keys.Alt | Keys.J, false); draft.Cancel();
        Check(!draft.Listening && draft.Modifiers == 6 && draft.Key == (uint)Keys.H
            && activeModifiers == 3 && activeKey == (uint)Keys.F6,
            "focus-loss cancellation policy restores the prior unsaved candidate", log);

        draft.SetCandidate(3, (uint)Keys.F6); draft.Begin();
        Check(draft.RecordHotkey(new IntPtr(((long)Keys.F6 << 16) | 0x4003L))
            && draft.Listening && draft.Modifiers == 3 && draft.Key == (uint)Keys.F6 && commits == 0,
            "current WM_HOTKEY is consumed as a candidate and recording stays active", log);
        bool reservedRejected = true;
        foreach (uint key in new uint[] { 0x20, 0x76, 0x77, 0x78, 0x79, 0x7A }) {
            reservedRejected &= draft.RecordHotkey(new IntPtr(((long)key << 16) | 3L));
            reservedRejected &= draft.Error != null && !draft.TrySave(commit);
        }
        Check(reservedRejected && draft.Listening && commits == 0 && activeKey == (uint)Keys.F6,
            "all reserved panel WM_HOTKEY combinations are consumed and cannot commit", log);
        bool invalidRejected = true;
        draft.Record(Keys.G, false);
        invalidRejected &= draft.Error != null && !draft.TrySave(commit);
        draft.Record(Keys.Control | Keys.F12, false);
        invalidRejected &= draft.Error != null && !draft.TrySave(commit);
        draft.Record(Keys.Control | Keys.Tab, false);
        invalidRejected &= draft.Error != null && !draft.TrySave(commit);
        draft.Record(Keys.Control | Keys.G, true);
        invalidRejected &= draft.Error != null && !draft.TrySave(commit);
        Check(invalidRejected && commits == 0 && draft.Key == (uint)Keys.F6,
            "unmodified, F12, unsupported and Windows-key candidates preserve the old binding", log);

        draft.Record(Keys.Alt | Keys.Shift | Keys.K, false);
        int failedAttempts = 0;
        bool failed = !draft.TrySave(delegate(uint modifiers, uint key) { failedAttempts++; return false; });
        Check(failed && failedAttempts == 1 && draft.Listening && draft.Key == (uint)Keys.K
            && activeModifiers == 3 && activeKey == (uint)Keys.F6,
            "failed explicit commit retains the active binding and candidate for retry", log);
        Check(draft.TrySave(commit) && commits == 1 && !draft.Listening
            && activeModifiers == 5 && activeKey == (uint)Keys.K,
            "explicit successful Save commits the valid candidate and stops recording", log);
        draft.Cancel();
        Check(draft.Key == (uint)Keys.K
            && !draft.RecordHotkey(new IntPtr(((long)Keys.F7 << 16) | 3L)),
            "completed recorder releases normal hotkey routing without undoing Save", log);
    }
    internal static int Run(string logPath) { return Run(logPath, false); }
    internal static int RunHeadless(string logPath) { return Run(logPath, true); }
    static int Run(string logPath, bool headless)
    {
        List<string> log = new List<string>();
        log.Add(headless ? "MODE: headless; private TEMP settings fixtures and scoped message-only hotkey registrations"
            : "MODE: interactive capture self-test");
        int result = 0;
        string temporary = Path.Combine(Path.GetTempPath(), "Ustte.Capture." + Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(temporary);
            string path = Path.Combine(temporary, "settings.txt");
            string missingWarning;
            CapturePreferences defaults = CapturePreferences.Load(path, out missingWarning);
            Check(missingWarning == null && defaults.Source == CaptureSource.PointerScreen
                && defaults.Modifiers == 3 && defaults.Key == (uint)Keys.F6
                && defaults.Bounds == Rectangle.Empty && defaults.Area == Rectangle.Empty,
                "fresh settings default to full pointer monitor, Ctrl+Alt+F6 and initial placement", log);
            CapturePreferences saved = new CapturePreferences { Opacity = 63, Source = CaptureSource.PointerScreen,
                Bounds = new Rectangle(-900, 40, 320, 200), Area = new Rectangle(-1800, 30, 360, 240) };
            Check(saved.Save(path) == null, "settings written only to unique TEMP directory", log);
            string warning;
            CapturePreferences loaded = CapturePreferences.Load(path, out warning);
            Check(warning == null && loaded.Opacity == saved.Opacity && loaded.Source == saved.Source
                && loaded.Bounds == saved.Bounds && loaded.Area == saved.Area && loaded.Key == saved.Key
                && loaded.Modifiers == saved.Modifiers, "settings round trip", log);
            saved.Opacity = 71;
            Check(saved.Save(path) == null && CapturePreferences.Load(path, out warning).Opacity == 71,
                "atomic replacement of existing settings", log);
            string legacy = "version=1\nmodifiers=6\nkey=75\nsource=2\nopacity=67\nbounds=-496,16,480,270\narea=-1800,30,360,240\n";
            File.WriteAllText(path, legacy, new UTF8Encoding(false));
            loaded = CapturePreferences.Load(path, out warning);
            Check(warning == null && loaded.Bounds == Rectangle.Empty && loaded.Opacity == 67
                && loaded.Modifiers == 6 && loaded.Key == (uint)Keys.K
                && loaded.Source == CaptureSource.ForegroundWindow
                && loaded.Area == new Rectangle(-1800, 30, 360, 240) && File.ReadAllText(path) == legacy,
                "valid v1 migration invalidates only placement and loading does not rewrite the fixture", log);
            Check(loaded.Save(path) == null && File.ReadAllLines(path)[0] == "version=2",
                "placement revision is persisted at the existing settings path", log);
            Rectangle manualBounds = new Rectangle(-1700, 90, 700, 394);
            loaded.Bounds = manualBounds;
            Check(loaded.Save(path) == null, "new manual placement saved after migration", log);
            loaded = CapturePreferences.Load(path, out warning);
            Check(warning == null && loaded.Bounds == manualBounds && loaded.Opacity == 67
                && loaded.Modifiers == 6 && loaded.Key == (uint)Keys.K
                && loaded.Source == CaptureSource.ForegroundWindow && loaded.Area == new Rectangle(-1800, 30, 360, 240),
                "revision 2 round trip preserves subsequent user placement and all other settings", log);
            File.WriteAllText(path, legacy.Replace("opacity=67", "opacity=101"), new UTF8Encoding(false));
            loaded = CapturePreferences.Load(path, out warning);
            Check(warning != null && loaded.Opacity == 85 && loaded.Bounds == Rectangle.Empty,
                "invalid legacy settings are rejected before placement migration", log);
            File.WriteAllText(path, "version=99\n");
            loaded = CapturePreferences.Load(path, out warning);
            Check(warning != null && loaded.Opacity == 85 && loaded.Area == Rectangle.Empty
                && loaded.Source == CaptureSource.PointerScreen, "corrupt settings fall back", log);
            Check(saved.Save(temporary) != null, "unwritable settings destination is nonfatal", log);
            Check(!CapturePreferences.ValidHotkey(0, (uint)Keys.F6)
                && !CapturePreferences.ValidHotkey(3, (uint)Keys.Space)
                && !CapturePreferences.ValidHotkey(2, (uint)Keys.F12)
                && CapturePreferences.ValidHotkey(3, (uint)Keys.F6), "hotkey validation", log);
            Rectangle desktop = new Rectangle(-1920, -200, 3840, 1280);
            Point firstPixel = desktop.Location, lastPixel = new Point(desktop.Right - 1, desktop.Bottom - 1);
            Check(CaptureGeometry.Selection(firstPixel, lastPixel, desktop) == desktop
                && CaptureGeometry.Selection(lastPixel, firstPixel, desktop) == desktop,
                "full drag in both directions includes bottom and right pixels", log);
            Check(CaptureGeometry.Selection(new Point(-50, -50), new Point(-49, -49), desktop)
                == new Rectangle(-50, -50, 2, 2), "minimum two-pixel drag", log);
            Rectangle selection = CaptureGeometry.Selection(new Point(-1500, -100), new Point(-1700, 100), desktop);
            Check(selection == new Rectangle(-1700, -100, 201, 201) && CaptureGeometry.Valid(selection, desktop),
                "negative monitor selection coordinates", log);
            Check(!CaptureGeometry.Valid(new Rectangle(-2000, 0, 200, 200), desktop)
                && !CaptureGeometry.Valid(new Rectangle(0, 0, 1, 1), desktop)
                && !CaptureGeometry.Valid(new Rectangle(0, 0, 16384, 16384), new Rectangle(0, 0, 20000, 20000)),
                "offscreen, minimal and excessive capture sizes rejected", log);
            Rectangle work = new Rectangle(-1920, 0, 1920, 1040);
            Rectangle initialPlacement = CaptureGeometry.Placement(Rectangle.Empty, new Size(1920, 1080), work);
            Check(initialPlacement == new Rectangle(-1904, 250, 960, 540)
                && (long)initialPlacement.Width * initialPlacement.Height == 4L * 480 * 270,
                "initial full-monitor reference has four times the old area and is left-centered", log);
            Rectangle negativeWork = new Rectangle(-1600, -900, 1280, 720);
            Rectangle negativePlacement = CaptureGeometry.Placement(Rectangle.Empty, new Size(1920, 1080), negativeWork);
            Check(negativeWork.Contains(negativePlacement) && negativePlacement.Left == negativeWork.Left + 16
                && negativePlacement.Top == negativeWork.Top + (negativeWork.Height - negativePlacement.Height) / 2
                && Math.Abs((long)negativePlacement.Width * 1080 - (long)negativePlacement.Height * 1920) <= 1920,
                "default placement preserves aspect within pixel rounding at negative monitor origins", log);
            Rectangle smallWork = new Rectangle(-620, -360, 600, 340);
            Rectangle portrait = CaptureGeometry.Placement(Rectangle.Empty, new Size(500, 2000), smallWork);
            Check(portrait == new Rectangle(-604, -344, 77, 308) && smallWork.Contains(portrait)
                && (long)portrait.Width * 2000 == (long)portrait.Height * 500,
                "portrait reference fits a small working area with margins and preserved aspect", log);
            Rectangle positioned = new Rectangle(-1400, 180, 730, 411);
            Check(CaptureGeometry.Placement(positioned, new Size(1920, 1080), work) == positioned,
                "valid explicit user placement wins over the new default", log);
            Rectangle clamped = CaptureGeometry.Placement(new Rectangle(5000, -5000, 4000, 3000), new Size(120, 80), work);
            Check(work.Contains(clamped)
                && Math.Abs((long)clamped.Width * 3000 - (long)clamped.Height * 4000) <= 4000,
                "saved overlay bounds clamp proportionally after monitor change", log);
            Policies(log);
            Hotkeys(log);
            if (headless) {
                log.Add("SKIP: interactive picker, tray, overlay, shortcut recorder UI, visual acceptance, physical hotkey routing and game behavior; no forms shown or activated and no desktop pixels captured");
            }
            else {
            int dispatches = 0;
            using (Form host = new Form { Text = "Üstte seçici olay sınaması", ClientSize = new Size(240, 80) }) {
                PickerButton button = new PickerButton(delegate(bool drag) { dispatches++; });
                host.Controls.Add(button); host.Show(); Application.DoEvents();
                IntPtr buttonHandle = button.Handle;
                MethodInfo click = typeof(PickerButton).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
                click.Invoke(button, new object[] { EventArgs.Empty });
                Check(dispatches == 0, "picker does not start inside button click stack", log);
                Application.DoEvents();
                Check(dispatches == 1, "picker dispatch occurs once after event unwinds; not a physical routing test", log);
            }
            using (ReferenceOverlay overlay = new ReferenceOverlay(delegate(Rectangle bounds) { }, delegate(string message) { throw new InvalidOperationException(message); })) {
                IntPtr foreground = Native.GetForegroundWindow();
                Bitmap first = new Bitmap(120, 80, PixelFormat.Format32bppRgb);
                using (Graphics graphics = Graphics.FromImage(first)) graphics.Clear(Color.CornflowerBlue);
                Rectangle bounds = CaptureGeometry.Placement(Rectangle.Empty, first.Size, Screen.PrimaryScreen.WorkingArea);
                try { overlay.Replace(first, bounds); }
                catch { first.Dispose(); throw; }
                Application.DoEvents();
                uint required = Native.Layered | Native.Transparent | Native.Topmost | 0x08000080U;
                Check((Native.ExStyle(overlay.Handle) & required) == required, "normal overlay native styles", log);
                Check(Native.GetForegroundWindow() == foreground, "synthetic overlay show preserves sampled foreground", log);
                overlay.SetPercent(63);
                uint color, flags; byte alpha;
                Check(Native.GetLayeredWindowAttributes(overlay.Handle, out color, out alpha, out flags)
                    && alpha == 161 && flags == Native.AlphaFlag, "overlay alpha independent of target manager", log);
                Bitmap second = new Bitmap(160, 90, PixelFormat.Format32bppRgb);
                using (Graphics graphics = Graphics.FromImage(second)) graphics.Clear(Color.Goldenrod);
                try { overlay.Replace(second, bounds); }
                catch { second.Dispose(); throw; }
                Check(BitmapDisposed(first) && Object.ReferenceEquals(overlay.CurrentImage, second), "replacement disposes prior bitmap", log);
                bool rejected = false;
                try { overlay.Replace(null, bounds); }
                catch (ArgumentException) { rejected = true; }
                Check(rejected && Object.ReferenceEquals(overlay.CurrentImage, second) && overlay.Visible,
                    "invalid replacement retains previous image", log);
                Check(Native.GetForegroundWindow() == foreground, "replacement preserves sampled foreground", log);
                overlay.BeginEdit();
                Check((Native.ExStyle(overlay.Handle) & (Native.Transparent | 0x08000000U)) == 0, "explicit placement enables interaction", log);
                if (Native.GetForegroundWindow() != overlay.Handle) log.Add("SKIP: placement foreground activation denied by Windows");
                overlay.Lock();
                Check((Native.ExStyle(overlay.Handle) & required) == required, "lock restores passive overlay styles", log);
                overlay.ClearImage();
                Check(!overlay.Visible && !overlay.HasImage && BitmapDisposed(second), "dismiss releases image", log);
            }
            log.Add("NOTE: no desktop pixels captured; physical picker, tray routing and game behavior require local interactive checks");
            }
        }
        catch (Exception error) { result = 1; log.Add("FAIL: " + error.ToString()); }
        finally {
            try {
                if (Directory.Exists(temporary)) {
                    File.Delete(Path.Combine(temporary, "settings.txt"));
                    Directory.Delete(temporary, false);
                }
            }
            catch (Exception error) { result = 1; log.Add("FAIL: TEMP cleanup: " + error.Message); }
        }
        log.Add(result == 0 ? "PASS" : "FAIL");
        try { File.WriteAllLines(logPath, log.ToArray(), new UTF8Encoding(false)); }
        catch (Exception) { result = 1; }
        return result;
    }
}
#endif
