using System.Buffers.Binary;

namespace Bunny.Infrastructure;

public sealed class PcmWaveFile : IDisposable
{
    public const int SampleRate = 16000;
    public const int BytesPerSecond = SampleRate * 2;
    private readonly FileStream stream;
    private bool disposed;
    private int maximumSample;

    public PcmWaveFile(string path)
    {
        stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        try { WriteHeader(); }
        catch { stream.Dispose(); throw; }
    }

    public long DataBytes { get; private set; }
    public double Peak => maximumSample / 32768.0;
    public TimeSpan Duration => TimeSpan.FromSeconds((double)DataBytes / BytesPerSecond);

    public double Write(ReadOnlySpan<byte> buffer, bool silent = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (buffer.Length % 2 != 0 || DataBytes + buffer.Length > uint.MaxValue - 36L)
            throw new InvalidDataException("Invalid PCM buffer length.");
        var peak = 0;
        if (silent)
        {
            Span<byte> zeroes = stackalloc byte[4096];
            zeroes.Clear();
            var remaining = buffer.Length;
            while (remaining > 0)
            {
                var count = Math.Min(remaining, zeroes.Length);
                stream.Write(zeroes[..count]);
                remaining -= count;
            }
        }
        else
        {
            for (var offset = 0; offset < buffer.Length; offset += 2)
                peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(buffer[offset..])));
            stream.Write(buffer);
        }
        DataBytes += buffer.Length;
        maximumSample = Math.Max(maximumSample, peak);
        return peak / 32768.0;
    }

    private void WriteHeader()
    {
        Span<byte> header = stackalloc byte[44];
        header.Clear();
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)(36 + DataBytes));
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..], SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..], BytesPerSecond);
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header[34..], 16);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[40..], (uint)DataBytes);
        stream.Position = 0;
        stream.Write(header);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        try
        {
            WriteHeader();
            stream.Flush(flushToDisk: true);
        }
        finally { stream.Dispose(); }
    }
}
