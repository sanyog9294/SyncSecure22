using System;

namespace SyncSecure22.Models
{
    public class DeviceConnection
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string ComputerName { get; set; } = "New Computer";
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 22;
        public string Protocol { get; set; } = "SFTP"; // "Local" or "SFTP"
        public string Username { get; set; } = "";
        public string EncryptedPassword { get; set; } = "";
        public string PrivateKeyPath { get; set; } = "";
        public bool IsLocal { get; set; } = false;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? LastConnected { get; set; }

        public override string ToString()
        {
            if (IsLocal) return "Local PC";
            return $"{ComputerName} ({Username}@{Host}:{Port})";
        }
    }
}

