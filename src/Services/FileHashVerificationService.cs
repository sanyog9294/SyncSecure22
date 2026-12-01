using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Renci.SshNet;

namespace SyncSecure22.Services
{
    public static class FileHashVerificationService
    {
        public static bool ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                int bytesRead = stream.Read(buffer, offset + totalRead, count - totalRead);
                if (bytesRead <= 0) break;
                totalRead += bytesRead;
            }
            return totalRead == count;
        }

        private static (byte[] Hash, long TotalBytesRead) ComputeStreamSha256(
            Stream stream,
            long maxBytesToRead = -1,
            CancellationToken cancellationToken = default)
        {
            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[128 * 1024];
            long totalRead = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int toRead = buffer.Length;
                if (maxBytesToRead >= 0)
                {
                    long remaining = maxBytesToRead - totalRead;
                    if (remaining <= 0) break;
                    if (remaining < toRead) toRead = (int)remaining;
                }

                int bytesRead = stream.Read(buffer, 0, toRead);
                if (bytesRead <= 0) break;

                sha256.AppendData(buffer, 0, bytesRead);
                totalRead += bytesRead;
            }

            return (sha256.GetHashAndReset(), totalRead);
        }

        public static bool VerifyLocalVsLocal(
            string srcPath,
            string dstPath,
            long expectedSize,
            CancellationToken cancellationToken = default,
            bool verifySameName = true)
        {
            try
            {
                if (verifySameName)
                {
                    string srcName = Path.GetFileName(srcPath);
                    string dstName = Path.GetFileName(dstPath);
                    if (!string.Equals(srcName, dstName, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                using var s1 = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var s2 = new FileStream(dstPath, FileMode.Open, FileAccess.Read, FileShare.Read);

                var (h1, len1) = ComputeStreamSha256(s1, -1, cancellationToken);
                var (h2, len2) = ComputeStreamSha256(s2, -1, cancellationToken);

                if (expectedSize >= 0 && (len1 != expectedSize || len2 != expectedSize))
                    return false;

                return len1 == len2 && CryptographicOperations.FixedTimeEquals(h1, h2);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"VerifyLocalVsLocal error: {ex.Message}");
                return false;
            }
        }

        public static bool VerifyLocalVsRemote(
            string localPath,
            SftpClient sftp,
            string remotePath,
            long expectedSize,
            CancellationToken cancellationToken = default,
            bool verifySameName = true)
        {
            try
            {
                if (verifySameName)
                {
                    string localName = Path.GetFileName(localPath);
                    string remoteName = Path.GetFileName(remotePath.Replace('\\', '/'));
                    if (!string.Equals(localName, remoteName, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                (byte[] localHash, long localLen) localRes;
                using (var localStream = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    localRes = ComputeStreamSha256(localStream, -1, cancellationToken);
                }

                (byte[] remoteHash, long remoteLen) remoteRes;
                using (var remoteStream = sftp.OpenRead(remotePath))
                {
                    remoteRes = ComputeStreamSha256(remoteStream, -1, cancellationToken);
                }

                if (expectedSize >= 0 && (localRes.localLen != expectedSize || remoteRes.remoteLen != expectedSize))
                    return false;

                return localRes.localLen == remoteRes.remoteLen &&
                       CryptographicOperations.FixedTimeEquals(localRes.localHash, remoteRes.remoteHash);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"VerifyLocalVsRemote error: {ex.Message}");
                return false;
            }
        }

        public static bool VerifyRemoteVsRemote(
            SftpClient srcSftp,
            string srcRemotePath,
            SftpClient dstSftp,
            string dstRemotePath,
            long expectedSize,
            CancellationToken cancellationToken = default,
            bool verifySameName = true)
        {
            try
            {
                if (verifySameName)
                {
                    string srcName = Path.GetFileName(srcRemotePath.Replace('\\', '/'));
                    string dstName = Path.GetFileName(dstRemotePath.Replace('\\', '/'));
                    if (!string.Equals(srcName, dstName, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                (byte[] h1, long len1) r1;
                (byte[] h2, long len2) r2;
                using (var s1 = srcSftp.OpenRead(srcRemotePath))
                    r1 = ComputeStreamSha256(s1, -1, cancellationToken);
                using (var s2 = dstSftp.OpenRead(dstRemotePath))
                    r2 = ComputeStreamSha256(s2, -1, cancellationToken);

                if (expectedSize >= 0 && (r1.len1 != expectedSize || r2.len2 != expectedSize))
                    return false;

                return r1.len1 == r2.len2 && CryptographicOperations.FixedTimeEquals(r1.h1, r2.h2);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"VerifyRemoteVsRemote error: {ex.Message}");
                return false;
            }
        }
    }
}
