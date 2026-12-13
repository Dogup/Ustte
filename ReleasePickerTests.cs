using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Invoked only by --release-picker-self-test, before the production mutex.
// No SendInput, SendKeys, cursor movement, global input hooks or process killing.
internal static class ReleasePickerTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const uint Mask = Native.Layered | Native.Transparent | Native.Topmost;
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int command);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder text, int count);
    [DllImport("user32.dll", SetLastError = true)] static extern bool GetWindowPlacement(IntPtr h, ref Placement placement);
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Placement
    {
        internal uint Length, Flags, Show;
        internal Point Min, Max;
        internal NativeRect Normal;
    }
    [StructLayout(LayoutKind.Sequential)] struct WindowPosition
    {
        internal IntPtr Handle, After;
        internal int X, Y, Width, Height;
        internal uint Flags;
    }
    sealed class Incomplete : Exception { internal Incomplete(string message) : base(message) { } }
    sealed class RefusingWindow : Form
    {
        internal bool RefuseZOrder;
        protected override void WndProc(ref Message m)
        {
            if (RefuseZOrder && m.Msg == 0x46 && m.LParam != IntPtr.Zero) {
                WindowPosition position = (WindowPosition)Marshal.PtrToStructure(m.LParam, typeof(WindowPosition));
                position.Flags |= 4; // SWP_NOZORDER: fixture refuses the requested change.
                Marshal.StructureToPtr(position, m.LParam, false);
            }
            base.WndProc(ref m);
        }
    }
    static void Check(bool condition, string name, List<string> log)
    {
        if (!condition) throw new InvalidOperationException(name);
        log.Add("PASS: " + name);
    }
    static void Pump(int milliseconds)
    {
        Stopwatch clock = Stopwatch.StartNew();
        do { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        while (clock.ElapsedMilliseconds < milliseconds);
    }
    static void Wait(Func<bool> condition, string name, int timeout)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < timeout) {
            Application.DoEvents();
            if (condition()) return;
            System.Threading.Thread.Sleep(5);
        }
        throw new InvalidOperationException("Timed out: " + name);
    }
    static T Field<T>(object instance, string name)
    {
        return (T)instance.GetType().GetField(name, Private).GetValue(instance);
    }
    static Rectangle NormalBounds(IntPtr h)
    {
        Placement p = new Placement { Length = (uint)Marshal.SizeOf(typeof(Placement)) };
        if (!GetWindowPlacement(h, ref p)) throw Native.Error("Fixture placement read failed");
        return Rectangle.FromLTRB(p.Normal.Left, p.Normal.Top, p.Normal.Right, p.Normal.Bottom);
    }
    static void CheckStyle(IntPtr h, Target original, string name, List<string> log)
    {
        Check((Native.ExStyle(h) & Mask) == (original.Ex & Mask), name + " native styles/topmost", log);
        if ((original.Ex & Native.Layered) != 0) {
            uint color, flags; byte alpha;
            Check(Native.GetLayeredWindowAttributes(h, out color, out alpha, out flags)
                && color == original.Color && alpha == original.Alpha && flags == original.Flags,
                name + " original alpha/color/flags", log);
        }
    }
    static void ReleaseCases(List<string> log)
    {
        string[] cases = { "normal", "hidden", "minimized", "maximized", "hidden-minimized",
            "hidden-maximized", "moved", "resized", "pid-loss", "tid-loss", "marker-loss", "destroyed" };
        for (int index = 0; index < cases.Length; index++) {
            string name = cases[index];
            using (Form target = new Form {
                Text = "Ustte scoped release fixture", StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(Screen.PrimaryScreen.WorkingArea.Left + 60,
                    Screen.PrimaryScreen.WorkingArea.Top + 60, 260, 160)
            }) {
                target.Show(); Pump(30);
                IntPtr h = target.Handle;
                Manager manager = new Manager(h);
                try {
                    if ((index & 1) != 0) {
                        Native.SetExStyle(h, Native.ExStyle(h) | Native.Layered | Native.Transparent);
                        Native.Layer(h, 0x010203, 173, 3);
                    }
                    if (index % 3 == 0) Native.ZOrder(h, true);
                    Target original = manager.Read(h);
                    Rectangle baseline = Native.Bounds(h);
                    manager.Pin(h, 64, true);
                    Check(manager.Step(DateTime.UtcNow.AddMinutes(2), true) == null
                        && Native.Bounds(h).Location == new Point(baseline.X + 2, baseline.Y),
                        name + " fixture actually shifted", log);
                    Target held = manager.Find(h);
                    string marker = Field<string>(manager, "marker");
                    bool lost = name.EndsWith("-loss", StringComparison.Ordinal);
                    if (name.IndexOf("minimized", StringComparison.Ordinal) >= 0) ShowWindow(h, 6);
                    if (name.IndexOf("maximized", StringComparison.Ordinal) >= 0) ShowWindow(h, 3);
                    if (name.StartsWith("hidden", StringComparison.Ordinal)) ShowWindow(h, 0);
                    if (name == "moved") Native.MovePosition(h, baseline.X + 31, baseline.Y + 19);
                    if (name == "resized") target.Size = new Size(target.Width + 17, target.Height + 11);
                    if (name == "pid-loss") held.Pid = 0;
                    if (name == "tid-loss") held.Tid = 0;
                    if (name == "marker-loss") Native.RemoveProp(h, marker);
                    Pump(30);
                    if (name == "destroyed") {
                        target.Close(); Pump(20);
                        Check(manager.Restore(h) == null && manager.Count == 0, "closed HWND is forgotten without rollback", log);
                        continue;
                    }
                    Rectangle before = Native.Bounds(h), normalBefore = NormalBounds(h);
                    bool visible = Native.IsWindowVisible(h), iconic = Native.IsIconic(h), zoomed = Native.IsZoomed(h);
                    uint beforeStyle = Native.ExStyle(h);
                    IntPtr foreground = Native.GetForegroundWindow();
                    string error = manager.Restore(h);
                    Check(error == null && manager.Count == 0, name + " releases the record", log);
                    Check(Native.GetForegroundWindow() == foreground && Native.IsWindowVisible(h) == visible
                        && Native.IsIconic(h) == iconic && Native.IsZoomed(h) == zoomed,
                        name + " preserves foreground and show state", log);
                    if (lost) {
                        Check(Native.ExStyle(h) == beforeStyle && Native.Bounds(h) == before
                            && NormalBounds(h) == normalBefore, name + " performs no stale-target rollback", log);
                        continue;
                    }
                    CheckStyle(h, original, name, log);
                    Check(Native.GetProp(h, marker) == IntPtr.Zero, name + " removes ownership marker", log);
                    if (iconic || zoomed) {
                        Check(Native.Bounds(h) == before && NormalBounds(h) == normalBefore
                            && manager.LastPixelCleanupWarning != null,
                            name + " preserves current and restore geometry; OLED warning is optional", log);
                    }
                    else Check(Native.Bounds(h) == ((name == "moved" || name == "resized") ? before : baseline),
                        name + " restores only its unchanged OLED offset", log);
                }
                finally { manager.RestoreAll(); }
            }
        }
        using (RefusingWindow target = new RefusingWindow {
            Text = "Ustte scoped failure fixture", StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(Screen.PrimaryScreen.WorkingArea.Left + 70,
                Screen.PrimaryScreen.WorkingArea.Top + 70, 260, 160)
        }) {
            target.Show(); Pump(20);
            IntPtr h = target.Handle;
            Manager manager = new Manager(h);
            Native.SetExStyle(h, Native.ExStyle(h) | Native.Layered);
            Native.Layer(h, 0x010203, 173, 3);
            Target original = manager.Read(h);
            try {
                manager.Pin(h, 64, true);
                Target held = manager.Find(h);
                held.Flags = 0x80000000U; // Invalid saved flags simulate an unfulfillable opacity restore.
                string error = manager.Restore(h);
                Check(error != null && manager.IsCurrent(held) && held.Releasing,
                    "actual opacity failure is reported and retains the guarded retry record", log);
                held.Flags = original.Flags;
                Check(manager.Restore(h) == null && manager.Count == 0, "opacity retry releases after correction", log);
                manager.Pin(h, 64, true);
                held = manager.Find(h); target.RefuseZOrder = true;
                error = manager.Restore(h);
                Check(error != null && manager.IsCurrent(held) && (Native.ExStyle(h) & Native.Topmost) != 0,
                    "fixture refusal of z-order is detected even when SetWindowPos returns success", log);
                target.RefuseZOrder = false;
                Check(manager.Restore(h) == null && manager.Count == 0, "z-order retry releases after refusal ends", log);
                CheckStyle(h, original, "failure recovery", log);
            }
            finally { target.RefuseZOrder = false; manager.RestoreAll(); }
        }
    }
    sealed class ExternalFixture : IDisposable
    {
        internal readonly string DirectoryPath, StatePath;
        internal Process Child;
        internal InteractionTests.FixtureState State;
        bool disposed;
        internal ExternalFixture(string logPath)
        {
            DirectoryPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(logPath)), "interaction-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DirectoryPath);
            StatePath = Path.Combine(DirectoryPath, "fixture.state");
            try {
                ProcessStartInfo start = new ProcessStartInfo(Application.ExecutablePath,
                    "--interaction-self-test \"" + StatePath + "\" --interaction-fixture " + Process.GetCurrentProcess().Id);
                start.UseShellExecute = false; start.WorkingDirectory = DirectoryPath;
                Child = Process.Start(start);
                if (Child == null) throw new InvalidOperationException("Fixture process did not start.");
                State = InteractionTests.StateAfter(StatePath, 0);
                Require();
            }
            catch { Dispose(); throw; }
        }
        internal IntPtr Handle { get { return State.Handle; } }
        internal void Require() { InteractionTests.RequireFixture(Handle, Child); }
        internal InteractionTests.FixtureState Refresh()
        {
            State = InteractionTests.StateAfter(StatePath, State.Serial);
            State = InteractionTests.StateAfter(StatePath, State.Serial);
            return State;
        }
        internal void Foreground()
        {
            Require();
            try { State = InteractionTests.ForegroundFixture(StatePath, State, Child); }
            catch (InvalidOperationException error) { throw new Incomplete("Interactive fixture foreground unavailable: " + error.Message); }
        }
        internal void CloseFixture()
        {
            Require();
            if (!Native.PostMessage(Handle, 0x10, IntPtr.Zero, IntPtr.Zero)) throw Native.Error("Fixture close failed");
            Wait(delegate { return Child.HasExited; }, "fixture normal exit", 5000);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            bool exited = Child == null || Child.HasExited;
            try {
                if (!exited) {
                    InteractionTests.FixtureState state = State ?? InteractionTests.ReadState(StatePath);
                    IntPtr h = state == null ? Child.MainWindowHandle : state.Handle;
                    uint pid;
                    if (h != IntPtr.Zero && Native.IsWindow(h) && Native.GetWindowThreadProcessId(h, out pid) != 0
                        && pid == (uint)Child.Id) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
                    exited = Child.WaitForExit(5000);
                }
            }
            finally {
                if (Child != null) Child.Dispose();
                if (exited && Directory.Exists(DirectoryPath)) {
                    File.Delete(StatePath); File.Delete(StatePath + ".tmp"); Directory.Delete(DirectoryPath, false);
                }
            }
            if (!exited) throw new InvalidOperationException("Fixture did not exit normally; no process killed. Retained: " + DirectoryPath);
        }
    }
    static void Closing(string path, List<string> log)
    {
        using (ExternalFixture first = new ExternalFixture(path))
        using (ExternalFixture second = new ExternalFixture(path))
        using (Panel panel = new Panel())
        using (Timer dismissOwnFailureDialog = new Timer { Interval = 40 }) {
            IntPtr panelHandle = panel.Handle;
            Manager manager = Field<Manager>(panel, "manager");
            Target[] originals = { manager.Read(first.Handle), manager.Read(second.Handle) };
            ExternalFixture[] fixtures = { first, second };
            int dialogs = 0;
            dismissOwnFailureDialog.Tick += delegate {
                Native.EnumWindows(delegate(IntPtr h, IntPtr unused) {
                    uint pid;
                    if (Native.GetWindow(h, 4) != panelHandle || Native.GetWindowThreadProcessId(h, out pid) == 0
                        || pid != (uint)Process.GetCurrentProcess().Id) return true;
                    StringBuilder c = new StringBuilder(64); GetClassName(h, c, c.Capacity);
                    if (c.ToString() == "#32770") { dialogs++; Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
                    return true;
                }, IntPtr.Zero);
            };
            try {
                for (int i = 0; i < fixtures.Length; i++) {
                    ExternalFixture f = fixtures[i]; f.Require();
                    manager.Pin(f.Handle, 64, true);
                    Target t = manager.Find(f.Handle);
                    // Seed a real two-pixel move plus its ledger without bypassing
                    // production interaction protections on external HWNDs.
                    f.Require(); Native.MovePosition(f.Handle, t.BaseRect.X + 2, t.BaseRect.Y);
                    t.LastRect = Native.Bounds(f.Handle); t.Phase = 1;
                    f.Require(); ShowWindow(f.Handle, i == 0 ? 6 : 0);
                }
                Pump(30);
                Rectangle firstNormal = NormalBounds(first.Handle), secondBounds = Native.Bounds(second.Handle);
                IntPtr foreground = Native.GetForegroundWindow();
                dismissOwnFailureDialog.Start();
                panel.Close();
                dismissOwnFailureDialog.Stop();
                Check(dialogs == 0 && panel.IsDisposed && manager.Count == 0,
                    "actual Panel.Close releases ALL fixtures and closes without an OLED-only modal dialog", log);
                first.Require(); second.Require();
                Check(Native.IsIconic(first.Handle) && !Native.IsWindowVisible(second.Handle)
                    && NormalBounds(first.Handle) == firstNormal && Native.Bounds(second.Handle) == managerExpectedBase(originals[1], secondBounds)
                    && Native.GetForegroundWindow() == foreground,
                    "closing preserves minimized/hidden state and foreground", log);
                CheckStyle(first.Handle, originals[0], "close first", log);
                CheckStyle(second.Handle, originals[1], "close second", log);
            }
            finally { dismissOwnFailureDialog.Stop(); manager.RestoreAll(); }
        }
    }
    static Rectangle managerExpectedBase(Target original, Rectangle shifted)
    {
        // Read() does not initialize the OLED ledger; the seeded offset is +2 X.
        return new Rectangle(shifted.X - 2, shifted.Y, shifted.Width, shifted.Height);
    }
    static IntPtr Coordinates(Control control, Point screen)
    {
        Point p = control.PointToClient(screen);
        if (p.X < Int16.MinValue || p.X > Int16.MaxValue || p.Y < Int16.MinValue || p.Y > Int16.MaxValue)
            throw new Incomplete("Fixture exceeds native mouse-coordinate range.");
        return new IntPtr(unchecked((p.Y << 16) | (p.X & 0xffff)));
    }
    static void Post(Control control, uint message, IntPtr w, IntPtr l)
    {
        uint pid;
        if (control.IsDisposed || !control.IsHandleCreated || Native.GetWindowThreadProcessId(control.Handle, out pid) == 0
            || pid != (uint)Process.GetCurrentProcess().Id) throw new InvalidOperationException("Queued input recipient is not an owned test control.");
        if (!Native.PostMessage(control.Handle, message, w, l)) throw Native.Error("Queued fixture message failed");
    }
    sealed class Session : IDisposable
    {
        internal readonly Manager Manager = new Manager(IntPtr.Zero);
        internal readonly Form Host;
        internal readonly PickerButton Button;
        internal readonly List<string> Events = new List<string>(), Errors = new List<string>();
        internal InteractionPicker Picker;
        internal int Starts, Ends, Commits;
        internal bool Drag, Aborted;
        readonly ExternalFixture fixture;
        internal Session(ExternalFixture fixture, string instruction)
        {
            this.fixture = fixture;
            Host = new Form { Text = "Ustte scoped picker probe", TopMost = true, StartPosition = FormStartPosition.Manual };
            Button = new PickerButton(delegate(bool drag) {
                Starts++; Drag = drag;
                Events.Add(drag ? "button-drag" : "button-click");
                if (InteractionNative.GetCapture() == Button.Handle) { Errors.Add("Button retained capture at handoff."); return; }
                Picker = new InteractionPicker(Manager, delegate(PickIdentity identity) {
                    try {
                        fixture.Require();
                        if (identity.Handle != fixture.Handle || !identity.Matches())
                            throw new InvalidOperationException("Selection was not the isolated fixture; no pin attempted.");
                        Manager.Pin(identity.Handle, 73, false); Commits++;
                    }
                    catch (Exception error) { Errors.Add(error.Message); }
                }, delegate(string error) { Errors.Add(error); }, delegate { Ends++; }, delegate(string state) { Events.Add(state); });
                try { Picker.Start(drag); }
                catch (Exception error) { Picker.Dispose(); Errors.Add(error.Message); }
            });
            if (instruction == null) {
                Host.FormBorderStyle = FormBorderStyle.None;
                Point p = Native.Cursor();
                Host.Bounds = MiniBar.Constrain(new Rectangle(p.X - 100, p.Y - 28, 200, 56), Screen.FromPoint(p).Bounds, false);
                Button.Dock = DockStyle.Fill;
            }
            else {
                Host.FormBorderStyle = FormBorderStyle.FixedToolWindow;
                Host.ClientSize = new Size(420, 160);
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                Host.Location = new Point(Math.Max(work.Left, work.Right - Host.Width - 24), work.Top + 24);
                Label label = new Label { Text = instruction, Dock = DockStyle.Fill, Padding = new Padding(10), Font = SystemFonts.MessageBoxFont };
                Host.Controls.Add(label); Button.Dock = DockStyle.Bottom; Button.Height = 52;
            }
            Host.Controls.Add(Button);
            Host.FormClosing += delegate { Aborted = true; if (Picker != null && !Picker.IsDisposed) Picker.Cancel(); };
        }
        internal void ShowHost()
        {
            fixture.Foreground(); Host.Show(); Host.Activate();
            if (Native.GetForegroundWindow() != Host.Handle) Native.SetForegroundWindow(Host.Handle);
            Pump(30);
            if (Native.GetForegroundWindow() != Host.Handle) throw new Incomplete("Probe host could not obtain foreground; no hidden fallback.");
        }
        internal void StartQueued()
        {
            ShowHost();
            Point pointer = Native.Cursor();
            if (WindowFromPoint(pointer) != Button.Handle)
                throw new Incomplete("Keep the pointer still over the probe button during queued button startup.");
            IntPtr position = Coordinates(Button, pointer);
            Post(Button, 0x201, new IntPtr(1), position);
            Wait(delegate { return InteractionNative.GetCapture() == Button.Handle; }, "queued button down owns capture", 3000);
            if (WindowFromPoint(Native.Cursor()) != Button.Handle)
                throw new Incomplete("Pointer left the probe button before queued release.");
            Post(Button, 0x202, IntPtr.Zero, position);
            Wait(delegate { return Starts != 0 || Errors.Count != 0; }, "queued Button.OnClick and deferred picker startup", 3000);
            if (Errors.Count != 0) throw new InvalidOperationException(String.Join("; ", Errors.ToArray()));
            if (Starts != 1 || Picker == null || Picker.IsDisposed || !Lease())
                throw new InvalidOperationException("Queued button lifecycle did not establish one live picker session.");
        }
        internal bool Lease()
        {
            return Picker != null && !Picker.IsDisposed && Native.GetForegroundWindow() == Picker.Handle
                && InteractionNative.GetCapture() == Picker.Handle;
        }
        internal Point TargetPoint()
        {
            fixture.Require(); Rectangle b = Native.Bounds(fixture.Handle);
            Point[] points = { new Point(b.Left + 30, b.Top + 60), new Point(b.Right - 30, b.Top + 60),
                new Point(b.Left + 30, b.Bottom - 30), new Point(b.Right - 30, b.Bottom - 30) };
            foreach (Point point in points) if (!Host.Bounds.Contains(point)) return point;
            throw new Incomplete("Probe host covers the complete fixture.");
        }
        internal void Mouse(uint message, Point point, int buttons)
        { Post(Picker, message, new IntPtr(buttons), Coordinates(Picker, point)); }
        public void Dispose()
        {
            if (Picker != null) Picker.Dispose();
            string error = Manager.RestoreAll(); Host.Dispose();
            if (error != null) throw new InvalidOperationException("Probe restore failed: " + error);
        }
    }
    static void SameCounts(InteractionTests.FixtureState before, InteractionTests.FixtureState after, string name, List<string> log)
    {
        Check(before.Down == after.Down && before.Up == after.Up && before.Click == after.Click && before.Key == after.Key,
            name + " forwards no fixture mouse/keyboard messages", log);
    }
    static void Queued(string path, List<string> log)
    {
        using (ExternalFixture fixture = new ExternalFixture(path)) {
            string[] cases = { "click", "repick", "Escape", "right", "capture", "focus", "timeout", "blocker" };
            foreach (string name in cases) {
                using (Form blocker = new Form { Text = "Ustte own ineligible blocker", TopMost = true,
                    StartPosition = FormStartPosition.Manual, Bounds = Native.Bounds(fixture.Handle) })
                using (Session session = new Session(fixture, null)) {
                    if (name == "repick") { fixture.Require(); session.Manager.Pin(fixture.Handle, 73, true); }
                    session.StartQueued();
                    Point point = session.TargetPoint();
                    if (name == "blocker") {
                        // Prepare the blocker without stealing active-picker focus.
                        session.Picker.Cancel(); session.Picker.Dispose();
                        blocker.Show(); blocker.Activate();
                        session.Host.Show(); session.Host.Activate();
                        session.Starts = session.Ends = session.Commits = 0;
                        session.Events.Clear(); session.Errors.Clear();
                        // ForegroundFixture would reorder the external fixture above
                        // the blocker. Raise the blocker again before startup.
                        fixture.Foreground(); blocker.Activate();
                        if (Native.GetForegroundWindow() != blocker.Handle) Native.SetForegroundWindow(blocker.Handle);
                        session.Host.Activate();
                        if (Native.GetForegroundWindow() != session.Host.Handle) Native.SetForegroundWindow(session.Host.Handle);
                        IntPtr p = Coordinates(session.Button, Native.Cursor());
                        if (WindowFromPoint(Native.Cursor()) != session.Button.Handle) throw new Incomplete("Pointer moved off queued blocker-case button.");
                        Post(session.Button, 0x201, new IntPtr(1), p);
                        Wait(delegate { return InteractionNative.GetCapture() == session.Button.Handle; }, "blocker-case button capture", 3000);
                        Post(session.Button, 0x202, IntPtr.Zero, p);
                        Wait(delegate { return session.Starts == 1; }, "blocker-case picker startup", 3000);
                        if (!session.Lease()) throw new InvalidOperationException("Blocker-case picker lost input ownership.");
                    }
                    InteractionTests.FixtureState before = fixture.Refresh();
                    session.Mouse(0x200, point, 0);
                    Pump(120);
                    Check(session.Lease(), name + " survives queued startup and hover with foreground/capture intact", log);
                    if (name == "click" || name == "repick" || name == "blocker") {
                        session.Mouse(0x201, point, 1);
                        Wait(delegate { return session.Events.Contains("left-down"); }, name + " queued down", 3000);
                        Pump(80);
                        Check(session.Lease(), name + " retains capture across down dispatch", log);
                        session.Mouse(0x202, point, 0);
                    }
                    else if (name == "Escape") Post(session.Picker, 0x100, new IntPtr((int)Keys.Escape), IntPtr.Zero);
                    else if (name == "right") { session.Mouse(0x204, point, 2); session.Mouse(0x205, point, 0); }
                    else if (name == "capture") {
                        if (!session.Lease() || !ReleaseCapture()) throw new InvalidOperationException("Scoped capture-loss setup failed.");
                        // A queued release after loss must never commit before the deferred check.
                        session.Mouse(0x202, point, 0);
                    }
                    else if (name == "focus") fixture.Foreground();
                    else typeof(InteractionPicker).GetField("deadline", Private).SetValue(session.Picker, DateTime.UtcNow.AddSeconds(-1));
                    Wait(delegate { return session.Ends != 0; }, name + " completion", 3000);
                    bool success = name == "click" || name == "repick";
                    Check(session.Starts == 1 && session.Ends == 1 && session.Commits == (success ? 1 : 0)
                        && session.Picker.Cleaned && InteractionNative.GetCapture() == IntPtr.Zero,
                        name + " completes once and releases resources", log);
                    Check(session.Errors.Count == (name == "blocker" ? 1 : 0), name + " expected error classification", log);
                    if (success) {
                        Target controlled = session.Manager.Find(fixture.Handle);
                        Check(session.Manager.IsCurrent(controlled) && controlled.Percent == 73 && !controlled.Through,
                            name + " pins only the external fixture with the requested interaction state", log);
                    }
                    else Check(session.Manager.Count == 0, name + " does not pin", log);
                    SameCounts(before, fixture.Refresh(), name, log);
                    log.Add("TRACE queued " + name + ": " + String.Join(",", session.Events.ToArray()));
                }
            }
            using (Form blocker = new Form { Text = "Ustte destruction backing fixture", TopMost = true,
                StartPosition = FormStartPosition.Manual, Bounds = Native.Bounds(fixture.Handle) }) {
                blocker.Show();
                using (Session session = new Session(fixture, null)) {
                    session.StartQueued();
                    Point point = session.TargetPoint();
                    session.Mouse(0x201, point, 1);
                    Dictionary<IntPtr, PickIdentity> identities = Field<Dictionary<IntPtr, PickIdentity>>(session.Picker, "identities");
                    Wait(delegate { return identities.ContainsKey(fixture.Handle); }, "hover identity observation", 3000);
                    PickIdentity identity = identities[fixture.Handle];
                    fixture.CloseFixture();
                    Wait(delegate { return identity.Invalidated; }, "real destruction WinEvent", 3000);
                    Check(!identity.Matches(), "destroyed fixture identity is invalidated by the native lifetime hook", log);
                    if (!session.Picker.IsDisposed) {
                        session.Mouse(0x202, point, 0);
                        Wait(delegate { return session.Ends != 0; }, "destroyed-target completion", 3000);
                    }
                    Check(session.Commits == 0 && session.Manager.Count == 0 && session.Picker.Cleaned,
                        "destroyed hovered fixture never commits a stale identity", log);
                }
            }
        }
        log.Add("COVERAGE: posted messages traversed the WinForms queue and real PickerButton mouse/capture lifecycle; OS physical hit testing was NOT simulated or proved.");
    }
    static void Physical(string path, List<string> log)
    {
        string[] instructions = {
            "1/5: Click Pencere sec, then click the external interaction fixture. Do not click any real application.",
            "2/5: Hold the left button on Pencere sec, drag onto the external fixture, then release.",
            "3/5: Click Pencere sec, then press Escape.",
            "4/5: Click Pencere sec, then right-click over the external fixture.",
            "5/5: Click Pencere sec, then use Alt+Tab to switch to the external interaction fixture. Selection must cancel."
        };
        using (ExternalFixture fixture = new ExternalFixture(path)) {
            for (int index = 0; index < instructions.Length; index++) {
                using (Session session = new Session(fixture, instructions[index])) {
                    InteractionTests.FixtureState before = fixture.Refresh();
                    session.ShowHost();
                    Stopwatch clock = Stopwatch.StartNew();
                    while (session.Ends == 0 && session.Errors.Count == 0 && !session.Aborted && clock.ElapsedMilliseconds < 60000) Pump(10);
                    if (session.Aborted || session.Starts == 0) throw new Incomplete("Physical step was not completed by the operator: " + (index + 1));
                    Check(session.Starts == 1 && session.Ends == 1 && session.Errors.Count == 0
                        && session.Picker != null && session.Picker.Cleaned,
                        "physical step " + (index + 1) + " completes one real button session", log);
                    bool selected = index < 2;
                    Check(session.Commits == (selected ? 1 : 0) && session.Drag == (index == 1),
                        "physical step " + (index + 1) + " expected click/drag/cancel result", log);
                    if (index == 0) Check(session.Events.Contains("left-down") && session.Events.Contains("left-up"), "physical click traverses picker native mouse dispatch", log);
                    if (index == 1) Check(session.Events.Contains("start-drag") && session.Events.Contains("left-up"), "physical drag transfers capture and completes on release", log);
                    if (index == 2) Check(session.Events.Contains("escape"), "physical Escape was observed", log);
                    if (index == 3) Check(session.Events.Contains("right-up"), "physical right-button release was observed", log);
                    if (index == 4) Check(!String.IsNullOrEmpty(session.Picker.CancellationReason), "physical foreground loss produces cancellation reason", log);
                    if (index < 4) SameCounts(before, fixture.Refresh(), "physical step " + (index + 1), log);
                    log.Add("TRACE physical " + (index + 1) + ": " + String.Join(",", session.Events.ToArray()));
                }
            }
        }
        log.Add("COVERAGE: operator-driven PickerButton/InteractionPicker fixture host. Main-panel, tray, passive-reference and visual acceptance remain separate local checks.");
    }
    internal static int Run(string logPath, string mode)
    {
        List<string> log = new List<string>(); int result = 0;
        log.Add("MODE: " + mode + "; isolated sacrificial fixtures only");
        try {
            logPath = Path.GetFullPath(logPath);
            Directory.CreateDirectory(Path.GetDirectoryName(logPath));
            if (mode == "release") { ReleaseCases(log); Closing(logPath, log); }
            else if (mode == "queued") Queued(logPath, log);
            else if (mode == "physical") Physical(logPath, log);
            else throw new ArgumentException("Mode must be release, queued or physical.");
        }
        catch (Incomplete error) { result = 2; log.Add("INCOMPLETE: " + error.Message); }
        catch (Exception error) { result = 1; log.Add("FAIL: " + error); }
        log.Add(result == 0 ? "PASS: requested mode only" : result == 2 ? "INCOMPLETE" : "FAIL");
        try { File.WriteAllLines(logPath, log.ToArray(), new UTF8Encoding(false)); }
        catch { result = 1; }
        return result;
    }
}
