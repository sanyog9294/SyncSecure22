using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using SyncSecure22.Models;

namespace SyncSecure22.Services
{
    /// <summary>
    /// Persistent device credential store implementing SyncSecure 22's 2-step DPAPI + App-Bound model
    /// with fail-closed corruption handling, explicit legacy-migration gating, atomic writes, and .bak recovery.
    /// </summary>
    public class DeviceManager
    {
        private static DeviceManager _instance;
        public static DeviceManager Instance => _instance ??= new DeviceManager();

        private readonly string _storageDir;
        private readonly string _storagePath;
        private readonly string _backupPath;
        private readonly object _fileLock = new();
        private readonly List<DeviceConnection> _devices = new();
        private bool _loadFailedPreserveOnDisk = false;

        public event Action DevicesChanged;

        public IReadOnlyList<DeviceConnection> Devices
        {
            get
            {
                lock (_fileLock)
                {
                    return new List<DeviceConnection>(_devices).AsReadOnly();
                }
            }
        }

        private DeviceManager()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _storageDir = Path.Combine(appData, "SyncSecure22");
            Directory.CreateDirectory(_storageDir);
            _storagePath = Path.Combine(_storageDir, "devices.json");
            _backupPath = Path.Combine(_storageDir, "devices.json.bak");
            LoadDevices();
        }

        private class StoredDeviceRecord
        {
            public string Id { get; set; } = "";
            public string EncryptedComputerName { get; set; } = "";
            public string EncryptedHost { get; set; } = "";
            public int Port { get; set; } = 22;
            public string Protocol { get; set; } = "SFTP";
            public string EncryptedUsername { get; set; } = "";
            public string EncryptedPassword { get; set; } = "";
            public string EncryptedPrivateKeyPath { get; set; } = "";
            public bool IsLocal { get; set; } = false;
            public DateTime CreatedAt { get; set; } = DateTime.Now;
            public DateTime? LastConnected { get; set; }

            // Legacy plaintext fields read only during explicitly confirmed migration; never serialized back
            public string ComputerName { get; set; }
            public string Host { get; set; }
            public string Username { get; set; }
            public string PrivateKeyPath { get; set; }
        }

        private static DeviceConnection CreateLocalPcEntry()
        {
            return new DeviceConnection
            {
                Id = "local_pc_primary",
                ComputerName = "Local PC",
                Host = "localhost",
                Port = 0,
                Protocol = "Local",
                Username = Environment.UserName,
                IsLocal = true,
                CreatedAt = DateTime.MinValue
            };
        }

        private void LoadDevices()
        {
            bool needsMigration = false;
            bool primaryFailed = false;
            bool loadedFromBackup = false;

            lock (_fileLock)
            {
                _devices.Clear();
                _devices.Add(CreateLocalPcEntry());
                _loadFailedPreserveOnDisk = false;

                List<DeviceConnection> loaded = null;
                if (File.Exists(_storagePath))
                {
                    if (!TryLoadFromFile(_storagePath, allowLegacyInteractivePrompt: true, out loaded, out needsMigration))
                    {
                        primaryFailed = true;
                        if (File.Exists(_backupPath) && TryLoadFromFile(_backupPath, allowLegacyInteractivePrompt: false, out loaded, out bool backupMigration))
                        {
                            loadedFromBackup = true;
                            needsMigration = backupMigration;
                        }
                        else
                        {
                            // Fail closed: preserve unreadable/corrupt storage files without overwriting or truncating .bak
                            _loadFailedPreserveOnDisk = true;
                        }
                    }
                }
                else if (File.Exists(_backupPath))
                {
                    if (TryLoadFromFile(_backupPath, allowLegacyInteractivePrompt: false, out loaded, out bool backupMigration))
                    {
                        loadedFromBackup = true;
                        needsMigration = backupMigration;
                    }
                    else
                    {
                        _loadFailedPreserveOnDisk = true;
                    }
                }

                if (loaded != null)
                {
                    foreach (var dev in loaded)
                    {
                        if (!dev.IsLocal)
                        {
                            _devices.Add(dev);
                        }
                    }
                }
            }

            if (_loadFailedPreserveOnDisk)
            {
                TryArchiveCorruptFile(_storagePath);
                if (Environment.UserInteractive && KnownHostsManager.IsInteractiveMode)
                {
                    MessageBox.Show(
                        "Saved device credentials could not be decrypted or verified and were quarantined.\n" +
                        "Check %APPDATA%\\SyncSecure22 for preserved .bak / .corrupt files.",
                        "Credential Store Integrity Warning",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
            else if (needsMigration || (primaryFailed && loadedFromBackup))
            {
                SaveDevices();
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

        private static bool TryLoadFromFile(string path, bool allowLegacyInteractivePrompt, out List<DeviceConnection> devices, out bool needsMigration)
        {
            devices = null;
            needsMigration = false;
            if (!File.Exists(path)) return false;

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
                if (!SecurityService.IsAppBoundPayload(rawContent) && allowLegacyInteractivePrompt && Environment.UserInteractive && KnownHostsManager.IsInteractiveMode)
                {
                    allowLegacy = MessageBox.Show(
                        "An un-enveloped legacy devices.json file was detected.\n\n" +
                        "Do you want to migrate it into the 2-step App-Bound DPAPI store? (Select No if unexpected.)",
                        "Legacy Credential Store Migration",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                }

                devices = DeserializeDevicesFromStorageContent(rawContent, out needsMigration, allowLegacyPlaintextMigration: allowLegacy);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed loading devices from '{path}': {ex.Message}");
                return false;
            }
        }

        public static List<DeviceConnection> DeserializeDevicesFromStorageContent(
            string rawContent,
            out bool needsMigration,
            bool allowLegacyPlaintextMigration = false)
        {
            needsMigration = false;
            string clean = rawContent.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');

            string json;
            if (SecurityService.IsAppBoundPayload(clean))
            {
                json = SecurityService.DecryptAppBound(clean);
            }
            else if (clean.StartsWith("[", StringComparison.Ordinal) || clean.StartsWith("{", StringComparison.Ordinal))
            {
                if (!allowLegacyPlaintextMigration)
                {
                    throw new CryptographicException("Unauthenticated legacy plaintext device store rejected without explicit migration consent.");
                }
                json = clean;
                needsMigration = true;
            }
            else
            {
                throw new CryptographicException("Unrecognized or corrupted SyncSecure22 device store format.");
            }

            var loaded = JsonSerializer.Deserialize<List<StoredDeviceRecord>>(json);
            var result = new List<DeviceConnection>();
            if (loaded == null) return result;

            foreach (var rec in loaded)
            {
                if (rec.IsLocal) continue;

                string name = DecryptOrMigrate(rec.EncryptedComputerName, rec.ComputerName, ref needsMigration, allowLegacyPlaintextMigration);
                string host = DecryptOrMigrate(rec.EncryptedHost, rec.Host, ref needsMigration, allowLegacyPlaintextMigration);
                string user = DecryptOrMigrate(rec.EncryptedUsername, rec.Username, ref needsMigration, allowLegacyPlaintextMigration);
                string keyPath = DecryptOrMigrate(rec.EncryptedPrivateKeyPath, rec.PrivateKeyPath, ref needsMigration, allowLegacyPlaintextMigration);

                // Verify EncryptedPassword decodes cleanly so DPAPI corruption fails closed instead of silently losing auth data
                if (!string.IsNullOrEmpty(rec.EncryptedPassword))
                {
                    _ = SecurityService.DecryptString(rec.EncryptedPassword);
                }

                result.Add(new DeviceConnection
                {
                    Id = string.IsNullOrWhiteSpace(rec.Id) ? Guid.NewGuid().ToString() : rec.Id,
                    ComputerName = string.IsNullOrWhiteSpace(name) ? "Remote Server" : name,
                    Host = host,
                    Port = rec.Port > 0 ? rec.Port : 22,
                    Protocol = string.IsNullOrWhiteSpace(rec.Protocol) ? "SFTP" : rec.Protocol,
                    Username = user,
                    EncryptedPassword = rec.EncryptedPassword ?? "",
                    PrivateKeyPath = keyPath,
                    IsLocal = false,
                    CreatedAt = rec.CreatedAt,
                    LastConnected = rec.LastConnected
                });
            }

            return result;
        }

        public static string SerializeDevicesToAppBound(IEnumerable<DeviceConnection> devices)
        {
            var toSave = new List<StoredDeviceRecord>();
            if (devices != null)
            {
                foreach (var dev in devices)
                {
                    if (dev == null || dev.IsLocal) continue;
                    toSave.Add(new StoredDeviceRecord
                    {
                        Id = dev.Id,
                        EncryptedComputerName = SecurityService.EncryptString(dev.ComputerName),
                        EncryptedHost = SecurityService.EncryptString(dev.Host),
                        Port = dev.Port,
                        Protocol = dev.Protocol,
                        EncryptedUsername = SecurityService.EncryptString(dev.Username),
                        EncryptedPassword = dev.EncryptedPassword ?? "",
                        EncryptedPrivateKeyPath = SecurityService.EncryptString(dev.PrivateKeyPath),
                        IsLocal = false,
                        CreatedAt = dev.CreatedAt,
                        LastConnected = dev.LastConnected
                    });
                }
            }

            string json = JsonSerializer.Serialize(toSave, new JsonSerializerOptions
            {
                WriteIndented = false,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            });

            return SecurityService.EncryptAppBound(json);
        }

        private static string DecryptOrMigrate(
            string encryptedValue,
            string legacyPlaintext,
            ref bool needsMigration,
            bool allowLegacyPlaintextMigration)
        {
            if (!string.IsNullOrEmpty(encryptedValue))
            {
                return SecurityService.DecryptString(encryptedValue);
            }

            if (!string.IsNullOrEmpty(legacyPlaintext))
            {
                if (!allowLegacyPlaintextMigration)
                {
                    throw new CryptographicException("Legacy plaintext field rejected without explicit migration approval.");
                }
                needsMigration = true;
                return legacyPlaintext;
            }

            return "";
        }

        public bool SaveDevices()
        {
            bool savedOk = false;
            lock (_fileLock)
            {
                try
                {
                    Directory.CreateDirectory(_storageDir);

                    string protectedPayload = SerializeDevicesToAppBound(_devices);
                    string tmpPath = _storagePath + ".tmp";

                    using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
                    {
                        writer.Write(protectedPayload);
                    }

                    if (!_loadFailedPreserveOnDisk && File.Exists(_storagePath))
                    {
                        try
                        {
                            File.Copy(_storagePath, _backupPath, overwrite: true);
                        }
                        catch { }
                    }

                    File.Move(tmpPath, _storagePath, overwrite: true);
                    _loadFailedPreserveOnDisk = false;
                    savedOk = true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed saving devices: {ex.Message}");
                }
            }

            if (savedOk)
            {
                DevicesChanged?.Invoke();
            }
            return savedOk;
        }

        public void AddDevice(DeviceConnection device)
        {
            if (device == null) return;
            lock (_fileLock)
            {
                _devices.Add(device);
            }
            SaveDevices();
        }

        public void UpdateDevice(DeviceConnection device)
        {
            if (device == null) return;
            bool updated = false;
            lock (_fileLock)
            {
                int index = _devices.FindIndex(d => d.Id == device.Id);
                if (index >= 0)
                {
                    _devices[index] = device;
                    updated = true;
                }
            }
            if (updated) SaveDevices();
        }

        public void DeleteDevice(string deviceId)
        {
            bool deleted = false;
            lock (_fileLock)
            {
                int index = _devices.FindIndex(d => d.Id == deviceId);
                if (index >= 0 && !_devices[index].IsLocal)
                {
                    _devices.RemoveAt(index);
                    deleted = true;
                }
            }
            if (deleted) SaveDevices();
        }

        public DeviceConnection GetDevice(string deviceId)
        {
            lock (_fileLock)
            {
                return _devices.Find(d => d.Id == deviceId);
            }
        }
    }
}
