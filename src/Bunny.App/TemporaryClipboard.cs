using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Interop;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;
namespace Bunny.App;

// Eagerly preserve clipboard formats without deserializing their contents. Unsupported
// virtual/stream/storage formats fail before replacing anything. No data is saved to disk.
internal sealed class ClipboardSnapshot : IDisposable
{
    internal sealed record Entry(ushort Format, STGMEDIUM Medium);
    internal readonly List<Entry> Entries = [];
    internal uint Sequence { get; private set; }
    public static ClipboardSnapshot Capture()
    {
        var snapshot = new ClipboardSnapshot();
        // Materialize native formats under one clipboard lock. Delayed rendering can
        // legitimately advance the sequence number; it is not another user's copy.
        // Other writers cannot replace clipboard contents while this lock is held.
        var opened = false;
        for (var attempt = 0; attempt < 10 && !opened; attempt++)
        { opened = ClipNative.OpenClipboard(IntPtr.Zero); if (!opened) Thread.Sleep(20); }
        if (!opened) throw new IOException("Clipboard is busy.");
        try
        {
            var ids = new List<ushort>(); uint previous = 0;
            while (true)
            {
                Marshal.SetLastPInvokeError(0);
                var id = ClipNative.EnumClipboardFormats(previous);
                if (id == 0)
                {
                    if (Marshal.GetLastPInvokeError() != 0) throw new IOException("Could not enumerate clipboard formats.");
                    break;
                }
                if (ids.Count >= 128) throw new IOException("Complex clipboard data cannot be safely preserved.");
                ids.Add(checked((ushort)id)); previous = id;
            }
            long bytes = 0;
            foreach (var id in ids)
            {
                if (id is 3 or 0x80 or 0x81 or 0x82 or 0x83 or 0x8E)
                    throw new IOException("Display-only/metafile clipboard data cannot be safely preserved.");
                var handle = ClipNative.GetClipboardData(id);
                if (handle == IntPtr.Zero) throw new IOException("An advertised clipboard format is unavailable.");
                var type = id is 2 or 9 ? TYMED.TYMED_GDI : id == 14 ? TYMED.TYMED_ENHMF : TYMED.TYMED_HGLOBAL;
                var borrowed = new STGMEDIUM { tymed = type, unionmember = handle, pUnkForRelease = null };
                bytes += ClipNative.Size(borrowed, id);
                if (bytes > 64 * 1024 * 1024) throw new IOException("Clipboard snapshot exceeds the safe memory limit.");
                var owned = new STGMEDIUM { tymed = type, unionmember = ClipNative.Duplicate(borrowed, id), pUnkForRelease = null };
                snapshot.Entries.Add(new Entry(id, owned));
            }
            snapshot.Sequence = ClipNative.GetClipboardSequenceNumber();
            return snapshot;
        }
        catch { snapshot.Dispose(); throw; }
        finally { ClipNative.CloseClipboard(); }
    }
    // Caller must hold OpenClipboard. All allocation happens before replacement.
    internal ClipboardRestore RestoreContents()
    {
            var copies = new List<(ushort Format, TYMED Type, IntPtr Handle)>();
            try
            {
                foreach (var entry in Entries.Where(e => !ClipNative.IsPrivacy(e.Format)))
                    copies.Add((entry.Format, entry.Medium.tymed, ClipNative.Duplicate(entry.Medium, entry.Format)));
                if (copies.Count > 0)
                    foreach (var format in ClipNative.PrivacyFormats) copies.Insert(0, (format, TYMED.TYMED_HGLOBAL, ClipNative.Allocate(new byte[4])));
                // Prepare all copies and privacy flags before EmptyClipboard, so allocation failure is non-destructive.
                if (!ClipNative.EmptyClipboard()) throw new IOException("Could not restore the clipboard.");
                for (var i = 0; i < copies.Count; i++)
                {
                    var copy = copies[i];
                    if (ClipNative.SetClipboardData(copy.Format, copy.Handle) == IntPtr.Zero) throw new IOException("Could not restore a clipboard format.");
                    copies[i] = (copy.Format, copy.Type, IntPtr.Zero); // ownership belongs to Windows
                }
                return ClipboardRestore.Restored;
            }
            finally { foreach (var copy in copies) if (copy.Handle != IntPtr.Zero) ClipNative.Free(copy.Type, copy.Handle); }
    }
    public void Dispose()
    {
        foreach (var entry in Entries) { var medium = entry.Medium; ClipNative.ReleaseStgMedium(ref medium); }
        Entries.Clear();
    }
}

internal enum ClipboardRestore { Restored, NewerContentKept, Busy }
internal sealed class TemporaryClipboard : IDisposable
{
    private readonly ClipboardSnapshot snapshot;
    private readonly HwndSource owner;
    private readonly PasteData data;
    private bool published;
    private bool disposed;
    internal TemporaryClipboard(string text)
    {
        snapshot = ClipboardSnapshot.Capture();
        try
        {
            owner = new HwndSource(new HwndSourceParameters("Bunny clipboard delivery") { Width = 0, Height = 0, WindowStyle = 0 });
            data = new PasteData(text);
        }
        catch { snapshot.Dispose(); throw; }
    }
    internal void Publish()
    {
        for (var attempt = 0; ; attempt++)
        {
            if (ClipNative.GetClipboardSequenceNumber() != snapshot.Sequence) throw new IOException("Clipboard changed before delivery.");
            var status = ClipNative.OleSetClipboard(data);
            if (status == 0) { published = true; return; }
            if (status != unchecked((int)0x800401D0) || attempt >= 9) Marshal.ThrowExceptionForHR(status);
            Thread.Sleep(20);
        }
    }
    internal bool IsCurrent => published && ClipNative.OleIsCurrentClipboard(data) == 0;
    internal void Arm() => data.Arm();
    internal async Task<bool> WaitForReadAsync()
    {
        // GetData is an acknowledgement of a clipboard read, not proof that the
        // target's document matches. Allow its paste handler to finish before restore.
        var read = await Task.WhenAny(data.Read.Task, Task.Delay(3000)) == data.Read.Task;
        if (read) await Task.Delay(300);
        return read;
    }
    internal ClipboardRestore TryRestore()
    {
        if (!published) return ClipboardRestore.Restored;
        if (!IsCurrent) return ClipboardRestore.NewerContentKept;
        if (!ClipNative.OpenClipboard(owner.Handle)) return ClipboardRestore.Busy;
        try
        {
            // Verify the unique token while holding the clipboard lock. A copy by
            // another app between the OLE check and this lock must win.
            var token = ClipNative.ReadUnicode(ClipNative.GetClipboardData(ClipNative.TokenFormat));
            if (token != data.Token) return ClipboardRestore.NewerContentKept;
            var restored = snapshot.RestoreContents();
            published = false; return restored;
        }
        finally { ClipNative.CloseClipboard(); }
    }
    internal async Task<ClipboardRestore> RestoreAsync()
    {
        for (var retry = 0; retry < 100; retry++)
        {
            var result = TryRestore(); if (result != ClipboardRestore.Busy) return result;
            await Task.Delay(30);
        }
        return ClipboardRestore.Busy;
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        snapshot.Dispose(); owner.Dispose(); GC.KeepAlive(data);
    }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class PasteData : ComData
{
    internal string Token { get; } = Guid.NewGuid().ToString("N");
    internal TaskCompletionSource Read { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly byte[] text;
    private bool armed;
    internal PasteData(string value) => text = Encoding.Unicode.GetBytes(value.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n") + "\0");
    internal void Arm() => armed = true;
    private ushort[] Formats => [13, ClipNative.TokenFormat, .. ClipNative.PrivacyFormats];
    public int QueryGetData(ref FORMATETC format) => format.dwAspect == DVASPECT.DVASPECT_CONTENT && format.lindex == -1 &&
        format.tymed.HasFlag(TYMED.TYMED_HGLOBAL) && Formats.Contains(unchecked((ushort)format.cfFormat)) ? 0 : unchecked((int)0x80040064);
    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        Marshal.ThrowExceptionForHR(QueryGetData(ref format)); var id = unchecked((ushort)format.cfFormat);
        var bytes = id == 13 ? text : id == ClipNative.TokenFormat ? Encoding.Unicode.GetBytes(Token + "\0") : new byte[4];
        medium = new STGMEDIUM { tymed = TYMED.TYMED_HGLOBAL, unionmember = ClipNative.Allocate(bytes), pUnkForRelease = null };
        if (id == 13 && armed) Read.TrySetResult();
    }
    public IEnumFORMATETC EnumFormatEtc(DATADIR direction) => direction == DATADIR.DATADIR_GET ? new FormatEnumerator(Formats.Select(id => new FORMATETC { cfFormat = unchecked((short)id), dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL }).ToArray()) : throw new COMException("Unsupported direction.", unchecked((int)0x80004001));
    public void GetDataHere(ref FORMATETC f, ref STGMEDIUM m) => throw new COMException("Not supported.", unchecked((int)0x80004001));
    public int GetCanonicalFormatEtc(ref FORMATETC input, out FORMATETC output) { output = input; output.ptd = IntPtr.Zero; return 0x00040130; }
    public void SetData(ref FORMATETC f, ref STGMEDIUM m, bool release) => throw new COMException("Read-only.", unchecked((int)0x80004001));
    public int DAdvise(ref FORMATETC f, ADVF flags, IAdviseSink sink, out int connection) { connection = 0; return unchecked((int)0x80040003); }
    public void DUnadvise(int connection) => throw new COMException("No advisory connection.", unchecked((int)0x80040004));
    public int EnumDAdvise(out IEnumSTATDATA? enumerator) { enumerator = null; return unchecked((int)0x80040003); }
}
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class FormatEnumerator(FORMATETC[] formats) : IEnumFORMATETC
{
    private int index;
    public int Next(int count, FORMATETC[] output, int[]? fetched)
    { var copied = 0; while (copied < count && index < formats.Length) output[copied++] = formats[index++]; if (fetched is { Length: > 0 }) fetched[0] = copied; return copied == count ? 0 : 1; }
    public int Skip(int count) { var old = index; index = Math.Min(index + count, formats.Length); return index - old == count ? 0 : 1; }
    public int Reset() { index = 0; return 0; }
    public void Clone(out IEnumFORMATETC other) => other = new FormatEnumerator(formats) { index = index };
}

internal static class ClipNative
{
    internal static readonly ushort TokenFormat = Register("Bunny.TransientPaste.Token");
    internal static readonly ushort[] PrivacyFormats = [Register("ExcludeClipboardContentFromMonitorProcessing"), Register("CanIncludeInClipboardHistory"), Register("CanUploadToCloudClipboard")];
    private static ushort Register(string name) => checked((ushort)RegisterClipboardFormat(name));
    internal static bool IsPrivacy(ushort id) => PrivacyFormats.Contains(id);
    internal static void SetPrivacy()
    {
        foreach (var format in PrivacyFormats)
        {
            var memory = Allocate(new byte[4]);
            if (SetClipboardData(format, memory) == IntPtr.Zero) { GlobalFree(memory); throw new IOException("Could not set clipboard privacy flags."); }
        }
    }
    internal static long Size(STGMEDIUM medium, ushort format)
    {
        if (medium.unionmember == IntPtr.Zero) throw new IOException("Clipboard data is unavailable.");
        if (medium.tymed == TYMED.TYMED_HGLOBAL) return checked((long)GlobalSize(medium.unionmember).ToUInt64());
        if (medium.tymed == TYMED.TYMED_ENHMF) return GetEnhMetaFileBits(medium.unionmember, 0, IntPtr.Zero);
        if (medium.tymed == TYMED.TYMED_GDI && format == 2 && GetObject(medium.unionmember, Marshal.SizeOf<Bitmap>(), out var bitmap) != 0)
            return Math.Abs((long)bitmap.Height) * bitmap.WidthBytes;
        if (medium.tymed == TYMED.TYMED_GDI && format == 9) return 4096;
        throw new IOException("This clipboard format cannot be safely preserved. Output remains saved.");
    }
    internal static IntPtr Duplicate(STGMEDIUM medium, ushort format)
    {
        var result = medium.tymed == TYMED.TYMED_ENHMF ? CopyEnhMetaFile(medium.unionmember, null) : OleDuplicateData(medium.unionmember, format, 2);
        if (result == IntPtr.Zero) throw new IOException("Could not preserve a clipboard format."); return result;
    }
    internal static void Free(TYMED type, IntPtr memory)
    { if (type == TYMED.TYMED_GDI) DeleteObject(memory); else if (type == TYMED.TYMED_ENHMF) DeleteEnhMetaFile(memory); else GlobalFree(memory); }
    internal static IntPtr Allocate(byte[] bytes)
    {
        var memory = GlobalAlloc(2, (UIntPtr)bytes.Length); if (memory == IntPtr.Zero) throw new OutOfMemoryException();
        var pointer = GlobalLock(memory); if (pointer == IntPtr.Zero) { GlobalFree(memory); throw new IOException("Could not lock clipboard memory."); }
        try { Marshal.Copy(bytes, 0, pointer, bytes.Length); } finally { GlobalUnlock(memory); } return memory;
    }
    internal static string? ReadUnicode(IntPtr memory)
    {
        if (memory == IntPtr.Zero) return null; var pointer = GlobalLock(memory); if (pointer == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(pointer); } finally { GlobalUnlock(memory); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Bitmap { internal int Type, Width, Height, WidthBytes; internal ushort Planes, BitsPixel; internal IntPtr Bits; }
    [DllImport("ole32.dll")] internal static extern int OleGetClipboard([MarshalAs(UnmanagedType.Interface)] out ComData data);
    [DllImport("ole32.dll")] internal static extern int OleSetClipboard([MarshalAs(UnmanagedType.Interface)] ComData data);
    [DllImport("ole32.dll")] internal static extern int OleIsCurrentClipboard([MarshalAs(UnmanagedType.Interface)] ComData data);
    [DllImport("ole32.dll")] internal static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    [DllImport("ole32.dll")] private static extern IntPtr OleDuplicateData(IntPtr source, ushort format, uint flags);
    [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", SetLastError = true)] internal static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32.dll")] internal static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] internal static extern bool CloseClipboard();
    [DllImport("user32.dll")] internal static extern bool EmptyClipboard();
    [DllImport("user32.dll")] internal static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll")] internal static extern IntPtr SetClipboardData(uint format, IntPtr memory);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
    [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr handle, int size, out Bitmap bitmap);
    [DllImport("gdi32.dll")] private static extern uint GetEnhMetaFileBits(IntPtr handle, uint bytes, IntPtr data);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CopyEnhMetaFile(IntPtr handle, string? filename);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(IntPtr handle);
}
