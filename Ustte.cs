using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Üstte")]
[assembly: System.Reflection.AssemblyProduct("Üstte")]
[assembly: System.Reflection.AssemblyDescription("Pencere sabitleme ve referans görüntü aracı")]
[assembly: System.Reflection.AssemblyVersion("2.1.0.0")]

static class Native
{
    public const uint Layered = 0x80000, Transparent = 0x20, Topmost = 8;
    public const uint AlphaFlag = 2;
    public delegate bool EnumProc(IntPtr h, IntPtr parameter);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int count);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)] static extern IntPtr GetLong64(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)] static extern int GetLong32(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] static extern IntPtr SetLong64(IntPtr h, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)] static extern int SetLong32(IntPtr h, int index, int value);
    [DllImport("kernel32.dll", EntryPoint = "SetLastError")] public static extern void ClearError(uint error);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool GetLayeredWindowAttributes(IntPtr h, out uint color, out byte alpha, out uint flags);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetLayeredWindowAttributes(IntPtr h, uint color, byte alpha, uint flags);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetProp(IntPtr h, string name, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetProp(IntPtr h, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr RemoveProp(IntPtr h, string name);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct FlashInfo { public uint Size; public IntPtr Handle; public uint Flags, Count, Timeout; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool GetWindowRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FlashInfo info);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool PostMessage(IntPtr h, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool AllowSetForegroundWindow(uint pid);
    public static Rectangle Bounds(IntPtr h)
    {
        Rect r;
        if (!GetWindowRect(h, out r)) throw Error("Pencere konumu okunamadı");
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }
    public static Point Cursor()
    {
        Point p;
        if (!GetCursorPos(out p)) throw Error("İmleç konumu okunamadı");
        return p;
    }
    public static void MovePosition(IntPtr h, int x, int y)
    {
        // NOSIZE | NOZORDER | NOACTIVATE | NOOWNERZORDER.
        if (!SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x215)) throw Error("OLED konumu değiştirilemedi");
    }
    public static void Flash(IntPtr h)
    {
        FlashInfo info = new FlashInfo { Size = (uint)Marshal.SizeOf(typeof(FlashInfo)), Handle = h, Flags = 3, Count = 3 };
        FlashWindowEx(ref info); // Return value describes the previous active state, not success.
    }

    public static Exception Error(string operation)
    {
        int error = Marshal.GetLastWin32Error();
        return new Win32Exception(error, operation + " (" + error + "): " + new Win32Exception(error).Message);
    }
    public static string Title(IntPtr h)
    {
        StringBuilder text = new StringBuilder(512);
        GetWindowText(h, text, text.Capacity);
        return text.ToString();
    }
    public static uint ExStyle(IntPtr h)
    {
        ClearError(0);
        IntPtr value = IntPtr.Size == 8 ? GetLong64(h, -20) : new IntPtr(GetLong32(h, -20));
        if (value == IntPtr.Zero && Marshal.GetLastWin32Error() != 0) throw Error("Pencere stili okunamadı");
        return unchecked((uint)value.ToInt64());
    }
    public static void SetExStyle(IntPtr h, uint value)
    {
        ClearError(0);
        IntPtr previous = IntPtr.Size == 8
            ? SetLong64(h, -20, new IntPtr(unchecked((int)value)))
            : new IntPtr(SetLong32(h, -20, unchecked((int)value)));
        if (previous == IntPtr.Zero && Marshal.GetLastWin32Error() != 0) throw Error("Pencere stili değiştirilemedi");
    }
    public static void Layer(IntPtr h, uint color, byte alpha, uint flags)
    {
        if (!SetLayeredWindowAttributes(h, color, alpha, flags)) throw Error("Saydamlık değiştirilemedi");
    }
    public static void ZOrder(IntPtr h, bool topmost)
    {
        // NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER.
        if (!SetWindowPos(h, new IntPtr(topmost ? -1 : -2), 0, 0, 0, 0, 0x213))
            throw Error("Üstte tutma değiştirilemedi");
    }
}

sealed class Target
{
    public IntPtr Handle;
    public uint Pid, Tid, Ex, Color, Flags;
    public byte Alpha;
    public int Percent;
    public bool Through;
    public string Name;
    public Rectangle BaseRect, LastRect;
    public DateTime NextShift;
    public int Phase;
    public bool PixelReady, PixelFailed, PixelErrorReported, Releasing;
}

sealed class Manager
{
    readonly Dictionary<IntPtr, Target> targets = new Dictionary<IntPtr, Target>();
    readonly string marker = "Ustte." + Guid.NewGuid().ToString("N");
    readonly IntPtr token = new IntPtr(1);
    readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
    public Manager() { OledEnabled = true; }
#if SELF_TESTS
    readonly IntPtr permittedOwnHandle;
    public Manager(IntPtr permittedOwnHandle) : this() { this.permittedOwnHandle = permittedOwnHandle; }
#endif
    public int Count { get { return targets.Count; } }
    public Target Find(IntPtr h) { Target t; return targets.TryGetValue(h, out t) ? t : null; }
    public bool IsCurrent(Target t) { return t != null && Object.ReferenceEquals(Find(t.Handle), t) && Owned(t); }
    public bool OledEnabled { get; private set; }
    // Optional position cleanup is deliberately separate from release failures.
    internal string LastPixelCleanupWarning { get; private set; }
    public Target FindControlledAt(Point point)
    {
        HashSet<IntPtr> seen = new HashSet<IntPtr>();
        for (IntPtr h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero && seen.Add(h); h = Native.GetWindow(h, 2))
        {
            Target t = Find(h);
            if (t != null && Owned(t) && Native.IsWindowVisible(h) && !Native.IsIconic(h)
                && Native.Bounds(h).Contains(point) && Owned(t)) return t;
        }
        return null;
    }
    void Rebase(Target t, Rectangle actual, DateTime now)
    {
        t.BaseRect = t.LastRect = actual;
        t.PixelReady = true; t.PixelFailed = false; t.Phase = 0;
        t.NextShift = now.AddSeconds(30);
    }
    void MovePixels(Target t, int x, int y)
    {
        Guard(t);
        Rectangle expected = new Rectangle(x, y, t.LastRect.Width, t.LastRect.Height);
        t.LastRect = expected; // Keep a pending offset even if the verification read fails.
        try { Native.MovePosition(t.Handle, x, y); }
        finally { if (Owned(t)) t.LastRect = Native.Bounds(t.Handle); }
        Guard(t);
        if (t.LastRect != expected) throw new InvalidOperationException("OLED konumu doğrulanamadı; geri alma kaydı korunuyor.");
    }
    void ResetPixels(Target t)
    {
        if (!t.PixelReady || (t.LastRect == t.BaseRect && !t.PixelFailed)) return;
        Guard(t);
        Rectangle actual = Native.Bounds(t.Handle);
        Guard(t);
        if (actual == t.BaseRect) { Rebase(t, actual, DateTime.UtcNow); return; }
        // GetWindowRect on an iconic/zoomed window is not its normal placement.
        // Never rebase to that rectangle or use SetWindowPlacement/ShowWindow:
        // those can change visibility, activation or the user's restore geometry.
        if (Native.IsIconic(t.Handle) || Native.IsZoomed(t.Handle))
            throw new InvalidOperationException("İsteğe bağlı OLED konumu temizlenmedi; küçültülmüş veya büyütülmüş pencerenin yerleşimi korundu.");
        if (actual != t.LastRect || actual.Size != t.BaseRect.Size) {
            Rebase(t, actual, DateTime.UtcNow);
            return;
        }
        if (Native.IsHungAppWindow(t.Handle))
            throw new InvalidOperationException("İsteğe bağlı OLED konumu temizlenmedi; pencere yanıt vermiyor.");
        // A hidden normal window is safe here: MovePosition has NOACTIVATE,
        // NOSIZE and no SHOWWINDOW flag. Only our exact recorded offset moves.
        Guard(t);
        Rectangle confirmed = Native.Bounds(t.Handle);
        Guard(t);
        if (Native.IsIconic(t.Handle) || Native.IsZoomed(t.Handle))
            throw new InvalidOperationException("İsteğe bağlı OLED konumu temizlenmedi; pencerenin durumu değişti.");
        if (confirmed != actual) { Rebase(t, confirmed, DateTime.UtcNow); return; }
        MovePixels(t, t.BaseRect.X, t.BaseRect.Y);
        Rebase(t, t.LastRect, DateTime.UtcNow);
    }
    public string SetOled(bool enabled)
    {
        OledEnabled = enabled;
        List<string> errors = new List<string>();
        foreach (Target t in targets.Values.ToArray())
        {
            if (!Owned(t)) continue;
            if (enabled) { t.NextShift = DateTime.UtcNow.AddSeconds(30); continue; }
            try { ResetPixels(t); }
            catch (Exception error) { t.PixelFailed = t.PixelErrorReported = true; errors.Add(t.Name + ": " + error.Message); }
        }
        return errors.Count == 0 ? null : String.Join("\n", errors.ToArray());
    }
#if SELF_TESTS
    public string Step(DateTime now, bool skipInteraction = false)
    {
        if (skipInteraction && permittedOwnHandle == IntPtr.Zero)
            throw new InvalidOperationException("Etkileşim atlama yalnızca öz sınama penceresinde kullanılabilir.");
#else
    public string Step(DateTime now)
    {
#endif
        List<string> errors = new List<string>();
        foreach (Target t in targets.Values.ToArray())
        {
            if (!Owned(t) || !t.PixelReady) continue;
            bool reset = !OledEnabled || t.Releasing || t.PixelFailed;
            if (reset ? t.LastRect == t.BaseRect && !t.PixelFailed : now < t.NextShift) continue;
            try
            {
                IntPtr h = t.Handle;
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.IsZoomed(h) || Native.IsHungAppWindow(h)) continue;
                bool bypass = false;
#if SELF_TESTS
                bypass = skipInteraction && h == permittedOwnHandle;
#endif
                if (!bypass && (Native.GetForegroundWindow() == h || Control.MouseButtons != MouseButtons.None)) continue;
                Guard(t);
                Rectangle actual = Native.Bounds(h);
                Guard(t);
                if (!bypass && actual.Contains(Native.Cursor())) continue;
                if (reset) { ResetPixels(t); continue; }
                if (actual != t.LastRect || actual.Size != t.BaseRect.Size) { Rebase(t, actual, now); continue; }
                if ((Native.ExStyle(h) & Native.Topmost) == 0) continue;
                Rectangle b = t.BaseRect, area = Screen.FromHandle(h).WorkingArea;
                int dx = t.Phase == 0 ? 2 : t.Phase == 2 ? -2 : 0;
                int dy = t.Phase == 1 ? 2 : t.Phase == 3 ? -2 : 0;
                dx = b.Left < area.Left || b.Right > area.Right ? 0 : Math.Max(area.Left - b.Left, Math.Min(area.Right - b.Right, dx));
                dy = b.Top < area.Top || b.Bottom > area.Bottom ? 0 : Math.Max(area.Top - b.Top, Math.Min(area.Bottom - b.Bottom, dy));
                t.Phase = (t.Phase + 1) % 4; t.NextShift = now.AddSeconds(30);
                if (actual.X != b.X + dx || actual.Y != b.Y + dy) MovePixels(t, b.X + dx, b.Y + dy);
            }
            catch (Exception error)
            {
                t.PixelFailed = true;
                if (!t.PixelErrorReported) { errors.Add(t.Name + ": " + error.Message); t.PixelErrorReported = true; }
            }
        }
        return errors.Count == 0 ? null : String.Join("\n", errors.ToArray());
    }
    public bool Eligible(IntPtr h)
    {
        if (h == IntPtr.Zero || !Native.IsWindow(h) || !Native.IsWindowVisible(h)) return false;
        if (h == Native.GetShellWindow() || h == Native.GetDesktopWindow() || Native.GetAncestor(h, 2) != h) return false;
        uint pid;
        if (Native.GetWindowThreadProcessId(h, out pid) == 0) return false;
#if SELF_TESTS
        if (h == permittedOwnHandle) return !String.IsNullOrWhiteSpace(Native.Title(h));
#endif
        return pid != ownPid && !String.IsNullOrWhiteSpace(Native.Title(h));
    }
    bool Owned(Target t)
    {
        uint pid;
        if (!Native.IsWindow(t.Handle)) return false;
        uint tid = Native.GetWindowThreadProcessId(t.Handle, out pid);
        return tid != 0 && tid == t.Tid && pid == t.Pid && Native.GetProp(t.Handle, marker) == token;
    }
    void Guard(Target t)
    {
        if (!Owned(t)) throw new InvalidOperationException("Hedef kapandı veya pencere kimliği değişti; işlem durduruldu.");
    }
    public int Sweep()
    {
        int removed = 0;
        foreach (Target t in targets.Values.ToArray())
            if (!Owned(t)) { targets.Remove(t.Handle); removed++; }
        return removed;
    }
    public Target Read(IntPtr h)
    {
        if (!Eligible(h)) throw new InvalidOperationException("Görünür, başlıklı bir harici pencere seçin.");
        Target t = new Target { Handle = h, Name = Native.Title(h), Alpha = 255 };
        t.Tid = Native.GetWindowThreadProcessId(h, out t.Pid);
        if (t.Tid == 0) throw Native.Error("Hedef kimliği okunamadı");
        t.Ex = Native.ExStyle(h);
        if ((t.Ex & Native.Layered) != 0 && !Native.GetLayeredWindowAttributes(h, out t.Color, out t.Alpha, out t.Flags))
            throw new InvalidOperationException("Katmanlı pencerenin saydamlığı okunamıyor; piksel tabanlı olabilir. Değişiklik yapılmadı. Win32: " + Marshal.GetLastWin32Error());
        return t;
    }
    public void Pin(IntPtr h, int percent, bool through)
    {
        if (percent < 20 || percent > 100) throw new ArgumentOutOfRangeException("percent");
        Target t = Find(h);
        if (t != null && !Owned(t)) {
            targets.Remove(h);
            throw new InvalidOperationException("Sabit pencere değişti. Listeden yeniden seçin.");
        }
        if (t == null)
        {
            t = Read(h);
            Native.ClearError(0);
            if (!Native.SetProp(h, marker, token))
                throw Native.Error("Hedef işaretlenemedi; daha yüksek yetkide olabilir");
            targets.Add(h, t);
        }
        try
        {
            Guard(t);
            if (!t.PixelReady) { Rectangle initial = Native.Bounds(h); Guard(t); Rebase(t, initial, DateTime.UtcNow); }
            uint ex = Native.ExStyle(h) | Native.Layered;
            ex = through ? ex | Native.Transparent : ex & ~Native.Transparent;
            Guard(t);
            Native.SetExStyle(h, ex);
            Guard(t);
            Native.Layer(h, t.Color, (byte)((percent * 255 + 50) / 100), t.Flags | Native.AlphaFlag);
            Guard(t);
            Native.ZOrder(h, true);
            t.Percent = percent;
            t.Through = through;
            t.Releasing = false;
        }
        catch (Exception error)
        {
            string rollback = Restore(h);
            throw new InvalidOperationException(error.Message + (rollback == null
                ? "\nHedef geri alındı veya kapandı."
                : "\nGeri alma başarısız; kayıt korunuyor:\n" + rollback), error);
        }
    }
    public string Restore(IntPtr h)
    {
        LastPixelCleanupWarning = null;
        Target t = Find(h);
        if (t == null) return null;
        if (!Owned(t)) { targets.Remove(h); return null; }
        t.Releasing = true;
        List<string> errors = new List<string>();
        try { ResetPixels(t); }
        catch (Exception error) {
            t.PixelFailed = true;
            LastPixelCleanupWarning = error.Message;
        }
        // Losing identity removes our authority to write, including rollback.
        if (!Owned(t)) { targets.Remove(h); return null; }
        try
        {
            Guard(t);
            const uint mask = Native.Layered | Native.Transparent;
            uint current = Native.ExStyle(h);
            Guard(t);
            Native.SetExStyle(h, (current & ~mask) | (t.Ex & mask));
            if ((t.Ex & Native.Layered) != 0) {
                Guard(t);
                Native.Layer(h, t.Color, t.Alpha, t.Flags);
                Guard(t);
                uint color, flags; byte alpha;
                if (!Native.GetLayeredWindowAttributes(h, out color, out alpha, out flags))
                    throw Native.Error("Geri alınan saydamlık okunamadı");
                if (flags != t.Flags || ((flags & 1) != 0 && color != t.Color)
                    || ((flags & Native.AlphaFlag) != 0 && alpha != t.Alpha))
                    throw new InvalidOperationException("Saydamlık geri alma işlemi doğrulanamadı; kayıt korunuyor.");
            }
            Guard(t);
            if ((Native.ExStyle(h) & mask) != (t.Ex & mask))
                throw new InvalidOperationException("Pencere stili geri alma işlemi doğrulanamadı; kayıt korunuyor.");
        }
        catch (Exception error) { errors.Add(error.Message); }
        if (!Owned(t)) { targets.Remove(h); return null; }
        try {
            Guard(t);
            Native.ZOrder(h, (t.Ex & Native.Topmost) != 0);
            Guard(t);
            const uint restored = Native.Layered | Native.Transparent | Native.Topmost;
            if ((Native.ExStyle(h) & restored) != (t.Ex & restored))
                throw new InvalidOperationException("Üstte tutma veya pencere stili geri alınamadı; kayıt korunuyor.");
        }
        catch (Exception error) { errors.Add(error.Message); }
        if (!Owned(t)) { targets.Remove(h); return null; }
        if (errors.Count == 0) {
            try {
                Guard(t);
                Native.ClearError(0);
                if (Native.RemoveProp(h, marker) != token) throw Native.Error("Hedef işareti kaldırılamadı");
                targets.Remove(h);
            }
            catch (Exception error) {
                if (!Owned(t)) { targets.Remove(h); return null; }
                errors.Add(error.Message);
            }
        }
        return errors.Count == 0 ? null : String.Join("\n", errors.ToArray());
    }
    public string RestoreAll()
    {
        List<string> errors = new List<string>(), optional = new List<string>();
        foreach (Target t in targets.Values.ToArray()) {
            string error = Restore(t.Handle);
            if (error != null) errors.Add(t.Name + ": " + error);
            if (LastPixelCleanupWarning != null) optional.Add(LastPixelCleanupWarning);
        }
        LastPixelCleanupWarning = optional.Count == 0 ? null : String.Join("\n", optional.ToArray());
        return errors.Count == 0 ? null : String.Join("\n", errors.ToArray());
    }
}

sealed class Item
{
    public IntPtr Handle;
    public string Name;
    readonly bool pinned;
    readonly PickIdentity identity;
    public Item(PickIdentity identity, string name, bool pinned)
    {
        this.identity = identity; Handle = identity.Handle; Name = name; this.pinned = pinned;
    }
    public void RequireCurrent()
    {
        if (!identity.Matches()) throw new InvalidOperationException("Seçilen pencere kapandı veya değişti. Listeden yeniden seçin.");
    }
    public override string ToString() { return (pinned ? "[Sabit] " : "") + Name; }
}

sealed class Panel : Form
{
    readonly Manager manager = new Manager();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1200 };
    const uint PanelModifiers = 3;
    readonly Dictionary<int, uint> registeredKeys = new Dictionary<int, uint>();
    readonly List<Font> ownedFonts = new List<Font>();
    readonly UiWindowList windows;
    readonly UiSlider opacity;
    readonly UiToggle through, oled;
    public const string WindowTitle = "Üstte — pencere kontrolü";
    public const uint ShowMessage = 0x8057;
    readonly NotifyIcon tray;
    readonly ContextMenuStrip trayMenu;
    readonly ToolTip tips = new ToolTip();
    readonly UiButton pin, release;
    readonly Label count, percent, status, keyWarning;
    readonly Label targetTitle, targetState, targetHint, throughHint;
    readonly Label shortcutHints;
    readonly TableLayoutPanel rootLayout;
    IntPtr active;
    bool syncing, started;
    string keyErrors = "";
    int lastOpacity = 85;
    readonly MiniBar mini;
    readonly UiButton miniLink;
    InteractionPicker picker;
    readonly CaptureController capture;
    bool changingVisibility, passiveShow;
    PanelAccessRestore panelAccess;

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, uint message, IntPtr w, IntPtr l);

    public Panel()
    {
        Font = OwnFont("Segoe UI", 10F);
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Text = WindowTitle;
        Icon = AppVisuals.Icon;
        AccessibleName = "Üstte pencere kontrol paneli";
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(736, 676);
        MinimumSize = new Size(680, 644);
        Padding = new Padding(6);
        DoubleBuffered = true;
        ResizeRedraw = true;
        Font heading = OwnFont("Segoe UI Semibold", 11F);
        Font titleFont = OwnFont("Segoe UI Semibold", 18F);
        Font targetFont = OwnFont("Segoe UI Semibold", 16F);
        Font numberFont = OwnFont("Segoe UI Semibold", 22F);
        Font symbol = OwnFont("Segoe UI", 12F);

        rootLayout = Grid(-100);
        rootLayout.Padding = new Padding(18, 4, 18, 10);
        rootLayout.RowCount = 6;
        rootLayout.RowStyles.Clear();
        foreach (float h in new float[] { 48, 88, -100, 44, 64, 56 })
            rootLayout.RowStyles.Add(new RowStyle(h < 0 ? SizeType.Percent : SizeType.Absolute, Math.Abs(h)));
        Controls.Add(rootLayout);

        TableLayoutPanel header = Grid(-100, 36, 36);
        header.TabIndex = 9;
        UiTitle title = new UiTitle(Font) { Font = titleFont, Dock = DockStyle.Fill, Margin = Padding.Empty };
        title.MouseDown += DragHeader;
        header.MouseDown += DragHeader;
        Divider(header, false);
        UiButton minimize = MakeButton("−", delegate { WindowState = FormWindowState.Minimized; }, false, true);
        UiButton close = MakeButton("×", delegate { Close(); }, false, true);
        minimize.Font = close.Font = symbol;
        minimize.AccessibleName = "Paneli tepsiye gizle";
        close.AccessibleName = "Pencereleri geri al ve kapat";
        minimize.Margin = close.Margin = new Padding(0, 6, 0, 6);
        minimize.TabIndex = 0; close.TabIndex = 1;
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(minimize, 1, 0);
        header.Controls.Add(close, 2, 0);
        rootLayout.Controls.Add(header, 0, 0);

        TableLayoutPanel selection = Grid(184, 24, -100);
        selection.TabIndex = 0;
        selection.Padding = new Padding(0, 18, 0, 18);
        PickerButton choose = new PickerButton(BeginPicker) {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Font = heading, TabIndex = 0
        };
        selection.Controls.Add(choose, 0, 0);
        TableLayoutPanel method = Grid(-100);
        method.RowCount = 2; method.RowStyles.Clear();
        method.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        method.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        method.Controls.Add(Label("Tıklayın veya hedefe sürükleyin.", Font, UiTheme.Text), 0, 0);
        method.Controls.Add(Label("Ctrl+Alt+Space  ·  Esc ile iptal", Font, UiTheme.Muted), 0, 1);
        selection.Controls.Add(method, 2, 0);
        rootLayout.Controls.Add(selection, 0, 1);

        TableLayoutPanel workspace = Grid(-40, 24, -60);
        workspace.TabIndex = 1;
        TableLayoutPanel browser = Grid(-100);
        browser.TabIndex = 0;
        browser.RowCount = 3; browser.RowStyles.Clear();
        browser.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        browser.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        browser.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        TableLayoutPanel listHeading = Grid(-100, 64);
        count = Label("Pencereler · 0", heading, UiTheme.Text);
        UiButton refresh = MakeButton("Yenile", delegate { RefreshList(SelectedHandle()); }, false, true);
        refresh.AccessibleName = "Pencere listesini yenile"; refresh.TabIndex = 0;
        listHeading.Controls.Add(count, 0, 0); listHeading.Controls.Add(refresh, 1, 0);
        browser.Controls.Add(listHeading, 0, 0);
        windows = new UiWindowList {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font, TabIndex = 1,
            AccessibleName = "Görünür pencereler",
            AccessibleDescription = "Ok tuşlarıyla seçin. Sabit pencereler ayrıca işaretlenir. Seçimi Sabitle düğmesiyle uygulayın."
        };
        windows.IsPinned = delegate(IntPtr h) { return manager.Find(h) != null; };
        browser.Controls.Add(windows, 0, 1);
        browser.Controls.Add(Label("Listeden seçin, ardından sabitleyin.", Font, UiTheme.Muted), 0, 2);
        workspace.Controls.Add(browser, 0, 0);

        TableLayoutPanel detail = Grid(-100);
        detail.TabIndex = 1;
        detail.RowCount = 7; detail.RowStyles.Clear();
        foreach (float h in new float[] { 76, 80, 64, 8, 44, 40, -100 })
            detail.RowStyles.Add(new RowStyle(h < 0 ? SizeType.Percent : SizeType.Absolute, Math.Abs(h)));
        TableLayoutPanel selected = Grid(-100);
        selected.RowCount = 3; selected.RowStyles.Clear();
        foreach (int h in new int[] { 22, 30, 24 }) selected.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
        TableLayoutPanel identity = Grid(-100, 140);
        identity.Controls.Add(Label("SEÇİLİ PENCERE", Font, UiTheme.Muted), 0, 0);
        targetState = Label("Seçim yok", Font, UiTheme.Muted);
        targetState.TextAlign = ContentAlignment.MiddleRight;
        identity.Controls.Add(targetState, 1, 0);
        targetTitle = Label("Pencerenizi seçin", targetFont, UiTheme.Text);
        targetTitle.AccessibleName = "Seçili pencerenin başlığı";
        targetHint = Label("Ekrandan veya soldaki listeden seçin.", Font, UiTheme.Muted);
        selected.Controls.Add(identity, 0, 0); selected.Controls.Add(targetTitle, 0, 1); selected.Controls.Add(targetHint, 0, 2);
        detail.Controls.Add(selected, 0, 0);

        TableLayoutPanel adjust = Grid(-100, 92);
        adjust.TabIndex = 0; adjust.Padding = new Padding(0, 8, 0, 4);
        adjust.RowCount = 2; adjust.RowStyles.Clear();
        adjust.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        adjust.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        adjust.Controls.Add(Label("Görünürlük", heading, UiTheme.Text), 0, 0);
        percent = Label("—", numberFont, UiTheme.Text);
        percent.TextAlign = ContentAlignment.MiddleRight;
        adjust.Controls.Add(percent, 1, 0);
        opacity = new UiSlider {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font, TabIndex = 0,
            AccessibleName = "Görünürlük",
            AccessibleDescription = "Yüzde 20 ile 100. Oklar bir, Page Up ve Page Down on adım değiştirir. Home en düşük, End en yüksek değeri seçer."
        };
        adjust.Controls.Add(opacity, 0, 1); adjust.SetColumnSpan(opacity, 2);
        detail.Controls.Add(adjust, 0, 1);

        TableLayoutPanel toggleRow = Grid(-100, 52);
        toggleRow.TabIndex = 1; toggleRow.Padding = new Padding(0, 8, 0, 8);
        Divider(toggleRow, true);
        TableLayoutPanel toggleText = Grid(-100);
        toggleText.RowCount = 2; toggleText.RowStyles.Clear();
        toggleText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        toggleText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        toggleText.Controls.Add(Label("Tıklama geçişi", heading, UiTheme.Text), 0, 0);
        throughHint = Label("Pencereyle normal etkileşim.", Font, UiTheme.Muted);
        toggleText.Controls.Add(throughHint, 0, 1);
        through = new UiToggle {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font, TabIndex = 0,
            AccessibleName = "Tıklama geçişi",
            AccessibleDescription = "Açıkken tıklamalar alttaki pencereye gider. Boşluk tuşuyla değiştirin."
        };
        toggleRow.Controls.Add(toggleText, 0, 0); toggleRow.Controls.Add(through, 1, 0);
        detail.Controls.Add(toggleRow, 0, 2);

        TableLayoutPanel actions = Grid(-50, -50);
        actions.TabIndex = 2;
        pin = MakeButton("Sabitle", delegate {
            IntPtr h = SelectedHandle();
            Item choice = windows.SelectedItem;
            if (choice == null) return;
            Perform(delegate {
                choice.RequireCurrent();
                manager.Pin(h, opacity.Value, through.Checked);
                RememberPin(h);
            }, h);
        }, false, false);
        release = MakeButton("Serbest bırak", delegate {
            IntPtr h = SelectedHandle();
            Perform(delegate { CheckRestore(manager.Restore(h)); }, h);
        }, false, false);
        pin.Font = heading;
        pin.Margin = new Padding(0, 0, 4, 4); release.Margin = new Padding(4, 0, 0, 4);
        pin.TabIndex = 0; release.TabIndex = 1;
        actions.Controls.Add(pin, 0, 0); actions.Controls.Add(release, 1, 0);
        detail.Controls.Add(actions, 0, 4);
        miniLink = MakeButton("Mini çubuğu aç", delegate {
            Target t = manager.Find(SelectedHandle());
            if (manager.IsCurrent(t)) mini.Track(t);
        }, false, true);
        miniLink.TabIndex = 3; miniLink.Margin = new Padding(0, 0, 0, 4);
        detail.Controls.Add(miniLink, 0, 5);
        workspace.Controls.Add(detail, 2, 0);
        rootLayout.Controls.Add(workspace, 0, 2);

        TableLayoutPanel captureRow = Grid(-100, 124, 152);
        captureRow.TabIndex = 2; captureRow.Padding = new Padding(0, 4, 0, 4);
        captureRow.Controls.Add(Label("Referans görüntü", heading, UiTheme.Text), 0, 0);
        UiButton captureNow = MakeButton("Görüntü al", delegate { capture.Request(false); }, false, false);
        UiButton captureSettings = MakeButton("Görüntü ayarları", delegate { capture.OpenSettings(); }, false, true);
        captureNow.TabIndex = 0; captureSettings.TabIndex = 1;
        captureNow.Margin = new Padding(0, 0, 6, 0);
        captureRow.Controls.Add(captureNow, 1, 0); captureRow.Controls.Add(captureSettings, 2, 0);
        rootLayout.Controls.Add(captureRow, 0, 3);

        TableLayoutPanel oledRow = Grid(-100, 52);
        oledRow.TabIndex = 3; oledRow.Padding = new Padding(0, 12, 0, 8);
        Divider(oledRow, true);
        TableLayoutPanel oledText = Grid(-100);
        oledText.RowCount = 2; oledText.RowStyles.Clear();
        oledText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        oledText.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        oledText.Controls.Add(Label("OLED kaydırma", heading, UiTheme.Text), 0, 0);
        oledText.Controls.Add(Label("Tüm sabit pencereler · 30 saniyede bir ±2 piksel", Font, UiTheme.Muted), 0, 1);
        oled = new UiToggle {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Font = Font, Checked = true, TabIndex = 0,
            AccessibleName = "OLED kaydırma",
            AccessibleDescription = "Tüm sabit pencereleri 30 saniyede bir en fazla iki piksel kaydırır. Başlangıçta açık."
        };
        oledRow.Controls.Add(oledText, 0, 0); oledRow.Controls.Add(oled, 1, 0);
        rootLayout.Controls.Add(oledRow, 0, 4);

        TableLayoutPanel footer = Grid(-100);
        footer.TabIndex = 4; footer.RowCount = 2; footer.RowStyles.Clear();
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        TableLayoutPanel stateRow = Grid(-100, 144);
        status = Label("Sabit pencere yok", Font, UiTheme.Muted);
        UiButton restoreAll = MakeButton("Tümünü geri al", delegate {
            Perform(delegate { CheckRestore(manager.RestoreAll()); }, SelectedHandle());
        }, false, true);
        restoreAll.TabIndex = 0;
        restoreAll.AccessibleDescription = "Tüm sabit pencerelerin önceki durumunu geri yükler.";
        stateRow.Controls.Add(status, 0, 0); stateRow.Controls.Add(restoreAll, 1, 0);
        footer.Controls.Add(stateRow, 0, 0);
        shortcutHints = Label("Ctrl+Alt+F7  Paneli aç    ·    Ctrl+Alt+F10  Tümünü geri al", Font, UiTheme.Muted);
        System.Windows.Forms.Panel footerMessage = new System.Windows.Forms.Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        footerMessage.Controls.Add(shortcutHints);
        footer.Controls.Add(footerMessage, 0, 1);
        rootLayout.Controls.Add(footer, 0, 5);
        keyWarning = Label("", Font, UiTheme.Accent);
        keyWarning.Visible = false;
        footerMessage.Controls.Add(keyWarning);
        string shortcutHelp = "Ctrl+Alt+F7: paneli göster\nCtrl+Alt+F8: öndeki pencereyi sabitle / geri al\nCtrl+Alt+F9: seçili sabit pencerenin tıklama geçişini değiştir\nCtrl+Alt+F10: tümünü geri al ve paneli göster\nCtrl+Alt+F11: imleç altındaki sabit pencereyi bırak\nCtrl+Alt+Space: ekrandan pencere seç · Esc iptal";
        shortcutHints.AccessibleDescription = shortcutHelp;
        tips.SetToolTip(shortcutHints, shortcutHelp);
        tips.SetToolTip(title, "Ctrl+Alt+F7: paneli göster; hedefler korunur.");
        tips.SetToolTip(choose, "Tıklayıp hedef pencereyi seçin veya düğmeyi hedefe sürükleyin. Seçim pencereyi sabitler. Ctrl+Alt+Space · Esc iptal.");
        tips.SetToolTip(minimize, "Tepsiye gizle. Ctrl+Alt+F7 ile geri açın.");
        tips.SetToolTip(close, "Tüm pencereleri geri al ve Üstte'yi kapat.");
        tips.SetToolTip(pin, "Seçili pencereyi bu ayarlarla sabitler. Ctrl+Alt+F8: öndeki pencereyi sabitle / geri al.");
        tips.SetToolTip(through, "Ctrl+Alt+F9: panelde seçili sabit pencerenin tıklama geçişini değiştir.");
        tips.SetToolTip(restoreAll, "Ctrl+Alt+F10: tümünü geri al ve paneli göster.");
        tips.SetToolTip(release, "Seçili pencereyi bırakır. Ctrl+Alt+F11: imleç altındaki sabit pencereyi bırak.");
        tips.SetToolTip(oled, "Genel ayar: yalnız sabit pencereler kaydırılır; görünürlük değiştirilmez.");

        mini = new MiniBar(manager, delegate(bool refreshList) {
            if (mini.Current != null) lastOpacity = mini.Current.Percent;
            if (refreshList) RefreshList(SelectedHandle()); else SelectWindow();
        }, delegate(Target t) {
            if (manager.IsCurrent(t)) { RefreshList(t.Handle); ShowPanel(); }
        }, delegate(string message, bool user) { if (user) Report(message); else Notice(message); });
        capture = new CaptureController(this, mini, manager, delegate { return picker == null; }, Notice);
        windows.SelectedIndexChanged += delegate { if (!syncing) SelectWindow(); };
        opacity.ValueChanged += delegate {
            percent.Text = SelectedHandle() == IntPtr.Zero ? "—" : "%" + opacity.Value;
            if (!syncing) { lastOpacity = opacity.Value; ApplySelected(); }
        };
        through.CheckedChanged += delegate { if (!syncing) { UpdateSelectionText(); ApplySelected(); } };
        trayMenu = new ContextMenuStrip {
            Font = Font, ForeColor = UiTheme.Text, BackColor = UiTheme.Surface, ShowImageMargin = false,
            Renderer = new ToolStripProfessionalRenderer(new UiMenuColors()) { RoundedEdges = false }
        };
        panelAccess = new PanelAccessRestore(this, trayMenu, delegate { return changingVisibility; }, RestorePanelCore);
        trayMenu.Items.Add("Göster", null, delegate { ShowPanel(); });
        trayMenu.Items.Add("Mini çubuk", null, delegate { mini.ShowTracked(); });
        capture.AddTray(trayMenu);
        trayMenu.Items.Add("Tümünü geri al", null, delegate { Perform(delegate { CheckRestore(manager.RestoreAll()); }, SelectedHandle()); });
        trayMenu.Items.Add("Çık", null, delegate { Close(); });
        tray = new NotifyIcon { Icon = AppVisuals.Icon, Text = "Üstte", ContextMenuStrip = trayMenu, Visible = true };
        panelAccess.BindTray(tray);
        oled.CheckedChanged += delegate { string error = manager.SetOled(oled.Checked); UpdateStatus(); if (error != null) Notice(error); };
        timer.Tick += delegate {
            if (picker != null || capture.Busy) return;
            if (manager.Sweep() != 0) RefreshList(SelectedHandle(), true);
            string error = manager.Step(DateTime.UtcNow);
            mini.Sync();
            if (error != null) Notice(error);
        };
        SelectWindow();
    }

    void RememberPin(IntPtr h)
    {
        active = h;
        Target t = manager.Find(h);
        if (manager.IsCurrent(t)) { lastOpacity = t.Percent; mini.Track(t); }
    }
    void BeginPicker(bool drag)
    {
        if (picker != null) { picker.Cancel(); return; }
        if (capture != null && capture.Busy) { Notice("Önce görüntü seçimini veya yerleştirmeyi bitirin."); return; }
        try {
            if (capture != null) capture.PauseReference();
            picker = new InteractionPicker(manager, delegate(PickIdentity chosen) {
                Perform(delegate {
                    if (!chosen.Matches()) throw new InvalidOperationException("Hedef kapandı veya kimliği değişti; seçim iptal edildi.");
                    manager.Pin(chosen.Handle, lastOpacity, false);
                    RememberPin(chosen.Handle);
                }, chosen.Handle);
            }, Report, delegate {
                InteractionPicker finished = picker; picker = null;
                if (capture != null) capture.ResumeReference();
                if (finished != null && !String.IsNullOrEmpty(finished.CancellationReason)) Notice(finished.CancellationReason);
            });
            picker.Start(drag);
        }
        catch (Exception error) {
            InteractionPicker failed = picker; picker = null;
            if (failed != null) failed.Dispose();
            if (capture != null) capture.ResumeReference();
            Report(error.Message);
        }
    }
    void ShowPanel()
    {
        if (!IsDisposed && !Disposing && panelAccess != null) panelAccess.Request();
    }
    void RestorePanelCore()
    {
        if (IsDisposed || Disposing) return;
        changingVisibility = true;
        try {
            // Cancellation may restore owned surfaces synchronously. Normalize last.
            if (picker != null) picker.Cancel();
            if (capture != null) capture.CancelPending();
            PanelAccessRestore.RestoreWindow(this);
        }
        finally {
            changingVisibility = false;
            if (panelAccess != null) panelAccess.Resume();
        }
    }
    internal void ShowPassive()
    {
        if (IsDisposed || Disposing) return;
        bool previous = changingVisibility, previousPassive = passiveShow;
        changingVisibility = passiveShow = true;
        try { Show(); }
        finally {
            passiveShow = previousPassive; changingVisibility = previous;
            if (panelAccess != null) panelAccess.Resume();
        }
    }
    protected override bool ShowWithoutActivation { get { return passiveShow; } }
    void Notice(string message)
    {
        status.Text = message;
        status.AccessibleDescription = message;
        tips.SetToolTip(status, message);
        tray.ShowBalloonTip(5000, "Üstte", message, ToolTipIcon.Info);
    }
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (!passiveShow && picker == null && (capture == null || !capture.Busy)) TopMost = true;
    }
    protected override void OnDeactivate(EventArgs e)
    { base.OnDeactivate(e); TopMost = false; }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!changingVisibility && WindowState == FormWindowState.Minimized) {
            changingVisibility = true;
            try {
                TopMost = false;
                Hide();
                // Keep the hidden form in a showable state, without recursive hiding.
                WindowState = FormWindowState.Normal;
            }
            finally {
                changingVisibility = false;
                if (panelAccess != null) panelAccess.Resume();
            }
        }
    }
    Font OwnFont(string family, float size) { Font f = new Font(family, size); ownedFonts.Add(f); return f; }
    static TableLayoutPanel Grid(params float[] widths)
    {
        return UiTheme.Grid(widths);
    }
    static void Divider(Control control, bool top)
    {
        control.Paint += delegate(object sender, PaintEventArgs e) {
            int y = top ? 0 : control.Height - 1;
            UiTheme.Line(e.Graphics, UiTheme.LineColor, 0, y, control.Width, y);
        };
    }
    static Label Label(string text, Font font, Color color)
    {
        return new UiLabel {
            Text = text, Font = font, ForeColor = color, BackColor = UiTheme.Background,
            Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true, UseMnemonic = false, TabStop = false
        };
    }
    static UiButton MakeButton(string text, Action action, bool filled, bool quiet)
    {
        UiButton b = new UiButton {
            Text = text, AccessibleName = text, Filled = filled, Quiet = quiet,
            Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        b.Click += delegate { action(); };
        return b;
    }
    void DragHeader(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
    }
    IntPtr SelectedHandle() { Item i = windows.SelectedItem as Item; return i == null ? IntPtr.Zero : i.Handle; }
    static void CheckRestore(string error) { if (error != null) throw new InvalidOperationException(error); }
    void Report(string message) { MessageBox.Show(this, message, "Üstte", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    void Perform(Action action, IntPtr preferred)
    {
        try { action(); }
        catch (Exception error) { Report(error.Message); }
        finally { RefreshList(preferred); }
    }
    void ApplySelected()
    {
        IntPtr h = SelectedHandle();
        if (manager.Find(h) == null) return;
        try {
            manager.Pin(h, opacity.Value, through.Checked);
            active = h;
            windows.Invalidate();
            UpdateStatus();
        }
        catch (Exception error) { Report(error.Message); RefreshList(h); }
    }
    void SelectWindow()
    {
        IntPtr h = SelectedHandle();
        Target t = manager.Find(h);
        active = t == null ? IntPtr.Zero : t.Handle;
        syncing = true;
        try {
            if (t != null) opacity.Value = t.Percent;
            else if (h == IntPtr.Zero) opacity.Value = 85;
            through.Checked = t != null && t.Through;
            opacity.Enabled = through.Enabled = pin.Enabled = h != IntPtr.Zero;
            release.Enabled = t != null;
            miniLink.Enabled = manager.IsCurrent(t) && !t.Releasing;
            percent.Text = h == IntPtr.Zero ? "—" : "%" + opacity.Value;
        }
        finally { syncing = false; }
        windows.Invalidate();
        UpdateStatus();
    }
    void UpdateStatus()
    {
        if (mini != null) mini.Sync();
        count.Text = "Pencereler · " + windows.Items.Count;
        status.Text = manager.Count == 0 ? "Sabit pencere yok" : manager.Count + " pencere sabit";
        status.AccessibleDescription = status.Text;
        tips.SetToolTip(status, status.Text);
        UpdateSelectionText();
        keyWarning.Text = keyErrors.Length == 0 ? "" : "Kısayol hatası · " + keyErrors;
        keyWarning.Visible = keyErrors.Length != 0;
        shortcutHints.Visible = keyErrors.Length == 0;
        keyWarning.AccessibleDescription = keyWarning.Text;
        tips.SetToolTip(keyWarning, keyWarning.Text + (keyErrors.Length == 0 ? "" : "\nCtrl+Alt birleşimi kaydedilemedi. Sayılar Windows hata kodlarıdır."));
    }
    void UpdateSelectionText()
    {
        Item selected = windows.SelectedItem;
        Target t = manager.Find(SelectedHandle());
        targetTitle.Text = selected == null ? "Pencerenizi seçin" : selected.Name;
        targetTitle.AccessibleDescription = targetTitle.Text;
        tips.SetToolTip(targetTitle, selected == null ? "Ekrandan veya listeden bir pencere seçin." : selected.Name);
        targetState.Text = t != null ? (t.Releasing ? "Geri alma bekliyor" : "Sabit") : selected == null ? "Seçim yok" : "Sabitlemeye hazır";
        targetState.ForeColor = t == null ? UiTheme.Muted : UiTheme.Accent;
        targetHint.Text = selected == null ? "Ekrandan veya soldaki listeden seçin." :
            t == null ? "Ayarları seçin, ardından sabitleyin." : "Değişiklikler bu pencereye uygulanır.";
        throughHint.Text = selected == null ? "Önce bir pencere seçin." : through.Checked ? "Tıklamalar alttaki pencereye gider." : "Pencereyle normal etkileşim.";
        pin.Text = t == null ? "Sabitle" : "Yeniden sabitle";
    }
    void RefreshList(IntPtr preferred, bool quiet = false)
    {
        IntPtr previous = SelectedHandle();
        try {
            manager.Sweep();
            List<Item> items = new List<Item>();
            if (!Native.EnumWindows(delegate(IntPtr h, IntPtr p) {
                uint pid;
                uint tid = Native.GetWindowThreadProcessId(h, out pid);
                if (tid != 0 && manager.Eligible(h)) {
                    PickIdentity identity = new PickIdentity(h, pid, tid);
                    string title = Native.Title(h);
                    if (identity.Matches()) items.Add(new Item(identity, title, manager.Find(h) != null));
                }
                return true;
            }, IntPtr.Zero)) throw Native.Error("Pencere listesi alınamadı");
            items.Sort(delegate(Item a, Item b) { return String.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            syncing = true;
            windows.BeginUpdate();
            try {
                windows.Items.Clear();
                foreach (Item item in items) windows.Items.Add(item);
                int index = items.FindIndex(delegate(Item item) { return item.Handle == preferred; });
                if (index < 0) index = items.FindIndex(delegate(Item item) { return item.Handle == previous; });
                windows.SelectedIndex = index >= 0 ? index : (items.Count > 0 ? 0 : -1);
            }
            finally { windows.EndUpdate(); syncing = false; }
            SelectWindow();
        }
        catch (Exception error) { UpdateStatus(); if (quiet) Notice(error.Message); else Report(error.Message); }
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (started) return;
        started = true;
        List<string> errors = new List<string>();
        for (int id = 7; id <= 12; id++) {
            uint key = id == 12 ? (uint)Keys.Space : (uint)(Keys.F7 + (id - 7));
            if (Native.RegisterHotKey(Handle, id, PanelModifiers | 0x4000U, key)) registeredKeys.Add(id, key);
            else {
                int code = Marshal.GetLastWin32Error();
                errors.Add(((Keys)key).ToString() + ": " + (code == 1409 ? "kullanımda" : code.ToString()));
            }
        }
        keyErrors = String.Join(" · ", errors.ToArray());
        RefreshList(IntPtr.Zero);
        timer.Start();
        capture.Start();
    }
    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.Style |= 0x20000 | 0x80000; return p; }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == ShowMessage) { ShowPanel(); return; }
        if (m.Msg == 0x312) {
            long rawId = m.WParam.ToInt64();
            if (rawId < 0 || rawId > Int32.MaxValue) return;
            int id = (int)rawId;
            bool takePicture = capture != null && capture.MatchesHotkey(id, m.LParam);
            uint panelKey;
            if (!takePicture && (!registeredKeys.TryGetValue(id, out panelKey)
                || !CaptureHotkey.MatchesKeys(m.LParam, PanelModifiers, panelKey))) return;
            if (capture != null && capture.RecordHotkey(m.LParam)) return;
            if (takePicture) { capture.Request(false); return; }
            if (id == 7) { ShowPanel(); return; }
            if (capture != null) capture.CancelPending();
            if (id != 12 && picker != null) picker.Cancel();
            if (id == 12) BeginPicker(false);
            else if (id == 8) {
                IntPtr h = Native.GetForegroundWindow();
                Perform(delegate {
                    if (manager.Find(h) != null) CheckRestore(manager.Restore(h));
                    else { manager.Pin(h, opacity.Value, through.Checked); RememberPin(h); }
                }, h);
            }
            else if (id == 9) Perform(delegate {
                Target t = manager.Find(active);
                if (t == null) throw new InvalidOperationException("Önce bir pencere sabitleyin veya listeden bir sabit seçin.");
                manager.Pin(t.Handle, t.Percent, !t.Through);
            }, SelectedHandle());
            else if (id == 10) {
                ShowPanel();
                Perform(delegate { CheckRestore(manager.RestoreAll()); }, SelectedHandle());
            }
            else if (id == 11) {
                try {
                    Target t = manager.FindControlledAt(Native.Cursor());
                    if (t == null) Notice("İmleç altında sabit pencere yok.");
                    else { string error = manager.Restore(t.Handle); RefreshList(SelectedHandle(), true); if (error != null) Notice(error); }
                }
                catch (Exception error) { Notice(error.Message); }
            }
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == 0x84 && WindowState == FormWindowState.Normal) {
            long packed = m.LParam.ToInt64();
            Point p = PointToClient(new Point(unchecked((short)(packed & 0xffff)), unchecked((short)((packed >> 16) & 0xffff))));
            int edge = UiTheme.Unit(this, 6);
            bool l = p.X < edge, r = p.X >= ClientSize.Width - edge;
            bool t = p.Y < edge, b = p.Y >= ClientSize.Height - edge;
            int hit = t ? (l ? 13 : r ? 14 : 12) : b ? (l ? 16 : r ? 17 : 15) : l ? 10 : r ? 11 : 0;
            if (hit != 0) m.Result = new IntPtr(hit);
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (Pen p = new Pen(UiTheme.LineColor))
            e.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (picker != null) picker.Cancel();
        if (capture != null) capture.CancelPending();
        base.OnFormClosing(e);
        if (e.Cancel) return;
        string error = manager.RestoreAll();
        if (error != null) {
            e.Cancel = true;
            ShowPanel();
            Report("Bazı pencereler geri alınamadı; kapanış iptal edildi.\n" + error);
            RefreshList(SelectedHandle());
            return;
        }
        capture.Dispose();
        mini.Dispose();
        timer.Stop();
        foreach (int id in registeredKeys.Keys) Native.UnregisterHotKey(Handle, id);
        registeredKeys.Clear();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            if (panelAccess != null) panelAccess.Dispose();
            if (picker != null) { picker.Dispose(); picker = null; }
            if (capture != null) capture.Dispose();
            if (mini != null) mini.Dispose();
            timer.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (trayMenu != null) trayMenu.Dispose();
            tips.Dispose();
            if (IsHandleCreated)
                foreach (int id in registeredKeys.Keys) Native.UnregisterHotKey(Handle, id);
            registeredKeys.Clear();
        }
        base.Dispose(disposing);
        if (disposing) {
            foreach (Font f in ownedFonts) f.Dispose();
            ownedFonts.Clear();
        }
    }
}

static class Program
{
    static int ShowExistingPanel()
    {
        // The first instance can own the mutex before Windows creates its panel.
        bool otherCopy = false;
        for (int attempt = 0; attempt < 16; ++attempt) {
            if (attempt != 0) Thread.Sleep(75);
            IntPtr existing = IntPtr.Zero;
            uint owner = 0;
            Native.EnumWindows(delegate(IntPtr h, IntPtr unused) {
                uint pid;
                if (Native.Title(h) != Panel.WindowTitle || Native.GetWindowThreadProcessId(h, out pid) == 0)
                    return true;
                try {
                    using (Process process = Process.GetProcessById((int)pid)) {
                        string file = process.MainModule.FileName;
                        if (!String.Equals(file, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) {
                            if (String.Equals(Path.GetFileName(file), "Ustte.exe", StringComparison.OrdinalIgnoreCase))
                                otherCopy = true;
                            return true;
                        }
                    }
                }
                catch (ArgumentException) { return true; }
                catch (InvalidOperationException) { return true; }
                catch (Win32Exception) { return true; }
                existing = h;
                owner = pid;
                return false;
            }, IntPtr.Zero);
            uint current;
            if (existing == IntPtr.Zero || Native.GetWindowThreadProcessId(existing, out current) == 0
                || current != owner || Native.Title(existing) != Panel.WindowTitle) continue;
            Native.AllowSetForegroundWindow(owner);
            if (Native.PostMessage(existing, Panel.ShowMessage, IntPtr.Zero, IntPtr.Zero)) return 0;
        }
        throw new InvalidOperationException(otherCopy
            ? "Üstte'nin başka bir kopyası çalışıyor. Sistem tepsisinde Üstte'ye sağ tıklayıp Çık'ı seçin ve bu kopyayı yeniden açın."
            : "Açık Üstte paneline ulaşılamadı. Birkaç saniye sonra yeniden deneyin.");
    }
#if SELF_TESTS
    static void Assert(bool condition, string name, List<string> log)
    {
        if (!condition) throw new InvalidOperationException(name);
        log.Add("PASS: " + name);
    }
    static int SelfTest(string logPath)
    {
        List<string> log = new List<string>();
        int result = 0;
        Manager manager = null;
        Form target = new Form { Text = "Üstte öz sınama", ClientSize = new Size(240, 100), StartPosition = FormStartPosition.Manual,
            Location = new Point(Screen.PrimaryScreen.WorkingArea.Left + 40, Screen.PrimaryScreen.WorkingArea.Top + 40) };
        try
        {
            target.Show();
            Application.DoEvents();
            IntPtr h = target.Handle;
            manager = new Manager(h); // Own-process exemption is limited to this exact handle.
            bool rejected = false;
            try { new Manager(IntPtr.Zero).Step(DateTime.UtcNow, true); }
            catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "production interaction bypass rejected", log);
            for (int test = 0; test < 2; test++)
            {
                if (test == 1)
                {
                    Native.SetExStyle(h, Native.ExStyle(h) | Native.Layered);
                    Native.Layer(h, 0x010203, 173, 3);
                }
                string prefix = test == 0 ? "ordinary: " : "existing layered: ";
                Target original = manager.Read(h);
                manager.Pin(h, 85, false);
                uint color, flags;
                byte alpha;
                uint mask = Native.Layered | Native.Transparent | Native.Topmost;
                Assert((Native.ExStyle(h) & mask) == (Native.Layered | Native.Topmost), prefix + "pin styles", log);
                Assert(Native.GetLayeredWindowAttributes(h, out color, out alpha, out flags)
                    && alpha == 217 && color == original.Color && flags == (original.Flags | Native.AlphaFlag), prefix + "native alpha/color/flags", log);
                manager.Pin(h, 85, true);
                Assert((Native.ExStyle(h) & mask) == mask, prefix + "clickthrough enabled", log);
                Rectangle lookup = Native.Bounds(h);
                Point inside = new Point(lookup.Left + lookup.Width / 2, lookup.Top + lookup.Height / 2);
                Target owned = manager.Find(h);
                Assert(manager.FindControlledAt(inside) == owned, prefix + "clickthrough under-cursor lookup", log);
                uint savedTid = owned.Tid;
                try { owned.Tid = 0; Assert(manager.FindControlledAt(inside) == null, prefix + "lookup rejects changed identity", log); }
                finally { owned.Tid = savedTid; }
                manager.Pin(h, 85, false);
                Assert((Native.ExStyle(h) & Native.Transparent) == 0, prefix + "clickthrough disabled", log);
                Rectangle baseline = Native.Bounds(h);
                DateTime tick = DateTime.UtcNow.AddMinutes(2);
                uint shiftStyle = Native.ExStyle(h);
                Assert(manager.Step(tick, true) == null, prefix + "pixel step success", log);
                Rectangle shifted = Native.Bounds(h);
                Assert(shifted.X == baseline.X + 2 && shifted.Y == baseline.Y && shifted.Size == baseline.Size, prefix + "two-pixel shift without resizing", log);
                Assert(Native.ExStyle(h) == shiftStyle && Native.GetLayeredWindowAttributes(h, out color, out alpha, out flags)
                    && alpha == 217 && color == original.Color && flags == (original.Flags | Native.AlphaFlag), prefix + "shift preserves styles and alpha", log);
                for (int step = 0; step < 8; step++) {
                    Assert(manager.Step(tick = tick.AddSeconds(31), true) == null, prefix + "repeated step success", log);
                    Rectangle r = Native.Bounds(h), work = Screen.FromHandle(h).WorkingArea;
                    Assert(Math.Abs(r.X - baseline.X) <= 2 && Math.Abs(r.Y - baseline.Y) <= 2 && r.Size == baseline.Size && work.Contains(r), prefix + "bounded without drift", log);
                }
                Assert(manager.SetOled(false) == null && Native.Bounds(h) == baseline, prefix + "disable restores baseline", log);
                manager.SetOled(true);
                Rectangle area = Screen.FromHandle(h).WorkingArea;
                Native.MovePosition(h, area.Right - baseline.Width, baseline.Y);
                Rectangle edge = Native.Bounds(h);
                Assert(manager.Step(tick = tick.AddSeconds(31), true) == null && Native.Bounds(h) == edge, prefix + "edge move rebased", log);
                Assert(manager.Step(tick = tick.AddSeconds(31), true) == null && Native.Bounds(h) == edge, prefix + "edge offset clamped without baseline creep", log);
                Assert(manager.SetOled(false) == null && Native.Bounds(h) == edge, prefix + "edge disable preserves baseline", log);
                target.Size = new Size(baseline.Width + 8, baseline.Height + 4);
                Native.MovePosition(h, baseline.X + 12, baseline.Y + 9);
                Rectangle manual = Native.Bounds(h);
                manager.SetOled(true);
                Assert(manager.Step(tick = tick.AddSeconds(31), true) == null && Native.Bounds(h) == manual, prefix + "manual move and resize adopted", log);
                Assert(manager.Step(tick = tick.AddSeconds(31), true) == null, prefix + "shift after manual rebase", log);
                shifted = Native.Bounds(h);
                int phase = manager.Find(h).Phase;
                manager.Pin(h, 85, false);
                Assert(manager.Find(h).BaseRect == manual && manager.Find(h).Phase == phase && Native.Bounds(h) == shifted, prefix + "pin refresh preserves pixel phase", log);
                string error = manager.Restore(h);
                Assert(error == null, prefix + "restore returned success: " + error, log);
                Assert(Native.Bounds(h) == manual, prefix + "release restores latest manual baseline and size", log);
                Assert(Native.ExStyle(h) == original.Ex && manager.Count == 0, prefix + "original styles/topmost restored", log);
                if ((original.Ex & Native.Layered) != 0)
                    Assert(Native.GetLayeredWindowAttributes(h, out color, out alpha, out flags)
                        && color == original.Color && alpha == original.Alpha && flags == original.Flags, prefix + "original alpha/color/flags restored", log);
            }
        }
        catch (Exception error) { result = 1; log.Add("FAIL: " + error.ToString()); }
        finally
        {
            if (manager != null)
            {
                string error = manager.RestoreAll();
                if (error != null) { result = 1; log.Add("FAIL: cleanup: " + error); }
            }
            target.Close();
            target.Dispose();
        }
        log.Add(result == 0 ? "PASS" : "FAIL");
        try { File.WriteAllLines(logPath, log.ToArray(), new UTF8Encoding(false)); }
        catch { result = 1; }
        return result;
    }
#endif
    [STAThread]
    static int Main(string[] args)
    {
#if SELF_TESTS
        if (args.Length > 0 && String.Equals(args[0], "--capture-headless-self-test", StringComparison.OrdinalIgnoreCase))
            return args.Length == 2 ? CaptureTests.RunHeadless(args[1]) : 1;
#else
        if (args.Length != 0) return 2;
#endif
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
#if SELF_TESTS
        if (args.Length > 0 && String.Equals(args[0], "--panel-access-self-test", StringComparison.OrdinalIgnoreCase))
            return args.Length == 2 ? PanelAccessTests.Run(args[1]) : 1;
        if (args.Length > 0 && String.Equals(args[0], "--release-picker-self-test", StringComparison.OrdinalIgnoreCase))
            return args.Length == 3 ? ReleasePickerTests.Run(args[1], args[2]) : 1;
        if (args.Length > 0 && String.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            return args.Length == 2 ? SelfTest(args[1]) : 1;
        if (args.Length > 0 && String.Equals(args[0], "--interaction-self-test", StringComparison.OrdinalIgnoreCase))
            return args.Length >= 2 ? InteractionTests.Run(args[1]) : 1;
        if (args.Length > 0 && String.Equals(args[0], "--capture-self-test", StringComparison.OrdinalIgnoreCase))
            return args.Length == 2 ? CaptureTests.Run(args[1]) : 1;
        return 2;
#else
        try
        {
            bool created;
            using (Mutex mutex = new Mutex(true, "Local\\Ustte.MVP", out created))
            {
                if (!created) return ShowExistingPanel();
                try { Application.Run(new Panel()); }
                finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
        catch (Exception error) { MessageBox.Show(error.Message, "Üstte", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
#endif
    }
}
