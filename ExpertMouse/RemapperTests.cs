using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml.Linq;

namespace ExpertMouse;

internal static class RemapperTests
{
    private sealed class FakeOutput : IInputOutput
    {
        internal List<string> Events { get; } = [];
        internal HashSet<ushort> PhysicalKeys { get; } = [];
        internal string? FailOn { get; set; }
        public bool IsKeyDown(ushort key) => PhysicalKeys.Contains(key);
        private void Emit(string value)
        {
            if (value == FailOn)
                throw new Win32Exception(5, "Simulated rejected output.");
            Events.Add(value);
        }
        public void Key(ushort key, bool down) => Emit($"K{key}:{down}");
        public void Mouse(OutputButton button, bool down) => Emit($"M{button}:{down}");
        public void Launch(string path) => Emit("Launch:" + path);
    }
    private static AppSettings With(params Binding[] changed)
    {
        var settings = Mappings.Defaults();
        foreach (var binding in changed)
            settings.Bindings[settings.Bindings.FindIndex(b => b.Control == binding.Control)] = binding;
        return settings;
    }
    internal static int Run()
    {
        var count = 0;
        void Check(bool condition, string label)
        {
            count++;
            if (!condition) throw new InvalidOperationException("FAIL: " + label);
        }
        void Invalid(Action action, string label)
        {
            var rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected, label);
        }
        Check(Marshal.SizeOf<InputNative.Input>() == 40, "x64 SendInput union layout");
        using (var grid = new DataGridView { AllowUserToAddRows = false })
        {
            grid.Columns.Add("control", "Control");
            grid.Columns.Add("action", "Action");
            grid.Columns.Add("value", "Value");
            var index = grid.Rows.Add("button", "PassThrough", "");
            var row = grid.Rows[index];
            MappingForm.SetValueCell(row, MappingAction.PassThrough, "");
            Check(row.Cells[2].ReadOnly, "attached pass-through grid cell is read-only");
            MappingForm.SetValueCell(row, MappingAction.Shortcut, "F13");
            Check(!row.Cells[2].ReadOnly && (string?)row.Cells[2].Value == "F13", "shortcut grid cell is editable");
            MappingForm.SetValueCell(row, MappingAction.MouseButton, "Right");
            Check(row.Cells[2] is DataGridViewComboBoxCell && !row.Cells[2].ReadOnly, "mouse action creates an attached editable dropdown");
        }
        Check(Marshal.SizeOf<InputNative.MouseHookData>() == 32, "x64 mouse hook structure layout");
        Check(InputNative.KeyEvent(0x25, false).Keyboard.Flags == 3, "extended arrow key release flags");
        Check(InputNative.MouseEvent(OutputButton.Forward, true).Mouse.Data == 2, "XBUTTON2 injected data");
        var trackball = new MouseDevice(1, @"HID\VID_047D&PID_1002", 11);
        var unnamed = new MouseDevice(2, null, 2);
        var full = PointerPolicy.Evaluate([trackball], false);
        var blocked = PointerPolicy.Evaluate([trackball, new(2, "another mouse", 2)], false);
        var limited = PointerPolicy.Evaluate([trackball, unnamed], false);
        Check(full.Mode == PointerMode.Full, "sole trackball allowed");
        Check(blocked.Mode == PointerMode.Blocked, "named second pointer blocks primary remapping");
        Check(!DeviceSurvey.IsSoleExpertMouse([]), "no pointer blocks primary remapping");
        CheckTaskbar(Check, full, limited, blocked);
        CheckUpperLaunch(Check, full, limited, blocked);
        Check(ShortcutKeys.Parse("Ctrl+Shift+Esc").SequenceEqual(new ushort[] { 17, 16, 27 }), "shortcut modifier parsing");
        Check(ShortcutKeys.Parse("Win+E").SequenceEqual(new ushort[] { 91, 69 }), "Windows key shortcut");
        Check(ShortcutKeys.Parse("F13").SequenceEqual(new ushort[] { 124 }), "extra function key shortcut");
        Invalid(() => ShortcutKeys.Parse("Ctrl+Ctrl+C"), "duplicate modifier rejected");
        Invalid(() => ShortcutKeys.Parse("Ctrl+"), "empty shortcut component rejected");
        Invalid(() => ShortcutKeys.Parse("A+B"), "multiple non-modifier keys rejected");
        Invalid(() => ShortcutKeys.Parse("Ctrl+Alt+Delete"), "unsupported secure attention sequence rejected");
        Invalid(() => Mappings.Validate(new(1, [])), "missing mappings rejected");
        Invalid(() => Mappings.Validate(With(new Binding(ControlId.Direct1, MappingAction.Shortcut, "Ctrl+"))), "invalid configured shortcut rejected");
        Invalid(() => Mappings.Validate(With(new Binding(ControlId.Direct1, MappingAction.LaunchApplication, "relative.exe"))), "relative app path rejected");
        Invalid(() => ExpertReport.Parse("0000"), "wrong hardware report length rejected");
        Invalid(() => ExpertReport.Parse("GG00000000"), "invalid hardware report hex rejected explicitly");
        Invalid(() => ExpertReport.Parse("2000000000"), "unknown main button bits rejected");
        Check(ExpertReport.Parse("1F0000FF3F") == new ExpertReport(2047, -1), "all eleven button bits and negative wheel decode");
        var tracker = new ButtonTracker();
        Check(tracker.Accept(new(32, 0)).Count == 0 && !tracker.Synced, "already-held launch button ignored until release baseline");
        tracker.Accept(new(0, 0));
        Check(tracker.Synced, "released baseline synchronizes");
        Check(tracker.Accept(new(32, 0)).SequenceEqual(new[] { (ControlId.Direct1, true) }), "launch press edge");
        Check(tracker.Accept(new(32, 0)).Count == 0, "duplicate report does not repeat shortcut");
        Check(tracker.Accept(new(0, 0)).SequenceEqual(new[] { (ControlId.Direct1, false) }), "launch release edge");

        var output = new FakeOutput();
        var engine = new MappingEngine(With(new Binding(ControlId.LowerLeft, MappingAction.MouseButton, "Right")), output);
        var policy = new MousePolicy(engine);
        Check(policy.Process(0x201, 0, true, full), "remapped down suppresses original click");
        Check(policy.Process(0x202, 0, true, full), "remapped up suppresses original release");
        Check(output.Events.SequenceEqual(["MRight:True", "MRight:False"]), "mapped mouse drag down/up output");
        output.Events.Clear();
        var queued = new Queue<Action>();
        var deferredPolicy = new MousePolicy(engine, action => queued.Enqueue(action));
        Check(deferredPolicy.Process(0x201, 0, true, full) && output.Events.Count == 0,
            "hook suppresses original before any SendInput side effects");
        Check(deferredPolicy.Process(0x202, 0, true, full) && queued.Count == 2,
            "deferred suppression preserves a quick down/up pair");
        while (queued.TryDequeue(out var action)) action();
        Check(output.Events.SequenceEqual(["MRight:True", "MRight:False"]), "deferred mapped outputs execute in order");
        output.Events.Clear();
        policy.Process(0x201, 0, true, full);
        engine.ReleaseAll();
        Check(policy.Process(0x202, 0, false, full), "paused release remains suppressed");
        Check(output.Events.SequenceEqual(["MRight:True", "MRight:False"]), "pause releases held output once");
        output.Events.Clear();
        policy.Process(0x201, 0, true, full);
        Check(!policy.Process(0x204, 0, true, blocked), "new other pointer event passes through");
        Check(output.Events.SequenceEqual(["MRight:True", "MRight:False"]), "other pointer cancels primary held output");
        Check(!policy.Process(0x202, 0, true, blocked), "other pointer release not consumed");
        output.Events.Clear();
        engine.Down(ControlId.LowerLeft);
        output.FailOn = "MRight:False";
        var releaseFailed = false;
        try { engine.ReleaseAll(); } catch (AggregateException) { releaseFailed = true; }
        Check(releaseFailed, "rejected output release is surfaced");
        output.FailOn = null;
        engine.ReleaseAll();
        Check(output.Events.SequenceEqual(["MRight:True", "MRight:False"]), "failed output release is retained and retried");
        engine.Apply(Mappings.Defaults());
        policy = new(engine);
        Check(!policy.Process(0x201, 0, true, full), "pass-through down unchanged");
        engine.Apply(With(new Binding(ControlId.LowerLeft, MappingAction.Disabled)));
        Check(!policy.Process(0x202, 0, true, full), "save during passed-through hold preserves native up");

        output = new();
        engine = new(With(new(ControlId.Direct1, MappingAction.MouseButton, "Left"),
            new(ControlId.Direct2, MappingAction.MouseButton, "Left")), output);
        engine.Down(ControlId.Direct1);
        engine.Down(ControlId.Direct2);
        engine.Up(ControlId.Direct1);
        Check(output.Events.SequenceEqual(["MLeft:True"]), "overlapping mappings do not prematurely release same output");
        engine.Up(ControlId.Direct2);
        Check(output.Events.SequenceEqual(["MLeft:True", "MLeft:False"]), "last mapped owner releases shared output");
        output.Events.Clear();
        engine.Down(ControlId.Direct1);
        engine.ReleaseBlocked(blocked);
        Check(output.Events.SequenceEqual(["MLeft:True"]), "another pointer does not release a DirectLaunch drag");
        engine.Apply(Mappings.Defaults());
        Check(output.Events.SequenceEqual(["MLeft:True", "MLeft:False"]), "configuration change releases old bindings");

        output = new();
        engine = new(With(new Binding(ControlId.Direct1, MappingAction.Shortcut, "Ctrl+C")), output);
        engine.Down(ControlId.Direct1);
        Check(output.Events.SequenceEqual(["K17:True", "K67:True", "K67:False", "K17:False"]), "shortcut releases keys in reverse order");
        output.Events.Clear();
        output.PhysicalKeys.Add(17);
        engine.Down(ControlId.Direct1);
        Check(output.Events.SequenceEqual(["K67:True", "K67:False"]), "physical modifier is not released");
        output.PhysicalKeys.Clear();
        output.Events.Clear();
        output.FailOn = "K67:True";
        var failed = false;
        try { engine.Down(ControlId.Direct1); } catch (AggregateException) { failed = true; }
        Check(failed && output.Events.SequenceEqual(["K17:True", "K17:False"]), "partially failed shortcut releases accepted modifiers");
        output.FailOn = null;
        output.Events.Clear();
        engine.Apply(With(new Binding(ControlId.WheelUp, MappingAction.MouseButton, "Middle")));
        policy = new(engine);
        Check(!policy.Process(0x20A, 120u << 16, true, limited) && output.Events.Count == 0,
            "wheel passes through with unnamed two-button pointer");
        Check(policy.Process(0x20A, 120u << 16, true, full), "mapped wheel consumes original scroll");
        Check(output.Events.SequenceEqual(["MMiddle:True", "MMiddle:False"]), "wheel mouse action taps rather than holds");
        Check(MouseRemapper.IsSynthetic(new() { Flags = 1 }), "injected mouse output does not recurse");
        Check(MouseRemapper.IsSynthetic(new() { Extra = 0xFF515780 }), "touch-emulated click passes through");
        Check(!MouseRemapper.IsSynthetic(new()), "physical mouse remains eligible");

        var xml = StartupTask.CreateXml(@"C:\Apps & Tools\ExpertMouse.exe", "S-1-5-21-123");
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var task = XDocument.Parse(xml);
        Check(task.Descendants(ns + "Command").Single().Value == @"C:\Apps & Tools\ExpertMouse.exe", "startup executable path XML escaped");
        Check(task.Descendants(ns + "LogonType").Single().Value == "InteractiveToken" &&
            task.Descendants(ns + "RunLevel").Single().Value == "HighestAvailable", "startup runs as current user, not SYSTEM");
        Check(task.Descendants(ns + "Arguments").Single().Value == "--tray", "startup opens in tray");
        var owned = new XElement(task.Root!);
        owned.Element(ns + "RegistrationInfo")!.Add(new XElement(ns + "URI", "\\" + StartupTask.NamePrefix + "S-1-5-21-123"));
        var unrelated = new XElement(owned);
        unrelated.Element(ns + "RegistrationInfo")!.Element(ns + "URI")!.Value = "\\AnotherApplication";
        var oldInstallation = new XElement(owned);
        oldInstallation.Element(ns + "Actions")!.Element(ns + "Exec")!.Element(ns + "Command")!.Value = @"C:\Old\ExpertMouse.exe";
        var tasks = new XDocument(new XElement("Tasks", owned, unrelated, oldInstallation));
        Check(StartupTask.TasksForExecutable(tasks, @"C:\Apps & Tools\ExpertMouse.exe").Length == 1,
            "uninstall cleanup only selects matching app task and executable");
        Check(StartupTask.TasksForExecutable(tasks, @"C:\Elsewhere\ExpertMouse.exe").Length == 0,
            "uninstall leaves other installations untouched");
        Check(StartupTask.ParseTasks("<Tasks><?xml version=\"1.0\"?>" + xml + "</Tasks>")
            .Descendants(ns + "Task").Count() == 1, "parse schtasks per-task XML declarations");
        var temporary = Path.Combine(Path.GetTempPath(), "ExpertMouse-settings-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var config = With(new(ControlId.Direct6, MappingAction.Shortcut, "Ctrl+Alt+F6"),
                new(ControlId.UpperLeft, MappingAction.MouseButton, "Right"),
                new(ControlId.UpperRight, MappingAction.MouseButton, "Right"));
            using var form = new MappingForm(false, showTray: false);
            form.Populate(config);
            var displayed = form.ReadMappings();
            Check(!MappingForm.SameMappings(Mappings.Defaults(), displayed),
                "test detects a displayed edit before using the saved mappings");
            SettingsStore.Save(displayed, temporary);
            var saved = SettingsStore.Load(temporary);
            Check(saved.Bindings.SequenceEqual(config.Bindings), "settings persist and round trip");
            saved.Bindings.Reverse();
            Check(MappingForm.SameMappings(saved, displayed), "unchanged assignments match by control regardless of order");

            Check(PointerPolicy.Evaluate([trackball], true).Mode == PointerMode.Blocked, "remote session blocks main buttons");
            Check(PointerPolicy.Evaluate([trackball, unnamed], true).Mode == PointerMode.Blocked, "no remote exception");
            Check(limited.Mode == PointerMode.UpperButtonsOnly &&
                limited == PointerPolicy.Evaluate([unnamed, trackball], false), "exact local pair in either order");
            foreach (uint? buttons in new uint?[] { null, 0, 1, 3, 4, 5, 11 })
                Check(PointerPolicy.Evaluate([trackball, unnamed with { ButtonCount = buttons }], false).Mode ==
                    PointerMode.Blocked, "reject unknown or different unnamed pointer button count");
            Check(PointerPolicy.Evaluate([trackball with { ButtonCount = null }, unnamed], false).Mode ==
                PointerMode.Blocked, "unknown trackball button count cannot grant the exception");
            Check(PointerPolicy.Evaluate([trackball, unnamed, new(3, null, 2)], false).Mode ==
                PointerMode.Blocked, "third device blocks the exception");
            Check(PointerPolicy.Evaluate([trackball, unnamed with { Handle = 0 }], false).Mode ==
                PointerMode.Blocked && PointerPolicy.Evaluate([trackball, unnamed with { Handle = 1 }], false).Mode ==
                PointerMode.Blocked, "missing or duplicate pointer handles cannot qualify");
            Check(PointerPolicy.Evaluate([trackball with { Path = "other" }, unnamed], false).Mode ==
                PointerMode.Blocked, "unrecognized 11-button device cannot grant the exception");
            Check(!limited.Allows(new(ControlId.UpperLeft, MappingAction.Shortcut, "F13")) &&
                !limited.Allows(new(ControlId.UpperLeft, MappingAction.MouseButton, "Left")) &&
                !limited.Allows(new(ControlId.UpperRight, MappingAction.Disabled)),
                "other upper-button assignments still pass through with a second pointer");

            var clicks = new FakeOutput();
            var upperPolicy = new MousePolicy(new MappingEngine(saved, clicks), queued.Enqueue);
            const uint back = 1u << 16, forward = 2u << 16;
            Check(MousePolicy.Decode(0x020B, back) == (ControlId.UpperLeft, true) &&
                MousePolicy.Decode(0x020C, back) == (ControlId.UpperLeft, false), "XButton1 identifies upper left");
            Check(!upperPolicy.Process(0x020B, back, false, limited) &&
                !upperPolicy.Process(0x020C, back, true, limited), "press during editing passes through until release");
            Check(!upperPolicy.Process(0x020B, back, true, blocked) &&
                !upperPolicy.Process(0x020C, back, true, blocked), "additional pointer leaves Back unchanged");
            while (queued.TryDequeue(out var cleanup)) cleanup();
            Check(clicks.Events.Count == 0, "no mapped clicks while blocked");
            Check(upperPolicy.Process(0x020B, back, true, full) && upperPolicy.Process(0x020C, back, true, full)
                && queued.Count == 2 && clicks.Events.Count == 0, "upper left suppresses both Back events before dispatch");
            while (queued.TryDequeue(out var click)) click();
            Check(clicks.Events.SequenceEqual(["MRight:True", "MRight:False"]), "upper left delivers one right click");
            Check(InputNative.MouseEvent(OutputButton.Right, true).Mouse.Flags == 0x0008 &&
                InputNative.MouseEvent(OutputButton.Right, false).Mouse.Flags == 0x0010, "native right press and release flags");
            clicks.Events.Clear();
            Check(upperPolicy.Process(0x020B, back, true, limited) && upperPolicy.Process(0x020B, forward, true, limited) &&
                upperPolicy.Process(0x020C, back, true, limited), "both upper buttons suppress their original actions");
            while (queued.TryDequeue(out var hold)) hold();
            Check(clicks.Events.SequenceEqual(["MRight:True"]), "upper right keeps the shared right drag held");
            Check(upperPolicy.Process(0x020C, forward, true, limited), "upper right release is suppressed");
            while (queued.TryDequeue(out var release)) release();
            Check(clicks.Events.SequenceEqual(["MRight:True", "MRight:False"]), "last upper button releases Right once");

            clicks.Events.Clear();
            var dragEngine = new MappingEngine(With(
                new(ControlId.UpperLeft, MappingAction.MouseButton, "Right"),
                new(ControlId.LowerLeft, MappingAction.MouseButton, "Middle"),
                new(ControlId.LowerRight, MappingAction.MouseButton, "Right"),
                new(ControlId.WheelClick, MappingAction.MouseButton, "Right"),
                new(ControlId.Direct1, MappingAction.MouseButton, "Left")), clicks);
            var drag = new MousePolicy(dragEngine);
            Check(drag.Process(0x020B, back, true, limited), "two-button exception suppresses Back down");
            dragEngine.ReleaseBlocked(limited);
            Check(!drag.Process(0x0201, 0, true, limited) && !drag.Process(0x0202, 0, true, limited) &&
                !drag.Process(0x0204, 0, true, limited) && !drag.Process(0x0205, 0, true, limited) &&
                !drag.Process(0x0207, 0, true, limited) && !drag.Process(0x0208, 0, true, limited) &&
                clicks.Events.SequenceEqual(["MRight:True"]), "health check and ordinary clicks preserve upper drag");
            Check(drag.Process(0x020C, back, true, limited) &&
                clicks.Events.SequenceEqual(["MRight:True", "MRight:False"]), "two-button exception completes one right-click");
            clicks.Events.Clear();
            dragEngine.Down(ControlId.Direct1);
            drag.Process(0x0201, 0, true, full);
            drag.Process(0x020B, back, true, full);
            drag.Process(0x0202, 0, true, limited);
            Check(clicks.Events.SequenceEqual(["MLeft:True", "MMiddle:True", "MRight:True", "MMiddle:False"]),
                "adding a two-button pointer releases only the disallowed lower mapping");
            drag.Process(0x0204, 0, true, blocked);
            dragEngine.ReleaseBlocked(blocked);
            Check(clicks.Events.Count == 5 && clicks.Events[^1] == "MRight:False",
                "losing the exception releases Right once and leaves DirectLaunch held");
            dragEngine.ReleaseAll();
            Check(clicks.Events.Count == 6 && clicks.Events[^1] == "MLeft:False", "pause releases remaining outputs");

            File.WriteAllText(temporary, "{\"Version\":99,\"Bindings\":[]}");
            Invalid(() => SettingsStore.Load(temporary), "invalid saved settings are not silently defaulted");
            File.WriteAllText(temporary, "{\"Version\":1}");
            var missingRejected = false;
            try { SettingsStore.Load(temporary); } catch (JsonException) { missingRejected = true; }
            Check(missingRejected, "missing required settings properties rejected");
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return count;
    }

    private static void CheckUpperLaunch(Action<bool, string> check, PointerPolicy full,
        PointerPolicy limited, PointerPolicy blocked)
    {
        var path = Environment.ProcessPath!;
        var output = new FakeOutput();
        var queued = new Queue<Action>();
        var settings = With(new(ControlId.UpperLeft, MappingAction.LaunchApplication, path),
            new(ControlId.UpperRight, MappingAction.LaunchApplication, path),
            new(ControlId.LowerLeft, MappingAction.LaunchApplication, path),
            new(ControlId.WheelUp, MappingAction.LaunchApplication, path));
        var policy = new MousePolicy(new MappingEngine(settings, output), queued.Enqueue);
        const uint back = 1u << 16, forward = 2u << 16;
        foreach (var button in new[] { back, forward })
        {
            foreach (var pointers in new[] { limited, full })
            {
                check(policy.Process(0x020B, button, true, pointers) &&
                    policy.Process(0x020B, button, true, pointers) &&
                    policy.Process(0x020C, button, true, pointers) && output.Events.Count == 0,
                    "upper launch suppresses the original down, repeat and up before dispatch");
                while (queued.TryDequeue(out var action)) action();
                check(output.Events.SequenceEqual(["Launch:" + path]), "one application launch per upper press");
                output.Events.Clear();
                foreach (var area in new[] { MouseArea.Protected, MouseArea.Taskbar })
                    check(!policy.Process(0x020B, button, true, pointers, area) &&
                        !policy.Process(0x020C, button, true, pointers), "restricted areas keep native presses");
            }
            check(!policy.Process(0x020B, button, false, limited) && !policy.Process(0x020C, button, true, limited) &&
                !policy.Process(0x020B, button, true, blocked) && !policy.Process(0x020C, button, true, blocked),
                "editing and blocked devices prevent upper launches");
        }
        check(!policy.Process(0x0201, 0, true, limited) && !policy.Process(0x0202, 0, true, limited) &&
            !policy.Process(0x020A, 120u << 16, true, limited), "lower buttons and wheel cannot launch in limited mode");
        while (queued.TryDequeue(out var pending)) pending();
        check(output.Events.Count == 0, "restricted presses queue no application launches");
    }

    private static void CheckTaskbar(Action<bool, string> check, PointerPolicy full,
        PointerPolicy limited, PointerPolicy blocked)
    {
        var taskbar = InputNative.ClassifyWindow(false, "Shell_TrayWnd");
        var secondary = InputNative.ClassifyWindow(false, "Shell_SecondaryTrayWnd");
        var popup = InputNative.ClassifyWindow(false, "TopLevelWindowForOverflowXamlIsland");
        check(taskbar == MouseArea.Taskbar && secondary == taskbar, "both taskbars use the restricted mapping rule");
        check(popup == MouseArea.Protected && InputNative.ClassifyWindow(false, "NotifyIconOverflowWindow") == popup &&
            InputNative.ClassifyWindow(true, "Shell_TrayWnd") == popup, "tray overflow and remapper windows stay protected");
        check(InputNative.ClassifyWindow(false, "CabinetWClass") == MouseArea.Normal, "Explorer keeps normal mappings");

        var output = new FakeOutput();
        var settings = With(new(ControlId.UpperLeft, MappingAction.MouseButton, "Right"),
            new(ControlId.UpperRight, MappingAction.MouseButton, "Right"),
            new(ControlId.LowerLeft, MappingAction.Disabled),
            new(ControlId.LowerRight, MappingAction.MouseButton, "Left"),
            new(ControlId.WheelClick, MappingAction.MouseButton, "Right"),
            new(ControlId.WheelUp, MappingAction.Shortcut, "F13"));
        var policy = new MousePolicy(new MappingEngine(settings, output));
        const uint back = 1u << 16, forward = 2u << 16;
        foreach (var pointers in new[] { full, limited })
        {
            output.Events.Clear();
            check(policy.Process(0x020B, back, true, pointers, taskbar) &&
                policy.Process(0x020C, back, true, pointers, popup) &&
                output.Events.SequenceEqual(["MRight:True", "MRight:False"]),
                "upper left on taskbar sends one right-click even when released over a popup");
            output.Events.Clear();
            check(policy.Process(0x020B, forward, true, pointers, secondary) &&
                policy.Process(0x020C, forward, true, pointers, secondary) &&
                output.Events.SequenceEqual(["MRight:True", "MRight:False"]), "secondary taskbar supports upper right");
        }
        output.Events.Clear();
        check(!policy.Process(0x020B, back, true, full, popup) && !policy.Process(0x020C, back, true, full, taskbar),
            "a native press in the tray overflow keeps its native release");
        foreach (var message in new[] { 0x0201, 0x0202, 0x0204, 0x0205, 0x0207, 0x0208 })
            check(!policy.Process(message, 0, true, full, taskbar), "native lower and middle buttons remain available");
        check(!policy.Process(0x020A, 120u << 16, true, full, taskbar), "taskbar scroll remains native");
        check(!full.Allows(new(ControlId.UpperLeft, MappingAction.Shortcut, "F13"), taskbar) &&
            !full.Allows(new(ControlId.UpperLeft, MappingAction.MouseButton, "Left"), taskbar) &&
            !full.Allows(new(ControlId.UpperLeft, MappingAction.Disabled), taskbar),
            "other upper assignments cannot override taskbar behavior");
        check(!policy.Process(0x020B, back, false, limited, taskbar) &&
            !policy.Process(0x020C, back, true, limited, taskbar) &&
            !policy.Process(0x020B, back, true, blocked, taskbar) &&
            !policy.Process(0x020C, back, true, blocked, taskbar) && output.Events.Count == 0,
            "taskbar exception respects pause, device restrictions and native releases");
    }

    internal static void VerifyCapture(string path)
    {
        var capture = JsonSerializer.Deserialize<UsbCaptureResult>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("No USB capture result.");
        if (capture.Errors.Count != 0 || capture.Target is null)
            throw new InvalidOperationException("Capture contains errors or no verified USB target.");
        var covered = new HashSet<ControlId>();
        foreach (var test in capture.Tests.Where(t => t.Completed && t.Reports.Count != 0))
        {
            var index = Array.IndexOf(CaptureForm.TestLabels, test.Label);
            if (index < 0)
                throw new InvalidOperationException("Unrecognized capture label: " + test.Label);
            var control = Mappings.Controls[index];
            var parsed = test.Reports.Select(r => ExpertReport.Parse(r.Hex)).ToArray();
            if (test.Reports.Any(r => r.Address != capture.Target.Address || r.Bus != capture.Target.Bus || r.Endpoint != 0x81))
                throw new InvalidOperationException("Unexpected USB source in labeled reports.");
            if (control.Mask != 0)
            {
                if (parsed.Length != 2 || parsed[0].Buttons != control.Mask || parsed[1].Buttons != 0)
                    throw new InvalidOperationException("Captured press/release does not match " + control.Label);
            }
            else if (parsed.Any(r => r.Wheel != (control.Id == ControlId.WheelUp ? 1 : -1)))
                throw new InvalidOperationException("Captured wheel direction does not match " + control.Label);
            covered.Add(control.Id);
        }
        if (covered.Count != 13)
            throw new InvalidOperationException($"Only {covered.Count}/13 captured controls verified.");
        Console.WriteLine("PASS: Remapper protocol matches all 13 controls in the user's saved hardware capture.");
    }
}
