using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace Teamspeak6Overlay.Core;

internal enum RtssState { Missing, Denied, Unsupported, Busy, NoSlot, Standby, Published }

// Values from the foreground application's SDK record. Resolution is available
// from v2.20 onward. Earlier hosts fall back to the Win32 client area.
internal readonly record struct RtssTarget(int Width, int Height, int Zoom, int OriginX, int OriginY, bool Images);

/// <summary>
/// A client of the RTSS v2 OSD interface. Only opens the server's existing map.
/// Slot 0 belongs to RTSS. Never select a non-empty slot owned by another provider.
/// </summary>
internal sealed class RtssChannel(string mapName = "RTSSSharedMemoryV2")
{
    private const uint Signature = 0x52545353; // RTSS
    private const int Header = 40, Frame = 32, Busy = 36, Owner = 256, Extended = 512;
    private const int Extended2 = Extended + 4096 + 262144;
    private static ReadOnlySpan<byte> Name => "Teamspeak6Overlay\0"u8;
    private readonly byte[] bytes = new byte[32768];
    public bool PendingClear { get; private set; }

    // RTSS uses the Windows ANSI code page. Avoid best-fit substitutions of
    // markup delimiters and ensure that a truncated line ends on a whole character.
    [DllImport("kernel32.dll")]
    private static extern uint GetACP();
    internal static readonly Encoding CodePage = CreateEncoding();
    private static Encoding CreateEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding((int)GetACP(), new EncoderReplacementFallback("?"), new DecoderReplacementFallback("?"));
    }

    public RtssState Publish(string text, uint foreground) => Publish(foreground, _ => text);

    // Expensive work, including any WPF rendering, happens only for a recognized
    // foreground application and before taking the shared OSD write lock.
    public RtssState Publish(uint foreground, Func<RtssTarget, string> render)
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting(mapName, MemoryMappedFileRights.ReadWrite);
            using var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.ReadWrite);
            if (view.Capacity is < Header or > 268435456) return RtssState.Unsupported;
            return Exchange(view, render, foreground);
        }
        catch (FileNotFoundException) { PendingClear = false; return RtssState.Missing; }
        catch (UnauthorizedAccessException) { return RtssState.Denied; }
        catch (IOException) { return RtssState.Missing; }
        catch (ArgumentException) { return RtssState.Unsupported; }
    }

    private static bool Range(uint offset, uint count, uint stride, int length) =>
        offset is >= Header && offset % 4 == 0 && count is > 0 and <= 4096 &&
        (ulong)offset + (ulong)count * stride <= (ulong)length;

    private unsafe RtssState Exchange(MemoryMappedViewAccessor view, Func<RtssTarget, string> render, uint foreground)
    {
        int capacity = (int)view.Capacity;
        byte* start = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref start);
        try
        {
            byte* data = start + view.PointerOffset;
            uint* fields = (uint*)data;
            uint version = fields[1];
            if (fields[0] != Signature || version is < 0x2000e or >= 0x30000)
                return RtssState.Unsupported;
            uint stride = fields[5], offset = fields[6], count = fields[7];
            uint appStride = fields[2], apps = fields[3], appCount = fields[4];
            if (stride < Extended + 4096 || count is < 2 or > 256 ||
                !Range(offset, count, stride, capacity) || appStride < 268 || !Range(apps, appCount, appStride, capacity) ||
                !(apps + appStride * appCount <= offset || offset + stride * count <= apps))
                return RtssState.Unsupported;

            int at = version >= 0x20014 && stride >= Extended2 + 32768 ? Extended2 : Extended;
            int limit = at == Extended2 ? 32768 : 4096;
            int length = 0;
            byte* active = null;
            for (uint i = 0; foreground != 0 && i < appCount; ++i)
            {
                byte* entry = data + apps + i * appStride;
                if (*(uint*)entry != foreground) continue;
                active = entry;
                break;
            }
            if (active != null)
            {
                // RTSS_SHARED_MEMORY_APP_ENTRY offsets in the published v2 ABI.
                int zoom = appStride >= 328 ? *(int*)(active + 324) : 1;
                if (zoom is < 1 or > 8) zoom = 1;
                int ox = appStride >= 328 ? *(int*)(active + 316) : 0;
                int oy = appStride >= 328 ? *(int*)(active + 320) : 0;
                bool images = version >= 0x20014;
                int w = images && appStride >= 9232 ? *(int*)(active + 9224) : 0;
                int h = images && appStride >= 9232 ? *(int*)(active + 9228) : 0;
                if (w is < 120 or > 16384 || h is < 90 or > 16384) w = h = 0;
                string text = render(new(w, h, zoom, Math.Clamp(ox, 0, 16384), Math.Clamp(oy, 0, 16384), images));
                CodePage.GetEncoder().Convert(text, bytes.AsSpan(0, limit - 1), true, out _, out length, out bool complete);
                if (!complete)
                {
                    int end = bytes.AsSpan(0, length).LastIndexOf((byte)'\n');
                    length = end > 0 ? end : 0;
                }
            }

            // RTSS 2.14+ reserves bit zero. Do not spin on the UI thread or
            // clear a bit held by somebody else. Most of the work is above.
            ref int gate = ref *(int*)(data + Busy);
            if ((Interlocked.Or(ref gate, 1) & 1) != 0) return RtssState.Busy;
            try
            {
                if (fields[0] != Signature || fields[1] != version) return RtssState.Unsupported;
                if (active != null && *(uint*)active != foreground) length = 0;
                Span<byte> slot = default, free = default;
                for (uint i = 1; i < count; i++)
                {
                    var candidate = new Span<byte>(data + offset + i * stride, (int)stride);
                    var owner = candidate.Slice(Owner, 256);
                    if (owner.StartsWith(Name)) { slot = candidate; break; }
                    if (owner[0] == 0 && free.IsEmpty) free = candidate;
                }
                bool changed = false;
                if (length == 0)
                {
                    if (!slot.IsEmpty) { slot.Clear(); changed = true; }
                    PendingClear = false;
                }
                else
                {
                    if (slot.IsEmpty)
                    {
                        if (free.IsEmpty) return RtssState.NoSlot;
                        slot = free;
                        slot.Clear();
                        Name.CopyTo(slot[Owner..]);
                    }
                    var destination = slot.Slice(at, limit);
                    if (!destination[..length].SequenceEqual(bytes.AsSpan(0, length)) || destination[length] != 0)
                    {
                        destination.Clear();
                        bytes.AsSpan(0, length).CopyTo(destination);
                        changed = true;
                    }
                    PendingClear = true;
                }
                if (changed) Interlocked.Increment(ref *(int*)(data + Frame));
                return length > 0 ? RtssState.Published : RtssState.Standby;
            }
            finally { Interlocked.And(ref gate, ~1); }
        }
        finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
    }

    public void Clear()
    {
        for (int i = 0; i < 8 && PendingClear; ++i)
        {
            if (Publish("", 0) != RtssState.Busy) break;
            Thread.Yield();
        }
        Array.Clear(bytes);
    }
}
