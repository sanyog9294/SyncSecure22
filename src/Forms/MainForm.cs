using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Renci.SshNet;
using SyncSecure22.Controls;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22.Forms
{
    public class MainForm : Form
    {
        private SmoothSplitContainer _verticalRootSplitter;
        private SmoothSplitContainer _mainSplitter;
        private PanelContainer _leftPanel;
        private PanelContainer _rightPanel;
        private TransferQueueControl _queueControl;
        private readonly ConcurrentDictionary<string, PendingMoveBatch> _pendingMoves = new();

        private sealed class PendingMoveBatch
        {
            public DeviceConnection SourceDevice { get; init; }
            public List<FileItemInfo> RootItems { get; init; }
            public HashSet<string> CompletedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
            public int TotalFileTasks { get; init; }
            public int FinishedTasks;
            public bool HasFailure;
            public readonly object SyncRoot = new();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED: smooth offscreen composition for zero startup/resize flicker
                return cp;
            }
        }

        public MainForm()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true
            );
            DoubleBuffered = true;

            InitializeComponent();
            RegisterEngineEvents();
            UiSmoothnessHelper.EnableDoubleBufferingRecursive(this);
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            Text = "SyncSecure22 - Resilient Dual-Panel SFTP & Local File Transfer Utility";
            Size = new Size(1280, 780);
            MinimumSize = new Size(900, 550);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(20, 22, 26);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9F);

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                if (File.Exists(icoPath))
                {
                    try { Icon = new Icon(icoPath); } catch { }
                }
            }

            // Resilient Transfer Queue at the bottom
            _queueControl = new TransferQueueControl
            {
                Dock = DockStyle.Fill
            };

            // Main Dual-Panel SplitContainer directly below Title Bar (No Menu Bar, No Ribbon)
            _mainSplitter = new SmoothSplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 6,
                BackColor = Color.FromArgb(35, 38, 46)
            };

            _leftPanel = new PanelContainer { Dock = DockStyle.Fill, IsRightPanel = false };
            _rightPanel = new PanelContainer { Dock = DockStyle.Fill, IsRightPanel = true };

            _leftPanel.FileTransferRequested += (srcDev, items, currPath) =>
            {
                HandleCrossPanelTransfer(_leftPanel, _rightPanel, srcDev, items, currPath);
            };

            _rightPanel.FileTransferRequested += (srcDev, items, currPath) =>
            {
                HandleCrossPanelTransfer(_rightPanel, _leftPanel, srcDev, items, currPath);
            };

            _leftPanel.FilePasteRequested += (srcDev, items, dstDev, targetDir, isCut) =>
            {
                ExecuteTransfer(srcDev, items, dstDev, targetDir, isMove: isCut);
            };

            _rightPanel.FilePasteRequested += (srcDev, items, dstDev, targetDir, isCut) =>
            {
                ExecuteTransfer(srcDev, items, dstDev, targetDir, isMove: isCut);
            };

            _mainSplitter.Panel1.Controls.Add(_leftPanel);
            _mainSplitter.Panel2.Controls.Add(_rightPanel);

            // Horizontal root splitter to allow resizing the bottom detail panel up and down!
            _verticalRootSplitter = new SmoothSplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterWidth = 6,
                BackColor = Color.FromArgb(42, 45, 54),
                FixedPanel = FixedPanel.Panel2
            };

            _verticalRootSplitter.Panel1.Controls.Add(_mainSplitter);
            _verticalRootSplitter.Panel2.Controls.Add(_queueControl);

            _queueControl.RequestToggleHeight += isCollapsed =>
            {
                using (UiSmoothnessHelper.SuspendPainting(this))
                {
                    if (isCollapsed)
                    {
                        if (_verticalRootSplitter.Height > 60)
                            _verticalRootSplitter.SplitterDistance = _verticalRootSplitter.Height - 44;
                    }
                    else
                    {
                        if (_verticalRootSplitter.Height > 200)
                            _verticalRootSplitter.SplitterDistance = _verticalRootSplitter.Height - 190;
                    }
                }
            };

            Controls.Add(_verticalRootSplitter);
            ResumeLayout(false);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            SuspendLayout();
            ApplyInitialSplitterDistances();
            SetupInitialTabs();
            UiSmoothnessHelper.EnableDoubleBufferingRecursive(this);
            ResumeLayout(true);
        }

        private void ApplyInitialSplitterDistances()
        {
            try
            {
                if (_mainSplitter.Width > 100)
                    _mainSplitter.SplitterDistance = _mainSplitter.Width / 2;
                if (_verticalRootSplitter.Height > 60)
                    _verticalRootSplitter.SplitterDistance = Math.Max(20, _verticalRootSplitter.Height - 44);
            }
            catch { }
        }

        private void SetupInitialTabs()
        {
            // Left Panel: Startup with default 'Local PC' tab opened alongside Home tab
            var localDevice = DeviceManager.Instance.GetDevice("local_pc_primary");
            if (localDevice != null)
            {
                _leftPanel.OpenDeviceInNewTab(localDevice);
            }

            // Right Panel: Starts with 'Home' tab active (Saved Computers List)
        }

        private Action<TransferTask> _onTaskCompleted;
        private Action<TransferTask, Exception> _onTaskFailed;
        private Action<TransferTask> _onTaskSkipped;
        private Action _onAllCancelled;

        private void RegisterEngineEvents()
        {
            var eng = ResilientTransferEngine.Instance;

            _onTaskCompleted = task =>
            {
                HandleMoveBatchTaskOutcome(task, succeeded: true);
                SafeUI(() => RefreshVisiblePanelsForTask(task));
            };

            _onTaskSkipped = task =>
            {
                HandleMoveBatchTaskOutcome(task, succeeded: false);
            };

            _onAllCancelled = () =>
            {
                foreach (var kvp in _pendingMoves)
                {
                    lock (kvp.Value.SyncRoot)
                    {
                        kvp.Value.HasFailure = true;
                    }
                }
                _pendingMoves.Clear();
            };

            _onTaskFailed = (task, ex) =>
            {
                HandleMoveBatchTaskOutcome(task, succeeded: false);
                SafeUI(() =>
                {
                    RefreshVisiblePanelsForTask(task);

                    string itemName = Path.GetFileName(task.SourcePath);
                    if (string.IsNullOrEmpty(itemName)) itemName = task.SourcePath;

                    string msg = $"Transfer failed for: '{itemName}'\n\nError: {ex.Message}";
                    if (ex is UnauthorizedAccessException)
                    {
                        msg += "\n\nNote: Destination directory may be write-protected by Windows (e.g. C:\\ root). Please select a subfolder or run as Administrator.";
                    }

                    MessageBox.Show(this, msg, "Transfer Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                });
            };

            eng.TaskCompleted += _onTaskCompleted;
            eng.TaskFailed += _onTaskFailed;
            eng.TaskSkipped += _onTaskSkipped;
            eng.AllTransfersCancelled += _onAllCancelled;
        }

        private void RefreshVisiblePanelsForTask(TransferTask task)
        {
            var leftBrowser = _leftPanel.ActiveBrowser;
            var rightBrowser = _rightPanel.ActiveBrowser;

            if (leftBrowser != null && leftBrowser.ShouldRefreshForTask(task))
            {
                leftBrowser.RefreshCurrentDirectory(silent: true);
            }

            if (rightBrowser != null && rightBrowser.ShouldRefreshForTask(task))
            {
                rightBrowser.RefreshCurrentDirectory(silent: true);
            }
        }

        private void HandleMoveBatchTaskOutcome(TransferTask task, bool succeeded)
        {
            if (task == null || string.IsNullOrEmpty(task.BatchId)) return;
            if (!_pendingMoves.TryGetValue(task.BatchId, out var batch)) return;

            bool readyToDelete = false;
            lock (batch.SyncRoot)
            {
                if (!succeeded) batch.HasFailure = true;
                batch.FinishedTasks++;
                if (batch.FinishedTasks >= batch.TotalFileTasks)
                {
                    readyToDelete = !batch.HasFailure;
                    _pendingMoves.TryRemove(task.BatchId, out _);
                }
            }

            if (readyToDelete)
            {
                Task.Run(() =>
                {
                    var deleteErrors = new List<string>();
                    foreach (var rootItem in batch.RootItems)
                    {
                        try
                        {
                            SftpClientHelper.DeleteItem(batch.SourceDevice, rootItem);
                        }
                        catch (Exception ex)
                        {
                            deleteErrors.Add($"{rootItem.Name}: {ex.Message}");
                        }
                    }

                    SafeUI(() =>
                    {
                        var syntheticTask = new TransferTask
                        {
                            SourceDevice = batch.SourceDevice,
                            SourcePath = batch.RootItems.Count > 0 ? batch.RootItems[0].FullPath : "",
                            DestinationDevice = batch.SourceDevice,
                            DestinationPath = batch.RootItems.Count > 0 ? batch.RootItems[0].FullPath : ""
                        };
                        RefreshVisiblePanelsForTask(syntheticTask);

                        if (deleteErrors.Count > 0)
                        {
                            MessageBox.Show(
                                this,
                                "Files were copied to the destination, but some source items could not be removed:\n\n" + string.Join("\n", deleteErrors),
                                "Move Cleanup Warning",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        }
                    });
                });
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            var eng = ResilientTransferEngine.Instance;
            if (_onTaskCompleted != null) eng.TaskCompleted -= _onTaskCompleted;
            if (_onTaskFailed != null) eng.TaskFailed -= _onTaskFailed;
            if (_onTaskSkipped != null) eng.TaskSkipped -= _onTaskSkipped;
            if (_onAllCancelled != null) eng.AllTransfersCancelled -= _onAllCancelled;
            eng.Shutdown();
            base.OnFormClosed(e);
        }

        private void SafeUI(Action action)
        {
            if (IsDisposed || Disposing) return;
            if (IsHandleCreated)
            {
                if (InvokeRequired)
                {
                    try { BeginInvoke(action); } catch { }
                }
                else
                {
                    action();
                }
            }
        }

        private void HandleCrossPanelTransfer(
            PanelContainer sourcePanel,
            PanelContainer targetPanel,
            DeviceConnection srcDev,
            List<FileItemInfo> items,
            string srcDirPath)
        {
            var targetBrowser = targetPanel.ActiveBrowser;
            if (targetBrowser == null)
            {
                MessageBox.Show(
                    "The destination panel is currently on the Home tab.\nPlease open or switch to a Local or Remote tab in that panel before transferring.",
                    "Destination Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
                return;
            }

            var dstDev = targetBrowser.Device;

            // If a folder is selected in the target panel, transfer INTO that folder!
            string dstDirPath = targetBrowser.CurrentPath;
            var targetSel = targetBrowser.GetSelectedFolder();
            if (targetSel != null)
            {
                dstDirPath = targetSel.FullPath;
            }

            ExecuteTransfer(srcDev, items, dstDev, dstDirPath);
        }

        private void ExecuteTransfer(
            DeviceConnection srcDev,
            List<FileItemInfo> items,
            DeviceConnection dstDev,
            string dstDirPath,
            bool isMove = false)
        {
            if (string.IsNullOrEmpty(dstDirPath) || FileBrowserControl.IsThisPC(dstDirPath))
            {
                MessageBox.Show("Please open a drive or destination folder in the target panel first.", "Destination Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Guard against transferring disk drives cleanly
            var filteredItems = items.FindAll(x => x != null && !x.IsParentDirectory && x.Extension != ".drive");
            if (filteredItems.Count == 0)
            {
                MessageBox.Show("Disk drives cannot be queued directly for transfer. Open a drive and select folders or files.", "Selection Required", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Guard against same-folder or nested self-move (e.g. moving a folder into one of its descendants)
            string targetDirNorm = dstDirPath.Replace('\\', '/').TrimEnd('/');
            if (isMove)
            {
                bool allInSameFolder = true;
                bool sameDev = (srcDev.Id == dstDev.Id || (srcDev.IsLocal && dstDev.IsLocal));
                foreach (var item in filteredItems)
                {
                    string itemSourceDir = SftpClientHelper.GetParentDirectoryNormalized(item.FullPath, srcDev.IsLocal).Replace('\\', '/');
                    if (!sameDev || !string.Equals(itemSourceDir, targetDirNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        allInSameFolder = false;
                    }

                    if (sameDev && item.IsDirectory)
                    {
                        string srcFolderNorm = item.FullPath.Replace('\\', '/').TrimEnd('/');
                        if (string.Equals(targetDirNorm, srcFolderNorm, StringComparison.OrdinalIgnoreCase) ||
                            targetDirNorm.StartsWith(srcFolderNorm + "/", StringComparison.OrdinalIgnoreCase))
                        {
                            MessageBox.Show(this, $"Cannot move '{item.Name}' into itself or its own subfolder.", "Invalid Move Destination", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                }
                if (allInSameFolder)
                {
                    MessageBox.Show(this, "Source and destination folders are identical.", "Move Skipped", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }

            // Proactively verify write access if local destination
            if (dstDev.IsLocal)
            {
                try
                {
                    string testProbe = Path.Combine(dstDirPath, ".syncsecure_write_test_" + Guid.NewGuid().ToString("N").Substring(0, 16));
                    File.WriteAllText(testProbe, "probe");
                    File.Delete(testProbe);
                }
                catch (UnauthorizedAccessException)
                {
                    MessageBox.Show(
                        $"Access to destination folder '{dstDirPath}' is denied.\n\n" +
                        "Windows prevents standard applications from writing files directly to the root of the system drive (C:\\).\n\n" +
                        "Please open a subfolder (e.g. C:\\tmp, C:\\Users, or create a new folder) or run SyncSecure22 as Administrator.",
                        "Access Denied (System Protection)",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                    return;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        $"Cannot write to destination folder '{dstDirPath}':\n\n{ex.Message}",
                        "Destination Directory Error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                    return;
                }
            }

            // Build detailed transfer plan with exact file counting
            bool hasDirectories = filteredItems.Exists(x => x.IsDirectory);
            List<TransferPlanItem> planList = null;
            bool allowMoveDelete = isMove;

            if (hasDirectories || filteredItems.Count > 10)
            {
                using var prepDialog = new PreparingTransferDialog();
                prepDialog.Shown += (s, e) =>
                {
                    prepDialog.StartScanning(srcDev, dstDev, dstDirPath, filteredItems);
                };

                if (prepDialog.ShowDialog(this) != DialogResult.OK || prepDialog.IsCancelled)
                {
                    return; // Cancelled by user during preparation!
                }

                if (!string.IsNullOrWhiteSpace(prepDialog.ErrorMessage))
                {
                    MessageBox.Show(this, prepDialog.ErrorMessage, "Preparation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                if (isMove && prepDialog.HasSkippedOrInaccessibleItems)
                {
                    allowMoveDelete = false;
                    MessageBox.Show(
                        this,
                        "Some entries inside the selected folder (symlinks, partial .syncpart files, deep >64 trees, or inaccessible items) were skipped.\n\n" +
                        "Readable items will still be copied, and the original source folders will be preserved so no uncopied data is lost.",
                        "Source Preservation Notice",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }

                planList = prepDialog.ResultPlanItems;
            }
            else
            {
                // Synchronous quick plan for small plain files
                planList = new List<TransferPlanItem>();
                Renci.SshNet.SftpClient remoteCheckClient = null;
                try
                {
                    foreach (var item in filteredItems)
                    {
                        string itemSourceDir = SftpClientHelper.GetParentDirectoryNormalized(item.FullPath, srcDev.IsLocal).Replace('\\', '/');
                        bool isSameDir = (srcDev.Id == dstDev.Id || (srcDev.IsLocal && dstDev.IsLocal)) &&
                                         string.Equals(itemSourceDir, targetDirNorm, StringComparison.OrdinalIgnoreCase);

                        string rootItemName = item.Name;
                        if (isSameDir)
                        {
                            if (!dstDev.IsLocal && remoteCheckClient == null)
                            {
                                remoteCheckClient = SftpClientHelper.CreateClient(dstDev);
                                SftpClientHelper.ConnectVerified(remoteCheckClient);
                            }

                            rootItemName = SftpClientHelper.BuildUniqueCopyName(item.Name, isDirectory: false, candidate =>
                            {
                                string safeCand = SafePathHelper.SanitizeFileName(candidate);
                                if (dstDev.IsLocal)
                                {
                                    string localCand = SafePathHelper.SafePathCombine(dstDirPath, safeCand);
                                    return File.Exists(localCand) || Directory.Exists(localCand);
                                }
                                string remoteCand = SafePathHelper.SafeRemotePathCombine(dstDirPath, safeCand);
                                return remoteCheckClient != null && remoteCheckClient.Exists(remoteCand);
                            });
                        }

                        string safeRootItem = SafePathHelper.SanitizeFileName(rootItemName);
                        string rootTargetItemPath = dstDev.IsLocal
                            ? SafePathHelper.SafePathCombine(dstDirPath, safeRootItem)
                            : SafePathHelper.SafeRemotePathCombine(dstDirPath, safeRootItem);

                        planList.Add(new TransferPlanItem
                        {
                            SourcePath = item.FullPath,
                            DestinationPath = rootTargetItemPath,
                            IsDirectory = false,
                            FileSize = item.Length
                        });
                    }
                }
                finally
                {
                    try { remoteCheckClient?.Disconnect(); } catch { }
                    try { remoteCheckClient?.Dispose(); } catch { }
                }
            }

            if (planList == null || planList.Count == 0) return;

            // Automatically expand the bottom queue so the user sees live progress!
            _queueControl.ExpandQueue();

            var engine = ResilientTransferEngine.Instance;
            int totalFiles = planList.Count;
            long totalBytes = 0;
            foreach (var p in planList) totalBytes += p.FileSize;
            string batchId = Guid.NewGuid().ToString("N");

            if (allowMoveDelete)
            {
                _pendingMoves[batchId] = new PendingMoveBatch
                {
                    SourceDevice = srcDev,
                    RootItems = new List<FileItemInfo>(filteredItems),
                    TotalFileTasks = totalFiles
                };
            }

            for (int i = 0; i < planList.Count; i++)
            {
                var entry = planList[i];
                int fileIndex = i + 1;
                engine.EnqueueTransfer(
                    srcDev,
                    entry.SourcePath,
                    dstDev,
                    entry.DestinationPath,
                    entry.IsDirectory,
                    fileIndex,
                    totalFiles,
                    entry.FileSize,
                    batchId,
                    totalBytes);
            }

            _queueControl.AutoAdjustDetailColumns();
        }
    }
}
