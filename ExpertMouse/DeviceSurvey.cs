using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ExpertMouse;

internal sealed record Capability(
    string Kind, ushort UsagePage, byte ReportId, ushort UsageMin, ushort UsageMax, string RawHex);

internal sealed record DeviceDescription(
    string Path, uint RawInputType, ushort UsagePage, ushort Usage,
    ushort InputBytes, ushort OutputBytes, ushort FeatureBytes,
    IReadOnlyList<Capability> Capabilities);

internal sealed record ConnectedDevice(nint Handle, DeviceDescription Description);
internal readonly record struct MouseDevice(nint Handle, string? Path, uint? ButtonCount);

internal static class DeviceSurvey
{
    internal delegate uint DeviceInfoReader(nint device, uint command, nint data, ref uint size);

    internal static bool IsTarget(string? path) =>
        path?.Contains("VID_047D&PID_1002", StringComparison.OrdinalIgnoreCase) == true;

    internal static List<ConnectedDevice> Find()
    {
        var result = new List<ConnectedDevice>();
        foreach (var device in Enumerate())
        {
            var path = GetName(device.Handle);
            if (path is null || !IsTarget(path))
                continue;
            using var handle = Native.CreateFile(path, 0, 3, 0, 3, 0, 0);
            if (handle.IsInvalid)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Open Expert Mouse for metadata");
            if (!Native.HidD_GetPreparsedData(handle, out var data))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Read Expert Mouse HID metadata");
            try
            {
                CheckHid(Native.HidP_GetCaps(data, out var caps), "Read HID capabilities");
                var capabilities = new List<Capability>();
                ReadCapabilities(data, 0, caps.NumberInputButtonCaps, true, "InputButton", capabilities);
                ReadCapabilities(data, 0, caps.NumberInputValueCaps, false, "InputValue", capabilities);
                ReadCapabilities(data, 1, caps.NumberOutputButtonCaps, true, "OutputButton", capabilities);
                ReadCapabilities(data, 1, caps.NumberOutputValueCaps, false, "OutputValue", capabilities);
                ReadCapabilities(data, 2, caps.NumberFeatureButtonCaps, true, "FeatureButton", capabilities);
                ReadCapabilities(data, 2, caps.NumberFeatureValueCaps, false, "FeatureValue", capabilities);
                result.Add(new(device.Handle, new(path, device.Type, caps.UsagePage, caps.Usage,
                    caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength,
                    capabilities)));
            }
            finally
            {
                if (!Native.HidD_FreePreparsedData(data))
                    throw new InvalidOperationException("Could not release HID metadata.");
            }
        }
        return result;
    }

    internal static MouseDevice[] MouseDevices() =>
        Enumerate().Where(d => d.Type == 0)
            .Select(d => new MouseDevice(d.Handle, GetName(d.Handle), GetButtonCount(d.Handle))).ToArray();

    internal delegate uint MouseInfoReader(nint device, uint command, ref Native.MouseInfo data, ref uint size);

    internal static uint? GetButtonCount(nint handle, MouseInfoReader? readInfo = null)
    {
        readInfo ??= Native.GetMouseInfo;
        var expected = (uint)Marshal.SizeOf<Native.MouseInfo>();
        var info = new Native.MouseInfo { Size = expected };
        var size = expected;
        var read = readInfo(handle, Native.DeviceInfo, ref info, ref size);
        // Unknown capabilities must never qualify a second pointer for the exception.
        return read == expected && size == expected && info.Size == expected && info.Type == 0 &&
            info.ButtonCount > 0 ? info.ButtonCount : null;
    }

    internal static bool IsSoleExpertMouse(IReadOnlyList<MouseDevice> devices) =>
        devices.Count == 1 && IsTarget(devices[0].Path);

    private static Native.DeviceList[] Enumerate()
    {
        uint count = 0;
        var entrySize = (uint)Marshal.SizeOf<Native.DeviceList>();
        Check(Native.GetRawInputDeviceList(null, ref count, entrySize), "List input devices");
        if (count == 0)
            return [];
        var devices = new Native.DeviceList[count];
        var read = Native.GetRawInputDeviceList(devices, ref count, entrySize);
        Check(read, "Read input device list");
        return devices.Take(checked((int)read)).ToArray();
    }

    private static void ReadCapabilities(nint data, int type, ushort count, bool buttons,
        string kind, List<Capability> result)
    {
        if (count == 0)
            return;
        const int size = 72;
        var bytes = new byte[count * size];
        var status = buttons
            ? Native.HidP_GetButtonCaps(type, bytes, ref count, data)
            : Native.HidP_GetValueCaps(type, bytes, ref count, data);
        CheckHid(status, $"Read {kind} capabilities");
        for (var i = 0; i < count; i++)
        {
            var cap = bytes.AsSpan(i * size, size);
            var min = BitConverter.ToUInt16(cap[56..]);
            var max = cap[12] != 0 ? BitConverter.ToUInt16(cap[58..]) : min;
            result.Add(new(kind, BitConverter.ToUInt16(cap), cap[2], min, max, Convert.ToHexString(cap)));
        }
    }

    internal static string? GetName(nint handle, DeviceInfoReader? readInfo = null)
    {
        readInfo ??= Native.GetRawInputDeviceInfo;
        uint chars = 0;
        Check(readInfo(handle, Native.DeviceName, 0, ref chars), "Size device name");
        if (chars == 0)
            throw new InvalidOperationException("Input device returned an invalid name size.");
        // Some virtual devices report only the terminator, then fail a name read with error 0.
        // Keep them as unnamed entries so they still block sole-mouse suppression.
        if (chars == 1)
            return null;
        var buffer = Marshal.AllocHGlobal(checked((int)(chars + 1) * 2));
        try
        {
            Check(readInfo(handle, Native.DeviceName, buffer, ref chars), "Read device name");
            var name = Marshal.PtrToStringUni(buffer);
            if (string.IsNullOrEmpty(name))
                throw new InvalidOperationException("Input device returned no name after reporting a nonempty name size.");
            return name;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    internal static void Check(uint result, string operation)
    {
        if (result == uint.MaxValue)
        {
            var code = Marshal.GetLastWin32Error();
            throw new Win32Exception(code, $"{operation} (Windows error {code}: {new Win32Exception(code).Message})");
        }
    }

    private static void CheckHid(int status, string operation)
    {
        if (status != Native.HidSuccess)
            throw new InvalidOperationException($"{operation}: HID status 0x{status:X8}");
    }
}
