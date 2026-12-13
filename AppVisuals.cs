using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Global namespace; compiled into the existing assembly with C# 5.
static class AppVisuals
{
    internal const string IconResource = "Ustte.AppIcon";
    internal const string MarkResource = "Ustte.AppMark";
    static readonly Lazy<Assets> assets = new Lazy<Assets>(Load);

    // Borrowed process-lifetime objects. Forms and NotifyIcon do not own them.
    internal static Icon Icon { get { return assets.Value.Icon; } }
    internal static Bitmap Mark { get { return assets.Value.Mark; } }

    sealed class Assets
    {
        internal Icon Icon;
        internal Bitmap Mark;
    }

    static Stream RequiredResource(string name)
    {
        Stream stream = typeof(AppVisuals).Assembly.GetManifestResourceStream(name);
        if (stream == null)
            throw new InvalidOperationException("Required embedded brand resource missing: " + name + ". Rebuild with build.ps1.");
        return stream;
    }

    static Assets Load()
    {
#if UNBRANDED
        Icon fallback = (Icon)SystemIcons.Application.Clone();
        return new Assets { Icon = fallback, Mark = fallback.ToBitmap() };
#else
        Icon icon = null;
        Bitmap mark = null;
        try {
            using (Stream stream = RequiredResource(IconResource))
            using (Icon decoded = new Icon(stream))
                icon = (Icon)decoded.Clone();
            using (Stream stream = RequiredResource(MarkResource))
            using (Image decoded = Image.FromStream(stream, true, true))
                mark = new Bitmap(decoded);
            return new Assets { Icon = icon, Mark = mark };
        }
        catch (Exception error) {
            if (mark != null) mark.Dispose();
            if (icon != null) icon.Dispose();
            throw new InvalidOperationException("Cannot load embedded Ustte branding (Ustte.AppIcon / Ustte.AppMark). Rebuild with valid assets.", error);
        }
#endif
    }
}

// UI-thread-only coordinator. A request survives mutations, menu teardown and
// a temporarily absent HWND. It never recreates a handle or polls foreground.
sealed class PanelAccessRestore : IDisposable
{
    readonly Form owner;
    readonly ContextMenuStrip menu;
    readonly Func<bool> mutating;
    readonly Action restore;
    readonly System.Windows.Forms.Timer trayDelay;
    readonly System.Windows.Forms.Timer settle;
    NotifyIcon tray;
    bool requested, posted, delivering, disposed;
    int handleEpoch;

    internal const int VisibilityLeaseMilliseconds = 3000;
    // Weak keys let the existing RestoreWindow(Form) caller and directly used
    // test forms share one lease per form without a static owner reference.
    static readonly ConditionalWeakTable<Form, VisibilityLease> visibilityLeases =
        new ConditionalWeakTable<Form, VisibilityLease>();

    sealed class VisibilityLease : IDisposable
    {
        readonly Form form;
        readonly System.Windows.Forms.Timer timer;
        bool disposed;

        internal VisibilityLease(Form form)
        {
            this.form = form;
            timer = new System.Windows.Forms.Timer { Interval = VisibilityLeaseMilliseconds };
            timer.Tick += Elapsed;
            form.VisibleChanged += VisibleChanged;
            form.Activated += Activated;
            form.Deactivate += Deactivated;
            form.HandleDestroyed += HandleDestroyed;
            form.Disposed += OwnerDisposed;
        }

        internal void Start()
        {
            if (disposed || form.IsDisposed || form.Disposing || !form.IsHandleCreated ||
                !form.Visible || !IsWindowVisible(form.Handle)) return;
            timer.Stop();
            form.TopMost = true;
            timer.Start();
        }

        internal void Cancel(bool dropTopMost)
        {
            if (disposed || !timer.Enabled) return;
            timer.Stop();
            if (dropTopMost && !form.IsDisposed && !form.Disposing)
                form.TopMost = false;
        }

        void Elapsed(object sender, EventArgs e)
        {
            // A late activation may precede its managed event. Preserve the
            // form's ordinary active-window topmost policy in that case.
            if (form.IsHandleCreated && Native.GetForegroundWindow() == form.Handle)
                Cancel(false);
            else
                Cancel(true);
        }

        void VisibleChanged(object sender, EventArgs e)
        {
            if (!form.Visible) Cancel(true);
        }
        void Activated(object sender, EventArgs e) { Cancel(false); }
        void Deactivated(object sender, EventArgs e) { Cancel(true); }
        void HandleDestroyed(object sender, EventArgs e) { Cancel(true); }
        void OwnerDisposed(object sender, EventArgs e) { Dispose(); }

        public void Dispose()
        {
            if (disposed) return;
            Cancel(true);
            disposed = true;
            timer.Tick -= Elapsed;
            timer.Dispose();
            form.VisibleChanged -= VisibleChanged;
            form.Activated -= Activated;
            form.Deactivate -= Deactivated;
            form.HandleDestroyed -= HandleDestroyed;
            form.Disposed -= OwnerDisposed;
            visibilityLeases.Remove(form);
        }
    }

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(IntPtr window);

    internal PanelAccessRestore(Form owner, ContextMenuStrip menu, Func<bool> mutating, Action restore)
    {
        if (owner == null) throw new ArgumentNullException("owner");
        if (mutating == null) throw new ArgumentNullException("mutating");
        if (restore == null) throw new ArgumentNullException("restore");
        this.owner = owner; this.menu = menu;
        this.mutating = mutating; this.restore = restore;
        trayDelay = new System.Windows.Forms.Timer();
        settle = new System.Windows.Forms.Timer { Interval = 1 };
        trayDelay.Tick += TrayDelayElapsed;
        settle.Tick += SettlementElapsed;
        owner.HandleCreated += HandleCreated;
        owner.HandleDestroyed += HandleDestroyed;
        owner.Disposed += OwnerDisposed;
        if (menu != null) menu.Closed += MenuClosed;
    }

    internal void BindTray(NotifyIcon value)
    {
        if (disposed) throw new ObjectDisposedException("PanelAccessRestore");
        if (value == null) throw new ArgumentNullException("value");
        if (tray != null) throw new InvalidOperationException("Tray routing is already bound.");
        tray = value;
        tray.MouseClick += TrayClick;
        tray.MouseDoubleClick += TrayClick;
    }

    void TrayClick(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !Alive) return;
        // An already queued explicit request must not be delayed by a tray event.
        if (requested && !trayDelay.Enabled) { Resume(); return; }
        requested = true;
        trayDelay.Stop();
        trayDelay.Interval = Math.Max(1, SystemInformation.DoubleClickTime);
        trayDelay.Start();
    }

    internal void Request()
    {
        if (!Alive) return;
        requested = true;
        trayDelay.Stop();
        Resume();
    }

    bool Alive { get { return !disposed && !owner.IsDisposed && !owner.Disposing; } }
    bool Ready
    {
        get { return Alive && requested && owner.IsHandleCreated && !mutating() && !trayDelay.Enabled && !delivering; }
    }

    // Call at the end of every visibility mutation, including passive ones.
    // This wakes a retained request; it never manufactures a restore request.
    internal void Resume()
    {
        if (!Ready || posted || settle.Enabled) return;
        posted = true;
        int epoch = handleEpoch;
        try {
            owner.BeginInvoke((MethodInvoker)delegate {
                if (disposed || epoch != handleEpoch) return;
                Prepare();
            });
        }
        catch (InvalidOperationException) {
            posted = false;
            if (Alive && owner.IsHandleCreated) throw;
            // A later HandleCreated resumes the retained request.
        }
    }

    void Prepare()
    {
        try {
            if (!Ready) return;
            // Never close the menu or activate synchronously inside its Click.
            if (menu != null && !menu.IsDisposed && menu.Visible)
                menu.Close(ToolStripDropDownCloseReason.ItemClicked);
            if (!Ready || MenuVisible) return;
            // BeginInvoke callbacks can drain in the same WinForms dispatch.
            // A one-shot WM_TIMER boundary lets menu activation messages settle.
            settle.Start();
        }
        finally { posted = false; }
    }

    bool MenuVisible { get { return menu != null && !menu.IsDisposed && menu.Visible; } }

    void SettlementElapsed(object sender, EventArgs e)
    {
        settle.Stop();
        if (!Ready || MenuVisible) return;
        requested = false;
        delivering = true;
        try { restore(); }
        finally {
            delivering = false;
            Resume();
        }
    }

    void TrayDelayElapsed(object sender, EventArgs e)
    {
        trayDelay.Stop();
        Resume();
    }
    void MenuClosed(object sender, EventArgs e) { Resume(); }
    void HandleCreated(object sender, EventArgs e) { Resume(); }
    void HandleDestroyed(object sender, EventArgs e)
    {
        handleEpoch++;
        posted = false;
        settle.Stop();
    }
    void OwnerDisposed(object sender, EventArgs e) { Dispose(); }

    // Also used by focused tests to exercise the denied-foreground branch
    // without attempting to control another process's foreground window.
    internal static void LeaseOnForegroundDenial(Form form)
    {
        if (form == null) throw new ArgumentNullException("form");
        if (form.IsDisposed || form.Disposing || !form.IsHandleCreated ||
            !form.Visible || !IsWindowVisible(form.Handle)) return;
        visibilityLeases.GetValue(form, delegate(Form key) { return new VisibilityLease(key); }).Start();
    }

    internal static void RestoreWindow(Form form)
    {
        if (form == null) throw new ArgumentNullException("form");
        if (form.IsDisposed || form.Disposing) return;
        form.WindowState = FormWindowState.Normal;
        form.Show();
        if (form.IsDisposed || form.Disposing) return;
        IntPtr handle = form.Handle;
        // Managed Visible/WindowState may already say normal while USER32 does not.
        if (Native.IsIconic(handle)) ShowWindow(handle, 9); // SW_RESTORE
        if (!IsWindowVisible(handle)) ShowWindow(handle, 4); // SW_SHOWNOACTIVATE
        form.WindowState = FormWindowState.Normal;
        FitWorkingArea(form);
        form.TopMost = true;
        try {
            // At most one foreground request; Windows may legitimately deny it.
            if (Native.GetForegroundWindow() != handle && !Native.SetForegroundWindow(handle))
                Native.Flash(handle);
        }
        finally {
            if (!form.IsDisposed && !form.Disposing && form.IsHandleCreated && form.Handle == handle) {
                if (Native.GetForegroundWindow() == handle) {
                    VisibilityLease lease;
                    if (visibilityLeases.TryGetValue(form, out lease)) lease.Cancel(false);
                    form.TopMost = true;
                }
                else
                    LeaseOnForegroundDenial(form);
            }
        }
    }

    internal static void FitWorkingArea(Form form)
    {
        Rectangle area = Screen.FromRectangle(form.Bounds).WorkingArea;
        if (area.Width <= 0 || area.Height <= 0) return;
        Rectangle bounds = RecoverBounds(form.Bounds, form.MinimumSize, area);
        if (form.Bounds != bounds) form.Bounds = bounds;
    }

    internal static Rectangle RecoverBounds(Rectangle bounds, Size minimum, Rectangle area)
    {
        if (area.Width <= 0 || area.Height <= 0) return bounds;
        int width = Math.Max(Math.Max(1, minimum.Width), Math.Min(bounds.Width, area.Width));
        int height = Math.Max(Math.Max(1, minimum.Height), Math.Min(bounds.Height, area.Height));
        int x = width >= area.Width ? area.Left : Math.Max(area.Left, Math.Min(bounds.X, area.Right - width));
        int y = height >= area.Height ? area.Top : Math.Max(area.Top, Math.Min(bounds.Y, area.Bottom - height));
        return new Rectangle(x, y, width, height);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        requested = posted = false;
        handleEpoch++;
        trayDelay.Stop(); settle.Stop();
        trayDelay.Tick -= TrayDelayElapsed;
        settle.Tick -= SettlementElapsed;
        trayDelay.Dispose(); settle.Dispose();
        owner.HandleCreated -= HandleCreated;
        owner.HandleDestroyed -= HandleDestroyed;
        owner.Disposed -= OwnerDisposed;
        if (menu != null) menu.Closed -= MenuClosed;
        if (tray != null) {
            tray.MouseClick -= TrayClick;
            tray.MouseDoubleClick -= TrayClick;
            tray = null;
        }
    }
}
