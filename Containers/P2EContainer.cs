/*
    Encrypted container format reader/writer (P2E2 legacy, P2E3 current).
    - Used by AccountManager, SettingsService, and ContactManager.
*/
using System.IO;

using Zer0Talk.Services;

namespace Zer0Talk.Containers
{
    public class P2EContainer
    {
        private readonly EncryptionService _encryption = new();

        // Save raw bytes to an encrypted .p2e file
        public void SaveFile(string path, byte[] rawData, string passphrase)
        {
            var cipher = _encryption.Encrypt(rawData, passphrase);
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath)!;
            Directory.CreateDirectory(directory);
            var tempPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{System.Guid.NewGuid():N}.tmp");

            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    stream.Write(cipher, 0, cipher.Length);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(tempPath, fullPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        // Load and decrypt raw bytes from an encrypted .p2e file
        public byte[] LoadFile(string path, string passphrase)
        {
            var cipher = File.ReadAllBytes(path);
            return _encryption.Decrypt(cipher, passphrase);
        }
    }
}
