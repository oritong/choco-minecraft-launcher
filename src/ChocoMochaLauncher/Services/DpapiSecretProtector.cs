using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ChocoMochaLauncher.Services;

/// <summary>
/// Encrypts and decrypts local user secrets using Windows DPAPI (CurrentUser scope).
/// </summary>
public static class DpapiSecretProtector
{
    public static string? Protect(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var plain = Encoding.UTF8.GetBytes(value.Trim());
        var input = Blob.FromBytes(plain);
        try
        {
            if (!CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var output))
                throw new CryptographicException(Marshal.GetLastWin32Error());
            try
            {
                return Convert.ToBase64String(output.ToArray());
            }
            finally
            {
                LocalFree(output.Data);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.Data);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public static string? Unprotect(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            var inputBytes = Convert.FromBase64String(value);
            if (inputBytes.Length == 0) return null;
            var input = Blob.FromBytes(inputBytes);
            try
            {
                if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var output))
                    return null;
                try
                {
                    return Encoding.UTF8.GetString(output.ToArray());
                }
                finally
                {
                    LocalFree(output.Data);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(input.Data);
                CryptographicOperations.ZeroMemory(inputBytes);
            }
        }
        catch (FormatException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Length;
        public IntPtr Data;

        public static Blob FromBytes(byte[] bytes)
        {
            var ptr = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            return new Blob { Length = bytes.Length, Data = ptr };
        }

        public byte[] ToArray()
        {
            var bytes = new byte[Length];
            Marshal.Copy(Data, bytes, 0, Length);
            return bytes;
        }
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref Blob input,
        string? description,
        IntPtr entropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out Blob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref Blob input,
        IntPtr description,
        IntPtr entropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out Blob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
