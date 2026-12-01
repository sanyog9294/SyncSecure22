using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Sftp;
using SyncSecure22.Models;

namespace SyncSecure22.Services
{
    public class ResilientTransferEngine
    {
        private static ResilientTransferEngine _instance;
        public static ResilientTransferEngine Instance => _instance ??= new ResilientTransferEngine();

        private readonly ConcurrentQueue<TransferTask> _queue = new ConcurrentQueue<TransferTask>();
        private readonly List<TransferTask> _allTasks = new List<TransferTask>();
        private readonly object _lock = new object();
        private readonly Dictionary<string, SftpClient> _clientPool = new Dictionary<string, SftpClient>();
        private bool _isRunning = false;
        private Task _workerLoopTask = null;
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private CancellationTokenSource _currentTaskCts;
        private TransferTask _currentRunningTask;
        private bool _isSkippingCurrent = false;

        public TransferTask CurrentRunningTask => _currentRunningTask;
        public bool HasActiveTransfers => _isRunning || _currentRunningTask != null || !_queue.IsEmpty;

        public event Action<TransferTask> TaskAdded;
        public event Action<TransferTask> TaskProgress;
        public event Action<TransferTask> TaskCompleted;
        public event Action<TransferTask> TaskStatusChanged;
        public event Action<TransferTask, Exception> TaskFailed;
        public event Action<TransferTask> TaskSkipped;
        public event Action AllTransfersCancelled;

        public const string IncompleteFileExtension = ".syncpart";

        public static bool IsPermissionDeniedException(Exception ex)
        {
            while (ex != null)
            {
                if (ex is UnauthorizedAccessException ||
                    ex is Renci.SshNet.Common.SftpPermissionDeniedException)
                {
                    return true;
                }

                string msg = ex.Message ?? "";
                if (msg.IndexOf("Permission denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("Access denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("SSH_FX_PERMISSION_DENIED", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    msg.IndexOf("not permitted", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                ex = ex.InnerException;
            }
            return false;
        }

        public IReadOnlyList<TransferTask> AllTasks
        {
            get
            {
                lock (_lock)
                {
                    return new List<TransferTask>(_allTasks);
                }
            }
        }

        private ResilientTransferEngine()
        {
            StartWorker();
        }

        public void EnqueueTransfer(
            DeviceConnection srcDev,
            string srcPath,
            DeviceConnection dstDev,
            string dstPath,
            bool isDir = false,
            int fileIndex = 1,
            int totalFiles = 1,
            long fileSize = 0,
            string batchId = "",
            long batchTotalBytes = 0)
        {
            string queueMsg;
            if (totalFiles > 1)
            {
                queueMsg = $"Queued ({fileIndex} of {totalFiles})";
            }
            else
            {
                queueMsg = (!srcDev.IsLocal || !dstDev.IsLocal) ? "Queued in LFTP Engine" : "Queued for Transfer";
            }

            var task = new TransferTask
            {
                SourceDevice = srcDev,
                SourcePath = srcPath,
                SourceIsRemote = !srcDev.IsLocal,
                DestinationDevice = dstDev,
                DestinationPath = dstPath,
                DestinationIsRemote = !dstDev.IsLocal,
                IsDirectory = isDir,
                TotalBytes = fileSize,
                FileIndex = fileIndex,
                TotalFiles = totalFiles,
                BatchId = batchId,
                BatchTotalBytes = batchTotalBytes,
                Status = TransferStatus.Queued,
                StatusMessage = queueMsg
            };

            lock (_lock)
            {
                _allTasks.Add(task);
            }

            _queue.Enqueue(task);
            TaskAdded?.Invoke(task);
            StartWorker();
        }

        private SftpClient GetOrCreateClient(DeviceConnection dev)
        {
            if (dev == null || dev.IsLocal) return null;

            lock (_lock)
            {
                if (_clientPool.TryGetValue(dev.Id, out var existing))
                {
                    if (existing != null && existing.IsConnected)
                    {
                        return existing;
                    }
                    _clientPool.Remove(dev.Id);
                    Task.Run(() => { try { existing?.Dispose(); } catch { } });
                }
            }

            // Connect OUTSIDE _lock so slow handshakes and KnownHosts UI prompts never deadlock UI Cancel/Skip actions
            var client = SftpClientHelper.CreateClient(dev);
            if (client == null) return null;

            try
            {
                client.BufferSize = 64 * 1024;
                SftpClientHelper.ConnectVerified(client);
            }
            catch
            {
                try { client.Dispose(); } catch { }
                throw;
            }

            lock (_lock)
            {
                if (_clientPool.TryGetValue(dev.Id, out var raced) && raced != null && raced.IsConnected)
                {
                    Task.Run(() =>
                    {
                        try { client.Disconnect(); } catch { }
                        try { client.Dispose(); } catch { }
                    });
                    return raced;
                }
                _clientPool[dev.Id] = client;
                return client;
            }
        }

        private void InvalidateClient(DeviceConnection dev)
        {
            if (dev == null || dev.IsLocal) return;

            SftpClient clientToDispose = null;
            lock (_lock)
            {
                if (_clientPool.TryGetValue(dev.Id, out var existing))
                {
                    clientToDispose = existing;
                    _clientPool.Remove(dev.Id);
                }
            }

            if (clientToDispose != null)
            {
                // Never block the caller or lock if network/socket is dead
                Task.Run(() =>
                {
                    try { clientToDispose.Dispose(); } catch { }
                });
            }
        }

        private void CloseAllPooledClients()
        {
            List<SftpClient> clientsToDispose;
            lock (_lock)
            {
                clientsToDispose = new List<SftpClient>(_clientPool.Values);
                _clientPool.Clear();
            }

            // Dispose sockets asynchronously in background so callers and UI never hang
            Task.Run(() =>
            {
                foreach (var client in clientsToDispose)
                {
                    try { client.Dispose(); } catch { }
                }
            });
        }

        private void StartWorker()
        {
            lock (_lock)
            {
                if (_workerLoopTask != null && !_workerLoopTask.IsCompleted)
                {
                    return;
                }
                _isRunning = true;
                _workerLoopTask = Task.Run(WorkerLoopAsync);
            }
        }

        private async Task WorkerLoopAsync()
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                TransferTask task = null;
                lock (_lock)
                {
                    if (!_queue.TryDequeue(out task))
                    {
                        _isRunning = false;
                        break;
                    }
                }

                if (task != null)
                {
                    try
                    {
                        await ProcessTransferTaskAsync(task, _cts.Token);
                    }
                    catch (Exception ex)
                    {
                        try
                        {
                            task.Status = TransferStatus.Failed;
                            task.StatusMessage = $"Failed: {ex.Message}";
                            TaskStatusChanged?.Invoke(task);
                            TaskFailed?.Invoke(task, ex);
                        }
                        catch { }
                    }
                }
            }

            lock (_lock)
            {
                _isRunning = false;
            }
        }

        public void SkipCurrentFile()
        {
            CancellationTokenSource toCancel = null;
            lock (_lock)
            {
                if (_currentRunningTask != null && _currentTaskCts != null && !_currentTaskCts.IsCancellationRequested)
                {
                    _isSkippingCurrent = true;
                    _currentRunningTask.Status = TransferStatus.Skipped;
                    _currentRunningTask.StatusMessage = "⏭ Skipped by user";
                    toCancel = _currentTaskCts;
                }
            }
            try { toCancel?.Cancel(); } catch { }
        }

        public void CancelAllTransfers()
        {
            var remainingTasks = new List<TransferTask>();
            CancellationTokenSource toCancel = null;

            lock (_lock)
            {
                // 1. Drain the queue so no more tasks run
                while (_queue.TryDequeue(out var t))
                {
                    t.Status = TransferStatus.Cancelled;
                    t.StatusMessage = "🛑 Cancelled by user";
                    remainingTasks.Add(t);
                }

                // 2. Abort current running task
                if (_currentRunningTask != null)
                {
                    _currentRunningTask.Status = TransferStatus.Cancelled;
                    _currentRunningTask.StatusMessage = "🛑 Cancelled by user";
                    toCancel = _currentTaskCts;
                }
            }

            // Immediately trigger cancellation token outside of lock
            try { toCancel?.Cancel(); } catch { }

            foreach (var t in remainingTasks)
            {
                TaskStatusChanged?.Invoke(t);
            }

            AllTransfersCancelled?.Invoke();
        }

        public void Shutdown()
        {
            try { CancelAllTransfers(); } catch { }
            try { _cts?.Cancel(); } catch { }
            CloseAllPooledClients();
        }

        private async Task ProcessTransferTaskAsync(TransferTask task, CancellationToken workerCt)
        {
            CancellationTokenSource taskCts;
            lock (_lock)
            {
                _currentRunningTask = task;
                _currentTaskCts = CancellationTokenSource.CreateLinkedTokenSource(workerCt);
                taskCts = _currentTaskCts;
                _isSkippingCurrent = false;
            }

            var ct = taskCts.Token;

            task.Status = TransferStatus.Transferring;
            task.StatusMessage = "Analyzing transfer...";
            TaskStatusChanged?.Invoke(task);

            try
            {
                if (!task.SourceIsRemote && !task.DestinationIsRemote)
                {
                    // === NORMAL LOCAL-TO-LOCAL TRANSFER (Standard Windows File/Directory Copy) ===
                    try
                    {
                        if (task.IsDirectory)
                        {
                            task.StatusMessage = "Copying local directory...";
                            TaskStatusChanged?.Invoke(task);
                            if (!CopyLocalDirectoryNormal(task.SourcePath, task.DestinationPath, ct))
                    {
                        task.Status = TransferStatus.Skipped;
                        task.StatusMessage = "Skipped some inaccessible or reparse items";
                    }
                        }
                        else
                        {
                            LocalCopyFileNormal(task, ct);
                        }

                        if (task.Status == TransferStatus.Skipped)
                        {
                            TaskSkipped?.Invoke(task);
                            return;
                        }

                        if (task.Status != TransferStatus.Completed)
                        {
                            task.Status = TransferStatus.Completed;
                            task.StatusMessage = "Transfer Completed Successfully";
                        }
                        TaskCompleted?.Invoke(task);
                        return;
                    }
                    catch (Exception ex) when (IsPermissionDeniedException(ex) && !ct.IsCancellationRequested)
                    {
                        task.Status = TransferStatus.Skipped;
                        task.StatusMessage = "⏭ Skipped (Permission Denied)";
                        task.SpeedBytesPerSec = 0;
                        TaskStatusChanged?.Invoke(task);
                        TaskSkipped?.Invoke(task);
                        return;
                    }
                }

                // === REMOTE SFTP / LFTP TRANSFER ===
                if (task.IsDirectory)
                {
                    await MirrorDirectoryResilientAsync(task, ct);
                }
                else
                {
                    await TransferSingleFileResilientAsync(task, ct);
                }

                if (task.Status == TransferStatus.Skipped)
                {
                    TaskSkipped?.Invoke(task);
                    return;
                }

                if (task.Status != TransferStatus.Completed)
                {
                    task.Status = TransferStatus.Completed;
                    task.StatusMessage = "Transfer Completed Successfully";
                }
                TaskCompleted?.Invoke(task);
            }
            catch (OperationCanceledException)
            {
                if (_isSkippingCurrent || task.Status == TransferStatus.Skipped)
                {
                    task.Status = TransferStatus.Skipped;
                    task.StatusMessage = "⏭ Skipped by user";
                    TaskSkipped?.Invoke(task);
                    TaskStatusChanged?.Invoke(task);
                }
                else
                {
                    task.Status = TransferStatus.Cancelled;
                    task.StatusMessage = "🛑 Transfer Cancelled";
                    TaskStatusChanged?.Invoke(task);
                }

                // Preserve partial destination file intact on abort so transfer can auto-resume!
            }
            catch (Exception ex)
            {
                if (IsPermissionDeniedException(ex))
                {
                    task.Status = TransferStatus.Skipped;
                    task.StatusMessage = "⏭ Skipped (Permission Denied)";
                    task.SpeedBytesPerSec = 0;
                    TaskStatusChanged?.Invoke(task);
                    TaskSkipped?.Invoke(task);
                }
                else
                {
                    task.Status = TransferStatus.Failed;
                    task.StatusMessage = $"Failed: {ex.Message}";
                    TaskStatusChanged?.Invoke(task);
                    TaskFailed?.Invoke(task, ex);
                }
            }
            finally
            {
                lock (_lock)
                {
                    _currentRunningTask = null;
                    if (_currentTaskCts == taskCts)
                    {
                        _currentTaskCts = null;
                    }
                    taskCts.Dispose();
                    _isSkippingCurrent = false;
                }
            }
        }

        #region Resilient Single File Transfer with Infinite Auto-Retry and Auto-Resume

        private async Task TransferSingleFileResilientAsync(TransferTask task, CancellationToken ct)
        {
            const int MaxRetryAttempts = 20;
            bool completed = false;
            task.RetryCount = 0;

            while (!completed && !ct.IsCancellationRequested)
            {
                try
                {
                    if (!task.SourceIsRemote && task.DestinationIsRemote)
                    {
                        // Local -> Remote SFTP (Upload with Put -c resume)
                        await UploadFileWithResumeAsync(task, ct);
                    }
                    else if (task.SourceIsRemote && !task.DestinationIsRemote)
                    {
                        // Remote SFTP -> Local (Download with Pget -c resume)
                        await DownloadFileWithResumeAsync(task, ct);
                    }
                    else if (!task.SourceIsRemote && !task.DestinationIsRemote)
                    {
                        // Local -> Local (Standard Windows File Copy)
                        LocalCopyFileNormal(task, ct);
                    }
                    else
                    {
                        // Remote -> Remote (Server-to-Server streaming bridge)
                        await RemoteToRemoteFileWithResumeAsync(task, ct);
                    }

                    completed = true;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    // Check if permission denied - NEVER retry or pretend connection lost!
                    if (IsPermissionDeniedException(ex))
                    {
                        try
                        {
                            if (!task.DestinationIsRemote)
                            {
                                string partPath = task.DestinationPath + IncompleteFileExtension;
                                if (File.Exists(partPath))
                                {
                                    var fi = new FileInfo(partPath);
                                    if (fi.Length == 0) File.Delete(partPath);
                                }
                            }
                            else
                            {
                                var sftp = GetOrCreateClient(task.DestinationDevice);
                                string remotePart = task.DestinationPath.Replace('\\', '/') + IncompleteFileExtension;
                                if (sftp.Exists(remotePart))
                                {
                                    var attr = sftp.GetAttributes(remotePart);
                                    if (attr.Size == 0) sftp.DeleteFile(remotePart);
                                }
                            }
                        }
                        catch { }

                        task.Status = TransferStatus.Skipped;
                        task.StatusMessage = "⏭ Skipped (Permission Denied)";
                        task.SpeedBytesPerSec = 0;
                        TaskStatusChanged?.Invoke(task);
                        completed = true;
                        return;
                    }

                    InvalidateClient(task.SourceDevice);
                    InvalidateClient(task.DestinationDevice);

                    // Terminal authentication and host-key rejections must stop immediately without retry or prompt storms
                    if (ex is Renci.SshNet.Common.SshAuthenticationException || SftpClientHelper.IsHostKeyRejected(ex))
                    {
                        throw;
                    }

                    task.RetryCount++;
                    if (task.RetryCount > MaxRetryAttempts)
                    {
                        throw new IOException($"Exceeded maximum retry limit ({MaxRetryAttempts}) after error: {ex.Message}", ex);
                    }

                    task.Status = TransferStatus.Retrying;
                    int backoffSeconds = Math.Min(60, 2 * (1 << Math.Min(task.RetryCount - 1, 5)));
                    int jitterMs = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 1000);
                    int delayMs = backoffSeconds * 1000 + jitterMs;
                    task.StatusMessage = $"Connection lost ({ex.Message}). Retrying in {backoffSeconds}s (Attempt #{task.RetryCount}/{MaxRetryAttempts})...";
                    TaskStatusChanged?.Invoke(task);

                    await Task.Delay(delayMs, ct);
                }
            }
        }

        private async Task UploadFileWithResumeAsync(TransferTask task, CancellationToken ct)
        {
            if (!File.Exists(task.SourcePath))
                throw new FileNotFoundException($"Source file not found: {task.SourcePath}");

            var localFileInfo = new FileInfo(task.SourcePath);
            task.TotalBytes = localFileInfo.Length;

            var sftp = GetOrCreateClient(task.DestinationDevice);

            string remoteDir = SftpClientHelper.GetParentDirectoryNormalized(task.DestinationPath, isLocal: false);
            if (!string.IsNullOrEmpty(remoteDir) && !sftp.Exists(remoteDir))
            {
                CreateRemoteDirectoryRecursive(sftp, remoteDir);
            }

            string remotePath = task.DestinationPath.Replace('\\', '/');
            string remotePartPath = remotePath + IncompleteFileExtension;

            // 1. Check if the final destination file already exists and is complete
            if (sftp.Exists(remotePath))
            {
                var remoteAttr = sftp.GetAttributes(remotePath);
                if (remoteAttr.Size == task.TotalBytes)
                {
                    task.StatusMessage = "Checking checksum...";
                    TaskStatusChanged?.Invoke(task);

                    bool isIdentical = FileHashVerificationService.VerifyLocalVsRemote(task.SourcePath, sftp, remotePath, task.TotalBytes, ct);
                    if (isIdentical)
                    {
                        if (sftp.Exists(remotePartPath))
                        {
                            try { sftp.DeleteFile(remotePartPath); } catch { }
                        }
                        task.TransferredBytes = task.TotalBytes;
                        task.SpeedBytesPerSec = 0;
                        task.Status = TransferStatus.Completed;
                        task.StatusMessage = "⚡ Already there (Hash verified)";
                        TaskProgress?.Invoke(task);
                        return;
                    }
                }
            }

            // 2. Check if a partial file exists to resume from (.syncpart)
            long remoteStartOffset = 0;
            try
            {
                if (sftp.Exists(remotePartPath))
                {
                    var partAttr = sftp.GetAttributes(remotePartPath);
                    if (partAttr.Size < task.TotalBytes && partAttr.Size > 0)
                    {
                        remoteStartOffset = partAttr.Size;
                    }
                    else
                    {
                        remoteStartOffset = 0;
                        try { sftp.DeleteFile(remotePartPath); } catch { }
                    }
                }
            }
            catch
            {
                remoteStartOffset = 0;
            }

            task.TransferredBytes = remoteStartOffset;
            task.Status = TransferStatus.Transferring;
            task.StatusMessage = remoteStartOffset > 0 
                ? $"Resuming upload from {FileItemInfo.FormatBytes(remoteStartOffset)}..." 
                : "Uploading...";
            TaskStatusChanged?.Invoke(task);

            using var localStream = new FileStream(task.SourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 128 * 1024);
            if (remoteStartOffset > 0)
            {
                localStream.Seek(remoteStartOffset, SeekOrigin.Begin);
            }

            FileMode sftpMode = remoteStartOffset > 0 ? FileMode.OpenOrCreate : FileMode.Create;
            using (var remoteStream = sftp.Open(remotePartPath, sftpMode, FileAccess.Write))
            {
                if (remoteStartOffset > 0)
                {
                    remoteStream.Seek(remoteStartOffset, SeekOrigin.Begin);
                }

                byte[] buffer = new byte[128 * 1024]; // 128 KB buffer
                var totalSw = Stopwatch.StartNew();
                var sw = Stopwatch.StartNew();
                long bytesSinceLastTick = 0;

                int bytesRead;
                while ((bytesRead = await localStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                {
                    await remoteStream.WriteAsync(buffer, 0, bytesRead, ct);
                    task.TransferredBytes += bytesRead;
                    bytesSinceLastTick += bytesRead;

                    if (sw.ElapsedMilliseconds >= 200)
                    {
                        task.SpeedBytesPerSec = bytesSinceLastTick / (sw.ElapsedMilliseconds / 1000.0);
                        task.StatusMessage = $"Uploading: {FileItemInfo.FormatSpeed(task.SpeedBytesPerSec)} ({task.ProgressPercentage:F1}%)";
                        TaskProgress?.Invoke(task);
                        sw.Restart();
                        bytesSinceLastTick = 0;
                    }
                }

                if (task.SpeedBytesPerSec <= 0 && totalSw.ElapsedMilliseconds > 0)
                {
                    task.SpeedBytesPerSec = (task.TotalBytes - remoteStartOffset) / (totalSw.ElapsedMilliseconds / 1000.0);
                }
                await remoteStream.FlushAsync(ct);
            }

            // 2b. Verify resumed upload integrity before promoting .syncpart
            if (remoteStartOffset > 0)
            {
                task.StatusMessage = "Verifying resumed upload checksum...";
                TaskStatusChanged?.Invoke(task);
                if (!FileHashVerificationService.VerifyLocalVsRemote(task.SourcePath, sftp, remotePartPath, task.TotalBytes, ct, verifySameName: false))
                {
                    try { sftp.DeleteFile(remotePartPath); } catch { }
                    throw new IOException("Resumed .syncpart upload failed SHA-256 verification; restarting transfer.");
                }
            }

            // 3. Atomically finalize: rename .syncpart -> final file
            if (sftp.Exists(remotePath))
            {
                try { sftp.DeleteFile(remotePath); } catch { }
            }
            try
            {
                sftp.RenameFile(remotePartPath, remotePath);
            }
            catch
            {
                try { sftp.DeleteFile(remotePath); } catch { }
                sftp.RenameFile(remotePartPath, remotePath);
            }

            task.TransferredBytes = task.TotalBytes;
            task.StatusMessage = "Uploaded successfully";
            TaskProgress?.Invoke(task);
        }

        private async Task DownloadFileWithResumeAsync(TransferTask task, CancellationToken ct)
        {
            var sftp = GetOrCreateClient(task.SourceDevice);

            string remotePath = task.SourcePath.Replace('\\', '/');
            if (!sftp.Exists(remotePath))
                throw new FileNotFoundException($"Remote file not found: {remotePath}");

            var remoteAttr = sftp.GetAttributes(remotePath);
            task.TotalBytes = remoteAttr.Size;

            string localDir = Path.GetDirectoryName(task.DestinationPath);
            if (!string.IsNullOrEmpty(localDir) && !Directory.Exists(localDir))
            {
                Directory.CreateDirectory(localDir);
            }

            string localPartPath = task.DestinationPath + IncompleteFileExtension;

            // 1. Check if the final destination file already exists and is complete
            if (File.Exists(task.DestinationPath))
            {
                var localInfo = new FileInfo(task.DestinationPath);
                if (localInfo.Length == task.TotalBytes)
                {
                    task.StatusMessage = "Checking checksum...";
                    TaskStatusChanged?.Invoke(task);

                    bool isIdentical = FileHashVerificationService.VerifyLocalVsRemote(task.DestinationPath, sftp, remotePath, task.TotalBytes, ct);
                    if (isIdentical)
                    {
                        if (File.Exists(localPartPath))
                        {
                            try { File.Delete(localPartPath); } catch { }
                        }
                        task.TransferredBytes = task.TotalBytes;
                        task.SpeedBytesPerSec = 0;
                        task.Status = TransferStatus.Completed;
                        task.StatusMessage = "⚡ Already there (Hash verified)";
                        TaskProgress?.Invoke(task);
                        return;
                    }
                }
            }

            // 2. Check if a partial file exists to resume from (.syncpart)
            long localStartOffset = 0;
            try
            {
                if (File.Exists(localPartPath))
                {
                    var partInfo = new FileInfo(localPartPath);
                    if (partInfo.Length < task.TotalBytes && partInfo.Length > 0)
                    {
                        localStartOffset = partInfo.Length;
                    }
                    else
                    {
                        localStartOffset = 0;
                        try { File.Delete(localPartPath); } catch { }
                    }
                }
            }
            catch
            {
                localStartOffset = 0;
            }

            task.TransferredBytes = localStartOffset;
            task.Status = TransferStatus.Transferring;
            task.StatusMessage = localStartOffset > 0 
                ? $"Resuming download from {FileItemInfo.FormatBytes(localStartOffset)}..." 
                : "Downloading...";
            TaskStatusChanged?.Invoke(task);

            using var remoteStream = sftp.OpenRead(remotePath);
            if (localStartOffset > 0)
            {
                remoteStream.Seek(localStartOffset, SeekOrigin.Begin);
            }

            FileMode localMode = localStartOffset > 0 ? FileMode.OpenOrCreate : FileMode.Create;
            using (var localStream = new FileStream(localPartPath, localMode, FileAccess.Write, FileShare.ReadWrite, 128 * 1024))
            {
                if (localStartOffset > 0)
                {
                    localStream.Seek(localStartOffset, SeekOrigin.Begin);
                }

                byte[] buffer = new byte[128 * 1024];
                var totalSw = Stopwatch.StartNew();
                var sw = Stopwatch.StartNew();
                long bytesSinceLastTick = 0;

                int bytesRead;
                while ((bytesRead = await remoteStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                {
                    await localStream.WriteAsync(buffer, 0, bytesRead, ct);
                    task.TransferredBytes += bytesRead;
                    bytesSinceLastTick += bytesRead;

                    if (sw.ElapsedMilliseconds >= 200)
                    {
                        task.SpeedBytesPerSec = bytesSinceLastTick / (sw.ElapsedMilliseconds / 1000.0);
                        task.StatusMessage = $"Downloading: {FileItemInfo.FormatSpeed(task.SpeedBytesPerSec)} ({task.ProgressPercentage:F1}%)";
                        TaskProgress?.Invoke(task);
                        sw.Restart();
                        bytesSinceLastTick = 0;
                    }
                }

                if (task.SpeedBytesPerSec <= 0 && totalSw.ElapsedMilliseconds > 0)
                {
                    task.SpeedBytesPerSec = (task.TotalBytes - localStartOffset) / (totalSw.ElapsedMilliseconds / 1000.0);
                }
                await localStream.FlushAsync(ct);
            }

            // 2b. Verify resumed download integrity before promoting .syncpart
            if (localStartOffset > 0)
            {
                task.StatusMessage = "Verifying resumed download checksum...";
                TaskStatusChanged?.Invoke(task);
                if (!FileHashVerificationService.VerifyLocalVsRemote(localPartPath, sftp, remotePath, task.TotalBytes, ct, verifySameName: false))
                {
                    try { File.Delete(localPartPath); } catch { }
                    throw new IOException("Resumed .syncpart download failed SHA-256 verification; restarting transfer.");
                }
            }

            // 3. Atomically finalize: rename .syncpart -> final file
            File.Move(localPartPath, task.DestinationPath, overwrite: true);

            task.TransferredBytes = task.TotalBytes;
            task.StatusMessage = "Downloaded successfully";
            TaskProgress?.Invoke(task);
        }

        private void LocalCopyFileNormal(TransferTask task, CancellationToken ct)
        {
            if (!File.Exists(task.SourcePath))
                throw new FileNotFoundException($"Source file not found: {task.SourcePath}");

            var srcInfo = new FileInfo(task.SourcePath);
            task.TotalBytes = srcInfo.Length;
            task.TransferredBytes = 0;
            task.Status = TransferStatus.Transferring;
            task.StatusMessage = "Copying local file...";
            TaskStatusChanged?.Invoke(task);

            string dstDir = Path.GetDirectoryName(task.DestinationPath);
            if (!string.IsNullOrEmpty(dstDir) && !Directory.Exists(dstDir))
            {
                Directory.CreateDirectory(dstDir);
            }

            if (string.Equals(task.SourcePath, task.DestinationPath, StringComparison.OrdinalIgnoreCase))
            {
                string dir = Path.GetDirectoryName(task.DestinationPath);
                string nameWithoutExt = Path.GetFileNameWithoutExtension(task.DestinationPath);
                string ext = Path.GetExtension(task.DestinationPath);
                task.DestinationPath = Path.Combine(dir, $"{nameWithoutExt} - Copy{ext}");
            }

            string localPartPath = task.DestinationPath + IncompleteFileExtension;

            // 1. Check if destination already exists and is complete
            if (File.Exists(task.DestinationPath))
            {
                var dstInfo = new FileInfo(task.DestinationPath);
                if (dstInfo.Length == task.TotalBytes)
                {
                    task.StatusMessage = "Checking checksum...";
                    TaskStatusChanged?.Invoke(task);

                    bool isIdentical = FileHashVerificationService.VerifyLocalVsLocal(task.SourcePath, task.DestinationPath, task.TotalBytes, ct);
                    if (isIdentical)
                    {
                        if (File.Exists(localPartPath))
                        {
                            try { File.Delete(localPartPath); } catch { }
                        }
                        task.TransferredBytes = task.TotalBytes;
                        task.SpeedBytesPerSec = 0;
                        task.Status = TransferStatus.Completed;
                        task.StatusMessage = "⚡ Already there (Hash verified)";
                        TaskProgress?.Invoke(task);
                        return;
                    }
                }
            }

            if (task.TotalBytes == 0)
            {
                File.WriteAllBytes(task.DestinationPath, Array.Empty<byte>());
                task.TransferredBytes = 0;
                task.SpeedBytesPerSec = 0;
                task.StatusMessage = "Local file copied successfully";
                TaskProgress?.Invoke(task);
                return;
            }

            for (int attempt = 0; attempt < 2; attempt++)
            {
                // 2. Check if partial file exists to resume from (.syncpart)
                long startOffset = 0;
                try
                {
                    if (File.Exists(localPartPath))
                    {
                        var partInfo = new FileInfo(localPartPath);
                        if (partInfo.Length < task.TotalBytes && partInfo.Length > 0)
                        {
                            startOffset = partInfo.Length;
                        }
                        else
                        {
                            startOffset = 0;
                            try { File.Delete(localPartPath); } catch { }
                        }
                    }
                }
                catch
                {
                    startOffset = 0;
                }

                task.TransferredBytes = startOffset;
                task.Status = TransferStatus.Transferring;
                task.StatusMessage = startOffset > 0
                    ? $"Resuming local copy from {FileItemInfo.FormatBytes(startOffset)}..."
                    : "Copying local file...";
                TaskStatusChanged?.Invoke(task);

                byte[] buffer = new byte[512 * 1024]; // 512 KB buffer
                var totalSw = Stopwatch.StartNew();
                var sw = Stopwatch.StartNew();
                long bytesSinceLastTick = 0;

                FileMode mode = startOffset > 0 ? FileMode.OpenOrCreate : FileMode.Create;
                using (var inStream = new FileStream(task.SourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 512 * 1024))
                using (var outStream = new FileStream(localPartPath, mode, FileAccess.Write, FileShare.ReadWrite, 512 * 1024))
                {
                    if (startOffset > 0)
                    {
                        inStream.Seek(startOffset, SeekOrigin.Begin);
                        outStream.Seek(startOffset, SeekOrigin.Begin);
                    }

                    int bytesRead;
                    while ((bytesRead = inStream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        outStream.Write(buffer, 0, bytesRead);
                        task.TransferredBytes += bytesRead;
                        bytesSinceLastTick += bytesRead;

                        if (sw.ElapsedMilliseconds >= 150)
                        {
                            task.SpeedBytesPerSec = bytesSinceLastTick / (sw.ElapsedMilliseconds / 1000.0);
                            task.StatusMessage = $"Copying: {FileItemInfo.FormatSpeed(task.SpeedBytesPerSec)} ({task.ProgressPercentage:F0}%)";
                            TaskProgress?.Invoke(task);
                            sw.Restart();
                            bytesSinceLastTick = 0;
                        }
                    }
                    outStream.Flush();
                }

                // 2b. Verify resumed local copy integrity before promoting .syncpart
                if (startOffset > 0)
                {
                    task.StatusMessage = "Verifying resumed file checksum...";
                    TaskStatusChanged?.Invoke(task);
                    if (!FileHashVerificationService.VerifyLocalVsLocal(task.SourcePath, localPartPath, task.TotalBytes, ct, verifySameName: false))
                    {
                        try { File.Delete(localPartPath); } catch { }
                        if (attempt == 0) continue; // Retry cleanly from offset 0
                        throw new IOException("Resumed local .syncpart copy failed SHA-256 verification.");
                    }
                }

                // 3. Atomically finalize: rename .syncpart -> final file
                File.Move(localPartPath, task.DestinationPath, overwrite: true);

                if (task.SpeedBytesPerSec <= 0 && totalSw.ElapsedMilliseconds > 0)
                {
                    task.SpeedBytesPerSec = task.TotalBytes / (totalSw.ElapsedMilliseconds / 1000.0);
                }
                task.TransferredBytes = task.TotalBytes;
                task.StatusMessage = "Local file copied successfully";
                TaskProgress?.Invoke(task);
                return;
            }
        }

        private bool CopyLocalDirectoryNormal(string sourceDir, string targetDir, CancellationToken ct, HashSet<string> visited = null, int depth = 0)
        {
            const int MaxRecursionDepth = 64;
            if (!Directory.Exists(sourceDir))
                throw new DirectoryNotFoundException($"Source directory not found: {sourceDir}");

            if (depth > MaxRecursionDepth) return false;

            string normSrc = Path.GetFullPath(sourceDir).TrimEnd('\\', '/');
            visited ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!visited.Add(normSrc)) return false;

            try
            {
                if ((File.GetAttributes(normSrc) & FileAttributes.ReparsePoint) != 0)
                    return false;
            }
            catch { return false; }

            if (string.Equals(normSrc, Path.GetFullPath(targetDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                string parent = Directory.GetParent(targetDir)?.FullName ?? targetDir;
                string name = Path.GetFileName(targetDir.TrimEnd('\\', '/'));
                targetDir = SafePathHelper.SafePathCombine(parent, $"{name} - Copy");
            }

            Directory.CreateDirectory(targetDir);
            bool allComplete = true;

            var enumOpts = new EnumerationOptions
            {
                IgnoreInaccessible = false,
                AttributesToSkip = 0
            };

            try
            {
                foreach (string file in Directory.EnumerateFiles(sourceDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                        {
                            allComplete = false;
                            continue;
                        }
                    }
                    catch { allComplete = false; continue; }

                    string safeFile = SafePathHelper.SanitizeFileName(Path.GetFileName(file));
                    string destFile = SafePathHelper.SafePathCombine(targetDir, safeFile);
                    try
                    {
                        File.Copy(file, destFile, overwrite: true);
                    }
                    catch
                    {
                        try
                        {
                            using var inStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                            using var outStream = new FileStream(destFile, FileMode.Create, FileAccess.Write, FileShare.Read);
                            inStream.CopyTo(outStream);
                        }
                        catch { allComplete = false; }
                    }
                }
            }
            catch { allComplete = false; }

            try
            {
                foreach (string subDir in Directory.EnumerateDirectories(sourceDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    string safeDir = SafePathHelper.SanitizeFileName(Path.GetFileName(subDir));
                    string destSubDir = SafePathHelper.SafePathCombine(targetDir, safeDir);
                    try
                    {
                        if (!CopyLocalDirectoryNormal(subDir, destSubDir, ct, visited, depth + 1))
                        {
                            allComplete = false;
                        }
                    }
                    catch { allComplete = false; }
                }
            }
            catch { allComplete = false; }

            return allComplete;
        }

        private async Task RemoteToRemoteFileWithResumeAsync(TransferTask task, CancellationToken ct)
        {
            var srcSftp = GetOrCreateClient(task.SourceDevice);
            var dstSftp = GetOrCreateClient(task.DestinationDevice);

            string srcRemotePath = task.SourcePath.Replace('\\', '/');
            string dstRemotePath = task.DestinationPath.Replace('\\', '/');
            string dstRemotePartPath = dstRemotePath + IncompleteFileExtension;

            var srcAttr = srcSftp.GetAttributes(srcRemotePath);
            task.TotalBytes = srcAttr.Size;

            string dstDir = SftpClientHelper.GetParentDirectoryNormalized(dstRemotePath, isLocal: false);
            if (!string.IsNullOrEmpty(dstDir) && !dstSftp.Exists(dstDir))
            {
                CreateRemoteDirectoryRecursive(dstSftp, dstDir);
            }

            // 1. Check if destination already exists and is complete
            if (dstSftp.Exists(dstRemotePath))
            {
                var dstAttr = dstSftp.GetAttributes(dstRemotePath);
                if (dstAttr.Size == task.TotalBytes)
                {
                    task.StatusMessage = "Checking checksum...";
                    TaskStatusChanged?.Invoke(task);

                    bool isIdentical = FileHashVerificationService.VerifyRemoteVsRemote(srcSftp, srcRemotePath, dstSftp, dstRemotePath, task.TotalBytes, ct);
                    if (isIdentical)
                    {
                        if (dstSftp.Exists(dstRemotePartPath))
                        {
                            try { dstSftp.DeleteFile(dstRemotePartPath); } catch { }
                        }
                        task.TransferredBytes = task.TotalBytes;
                        task.SpeedBytesPerSec = 0;
                        task.Status = TransferStatus.Completed;
                        task.StatusMessage = "⚡ Already there (Hash verified)";
                        TaskProgress?.Invoke(task);
                        return;
                    }
                }
            }

            // 2. Check if partial file exists to resume from (.syncpart)
            long startOffset = 0;
            try
            {
                if (dstSftp.Exists(dstRemotePartPath))
                {
                    var partAttr = dstSftp.GetAttributes(dstRemotePartPath);
                    if (partAttr.Size < task.TotalBytes && partAttr.Size > 0)
                    {
                        startOffset = partAttr.Size;
                    }
                    else
                    {
                        startOffset = 0;
                        try { dstSftp.DeleteFile(dstRemotePartPath); } catch { }
                    }
                }
            }
            catch
            {
                startOffset = 0;
            }

            task.TransferredBytes = startOffset;
            task.Status = TransferStatus.Transferring;
            task.StatusMessage = startOffset > 0 
                ? $"Resuming bridge transfer from {FileItemInfo.FormatBytes(startOffset)}..." 
                : "Streaming Server-to-Server...";
            TaskStatusChanged?.Invoke(task);

            using var srcStream = srcSftp.OpenRead(srcRemotePath);
            if (startOffset > 0) srcStream.Seek(startOffset, SeekOrigin.Begin);

            FileMode dstMode = startOffset > 0 ? FileMode.OpenOrCreate : FileMode.Create;
            using (var dstStream = dstSftp.Open(dstRemotePartPath, dstMode, FileAccess.Write))
            {
                if (startOffset > 0) dstStream.Seek(startOffset, SeekOrigin.Begin);

                byte[] buffer = new byte[128 * 1024];
                var totalSw = Stopwatch.StartNew();
                var sw = Stopwatch.StartNew();
                long bytesSinceLastTick = 0;

                int bytesRead;
                while ((bytesRead = await srcStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                {
                    await dstStream.WriteAsync(buffer, 0, bytesRead, ct);
                    task.TransferredBytes += bytesRead;
                    bytesSinceLastTick += bytesRead;

                    if (sw.ElapsedMilliseconds >= 200)
                    {
                        task.SpeedBytesPerSec = bytesSinceLastTick / (sw.ElapsedMilliseconds / 1000.0);
                        task.StatusMessage = $"Bridge: {FileItemInfo.FormatSpeed(task.SpeedBytesPerSec)} ({task.ProgressPercentage:F1}%)";
                        TaskProgress?.Invoke(task);
                        sw.Restart();
                        bytesSinceLastTick = 0;
                    }
                }

                if (task.SpeedBytesPerSec <= 0 && totalSw.ElapsedMilliseconds > 0)
                {
                    task.SpeedBytesPerSec = (task.TotalBytes - startOffset) / (totalSw.ElapsedMilliseconds / 1000.0);
                }
                await dstStream.FlushAsync(ct);
            }

            // 2b. Verify resumed bridge transfer integrity before promoting .syncpart
            if (startOffset > 0)
            {
                task.StatusMessage = "Verifying resumed bridge checksum...";
                TaskStatusChanged?.Invoke(task);
                if (!FileHashVerificationService.VerifyRemoteVsRemote(srcSftp, srcRemotePath, dstSftp, dstRemotePartPath, task.TotalBytes, ct, verifySameName: false))
                {
                    try { dstSftp.DeleteFile(dstRemotePartPath); } catch { }
                    throw new IOException("Resumed .syncpart bridge transfer failed SHA-256 verification; restarting transfer.");
                }
            }

            // 3. Atomically finalize: rename .syncpart -> final file
            if (dstSftp.Exists(dstRemotePath))
            {
                try { dstSftp.DeleteFile(dstRemotePath); } catch { }
            }
            try
            {
                dstSftp.RenameFile(dstRemotePartPath, dstRemotePath);
            }
            catch
            {
                try { dstSftp.DeleteFile(dstRemotePath); } catch { }
                dstSftp.RenameFile(dstRemotePartPath, dstRemotePath);
            }

            task.TransferredBytes = task.TotalBytes;
            task.StatusMessage = "Transferred successfully";
            TaskProgress?.Invoke(task);
        }

        #endregion

        #region Resilient Directory Mirroring (mirror -c)

        private async Task MirrorDirectoryResilientAsync(TransferTask task, CancellationToken ct)
        {
            task.StatusMessage = "Scanning directory structure for mirror...";
            TaskStatusChanged?.Invoke(task);

            bool allComplete = true;
            if (!task.SourceIsRemote && task.DestinationIsRemote)
            {
                var sftp = GetOrCreateClient(task.DestinationDevice);
                allComplete = await MirrorLocalToRemoteAsync(sftp, task.SourcePath, task.DestinationPath.Replace('\\', '/'), task, ct, new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0);
            }
            else if (task.SourceIsRemote && !task.DestinationIsRemote)
            {
                var sftp = GetOrCreateClient(task.SourceDevice);
                string startRemote = task.SourcePath.Replace('\\', '/').TrimEnd('/');
                if (string.IsNullOrEmpty(startRemote)) startRemote = "/";
                var visited = new HashSet<string>(StringComparer.Ordinal) { startRemote };
                allComplete = await MirrorRemoteToLocalAsync(sftp, task.SourcePath.Replace('\\', '/'), task.DestinationPath, task, ct, visited, 0);
            }
            else if (!task.SourceIsRemote && !task.DestinationIsRemote)
            {
                allComplete = await MirrorLocalToLocalAsync(task.SourcePath, task.DestinationPath, task, ct, new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0);
            }

            if (!allComplete)
            {
                task.Status = TransferStatus.Skipped;
                task.StatusMessage = "Completed with skipped/unreadable items";
            }
        }

        private async Task<bool> MirrorLocalToRemoteAsync(SftpClient sftp, string localDir, string remoteDir, TransferTask parentTask, CancellationToken ct, HashSet<string> visitedDirs, int depth)
        {
            const int MaxRecursionDepth = 64;
            if (depth > MaxRecursionDepth) return false;

            string normLocal = Path.GetFullPath(localDir).TrimEnd('\\', '/');
            if (!visitedDirs.Add(normLocal)) return false;
            try
            {
                if ((File.GetAttributes(normLocal) & FileAttributes.ReparsePoint) != 0)
                    return false;
            }
            catch { return false; }

            CreateRemoteDirectoryRecursive(sftp, remoteDir);
            bool allComplete = true;
            var enumOpts = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 };

            try
            {
                foreach (var file in Directory.EnumerateFiles(localDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                        {
                            allComplete = false;
                            continue;
                        }
                    }
                    catch { allComplete = false; continue; }

                    string fileName = Path.GetFileName(file);
                    string remoteFilePath = remoteDir + "/" + fileName;

                    var subTask = new TransferTask
                    {
                        SourceDevice = parentTask.SourceDevice,
                        SourcePath = file,
                        SourceIsRemote = false,
                        DestinationDevice = parentTask.DestinationDevice,
                        DestinationPath = remoteFilePath,
                        DestinationIsRemote = true
                    };

                    await TransferSingleFileResilientAsync(subTask, ct);
                    if (subTask.Status == TransferStatus.Skipped || subTask.Status == TransferStatus.Failed)
                        allComplete = false;
                }
            }
            catch { allComplete = false; }

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(localDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    string dirName = Path.GetFileName(dir);
                    string subRemoteDir = remoteDir + "/" + dirName;
                    if (!await MirrorLocalToRemoteAsync(sftp, dir, subRemoteDir, parentTask, ct, visitedDirs, depth + 1))
                        allComplete = false;
                }
            }
            catch { allComplete = false; }

            return allComplete;
        }

        private async Task<bool> MirrorRemoteToLocalAsync(SftpClient sftp, string remoteDir, string localDir, TransferTask parentTask, CancellationToken ct, HashSet<string> visitedDirs, int depth)
        {
            const int MaxRecursionDepth = 64;
            if (depth > MaxRecursionDepth) return false;
            Directory.CreateDirectory(localDir);

            IEnumerable<Renci.SshNet.Sftp.ISftpFile> items = null;
            try
            {
                items = sftp.ListDirectory(remoteDir);
            }
            catch (Exception ex) when (IsPermissionDeniedException(ex))
            {
                return false;
            }

            if (items == null) return true;
            bool allComplete = true;

            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                if (item.Name == "." || item.Name == "..") continue;
                if (item.IsSymbolicLink)
                {
                    allComplete = false;
                    continue;
                }

                string safeItemName = SafePathHelper.SanitizeFileName(item.Name);

                if (item.IsDirectory)
                {
                    string nextRemote = item.FullName.Replace('\\', '/').TrimEnd('/');
                    if (!string.IsNullOrEmpty(nextRemote) && visitedDirs.Add(nextRemote))
                    {
                        string subLocalDir = SafePathHelper.SafePathCombine(localDir, safeItemName);
                        if (!await MirrorRemoteToLocalAsync(sftp, item.FullName, subLocalDir, parentTask, ct, visitedDirs, depth + 1))
                            allComplete = false;
                    }
                    else
                    {
                        allComplete = false;
                    }
                }
                else
                {
                    string localFilePath = SafePathHelper.SafePathCombine(localDir, safeItemName);
                    var subTask = new TransferTask
                    {
                        SourceDevice = parentTask.SourceDevice,
                        SourcePath = item.FullName,
                        SourceIsRemote = true,
                        DestinationDevice = parentTask.DestinationDevice,
                        DestinationPath = localFilePath,
                        DestinationIsRemote = false
                    };

                    await TransferSingleFileResilientAsync(subTask, ct);
                    if (subTask.Status == TransferStatus.Skipped || subTask.Status == TransferStatus.Failed)
                        allComplete = false;
                }
            }

            return allComplete;
        }

        private async Task<bool> MirrorLocalToLocalAsync(string srcDir, string dstDir, TransferTask parentTask, CancellationToken ct, HashSet<string> visitedDirs, int depth)
        {
            const int MaxRecursionDepth = 64;
            if (depth > MaxRecursionDepth) return false;

            string normSrc = Path.GetFullPath(srcDir).TrimEnd('\\', '/');
            if (!visitedDirs.Add(normSrc)) return false;
            try
            {
                if ((File.GetAttributes(normSrc) & FileAttributes.ReparsePoint) != 0)
                    return false;
            }
            catch { return false; }

            Directory.CreateDirectory(dstDir);
            bool allComplete = true;
            var enumOpts = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 };

            try
            {
                foreach (var file in Directory.EnumerateFiles(srcDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                        {
                            allComplete = false;
                            continue;
                        }
                    }
                    catch { allComplete = false; continue; }

                    string safeFileName = SafePathHelper.SanitizeFileName(Path.GetFileName(file));
                    string dstFilePath = SafePathHelper.SafePathCombine(dstDir, safeFileName);

                    var subTask = new TransferTask
                    {
                        SourceDevice = parentTask.SourceDevice,
                        SourcePath = file,
                        SourceIsRemote = false,
                        DestinationDevice = parentTask.DestinationDevice,
                        DestinationPath = dstFilePath,
                        DestinationIsRemote = false
                    };

                    await TransferSingleFileResilientAsync(subTask, ct);
                    if (subTask.Status == TransferStatus.Skipped || subTask.Status == TransferStatus.Failed)
                        allComplete = false;
                }
            }
            catch { allComplete = false; }

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(srcDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    string safeDirName = SafePathHelper.SanitizeFileName(Path.GetFileName(dir));
                    string subDstDir = SafePathHelper.SafePathCombine(dstDir, safeDirName);
                    if (!await MirrorLocalToLocalAsync(dir, subDstDir, parentTask, ct, visitedDirs, depth + 1))
                        allComplete = false;
                }
            }
            catch { allComplete = false; }

            return allComplete;
        }

        private void CreateRemoteDirectoryRecursive(SftpClient sftp, string remoteDir)
        {
            string[] parts = remoteDir.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            string current = remoteDir.StartsWith("/") ? "/" : "";

            foreach (var part in parts)
            {
                current = (current == "/" ? "/" : current + "/") + part;
                if (!sftp.Exists(current))
                {
                    try { sftp.CreateDirectory(current); } catch { }
                }
            }
        }

        #endregion
    }
}

