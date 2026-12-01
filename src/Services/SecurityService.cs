using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace SyncSecure22.Services
{
    /// <summary>
    /// Dual-layer credential and storage encryption service matching RDP Shadow's 2-step DPAPI architecture:
    /// Step 1 (Per-field): Windows DPAPI (CurrentUser + entropy) isolates credentials per Windows user account.
    /// Step 2 (Storage envelope): App-Bound AES-256-GCM (bound to MachineGuid, User SID, and App Identity)
    /// wrapped inside Windows DPAPI (CurrentUser) protects persisted storage against tampering and offline extraction.
    /// Note: User-mode CurrentUser DPAPI provides OS user-account and offline-disk isolation, not same-user
    /// co-resident process isolation.
    /// </summary>
    public static class SecurityService
    {
        private static readonly byte[] FieldEntropy = Encoding.UTF8.GetBytes("SyncSecure22_Entropy_Key_#2026");
        private static readonly byte[] AppBoundEnvelopeEntropy = Encoding.UTF8.GetBytes("SyncSecure22_AppBound_Envelope_Salt_#2026");

        public const string AppBoundHeader = "SS22_APPBOUND_V1:";
        private const string AppGuid = "8c9e3f14-2a7b-4f88-9d2e-61a5b4e29c10";
        private const string AppIdentity = "SyncSecure22_AppBound_ProcessGuard_2026";
        private const int GcmNonceSize = 12;
        private const int GcmTagSize = 16;

        public static string EncryptString(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return "";
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            try
            {
                byte[] cipherBytes = ProtectedData.Protect(plainBytes, FieldEntropy, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(cipherBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plainBytes);
            }
        }

        public static string DecryptString(string cipherText)
        {
            if (string.IsNullOrEmpty(cipherText)) return "";
            byte[] cipherBytes = Convert.FromBase64String(cipherText);
            byte[] plainBytes = ProtectedData.Unprotect(cipherBytes, FieldEntropy, DataProtectionScope.CurrentUser);
            try
            {
                return Encoding.UTF8.GetString(plainBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plainBytes);
            }
        }

        public static bool IsAppBoundPayload(string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return false;
            string trimmed = content.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
            return trimmed.StartsWith(AppBoundHeader, StringComparison.Ordinal);
        }

        public static string EncryptAppBound(string rawText)
        {
            if (string.IsNullOrEmpty(rawText)) return string.Empty;

            byte[] key = GetAppBoundKey();
            byte[] plainBytes = Encoding.UTF8.GetBytes(rawText);
            byte[] nonce = new byte[GcmNonceSize];
            byte[] cipherText = new byte[plainBytes.Length];
            byte[] tag = new byte[GcmTagSize];
            byte[] packedLayer1 = new byte[GcmNonceSize + GcmTagSize + cipherText.Length];

            try
            {
                RandomNumberGenerator.Fill(nonce);

                using (var aesGcm = new AesGcm(key, GcmTagSize))
                {
                    aesGcm.Encrypt(nonce, plainBytes, cipherText, tag);
                }

                Buffer.BlockCopy(nonce, 0, packedLayer1, 0, GcmNonceSize);
                Buffer.BlockCopy(tag, 0, packedLayer1, GcmNonceSize, GcmTagSize);
                Buffer.BlockCopy(cipherText, 0, packedLayer1, GcmNonceSize + GcmTagSize, cipherText.Length);

                byte[] dpapiProtected = ProtectedData.Protect(packedLayer1, AppBoundEnvelopeEntropy, DataProtectionScope.CurrentUser);
                return AppBoundHeader + Convert.ToBase64String(dpapiProtected);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plainBytes);
                CryptographicOperations.ZeroMemory(packedLayer1);
            }
        }

        public static string DecryptAppBound(string encryptedPayload)
        {
            if (string.IsNullOrWhiteSpace(encryptedPayload))
                throw new CryptographicException("Empty encrypted payload.");

            string clean = encryptedPayload.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
            if (!clean.StartsWith(AppBoundHeader, StringComparison.Ordinal))
                throw new CryptographicException("Unrecognized App-Bound storage header.");

            string base64 = clean.Substring(AppBoundHeader.Length).Trim();
            byte[] dpapiBytes = Convert.FromBase64String(base64);

            byte[] packedLayer1 = ProtectedData.Unprotect(dpapiBytes, AppBoundEnvelopeEntropy, DataProtectionScope.CurrentUser);
            byte[] key = GetAppBoundKey();

            try
            {
                if (packedLayer1.Length < GcmNonceSize + GcmTagSize)
                    throw new CryptographicException("Truncated App-Bound cipher payload.");

                byte[] nonce = new byte[GcmNonceSize];
                byte[] tag = new byte[GcmTagSize];
                int cipherLen = packedLayer1.Length - GcmNonceSize - GcmTagSize;
                byte[] cipherText = new byte[cipherLen];
                byte[] plainBytes = new byte[cipherLen];

                try
                {
                    Buffer.BlockCopy(packedLayer1, 0, nonce, 0, GcmNonceSize);
                    Buffer.BlockCopy(packedLayer1, GcmNonceSize, tag, 0, GcmTagSize);
                    Buffer.BlockCopy(packedLayer1, GcmNonceSize + GcmTagSize, cipherText, 0, cipherLen);

                    using (var aesGcm = new AesGcm(key, GcmTagSize))
                    {
                        aesGcm.Decrypt(nonce, cipherText, tag, plainBytes);
                    }

                    return Encoding.UTF8.GetString(plainBytes);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plainBytes);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(packedLayer1);
            }
        }

        private static byte[] GetAppBoundKey()
        {
            string machineGuid;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                machineGuid = key?.GetValue("MachineGuid")?.ToString();
            }
            catch (Exception ex)
            {
                throw new CryptographicException("Unable to read Windows MachineGuid for App-Bound key derivation.", ex);
            }

            string userSid;
            try
            {
                userSid = WindowsIdentity.GetCurrent().User?.Value;
            }
            catch (Exception ex)
            {
                throw new CryptographicException("Unable to resolve current Windows User SID for App-Bound key derivation.", ex);
            }

            if (string.IsNullOrWhiteSpace(machineGuid) || string.IsNullOrWhiteSpace(userSid))
            {
                throw new CryptographicException("MachineGuid or Windows User SID is missing; failing closed for App-Bound key derivation.");
            }

            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            AppendPart(hasher, machineGuid);
            hasher.AppendData(new[] { (byte)':' });
            AppendPart(hasher, userSid);
            hasher.AppendData(new[] { (byte)':' });
            AppendPart(hasher, AppGuid);
            hasher.AppendData(new[] { (byte)':' });
            AppendPart(hasher, AppIdentity);
            return hasher.GetHashAndReset();
        }

        private static void AppendPart(IncrementalHash hasher, string value)
        {
            byte[] buf = Encoding.UTF8.GetBytes(value);
            try
            {
                hasher.AppendData(buf);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(buf);
            }
        }
    }
}
