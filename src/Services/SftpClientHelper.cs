using System;
using System.IO;
using System.Runtime.CompilerServices;
using Renci.SshNet;
using SyncSecure22.Models;

namespace SyncSecure22.Services
{
    public sealed class HostKeyRejectedException : Exception
    {
        public HostKeyRejectedException(string message, Exception innerException = null)
            : base(message, innerException)
        {
        }
    }

    public static class SftpClientHelper
    {
        private static readonly ConditionalWeakTable<SftpClient, StrongBox<bool>> _hostKeyRejectedFlags = new();

        public static bool IsHostKeyRejected(Exception ex)
        {
            while (ex != null)
            {
                if (ex is HostKeyRejectedException) return true;
                ex = ex.InnerException;
            }
            return false;
        }

        public static SftpClient CreateClient(DeviceConnection device)
        {
            if (device == null || device.IsLocal) return null;

            ConnectionInfo connInfo;
            string plainPass = SecurityService.DecryptString(device.EncryptedPassword);

            if (!string.IsNullOrWhiteSpace(device.PrivateKeyPath))
            {
                if (!File.Exists(device.PrivateKeyPath))
                {
                    throw new FileNotFoundException(
                        $"Configured SSH private key file was not found: '{device.PrivateKeyPath}'. Key authentication fails closed instead of falling back to password authentication.",
                        device.PrivateKeyPath);
                }

                var keyFile = string.IsNullOrEmpty(plainPass)
                    ? new PrivateKeyFile(device.PrivateKeyPath)
                    : new PrivateKeyFile(device.PrivateKeyPath, plainPass);

                var authMethod = new PrivateKeyAuthenticationMethod(device.Username, keyFile);
                connInfo = new ConnectionInfo(device.Host, device.Port, device.Username, authMethod);
            }
            else
            {
                var authMethod = new PasswordAuthenticationMethod(device.Username, plainPass);
                connInfo = new ConnectionInfo(device.Host, device.Port, device.Username, authMethod);
            }

            connInfo.Timeout = TimeSpan.FromSeconds(15);
            var client = new SftpClient(connInfo);
            var rejectedBox = _hostKeyRejectedFlags.GetOrCreateValue(client);

            client.HostKeyReceived += (sender, e) =>
            {
                bool trusted = KnownHostsManager.Instance.VerifyHostKey(
                    device.Host,
                    device.Port,
                    e.HostKeyName,
                    e.HostKey,
                    e.KeyLength);
                e.CanTrust = trusted;
                if (!trusted)
                {
                    rejectedBox.Value = true;
                }
            };
            return client;
        }

        public static void ConnectVerified(SftpClient client)
        {
            if (client == null) throw new ArgumentNullException(nameof(client));
            if (_hostKeyRejectedFlags.TryGetValue(client, out var box))
            {
                box.Value = false;
            }

            try
            {
                client.Connect();
            }
            catch (Exception ex) when (_hostKeyRejectedFlags.TryGetValue(client, out var rejected) && rejected.Value)
            {
                throw new HostKeyRejectedException("SSH host key verification failed or was rejected.", ex);
            }
        }

        public static (bool Success, string Message) TestConnection(DeviceConnection device)
        {
            if (device == null || device.IsLocal)
                return (true, "Local PC is always connected.");

            try
            {
                using var client = CreateClient(device);
                ConnectVerified(client);
                string banner = client.ConnectionInfo.ServerVersion;
                client.Disconnect();
                return (true, $"Successfully connected to SFTP! Server: {banner}");
            }
            catch (Exception ex)
            {
                return (false, $"Connection failed: {ex.Message}");
            }
        }

        public static bool IsPathNotFoundException(Exception ex)
        {
            while (ex != null)
            {
                if (ex is FileNotFoundException ||
                    ex is DirectoryNotFoundException ||
                    ex is Renci.SshNet.Common.SftpPathNotFoundException)
                {
                    return true;
                }

                string msg = ex.Message ?? "";
                if (msg.IndexOf("No such file", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("File not found", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("Path not found", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("cannot find the path", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("SSH_FX_NO_SUCH_FILE", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                ex = ex.InnerException;
            }
            return false;
        }

        public static string GetParentDirectoryNormalized(string path, bool isLocal)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            if (isLocal)
            {
                return (Path.GetDirectoryName(path) ?? "").TrimEnd('\\', '/');
            }

            string normalized = path.Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrEmpty(normalized)) return "/";
            int lastSlash = normalized.LastIndexOf('/');
            if (lastSlash < 0) return "";
            if (lastSlash == 0) return "/";
            return normalized.Substring(0, lastSlash);
        }

        public static string BuildUniqueCopyName(string originalName, bool isDirectory, Func<string, bool> existsPredicate)
        {
            string nameWithoutExt = isDirectory ? originalName : Path.GetFileNameWithoutExtension(originalName);
            string ext = isDirectory ? "" : Path.GetExtension(originalName);
            string candidate = $"{nameWithoutExt} - Copy{ext}";
            if (existsPredicate == null || !existsPredicate(candidate))
            {
                return candidate;
            }

            int idx = 2;
            while (idx < 1000)
            {
                string nextCandidate = $"{nameWithoutExt} - Copy ({idx}){ext}";
                if (!existsPredicate(nextCandidate))
                {
                    return nextCandidate;
                }
                idx++;
            }
            return $"{nameWithoutExt} - Copy ({DateTime.UtcNow.Ticks}){ext}";
        }

        public static void DeleteRemotePathRecursive(SftpClient client, string remotePath, int depth = 0)
        {
            if (client == null || string.IsNullOrWhiteSpace(remotePath)) return;
            if (depth > 64)
            {
                throw new InvalidOperationException($"Maximum recursion depth exceeded while deleting '{remotePath}'.");
            }

            string normalized = remotePath.Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrEmpty(normalized) || normalized == "/")
            {
                throw new InvalidOperationException("Refusing to recursively delete root directory.");
            }

            // On entry, prefer SSH_FXP_READDIR from parent directory so symlinks are never dereferenced.
            bool? isSymlink = null;
            bool? isDirectory = null;
            try
            {
                string parent = GetParentDirectoryNormalized(normalized, isLocal: false);
                if (string.IsNullOrEmpty(parent)) parent = "/";
                int lastSlash = normalized.LastIndexOf('/');
                string leafName = lastSlash >= 0 ? normalized.Substring(lastSlash + 1) : normalized;

                foreach (var entry in client.ListDirectory(parent))
                {
                    if (string.Equals(entry.Name, leafName, StringComparison.Ordinal))
                    {
                        isSymlink = entry.IsSymbolicLink;
                        isDirectory = entry.IsDirectory;
                        break;
                    }
                }
            }
            catch
            {
                // Parent directory may be non-listable (e.g., restricted root); inspect direct handle below.
            }

            if (!isDirectory.HasValue)
            {
                throw new UnauthorizedAccessException($"Cannot safely verify symlink status for '{normalized}' because parent directory could not be enumerated.");
            }

            if (isSymlink == true || isDirectory == false)
            {
                client.DeleteFile(normalized);
                return;
            }

            foreach (var entry in client.ListDirectory(normalized))
            {
                if (entry.Name == "." || entry.Name == "..") continue;

                if (entry.IsSymbolicLink || !entry.IsDirectory)
                {
                    client.DeleteFile(entry.FullName);
                }
                else
                {
                    DeleteRemotePathRecursive(client, entry.FullName, depth + 1);
                }
            }

            client.DeleteDirectory(normalized);
        }

        public static void DeleteItem(DeviceConnection device, FileItemInfo item, SftpClient existingClient = null)
        {
            if (device == null || item == null || item.IsParentDirectory) return;

            if (device.IsLocal)
            {
                if (item.IsDirectory)
                {
                    if (Directory.Exists(item.FullPath))
                    {
                        var attrs = File.GetAttributes(item.FullPath);
                        if ((attrs & FileAttributes.ReparsePoint) != 0)
                        {
                            Directory.Delete(item.FullPath, recursive: false);
                        }
                        else
                        {
                            Directory.Delete(item.FullPath, recursive: true);
                        }
                    }
                }
                else if (File.Exists(item.FullPath))
                {
                    File.Delete(item.FullPath);
                }
                return;
            }

            if (existingClient != null && existingClient.IsConnected)
            {
                DeleteRemotePathRecursive(existingClient, item.FullPath);
                return;
            }

            using var tempClient = CreateClient(device);
            ConnectVerified(tempClient);
            try
            {
                DeleteRemotePathRecursive(tempClient, item.FullPath);
            }
            finally
            {
                try { tempClient.Disconnect(); } catch { }
            }
        }
    }
}
