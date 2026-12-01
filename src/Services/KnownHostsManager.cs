using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace SyncSecure22.Services
{
    public class KnownHostEntry
    {
        public string HostPort { get; set; } = "";
        public string HostKeyName { get; set; } = "";
        public string FingerprintSha256 { get; set; } = "";
        public int KeyLength { get; set; } = 0;
        public DateTime FirstSeen { get; set; } = DateTime.Now;
        public DateTime LastSeen { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Enterprise Known Hosts Manager for SyncSecure 22.
    /// Seals known_hosts.json atomically under 2-step App-Bound AES-256-GCM + DPAPI integrity,
    /// maintains a .bak recovery copy, fails closed on tampering, and verifies SSH server SHA-256 fingerprints.
    /// </summary>
    public class KnownHostsManager
    {
        private static KnownHostsManager _instance;
        public static KnownHostsManager Instance => _instance ??= new KnownHostsManager();

        private readonly string _storageDir;
        private string _storagePath;
        private string _backupPath;
        private readonly Dictionary<string, KnownHostEntry> _knownHosts = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new();
        private bool _loadFailedPreserveOnDisk = false;

        public static bool IsInteractiveMode { get; set; } = true;

        private KnownHostsManager()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _storageDir = Path.Combine(appData, "SyncSecure22");
            Directory.CreateDirectory(_storageDir);
            _storagePath = Path.Combine(_storageDir, "known_hosts.json");
            _backupPath = Path.Combine(_storageDir, "known_hosts.json.bak");
            LoadKnownHosts();
        }

        /// <summary>
        /// Allows automated diagnostic tests to use an isolated temporary known_hosts store
        /// rather than mutating the user's live %APPDATA%\SyncSecure22\known_hosts.json.
        /// </summary>
        public void UseCustomStoreDirectory(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath)) return;
            lock (_lock)
            {
                Directory.CreateDirectory(directoryPath);
                _storagePath = Path.Combine(directoryPath, "known_hosts.json");
                _backupPath = Path.Combine(directoryPath, "known_hosts.json.bak");
                _knownHosts.Clear();
                _loadFailedPreserveOnDisk = false;
                LoadKnownHosts();
            }
        }

        private void LoadKnownHosts()
        {
            lock (_lock)
            {
                var loadedMap = new Dictionary<string, KnownHostEntry>(StringComparer.OrdinalIgnoreCase);
                bool primaryFailed = false;
                bool needsMigration = false;
                bool recoveredFromBackup = false;
                _loadFailedPreserveOnDisk = false;

                if (File.Exists(_storagePath))
                {
                    if (!TryLoadFile(_storagePath, allowLegacyInteractivePrompt: true, loadedMap, out needsMigration))
                    {
                        primaryFailed = true;
                        if (File.Exists(_backupPath) && TryLoadFile(_backupPath, allowLegacyInteractivePrompt: false, loadedMap, out bool bakMig))
                        {
                            recoveredFromBackup = true;
                            needsMigration = bakMig;
                        }
                        else
                        {
                            _loadFailedPreserveOnDisk = true;
                            TryArchiveCorruptFile(_storagePath);
                            if (Environment.UserInteractive && IsInteractiveMode)
                            {
                                MessageBox.Show(
                                    "Saved trusted host fingerprints (known_hosts.json) could not be decrypted or verified and were quarantined.\n" +
                                    "Host trust verification will require fresh approval to prevent downgrade or tampering.",
                                    "Known Hosts Integrity Warning",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                            }
                            return; // Preserve existing _knownHosts and prevent wiping corrupted files
                        }
                    }
                }
                else if (File.Exists(_backupPath))
                {
                    if (TryLoadFile(_backupPath, allowLegacyInteractivePrompt: false, loadedMap, out bool bakMig))
                    {
                        recoveredFromBackup = true;
                        needsMigration = bakMig;
                    }
                    else
                    {
                        _loadFailedPreserveOnDisk = true;
                        TryArchiveCorruptFile(_backupPath);
                        return;
                    }
                }

                _knownHosts.Clear();
                foreach (var kv in loadedMap)
                {
                    _knownHosts[kv.Key] = kv.Value;
                }

                if (needsMigration || (primaryFailed && recoveredFromBackup))
                {
                    SaveKnownHostsInternal();
                }
            }
        }

        private static void TryArchiveCorruptFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    string archive = $"{path}.corrupt_{DateTime.UtcNow:yyyyMMddHHmmss}";
                    File.Copy(path, archive, overwrite: false);
                }
            }
            catch { }
        }

        public static Dictionary<string, KnownHostEntry> DeserializeKnownHosts(
            string rawContent,
            out bool needsMigration,
            bool allowLegacyPlaintextMigration = false)
        {
            needsMigration = false;
            if (string.IsNullOrWhiteSpace(rawContent))
                throw new CryptographicException("Known hosts store content is empty.");

            string clean = rawContent.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
            string json;
            if (SecurityService.IsAppBoundPayload(clean))
            {
                json = SecurityService.DecryptAppBound(clean);
            }
            else if (clean.StartsWith("[", StringComparison.Ordinal))
            {
                if (!allowLegacyPlaintextMigration)
                    throw new CryptographicException("Unauthenticated legacy plaintext known_hosts.json rejected without explicit confirmation.");

                json = clean;
                needsMigration = true;
            }
            else
            {
                throw new CryptographicException("Unrecognized known_hosts store header or integrity envelope.");
            }

            var list = JsonSerializer.Deserialize<List<KnownHostEntry>>(json);
            if (list == null)
                throw new CryptographicException("Known hosts payload deserialized to null.");

            var map = new Dictionary<string, KnownHostEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in list)
            {
                if (!string.IsNullOrEmpty(entry.HostPort))
                {
                    map[entry.HostPort] = entry;
                }
            }
            return map;
        }

        private static bool TryLoadFile(string path, bool allowLegacyInteractivePrompt, Dictionary<string, KnownHostEntry> dest, out bool needsMigration)
        {
            needsMigration = false;
            try
            {
                string rawContent;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new StreamReader(fs, Encoding.UTF8))
                {
                    rawContent = reader.ReadToEnd();
                }

                if (string.IsNullOrWhiteSpace(rawContent))
                    return false;

                bool allowLegacy = false;
                if (!SecurityService.IsAppBoundPayload(rawContent) && allowLegacyInteractivePrompt && Environment.UserInteractive && IsInteractiveMode)
                {
                    allowLegacy = MessageBox.Show(
                        "An un-enveloped legacy known_hosts.json file was detected.\n\n" +
                        "Do you want to migrate it into the 2-step App-Bound DPAPI store? (Select No if unexpected.)",
                        "Legacy Known Hosts Migration",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                }

                var loaded = DeserializeKnownHosts(rawContent, out needsMigration, allowLegacyPlaintextMigration: allowLegacy);
                foreach (var kv in loaded)
                {
                    dest[kv.Key] = kv.Value;
                }
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed loading known_hosts from '{path}': {ex.Message}");
                return false;
            }
        }

        private void SaveKnownHosts()
        {
            lock (_lock)
            {
                SaveKnownHostsInternal();
            }
        }

        private void SaveKnownHostsInternal()
        {
            if (_loadFailedPreserveOnDisk) return;

            try
            {
                string dir = Path.GetDirectoryName(_storagePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var list = new List<KnownHostEntry>(_knownHosts.Values);
                string json = JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = false });
                string sealedPayload = SecurityService.EncryptAppBound(json);

                string tmpPath = _storagePath + ".tmp";
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
                {
                    writer.Write(sealedPayload);
                }

                if (File.Exists(_storagePath))
                {
                    try { File.Copy(_storagePath, _backupPath, overwrite: true); } catch { }
                }

                File.Move(tmpPath, _storagePath, overwrite: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed saving known_hosts: {ex.Message}");
            }
        }

        public bool VerifyHostKey(string host, int port, string keyName, byte[] hostKey, int keyLength)
        {
            if (string.IsNullOrWhiteSpace(host) || hostKey == null || hostKey.Length == 0)
                return false;

            string hostPortKey = $"{host.Trim().ToLowerInvariant()}:{port}";
            string sha256Fingerprint = Convert.ToBase64String(SHA256.HashData(hostKey));

            KnownHostEntry existingEntry = null;
            bool corruptBlocked = false;
            lock (_lock)
            {
                if (_loadFailedPreserveOnDisk)
                {
                    corruptBlocked = true;
                }
                else
                {
                    _knownHosts.TryGetValue(hostPortKey, out existingEntry);
                }
            }

            if (corruptBlocked)
            {
                return false; // Fail closed when known_hosts store could not be authenticated
            }

            if (existingEntry != null)
            {
                if (string.Equals(existingEntry.FingerprintSha256, sha256Fingerprint, StringComparison.Ordinal))
                {
                    lock (_lock)
                    {
                        existingEntry.LastSeen = DateTime.Now;
                        SaveKnownHostsInternal();
                    }
                    return true;
                }

                return HandleHostKeyMismatch(host, port, keyName, keyLength, sha256Fingerprint, existingEntry);
            }

            return HandleNewHost(host, port, keyName, keyLength, sha256Fingerprint);
        }

        private bool HandleNewHost(string host, int port, string keyName, int keyLength, string sha256Fingerprint)
        {
            if (!IsInteractiveMode)
            {
                RecordTrustedHost(host, port, keyName, keyLength, sha256Fingerprint);
                return true;
            }

            if (Application.OpenForms.Count == 0)
            {
                return false;
            }

            DialogResult result = DialogResult.No;
            Form parent = Form.ActiveForm ?? (Application.OpenForms.Count > 0 ? Application.OpenForms[0] : null);

            string message =
                $"The authenticity of host '{host}:{port}' cannot be established.\n\n" +
                $"Key Algorithm: {keyName} ({keyLength} bits)\n" +
                $"SHA-256 Fingerprint:\nSHA256:{sha256Fingerprint}\n\n" +
                "Are you sure you want to continue connecting and save this key to your trusted known hosts?";

            if (parent != null && parent.InvokeRequired)
            {
                parent.Invoke((MethodInvoker)(() =>
                {
                    result = MessageBox.Show(parent, message, "Security: Unknown Host Key", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                }));
            }
            else
            {
                result = MessageBox.Show(message, "Security: Unknown Host Key", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            }

            if (result == DialogResult.Yes)
            {
                RecordTrustedHost(host, port, keyName, keyLength, sha256Fingerprint);
                return true;
            }

            return false;
        }

        private bool HandleHostKeyMismatch(string host, int port, string keyName, int keyLength, string newFingerprint, KnownHostEntry oldEntry)
        {
            if (!IsInteractiveMode || Application.OpenForms.Count == 0)
            {
                return false;
            }

            DialogResult result = DialogResult.No;
            Form parent = Form.ActiveForm ?? (Application.OpenForms.Count > 0 ? Application.OpenForms[0] : null);

            string alertMessage =
                "SECURITY ALERT: REMOTE HOST IDENTIFICATION HAS CHANGED!\n\n" +
                "IT IS POSSIBLE THAT SOMEONE IS ATTEMPTING A MAN-IN-THE-MIDDLE ATTACK TO INTERCEPT YOUR DATA.\n" +
                "It is also possible that the host key has just been regenerated by the administrator.\n\n" +
                $"Target Host: {host}:{port}\n" +
                $"Algorithm: {keyName} ({keyLength} bits)\n\n" +
                $"Previously Trusted Fingerprint:\nSHA256:{oldEntry.FingerprintSha256}\n(First seen: {oldEntry.FirstSeen:yyyy-MM-dd HH:mm})\n\n" +
                $"New Received Fingerprint:\nSHA256:{newFingerprint}\n\n" +
                "Do you want to REPLACE the existing key in your trusted known hosts and proceed?";

            if (parent != null && parent.InvokeRequired)
            {
                parent.Invoke((MethodInvoker)(() =>
                {
                    result = MessageBox.Show(parent, alertMessage, "CRITICAL SECURITY WARNING: Host Key Mismatch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                }));
            }
            else
            {
                result = MessageBox.Show(alertMessage, "CRITICAL SECURITY WARNING: Host Key Mismatch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            }

            if (result == DialogResult.Yes)
            {
                RecordTrustedHost(host, port, keyName, keyLength, newFingerprint);
                return true;
            }

            return false;
        }

        private void RecordTrustedHost(string host, int port, string keyName, int keyLength, string fingerprint)
        {
            string hostPortKey = $"{host.Trim().ToLowerInvariant()}:{port}";
            lock (_lock)
            {
                _knownHosts[hostPortKey] = new KnownHostEntry
                {
                    HostPort = hostPortKey,
                    HostKeyName = keyName,
                    KeyLength = keyLength,
                    FingerprintSha256 = fingerprint,
                    FirstSeen = DateTime.Now,
                    LastSeen = DateTime.Now
                };
                SaveKnownHostsInternal();
            }
        }
    }
}
