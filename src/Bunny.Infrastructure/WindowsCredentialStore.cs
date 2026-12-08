using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Bunny.Core;

namespace Bunny.Infrastructure;

public sealed class WindowsCredentialStore(string filePath)
{
    public bool Exists => File.Exists(filePath);

    public ApiCredentials? Load()
    {
        if (!Exists) return null;
        byte[]? plaintext = null;
        try
        {
            plaintext = Transform(File.ReadAllBytes(filePath), false);
            var credentials = JsonSerializer.Deserialize<ApiCredentials>(plaintext)
                ?? throw new InvalidDataException();
            credentials.Validate();
            return credentials;
        }
        catch
        {
            throw new IOException("Saved API credentials could not be unlocked. Replace them in Bunny Settings on this Windows account.");
        }
        finally { if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext); }
    }

    public void Save(ApiCredentials credentials)
    {
        credentials.Validate();
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(credentials);
        var temporary = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var encrypted = Transform(plaintext, true);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
            File.WriteAllBytes(temporary, encrypted);
            File.Move(temporary, filePath, true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public void Delete() => File.Delete(filePath);

    private static byte[] Transform(byte[] input, bool protect)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var source = new Blob { Length = input.Length, Data = Marshal.AllocHGlobal(input.Length) };
        var output = new Blob();
        try
        {
            Marshal.Copy(input, 0, source.Data, input.Length);
            var success = protect
                ? CryptProtectData(ref source, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref source, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!success) throw new CryptographicException("Windows credential protection failed.");
            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            for (var offset = 0; offset < source.Length; offset++) Marshal.WriteByte(source.Data, offset, 0);
            Marshal.FreeHGlobal(source.Data);
            if (output.Data != IntPtr.Zero)
            {
                for (var offset = 0; offset < output.Length; offset++) Marshal.WriteByte(output.Data, offset, 0);
                _ = LocalFree(output.Data);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
