using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ExpertMouse;

internal sealed class InputTestForm : Form
{
    private readonly ListBox events = new() { Dock = DockStyle.Fill };
    private readonly InputNative.HookProc observeClick;
    private nint observer;
    private readonly List<string> recorded = [];
    private readonly Dictionary<nint, string?> pointerPaths = [];
    private readonly HashSet<nint> reportingPointers = [];
    private readonly Label rawStatus = new()
    {
        AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(10), MaximumSize = new Size(760, 0)
    };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private long rawPackets;
    private long rawButtonPackets;
    private string pointerCheck = "";
    private bool registered;
    private bool diagnosticFailed;

    internal InputTestForm()
    {
        observeClick = ObserveClick;
        Text = AppBranding.AppName + " - input test";
        Width = 800;
        Height = 660;
        KeyPreview = true;
        var instructions = new Label
        {
            AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(10),
            Text = "Only this focused window displays received input. Nothing is typed into other apps by this test window.\r\n" +
                "Press a mapped button. Shortcuts show key events; mapped mouse buttons show DOWN and UP.\r\n" +
                "For a drag, hold a mapped button, move the ball, then release.\r\n" +
                "Click this list, then press upper-left three times over the list. Save test events when finished.\r\n" +
                "RAW shows the source. Hook shows Back and Right events. Mouse shows delivered clicks."
        };
        var save = new Button { Text = "Save test events and close", Dock = DockStyle.Bottom, Height = 38 };
        var lastMove = DateTime.UtcNow;
        events.MouseDown += (_, e) => Record($"Mouse DOWN {e.Button}");
        events.MouseUp += (_, e) => Record($"Mouse UP {e.Button}");
        events.MouseWheel += (_, e) => Record($"Wheel {e.Delta}");
        events.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.None && DateTime.UtcNow - lastMove > TimeSpan.FromMilliseconds(100))
            {
                lastMove = DateTime.UtcNow;
                Record($"Mouse MOVE held={e.Button}");
            }
        };
        KeyDown += (_, e) => { Record($"Key DOWN {e.KeyCode} modifiers={e.Modifiers}"); e.SuppressKeyPress = true; };
        KeyUp += (_, e) => Record($"Key UP {e.KeyCode} modifiers={e.Modifiers}");
        Controls.Add(events);
        Controls.Add(save);
        Controls.Add(rawStatus);
        Controls.Add(instructions);
        save.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(SettingsStore.DirectoryPath);
                var path = Path.Combine(SettingsStore.DirectoryPath, "input-test-events.json");
                File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(recorded, Mappings.Json));
                Close();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, ex.Message, "Test events not saved", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        timer.Tick += (_, _) => UpdateRawStatus();
        Activated += (_, _) => StartObserver();
        Deactivate += (_, _) => StopObserver();
        Shown += (_, _) =>
        {
            StartPointerDiagnostic();
            events.Focus();
        };
        Disposed += (_, _) => timer.Dispose();
        AppTheme.Apply(this, save);
    }

    private void StartObserver()
    {
        if (observer != 0)
            return;
        observer = InputNative.SetWindowsHookExW(14, observeClick, 0, 0);
        if (observer == 0)
            Record($"Click check unavailable (Windows error {Marshal.GetLastWin32Error()}).");
    }

    private void StopObserver()
    {
        if (observer == 0)
            return;
        if (InputNative.UnhookWindowsHookEx(observer) || Marshal.GetLastWin32Error() == 1404)
            observer = 0;
        else
            Record($"Could not stop click check (Windows error {Marshal.GetLastWin32Error()}).");
    }

    // The test process observes the result from the rest of the hook chain. It must
    // never consume input or record clicks outside the focused event list.
    private nint ObserveClick(int code, nint message, nint pointer)
    {
        var id = (int)message;
        if (code < 0 || id is not (0x020B or 0x020C or 0x0204 or 0x0205) || !events.Focused)
            return InputNative.CallNextHookEx(observer, code, message, pointer);
        var data = Marshal.PtrToStructure<InputNative.MouseHookData>(pointer);
        var overList = InputNative.WindowFromPoint(new Point(data.X, data.Y)) == events.Handle;
        var result = InputNative.CallNextHookEx(observer, code, message, pointer);
        if (overList && IsHandleCreated && !Disposing)
        {
            var button = id is 0x0204 or 0x0205 ? "Right" : $"XButton{data.Data >> 16}";
            var edge = id is 0x0204 or 0x020B ? "DOWN" : "UP";
            var line = $"Hook {edge} {button} synthetic={MouseRemapper.IsSynthetic(data)} suppressed={result != 0}";
            BeginInvoke(() => Record(line));
        }
        return result;
    }

    private void Record(string text)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {text}";
        recorded.Add(line);
        events.Items.Add(line);
        if (events.Items.Count > 300) events.Items.RemoveAt(0);
        if (recorded.Count > 2000) recorded.RemoveAt(0);
        events.TopIndex = events.Items.Count - 1;
    }

    private void RefreshPointerInventory()
    {
        var devices = DeviceSurvey.MouseDevices();
        pointerPaths.Clear();
        foreach (var (handle, path, buttons) in devices)
        {
            pointerPaths[handle] = path;
            Record($"Pointer 0x{handle:X}: {path ?? "<unnamed>"} (buttons: {buttons?.ToString() ?? "unknown"})");
        }
        var pointers = PointerPolicy.Evaluate(devices, SystemInformation.TerminalServerSession);
        pointerCheck = "Main-button safety check: " + (pointers.Mode switch
        {
            PointerMode.Full => "sole trackball. Check the tray for remapping status.",
            PointerMode.UpperButtonsOnly => "unnamed two-button pointer. Upper buttons support Right and LaunchApplication.",
            _ => $"blocked by {pointers.BlockReason}. Original clicks pass through."
        });
        Record(pointerCheck);
    }

    private void StartPointerDiagnostic()
    {
        try
        {
            if (!Native.RegisterRawInputDevices(
                    [new() { UsagePage = 1, Usage = 2, Flags = 0x2000, Target = Handle }],
                    1, (uint)Marshal.SizeOf<Native.Registration>()))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Register focused pointer diagnostics");
            registered = true;
            RefreshPointerInventory();
            Record("RAW flags: 0001=Left down, 0002=Left up, 0040=Back down, 0080=Back up.");
            UpdateRawStatus();
            timer.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or OverflowException)
        {
            FailDiagnostic(ex);
        }
    }

    private void UpdateRawStatus()
    {
        if (!diagnosticFailed)
            rawStatus.Text = pointerCheck + Environment.NewLine +
                $"Focused Raw Input: {rawPackets} mouse packets; {rawButtonPackets} button/wheel packets; " +
                $"{reportingPointers.Count} sources reporting. No packets is inconclusive.";
    }

    private void FailDiagnostic(Exception error)
    {
        diagnosticFailed = true;
        timer.Stop();
        rawStatus.Text = "Pointer diagnostic stopped: " + error.Message;
        Record("ERROR: " + error.Message);
    }

    protected override void WndProc(ref Message message)
    {
        try
        {
            if (registered && !diagnosticFailed && message.Msg == 0x00FF)
            {
                var (header, bytes) = RawPacket.ReadInput(message.LParam);
                if (header.Type == 0)
                {
                    var packet = RawPacket.Decode(header.Type, bytes);
                    rawPackets++;
                    if (!pointerPaths.TryGetValue(header.Device, out var path))
                    {
                        path = header.Device == 0 ? "<no device handle>" : DeviceSurvey.GetName(header.Device);
                        pointerPaths[header.Device] = path;
                    }
                    if (reportingPointers.Add(header.Device))
                        Record($"RAW source 0x{header.Device:X}: {path ?? "<unnamed>"}");
                    if (packet.ButtonFlags != 0)
                    {
                        rawButtonPackets++;
                        Record($"RAW 0x{header.Device:X} flags=0x{packet.ButtonFlags:X4} data={packet.ButtonData}");
                    }
                }
            }
            if (registered && !diagnosticFailed && message.Msg == 0x00FE)
            {
                Record($"Pointer {(message.WParam == 1 ? "arrived" : "removed")}: 0x{message.LParam:X}.");
                RefreshPointerInventory();
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or OverflowException)
        {
            FailDiagnostic(ex);
        }
        finally
        {
            base.WndProc(ref message);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopObserver();
        timer.Stop();
        if (registered)
        {
            if (!Native.RegisterRawInputDevices(
                    [new() { UsagePage = 1, Usage = 2, Flags = 1 }], 1,
                    (uint)Marshal.SizeOf<Native.Registration>()))
                MessageBox.Show(this, new Win32Exception(Marshal.GetLastWin32Error(),
                    "Unregister pointer diagnostics").Message, "Pointer diagnostic cleanup failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            registered = false;
        }
        base.OnFormClosed(e);
    }
}
