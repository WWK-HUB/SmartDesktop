using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.App;

internal sealed record SavedAiSettings(int Version, string Address, ModelProtocol Protocol, string Model,
    ModelOutput Output, string? ProtectedKey, ModelConsent? Consent);

internal sealed class AiSettingsFile(string? root)
{
    private string? PathName => root is null ? null : Path.Combine(root, "ai-settings.json");
    private SavedAiSettings? _memory;
    public string? SessionKey { get; set; }
    public bool BlockRequests { get; set; }

    public SavedAiSettings? Load()
    {
        var path = PathName;
        if (path is null) return _memory;
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 64 * 1024) throw new InvalidDataException();
            var settings = JsonSerializer.Deserialize<SavedAiSettings>(stream);
            if (settings is not { Version: 1, Address: not null, Model: not null } ||
                !Enum.IsDefined(settings.Protocol) || !Enum.IsDefined(settings.Output))
                throw new InvalidDataException();
            return settings;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public void Save(SavedAiSettings settings)
    {
        var path = PathName;
        if (path is null)
        {
            _memory = settings with { ProtectedKey = null };
            return;
        }
        Directory.CreateDirectory(root!);
        var temporary = Path.Combine(root!, ".ai-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew))
            {
                JsonSerializer.Serialize(stream, settings);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static string Protect(string secret) => Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(secret), true));

    public static string Unprotect(string blob)
    {
        var clear = Transform(Convert.FromBase64String(blob), false);
        try { return Encoding.UTF8.GetString(clear); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    private static byte[] Transform(byte[] bytes, bool encrypt)
    {
        var input = new Blob { Size = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            var success = encrypt
                ? CryptProtectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!success || output.Size <= 0 || output.Size > 64 * 1024)
                throw new CryptographicException("Windows 无法保护或读取模型密钥。");
            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            for (var i = 0; i < input.Size; i++) Marshal.WriteByte(input.Data, i, 0);
            Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero)
            {
                if (!encrypt && output.Size is > 0 and <= 65536)
                    for (var i = 0; i < output.Size; i++) Marshal.WriteByte(output.Data, i, 0);
                LocalFree(output.Data);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
