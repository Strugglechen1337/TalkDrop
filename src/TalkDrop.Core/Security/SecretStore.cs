using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace TalkDrop.Core.Security;

public interface ISecretProvider
{
    string? Get(string name);
}

/// <summary>
/// Stores API keys encrypted with DPAPI (CurrentUser scope) in secrets.json.
/// Only the same Windows user on the same machine can decrypt them. No admin needed.
/// </summary>
public sealed class SecretStore : ISecretProvider
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TalkDrop.v1");
    private readonly string _path;
    private readonly object _sync = new();

    public SecretStore(string path) => _path = path;

    public bool Has(string name) => !string.IsNullOrEmpty(Get(name));

    public string? Get(string name)
    {
        lock (_sync)
        {
            var map = ReadMap();
            if (!map.TryGetValue(name, out var b64) || string.IsNullOrEmpty(b64))
            {
                return null;
            }

            try
            {
                var plain = Dpapi.Unprotect(Convert.FromBase64String(b64), Entropy);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex)
            {
                Log.Error($"Secret '{name}' could not be decrypted (other user or machine?)", ex);
                return null;
            }
        }
    }

    public void Set(string name, string? value)
    {
        lock (_sync)
        {
            var map = ReadMap(forUpdate: true);
            if (string.IsNullOrEmpty(value))
            {
                map.Remove(name);
            }
            else
            {
                var cipher = Dpapi.Protect(Encoding.UTF8.GetBytes(value), Entropy);
                map[name] = Convert.ToBase64String(cipher);
            }

            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, _path, overwrite: true);
        }
    }

    /// <param name="forUpdate">Fail if the file is only locked: writing an empty map would delete the other keys.</param>
    private Dictionary<string, string> ReadMap(bool forUpdate = false)
    {
        try
        {
            if (File.Exists(_path))
            {
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path))
                       ?? new Dictionary<string, string>();
            }
        }
        catch (Exception ex) when (!(forUpdate && ex is IOException))
        {
            Log.Error("secrets.json unreadable", ex);
        }

        return new Dictionary<string, string>();
    }

    /// <summary>Direct P/Invoke to crypt32 so no NuGet package is needed.</summary>
    private static class Dpapi
    {
        private const int CryptprotectUiForbidden = 0x1;

        public static byte[] Protect(byte[] data, byte[] entropy) => Run(data, entropy, protect: true);

        public static byte[] Unprotect(byte[] data, byte[] entropy) => Run(data, entropy, protect: false);

        private static byte[] Run(byte[] data, byte[] entropy, bool protect)
        {
            var dataHandle = GCHandle.Alloc(data, GCHandleType.Pinned);
            var entropyHandle = GCHandle.Alloc(entropy, GCHandleType.Pinned);
            var output = default(DataBlob);
            try
            {
                var input = new DataBlob { cbData = data.Length, pbData = dataHandle.AddrOfPinnedObject() };
                var ent = new DataBlob { cbData = entropy.Length, pbData = entropyHandle.AddrOfPinnedObject() };
                var ok = protect
                    ? CryptProtectData(ref input, "TalkDrop", ref ent, IntPtr.Zero, IntPtr.Zero, CryptprotectUiForbidden, ref output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref ent, IntPtr.Zero, IntPtr.Zero, CryptprotectUiForbidden, ref output);
                if (!ok)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally
            {
                if (output.pbData != IntPtr.Zero)
                {
                    LocalFree(output.pbData);
                }

                dataHandle.Free();
                entropyHandle.Free();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(
            ref DataBlob pDataIn, string szDataDescr, ref DataBlob pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(
            ref DataBlob pDataIn, IntPtr ppszDataDescr, ref DataBlob pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);
    }
}
