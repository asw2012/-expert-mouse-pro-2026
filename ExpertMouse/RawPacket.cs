using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace ExpertMouse;

internal sealed record RawPacket(
    DateTimeOffset Time, string Kind, ushort MotionFlags, ushort ButtonFlags,
    short ButtonData, uint RawButtons, int X, int Y, uint ExtraInformation, string? HidHex)
{
    internal delegate uint InputReader(nint input, uint command, nint data, ref uint size, uint headerSize);

    internal static (Native.Header Header, byte[] Data) ReadInput(nint input, InputReader? reader = null)
    {
        reader ??= Native.GetRawInputData;
        var headerSize = (uint)Marshal.SizeOf<Native.Header>();
        uint size = 0;
        DeviceSurvey.Check(reader(input, Native.Input, 0, ref size, headerSize), "Size Raw Input packet");
        if (size < headerSize || size > 1024 * 1024)
            throw new InvalidOperationException($"Invalid Raw Input packet size {size}.");
        var capacity = size;
        var buffer = Marshal.AllocHGlobal(checked((int)capacity));
        try
        {
            var read = reader(input, Native.Input, buffer, ref size, headerSize);
            DeviceSurvey.Check(read, "Read Raw Input packet");
            if (read < headerSize || read > capacity)
                throw new InvalidOperationException("Invalid Raw Input packet length.");
            var header = Marshal.PtrToStructure<Native.Header>(buffer);
            if (header.Size != read)
                throw new InvalidOperationException("Raw Input header and buffer sizes disagree.");
            var bytes = new byte[read - headerSize];
            Marshal.Copy(buffer + (int)headerSize, bytes, 0, bytes.Length);
            return (header, bytes);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    internal static RawPacket Decode(uint type, ReadOnlySpan<byte> data)
    {
        var now = DateTimeOffset.UtcNow;
        if (type == 0)
        {
            if (data.Length < 24)
                throw new InvalidOperationException("Truncated RAWMOUSE packet.");
            return new(now, "Mouse", BinaryPrimitives.ReadUInt16LittleEndian(data),
                BinaryPrimitives.ReadUInt16LittleEndian(data[4..]),
                BinaryPrimitives.ReadInt16LittleEndian(data[6..]),
                BinaryPrimitives.ReadUInt32LittleEndian(data[8..]),
                BinaryPrimitives.ReadInt32LittleEndian(data[12..]),
                BinaryPrimitives.ReadInt32LittleEndian(data[16..]),
                BinaryPrimitives.ReadUInt32LittleEndian(data[20..]), null);
        }
        if (type == 2)
        {
            if (data.Length < 8)
                throw new InvalidOperationException("Truncated RAWHID header.");
            var size = BinaryPrimitives.ReadUInt32LittleEndian(data);
            var count = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
            var length = (ulong)size * count;
            if (length > (ulong)(data.Length - 8) || length == 0)
                throw new InvalidOperationException("Invalid RAWHID report lengths.");
            return new(now, "Hid", 0, 0, 0, 0, 0, 0, 0,
                Convert.ToHexString(data.Slice(8, checked((int)length))));
        }
        throw new InvalidOperationException($"Unexpected raw input type {type} for the Expert Mouse.");
    }
}
