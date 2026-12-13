using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Opt-in component tests. Never constructs the production Panel/Manager/capture
// controller, registers hotkeys, injects input or captures the desktop.
static class PanelAccessTests
{
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr module);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate bool ResourceNameCallback(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool EnumResourceNames(IntPtr module, IntPtr type, ResourceNameCallback callback, IntPtr parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")]
    static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32.dll")]
    static extern uint SizeofResource(IntPtr module, IntPtr resource);

    sealed class TestWindow : Form
    {
        internal TestWindow()
        {
            Text = "Ustte panel access component test";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(Screen.PrimaryScreen.WorkingArea.Location, new Size(360, 220));
            MinimumSize = new Size(200, 140);
            Icon = AppVisuals.Icon;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            TopMost = true;
        }
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            TopMost = false;
        }
        internal void DeliverOwnActivate() { OnActivated(EventArgs.Empty); }
        internal void DeliverOwnDeactivate() { OnDeactivate(EventArgs.Empty); }
    }

    sealed class Harness : IDisposable
    {
        internal readonly TestWindow Window = new TestWindow();
        internal readonly ContextMenuStrip Menu = new ContextMenuStrip();
        internal readonly NotifyIcon Tray;
        internal readonly PanelAccessRestore Access;
        internal bool Mutating;
        internal int Restores;
        internal Action AfterRestore;
        internal Harness(bool createHandle)
        {
            Tray = new NotifyIcon { Icon = AppVisuals.Icon, Text = "Ustte test", Visible = false, ContextMenuStrip = Menu };
            Access = new PanelAccessRestore(Window, Menu, delegate { return Mutating; }, delegate {
                Assert(!Menu.Visible, "Restore ran while its menu was visible.");
                Mutating = true;
                try {
                    PanelAccessRestore.RestoreWindow(Window);
                    Restores++;
                    if (AfterRestore != null) AfterRestore();
                }
                finally { Mutating = false; Access.Resume(); }
            });
            Access.BindTray(Tray);
            Menu.Items.Add("Show", null, delegate { Access.Request(); });
            if (createHandle) { IntPtr ignored = Window.Handle; }
        }
        public void Dispose()
        {
            Access.Dispose();
            Tray.Dispose();
            Menu.Dispose();
            Window.Dispose();
        }
    }

    internal static int Run(string logPath)
    {
        List<string> log = new List<string>();
        int result = 1;
        log.Add("Panel access component test; no physical shell acceptance is claimed.");
        log.Add("Only owned forms/menu/hidden NotifyIcon; no production Panel, Manager, capture, hotkeys or input injection.");
        try {
            Assert(Thread.CurrentThread.GetApartmentState() == ApartmentState.STA, "STA entry required.");
#if UNBRANDED
            Assert(AppVisuals.Icon.Width > 0 && AppVisuals.Mark.Width > 0, "Missing fallback icon.");
            log.Add("PASS Windows fallback icon and panel mark. Original assets omitted.");
#else
            ManagedAssets();
            log.Add("PASS managed icon/PNG resources, cache identity and detached image data.");
            NativeExecutableIcon();
            log.Add("PASS native ICO directory/frame identity against the embedded ICO.");
#endif
            RepeatedRestore(log);
            FallbackLease(log);
            log.Add("PASS own-window foreground-aware lease, activation/deactivation, hide and disposal; real foreground denial is not claimed.");
            DeferredRequests();
            log.Add("PASS coalescing, mutation-unwind retention, reentrant requests and pre-handle request retention.");
            TrayRouting();
            log.Add("PASS reflected own NotifyIcon left/double routing and right-button exclusion; NOT physical clicks.");
            MenuTeardown();
            log.Add("PASS deferred Show-menu route, teardown and cancelled-close retention.");
            Geometry();
            log.Add("PASS offscreen recovery and bounded negative/small working-area geometry.");
            Disposal();
            log.Add("PASS posted/debounced disposal and shared icon lifetime.");
            log.Add("LIMIT: complete production caller/capture behavior, physical tray interaction, monitor removal, real foreground denial and UI appearance require local acceptance.");
            result = 0;
        }
        catch (Exception error) { log.Add("FAIL " + error.ToString()); }
        try { File.WriteAllLines(logPath, log.ToArray(), new UTF8Encoding(false)); }
        catch { return 1; }
        return result;
    }

    static void Assert(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    static void WaitUntil(Func<bool> condition, int timeout, string message)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (!condition() && clock.ElapsedMilliseconds < timeout) {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Assert(condition(), message);
    }

    static void Pump(int milliseconds)
    {
        Stopwatch clock = Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(5); }
        while (clock.ElapsedMilliseconds < milliseconds);
    }

    static void CheckRestored(Harness h, IntPtr original)
    {
        Assert(h.Window.Handle == original, "Restore recreated the HWND.");
        Assert(h.Window.Visible && PanelAccessRestore.IsWindowVisible(original), "Managed/native visibility was not restored.");
        Assert(h.Window.WindowState == FormWindowState.Normal && !Native.IsIconic(original), "Managed/native minimized state was not cleared.");
        Rectangle area = Screen.FromRectangle(h.Window.Bounds).WorkingArea;
        Assert(area.Contains(h.Window.Bounds), "Test form did not fit its current working area.");
    }

    static void RepeatedRestore(List<string> log)
    {
        using (Harness h = new Harness(true)) {
            IntPtr original = h.Window.Handle;
            for (int i = 0; i < 12; i++) {
                h.Window.Hide();
                if ((i % 3) == 0) h.Window.WindowState = FormWindowState.Minimized;
                else if ((i % 3) == 1) ShowWindow(original, 6); // Own HWND only.
                int before = h.Restores;
                h.Access.Request(); h.Access.Request(); h.Access.Request();
                Assert(h.Restores == before, "Request restored synchronously.");
                WaitUntil(delegate { return h.Restores == before + 1; }, 2500, "Repeated restore timed out.");
                CheckRestored(h, original);
                Pump(30);
                Assert(h.Restores == before + 1, "Repeated requests did not coalesce.");
            }
            // Native-only hide can leave the managed Visible property unchanged.
            ShowWindow(original, 0);
            Assert(!PanelAccessRestore.IsWindowVisible(original), "Could not hide own native window.");
            int count = h.Restores;
            h.Access.Request();
            WaitUntil(delegate { return h.Restores == count + 1; }, 2500, "Native-only hide recovery timed out.");
            CheckRestored(h, original);
            NativeFormIcons(h.Window);
            bool foreground = Native.GetForegroundWindow() == original;
            log.Add("PASS 12 hide/minimize/restore cycles, native-only hiding, stable HWND and assigned native form icons.");
            log.Add("OBSERVATION own form foreground at sample: " + foreground + "; this is not a physical click result.");
            h.Window.TopMost = true;
            h.Window.DeliverOwnDeactivate();
            Assert(!h.Window.TopMost, "Own deactivate handler retained topmost.");
            log.Add("PASS own-form deactivate policy event; production physical deactivation still requires acceptance.");
        }
    }

    static void FallbackLease(List<string> log)
    {
        using (Form foregroundFixture = new Form { Text = "Ustte owned foreground fixture", ShowInTaskbar = false })
        using (Harness h = new Harness(true)) {
            h.Window.Show();
            foregroundFixture.Show(); foregroundFixture.Activate();
            IntPtr original = h.Window.Handle;
            Assert(Native.GetForegroundWindow() != original, "Owned foreground fixture did not establish an inactive lease target.");
            // Exercise the exact fallback entry point with an owned window;
            // no foreign window is changed and no real foreground denial is claimed.
            PanelAccessRestore.LeaseOnForegroundDenial(h.Window);
            Assert(h.Window.TopMost && h.Window.Handle == original, "Denied-foreground lease did not make the existing window visible on top.");
            Pump(PanelAccessRestore.VisibilityLeaseMilliseconds + 100);
            bool activeAtExpiry = Native.GetForegroundWindow() == original;
            Assert(activeAtExpiry || !h.Window.TopMost, "Inactive denied-foreground lease failed to expire.");
            log.Add(activeAtExpiry
                ? "LIMIT lease expiry sample became foreground; active-window retention verified, inactive expiry branch not exercised in this sample."
                : "PASS inactive own-window topmost lease expired within its deadline.");
            Assert(h.Window.Visible && h.Restores == 0, "Lease expiry changed visibility or requested restoration.");

            PanelAccessRestore.LeaseOnForegroundDenial(h.Window);
            Assert(h.Window.TopMost, "Second explicit lease did not start.");
            h.Window.DeliverOwnActivate();
            Assert(h.Window.TopMost, "Activation lost the ordinary active-window topmost policy.");
            Pump(PanelAccessRestore.VisibilityLeaseMilliseconds + 100);
            Assert(h.Window.TopMost, "Expired fallback overrode the activated-window policy.");
            h.Window.DeliverOwnDeactivate();
            Assert(!h.Window.TopMost, "Intentional deactivation retained topmost.");

            PanelAccessRestore.LeaseOnForegroundDenial(h.Window);
            Assert(h.Window.TopMost, "Lease could not start before hide.");
            h.Window.Hide();
            Assert(!h.Window.TopMost, "Hiding did not cancel the topmost lease.");
            Pump(PanelAccessRestore.VisibilityLeaseMilliseconds + 100);
            Assert(!h.Window.Visible && !PanelAccessRestore.IsWindowVisible(original) &&
                !h.Window.TopMost && h.Restores == 0, "Lease reactivated or reshown a hidden window.");
        }
        Harness disposed = new Harness(true);
        try {
            disposed.Window.Show();
            PanelAccessRestore.LeaseOnForegroundDenial(disposed.Window);
            Assert(disposed.Window.TopMost, "Lease could not start before disposal.");
            disposed.Window.Dispose();
            Pump(PanelAccessRestore.VisibilityLeaseMilliseconds + 100);
            Assert(disposed.Window.IsDisposed && disposed.Restores == 0,
                "Disposed owner's lease delivered a restore or activation.");
        }
        finally { disposed.Dispose(); }
    }

    static void DeferredRequests()
    {
        using (Harness h = new Harness(true)) {
            h.Mutating = true;
            h.Access.Request(); h.Access.Request();
            Pump(60);
            Assert(h.Restores == 0, "Restore entered an active visibility mutation.");
            h.Mutating = false;
            h.Access.Resume();
            WaitUntil(delegate { return h.Restores == 1; }, 2500, "Mutation-unwind request was lost.");
            int before = h.Restores;
            h.AfterRestore = delegate {
                if (h.Restores == before + 1) {
                    h.Access.Request(); h.Access.Request();
                    Application.DoEvents();
                    Assert(h.Restores == before + 1, "Restore reentered itself.");
                }
            };
            h.Access.Request();
            WaitUntil(delegate { return h.Restores == before + 2; }, 2500, "Request during restore was lost.");
            Pump(40);
            Assert(h.Restores == before + 2, "Reentrant requests did not coalesce.");
            h.AfterRestore = null;
            // Resume alone must not turn a passive visibility operation into restore.
            h.Window.Hide();
            int passiveCount = h.Restores;
            h.Mutating = true;
            h.Window.Show();
            h.Mutating = false;
            h.Access.Resume();
            Pump(40);
            Assert(h.Restores == passiveCount, "Passive Resume manufactured a restore request.");
        }
        using (Harness h = new Harness(false)) {
            Assert(!h.Window.IsHandleCreated, "Pre-handle fixture unexpectedly created an HWND.");
            h.Access.Request();
            Pump(30);
            Assert(!h.Window.IsHandleCreated && h.Restores == 0, "Request forced handle creation.");
            IntPtr ignored = h.Window.Handle;
            WaitUntil(delegate { return h.Restores == 1; }, 2500, "Pre-handle request was lost.");
        }
    }

    static void RaiseTray(NotifyIcon tray, string method, MouseButtons button, int clicks)
    {
        MethodInfo info = typeof(NotifyIcon).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert(info != null, "NotifyIcon event method unavailable: " + method);
        info.Invoke(tray, new object[] { new MouseEventArgs(button, clicks, 0, 0, 0) });
    }

    static void TrayRouting()
    {
        int interval = Math.Max(1, SystemInformation.DoubleClickTime);
        using (Harness h = new Harness(true)) {
            RaiseTray(h.Tray, "OnMouseClick", MouseButtons.Right, 1);
            RaiseTray(h.Tray, "OnMouseDoubleClick", MouseButtons.Right, 2);
            Pump(interval + 80);
            Assert(h.Restores == 0, "Right-button tray event requested restore.");
            RaiseTray(h.Tray, "OnMouseClick", MouseButtons.Left, 1);
            Assert(h.Restores == 0, "Tray click restored synchronously.");
            WaitUntil(delegate { return h.Restores == 1; }, interval + 2500, "Single-left route did not restore.");
            h.Window.Hide();
            RaiseTray(h.Tray, "OnMouseClick", MouseButtons.Left, 1);
            RaiseTray(h.Tray, "OnMouseDoubleClick", MouseButtons.Left, 2);
            RaiseTray(h.Tray, "OnMouseClick", MouseButtons.Left, 1);
            WaitUntil(delegate { return h.Restores == 2; }, interval + 2500, "Double-left route did not restore.");
            Pump(interval + 80);
            Assert(h.Restores == 2, "Double-left gesture restored more than once.");
            h.Window.Hide();
            RaiseTray(h.Tray, "OnMouseClick", MouseButtons.Left, 1);
            h.Access.Request();
            WaitUntil(delegate { return h.Restores == 3; }, 2500, "Explicit request did not supersede tray debounce.");
            Pump(interval + 80);
            Assert(h.Restores == 3, "Superseded tray debounce restored again.");
        }
    }

    static void MenuTeardown()
    {
        using (Harness h = new Harness(true)) {
            h.Window.Show();
            h.Menu.Show(h.Window, new Point(12, 12));
            Assert(h.Menu.Visible, "Owned context menu could not be shown.");
            bool clickStack = true;
            h.AfterRestore = delegate { Assert(!clickStack, "Restore ran inside menu click."); };
            h.Menu.Items[0].PerformClick();
            Assert(h.Restores == 0, "Menu route restored synchronously.");
            clickStack = false;
            WaitUntil(delegate { return h.Restores == 1; }, 2500, "Menu restore timed out.");
            Assert(!h.Menu.Visible, "Menu was not torn down before restoration.");
            h.Menu.Show(h.Window, new Point(12, 12));
            ToolStripDropDownClosingEventHandler cancel = delegate(object sender, ToolStripDropDownClosingEventArgs e) { e.Cancel = true; };
            h.Menu.Closing += cancel;
            h.Access.Request();
            Pump(80);
            Assert(h.Restores == 1 && h.Menu.Visible, "Cancelled menu close was ignored.");
            h.Menu.Closing -= cancel;
            h.Menu.Close();
            WaitUntil(delegate { return h.Restores == 2; }, 2500, "Request was lost while menu closure was cancelled.");
        }
    }

    static void Geometry()
    {
        Rectangle negativeArea = new Rectangle(-1920, 40, 1920, 1040);
        Rectangle fit = PanelAccessRestore.RecoverBounds(new Rectangle(30000, -30000, 736, 676), new Size(680, 644), negativeArea);
        Assert(negativeArea.Contains(fit), "Negative-origin work area recovery failed.");
        Rectangle smallArea = new Rectangle(-800, 24, 500, 300);
        Rectangle small = PanelAccessRestore.RecoverBounds(new Rectangle(9000, 9000, 736, 676), new Size(680, 644), smallArea);
        Assert(small.Location == smallArea.Location && small.Size == new Size(680, 644), "Small-area recovery lost minimum size or reachable header.");
        using (Harness h = new Harness(true)) {
            h.Window.Location = new Point(30000, 30000);
            IntPtr original = h.Window.Handle;
            h.Access.Request();
            WaitUntil(delegate { return h.Restores == 1; }, 2500, "Offscreen restore timed out.");
            CheckRestored(h, original);
            Rectangle once = h.Window.Bounds;
            PanelAccessRestore.FitWorkingArea(h.Window);
            Assert(h.Window.Bounds == once, "Working-area correction was not idempotent.");
        }
    }

    static void Disposal()
    {
        Harness posted = new Harness(true);
        posted.Access.Request();
        posted.Dispose();
        Pump(60);
        Assert(posted.Restores == 0, "Disposed posted request executed.");
        Harness delayed = new Harness(true);
        RaiseTray(delayed.Tray, "OnMouseClick", MouseButtons.Left, 1);
        delayed.Window.Dispose(); // Exercise the coordinator's owner-disposal hook.
        Pump(Math.Max(1, SystemInformation.DoubleClickTime) + 80);
        Assert(delayed.Restores == 0, "Disposed tray debounce executed.");
        delayed.Dispose();
        using (Bitmap stillAlive = AppVisuals.Icon.ToBitmap())
            Assert(stillAlive.Width > 0 && AppVisuals.Mark.Width > 0, "A consumer disposed shared brand assets.");
    }

    static byte[] ResourceBytes(string name)
    {
        using (Stream stream = typeof(AppVisuals).Assembly.GetManifestResourceStream(name)) {
            Assert(stream != null, "Missing managed resource: " + name);
            using (MemoryStream copy = new MemoryStream()) {
                stream.CopyTo(copy);
                return copy.ToArray();
            }
        }
    }

    static void ManagedAssets()
    {
        Assert(Object.ReferenceEquals(AppVisuals.Icon, AppVisuals.Icon), "Icon was not cached.");
        Assert(Object.ReferenceEquals(AppVisuals.Mark, AppVisuals.Mark), "PNG was not cached.");
        byte[] ico = ResourceBytes(AppVisuals.IconResource);
        Assert(ico.Length >= 6 && U16(ico, 0) == 0 && U16(ico, 2) == 1 && U16(ico, 4) >= 2, "Embedded ICO is not multiframe.");
        using (MemoryStream stream = new MemoryStream(ico))
        using (Icon expected = new Icon(stream))
        using (Bitmap a = expected.ToBitmap())
        using (Bitmap b = AppVisuals.Icon.ToBitmap())
            EqualPixels(a, b, "Managed ICO rendering");
        byte[] png = ResourceBytes(AppVisuals.MarkResource);
        using (MemoryStream stream = new MemoryStream(png))
        using (Image source = Image.FromStream(stream, true, true))
        using (Bitmap expected = new Bitmap(source))
            EqualPixels(expected, AppVisuals.Mark, "Managed PNG pixels");
        // The loader's resource streams have already been disposed at this point.
        using (Bitmap canvas = new Bitmap(48, 48))
        using (Graphics graphics = Graphics.FromImage(canvas)) {
            graphics.DrawImage(AppVisuals.Mark, new Rectangle(0, 0, 24, 24));
            graphics.DrawIcon(AppVisuals.Icon, new Rectangle(24, 24, 24, 24));
        }
    }

    static void EqualPixels(Bitmap a, Bitmap b, string label)
    {
        Assert(a.Size == b.Size, label + " size mismatch.");
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
                Assert(a.GetPixel(x, y).ToArgb() == b.GetPixel(x, y).ToArgb(), label + " pixel mismatch.");
    }

    static void NativeFormIcons(Form form)
    {
        Assert(Object.ReferenceEquals(form.Icon, AppVisuals.Icon), "Owned form lost its assigned embedded brand icon.");

        IntPtr large = SendMessage(form.Handle, 0x007F, new IntPtr(1), IntPtr.Zero); // WM_GETICON, ICON_BIG
        Assert(large != IntPtr.Zero, "Owned form native large icon missing.");
        Assert(large == AppVisuals.Icon.Handle, "Owned form native large icon is not the assigned brand icon.");

        IntPtr small = SendMessage(form.Handle, 0x007F, IntPtr.Zero, IntPtr.Zero); // WM_GETICON, ICON_SMALL
        Assert(small != IntPtr.Zero, "Owned form native small icon missing.");
        // WinForms constructs ICON_SMALL using this requested size. An HICON's
        // reported Size can reflect its selected ICO frame, not that request.
        using (Icon expected = new Icon(AppVisuals.Icon, SystemInformation.SmallIconSize))
        using (Icon borrowed = Icon.FromHandle(small))
        using (Bitmap expectedPixels = expected.ToBitmap())
        using (Bitmap actualPixels = borrowed.ToBitmap())
            EqualPixels(expectedPixels, actualPixels, "Owned form native small icon");
    }

    static int U16(byte[] data, int offset)
    {
        Assert(offset >= 0 && offset + 2 <= data.Length, "Truncated icon WORD.");
        return data[offset] | (data[offset + 1] << 8);
    }

    static int U32(byte[] data, int offset)
    {
        Assert(offset >= 0 && offset + 4 <= data.Length, "Truncated icon DWORD.");
        uint value = BitConverter.ToUInt32(data, offset);
        Assert(value <= Int32.MaxValue, "Icon value exceeds supported test range.");
        return (int)value;
    }

    static byte[] NativeResource(IntPtr module, IntPtr name, int type)
    {
        IntPtr resource = FindResource(module, name, new IntPtr(type));
        Assert(resource != IntPtr.Zero, "Missing native resource type " + type);
        uint size = SizeofResource(module, resource);
        Assert(size > 0 && size <= Int32.MaxValue, "Invalid native resource size.");
        IntPtr loaded = LoadResource(module, resource);
        Assert(loaded != IntPtr.Zero, "LoadResource failed.");
        IntPtr address = LockResource(loaded);
        Assert(address != IntPtr.Zero, "LockResource failed.");
        byte[] bytes = new byte[(int)size];
        Marshal.Copy(address, bytes, 0, bytes.Length);
        return bytes;
    }

    static bool SameNativeGroup(IntPtr module, byte[] group, byte[] ico)
    {
        int count = U16(ico, 4);
        if (group.Length < 6 || U16(group, 0) != 0 || U16(group, 2) != 1 || U16(group, 4) != count)
            return false;
        Assert(group.Length >= 6 + 14 * count && ico.Length >= 6 + 16 * count, "Truncated icon directory.");
        for (int i = 0; i < count; i++) {
            int input = 6 + 16 * i, native = 6 + 14 * i;
            for (int j = 0; j < 12; j++)
                if (ico[input + j] != group[native + j]) return false;
            int size = U32(ico, input + 8), offset = U32(ico, input + 12);
            Assert(size > 0 && offset >= 6 + 16 * count && offset <= ico.Length - size, "Invalid embedded ICO frame extent.");
            byte[] frame = NativeResource(module, new IntPtr(U16(group, native + 12)), 3);
            if (frame.Length != size) return false;
            for (int j = 0; j < size; j++)
                if (frame[j] != ico[offset + j]) return false;
        }
        return true;
    }

    static void NativeExecutableIcon()
    {
        byte[] ico = ResourceBytes(AppVisuals.IconResource);
        // Map this executable as resource data only; do not execute another module.
        IntPtr module = LoadLibraryEx(Application.ExecutablePath, IntPtr.Zero, 0x22);
        Assert(module != IntPtr.Zero, "Could not map own executable resources.");
        try {
            bool matched = false;
            Exception callbackError = null;
            ResourceNameCallback callback = delegate(IntPtr m, IntPtr type, IntPtr name, IntPtr parameter) {
                try {
                    if (SameNativeGroup(m, NativeResource(m, name, 14), ico)) matched = true;
                    return true;
                }
                catch (Exception error) { callbackError = error; return false; }
            };
            bool enumerated = EnumResourceNames(module, new IntPtr(14), callback, IntPtr.Zero);
            GC.KeepAlive(callback);
            if (callbackError != null) throw new InvalidOperationException("Native icon resource inspection failed.", callbackError);
            Assert(enumerated && matched, "No native icon group exactly matches Ustte.AppIcon. Check /win32icon.");
        }
        finally { FreeLibrary(module); }
    }
}
