using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
namespace Sts.Core;

public enum FrameKind { Load = 1, Prepend = 2, Tail = 3, AppendAfter = 4, ReplaceCols = 5 }
public enum FrameCompression { None, Deflate }

[Flags]
public enum FrameFlags : ushort { None = 0, Deflate = 1, Shuffled = 2, TimeDelta = 4 }

/// <summary>How history frames are encoded. Live tail frames are never compressed.</summary>
public sealed class FrameOptions
{
    public FrameCompression Compression { get; set; } = FrameCompression.None;
    /// <summary>Byte-plane shuffle + timestamp deltas before compression (lossless; makes float64 columns compressible).</summary>
    public bool Precondition { get; set; } = true;
    public int MinCompressBytes { get; set; } = 32 * 1024;
    public CompressionLevel Level { get; set; } = CompressionLevel.Fastest;
}

public readonly record struct FrameHeader(FrameKind Kind, int Rows, int Cols, int Start, int Total, int Seq, int Ticks, int KeepLo, int KeepHi, int ColOffset,
    double Stamp, double SentAt, FrameFlags Flags = FrameFlags.None);

/// <summary>
/// Chart frame format v2 (little-endian):
///   0 magic 'STS1' · 4 kind · 8 rows · 12 cols · 16 start (global bar index) · 20 total bars · 24 seq · 28 ticks
///   32 keepLo · 36 keepHi · 40 colOffset · 44 version (u16 = 2) · 46 flags (u16) · 48 stamp (f64 ms) · 56 sentAt (f64 ms)
///   64.. payload: rows × cols float64, column-major (col 0 = time in unix seconds when present). NaN = missing value.
///   Compressed frames: payload is raw DEFLATE of the (optionally shuffled/delta-coded) payload; its decompressed size must
///   equal rows × cols × 8 exactly.
/// Every header byte is written explicitly; nothing uninitialised is ever sent.
/// </summary>
public static class FrameCodec
{
    public const int HeaderBytes = 64, Magic = 0x31535453, MaxRows = 4_000_000, MaxCols = 512;
    public const ushort Version = 2;

    public static int PayloadBytes(int rows, int cols)
    {
        if ((uint)rows > MaxRows || (uint)cols > MaxCols) throw new ArgumentOutOfRangeException(nameof(rows), "frame dimensions out of range");
        return checked(rows * cols * 8);
    }

    public static void WriteHeader(Span<byte> h, in FrameHeader f)
    {
        h = h[..HeaderBytes];
        h.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(h[0..], Magic);
        BinaryPrimitives.WriteInt32LittleEndian(h[4..], (int)f.Kind);
        BinaryPrimitives.WriteInt32LittleEndian(h[8..], f.Rows);
        BinaryPrimitives.WriteInt32LittleEndian(h[12..], f.Cols);
        BinaryPrimitives.WriteInt32LittleEndian(h[16..], f.Start);
        BinaryPrimitives.WriteInt32LittleEndian(h[20..], f.Total);
        BinaryPrimitives.WriteInt32LittleEndian(h[24..], f.Seq);
        BinaryPrimitives.WriteInt32LittleEndian(h[28..], f.Ticks);
        BinaryPrimitives.WriteInt32LittleEndian(h[32..], f.KeepLo);
        BinaryPrimitives.WriteInt32LittleEndian(h[36..], f.KeepHi);
        BinaryPrimitives.WriteInt32LittleEndian(h[40..], f.ColOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(h[44..], Version);
        BinaryPrimitives.WriteUInt16LittleEndian(h[46..], (ushort)f.Flags);
        BinaryPrimitives.WriteDoubleLittleEndian(h[48..], f.Stamp);
        BinaryPrimitives.WriteDoubleLittleEndian(h[56..], f.SentAt);
    }

    /// <summary>Build a frame. time (optional) is written as column 0. Compression only when worthwhile.</summary>
    public static byte[] Build(FrameHeader h, ReadOnlySpan<long> time, IReadOnlyList<double[]> cols, int lo, FrameOptions? opt = null)
    {
        int n = h.Rows, nc = h.Cols, payload = PayloadBytes(n, nc);
        bool hasTime = cols.Count + 1 == nc;
        if (!hasTime && cols.Count != nc) throw new ArgumentException("column count mismatch");
        bool compress = opt is { Compression: FrameCompression.Deflate } && payload >= opt.MinCompressBytes && h.Kind != FrameKind.Tail;
        if (!compress)
        {
            var buf = GC.AllocateUninitializedArray<byte>(HeaderBytes + payload);
            WriteHeader(buf, h with { Flags = FrameFlags.None });
            WritePayload(buf.AsSpan(HeaderBytes, payload), n, time, hasTime, cols, lo, timeDelta: false);
            return buf;
        }
        bool pre = opt!.Precondition;
        var flags = FrameFlags.Deflate | (pre ? FrameFlags.Shuffled | (hasTime ? FrameFlags.TimeDelta : 0) : 0);
        byte[] a = ArrayPool<byte>.Shared.Rent(payload), b = pre ? ArrayPool<byte>.Shared.Rent(payload) : a;
        byte[] o = ArrayPool<byte>.Shared.Rent(payload + payload / 16 + 1024);
        try
        {
            WritePayload(a.AsSpan(0, payload), n, time, hasTime, cols, lo, timeDelta: pre && hasTime);
            if (pre) Shuffle(a.AsSpan(0, payload), b.AsSpan(0, payload), n, nc);
            int clen;
            using (var ms = new MemoryStream(o, 0, o.Length, writable: true))
            {
                using (var z = new DeflateStream(ms, opt.Level, leaveOpen: true)) z.Write(b, 0, payload);
                clen = (int)ms.Position;
            }
            var buf = GC.AllocateUninitializedArray<byte>(HeaderBytes + clen);   // exact length: interop sends the whole array
            WriteHeader(buf, h with { Flags = flags });
            o.AsSpan(0, clen).CopyTo(buf.AsSpan(HeaderBytes));
            return buf;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(a); if (pre) ArrayPool<byte>.Shared.Return(b); ArrayPool<byte>.Shared.Return(o);
        }
    }

    static void WritePayload(Span<byte> dst, int n, ReadOnlySpan<long> time, bool hasTime, IReadOnlyList<double[]> cols, int lo, bool timeDelta)
    {
        int off = 0;
        if (hasTime)
        {
            var d = MemoryMarshal.Cast<byte, double>(dst.Slice(0, n * 8));
            if (timeDelta) { long prev = 0; for (int i = 0; i < n; i++) { long t = time[lo + i]; d[i] = t - prev; prev = t; } }
            else for (int i = 0; i < n; i++) d[i] = time[lo + i];
            if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException();
            off = n * 8;
        }
        foreach (var c in cols) { MemoryMarshal.AsBytes(c.AsSpan(lo, n)).CopyTo(dst.Slice(off)); off += n * 8; }
    }

    /// <summary>Byte-plane shuffle per column: the 8 bytes of each float64 are grouped by significance.</summary>
    public static void Shuffle(ReadOnlySpan<byte> src, Span<byte> dst, int n, int nc)
    {
        for (int c = 0; c < nc; c++)
        {
            var s = src.Slice(c * n * 8, n * 8); var d = dst.Slice(c * n * 8, n * 8);
            for (int b = 0; b < 8; b++) { var plane = d.Slice(b * n, n); for (int i = 0; i < n; i++) plane[i] = s[i * 8 + b]; }
        }
    }
    public static void Unshuffle(ReadOnlySpan<byte> src, Span<byte> dst, int n, int nc)
    {
        for (int c = 0; c < nc; c++)
        {
            var s = src.Slice(c * n * 8, n * 8); var d = dst.Slice(c * n * 8, n * 8);
            for (int b = 0; b < 8; b++) { var plane = s.Slice(b * n, n); for (int i = 0; i < n; i++) d[i * 8 + b] = plane[i]; }
        }
    }

    /// <summary>Validating reader (tests, tools): rejects anything malformed; returns the header and the decoded payload.</summary>
    public static (FrameHeader h, double[] payload) Read(ReadOnlySpan<byte> frame, int maxPayloadBytes = 64 << 20)
    {
        if (frame.Length < HeaderBytes) throw new InvalidDataException("frame shorter than header");
        if (BinaryPrimitives.ReadInt32LittleEndian(frame) != Magic) throw new InvalidDataException("bad magic");
        if (BinaryPrimitives.ReadUInt16LittleEndian(frame[44..]) != Version) throw new InvalidDataException("unsupported version");
        var kind = (FrameKind)BinaryPrimitives.ReadInt32LittleEndian(frame[4..]);
        if (kind is < FrameKind.Load or > FrameKind.ReplaceCols) throw new InvalidDataException("bad kind");
        int n = BinaryPrimitives.ReadInt32LittleEndian(frame[8..]), nc = BinaryPrimitives.ReadInt32LittleEndian(frame[12..]);
        if (n < 0 || nc < 0 || n > MaxRows || nc > MaxCols) throw new InvalidDataException("bad dimensions");
        long payload = (long)n * nc * 8;
        if (payload > maxPayloadBytes) throw new InvalidDataException("payload too large");
        var flags = (FrameFlags)BinaryPrimitives.ReadUInt16LittleEndian(frame[46..]);
        if ((flags & ~(FrameFlags.Deflate | FrameFlags.Shuffled | FrameFlags.TimeDelta)) != 0) throw new InvalidDataException("unknown flags");
        var h = new FrameHeader(kind, n, nc, BinaryPrimitives.ReadInt32LittleEndian(frame[16..]), BinaryPrimitives.ReadInt32LittleEndian(frame[20..]),
            BinaryPrimitives.ReadInt32LittleEndian(frame[24..]), BinaryPrimitives.ReadInt32LittleEndian(frame[28..]), BinaryPrimitives.ReadInt32LittleEndian(frame[32..]),
            BinaryPrimitives.ReadInt32LittleEndian(frame[36..]), BinaryPrimitives.ReadInt32LittleEndian(frame[40..]),
            BinaryPrimitives.ReadDoubleLittleEndian(frame[48..]), BinaryPrimitives.ReadDoubleLittleEndian(frame[56..]), flags);
        if (h.Start < 0 || h.Total < 0 || h.KeepLo < -1 || h.KeepHi < -1 || h.ColOffset < 0) throw new InvalidDataException("bad header field");
        var bytes = new byte[payload];
        var body = frame[HeaderBytes..];
        if ((flags & FrameFlags.Deflate) == 0)
        {
            if (body.Length != payload) throw new InvalidDataException("length mismatch");
            body.CopyTo(bytes);
        }
        else
        {
            using var z = new DeflateStream(new MemoryStream(body.ToArray()), CompressionMode.Decompress);
            int got = 0, r;
            while (got < payload && (r = z.Read(bytes, got, (int)payload - got)) > 0) got += r;
            if (got != payload || z.Read(new byte[1], 0, 1) != 0) throw new InvalidDataException("decompressed size mismatch");
            if ((flags & FrameFlags.Shuffled) != 0) { var u = new byte[payload]; Unshuffle(bytes, u, n, nc); bytes = u; }
        }
        var d = MemoryMarshal.Cast<byte, double>(bytes).ToArray();
        if ((flags & FrameFlags.TimeDelta) != 0) { double acc = 0; for (int i = 0; i < n; i++) { acc += d[i]; d[i] = acc; } }
        return (h, d);
    }
}
