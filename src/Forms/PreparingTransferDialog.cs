using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Renci.SshNet;
using Renci.SshNet.Sftp;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22.Forms
{
    public class CircularSpinnerControl : Control
    {
        private System.Windows.Forms.Timer _timer;
        private int _angle = 0;

        public CircularSpinnerControl()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(48, 48);
            BackColor = Color.FromArgb(28, 31, 38);

            _timer = new System.Windows.Forms.Timer { Interval = 25 };
            _timer.Tick += (s, e) =>
            {
                _angle = (_angle + 12) % 360;
                Invalidate();
            };
            _timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int penWidth = 4;
            var rect = new Rectangle(penWidth, penWidth, Width - penWidth * 2 - 1, Height - penWidth * 2 - 1);

            using (var trackPen = new Pen(Color.FromArgb(48, 54, 66), penWidth))
            {
                g.DrawEllipse(trackPen, rect);
            }

            using (var arcPen = new Pen(Color.FromArgb(28, 144, 255), penWidth))
            {
                arcPen.StartCap = LineCap.Round;
                arcPen.EndCap = LineCap.Round;
                g.DrawArc(arcPen, rect, _angle, 105);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer?.Stop();
                _timer?.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    public class PreparingTransferDialog : Form
    {
        private CircularSpinnerControl _spinner;
        private Label _lblTitle;
        private Label _lblStatus;
        private Label _lblCurrent;
        private Button _btnCancel;
        private Icon _ownedIcon;
        private Font _formFont;
        private Font _titleFont;
        private Font _statusFont;
        private Font _currentFont;
        private Font _cancelFont;
        private CancellationTokenSource _cts;

        public List<TransferPlanItem> ResultPlanItems { get; private set; } = new List<TransferPlanItem>();
        public bool IsCancelled { get; private set; } = false;
        public string ErrorMessage { get; private set; }
        public bool HasSkippedOrInaccessibleItems { get; private set; }

        public PreparingTransferDialog()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            DoubleBuffered = true;
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text = "Preparing transfer";
            ClientSize = new Size(466, 185);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(28, 31, 38);
            ForeColor = Color.White;
            _formFont = new Font("Segoe UI", 9F);
            _titleFont = new Font("Segoe UI", 12F, FontStyle.Bold);
            _statusFont = new Font("Segoe UI", 9.5F);
            _currentFont = new Font("Segoe UI", 8F);
            _cancelFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            Font = _formFont;

            try
            {
                _ownedIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (_ownedIcon != null) Icon = _ownedIcon;
            }
            catch { }

            _spinner = new CircularSpinnerControl
            {
                Location = new Point(24, 26),
                Size = new Size(48, 48)
            };

            _lblTitle = new Label
            {
                Text = "Preparing transfer...",
                Font = _titleFont,
                Location = new Point(88, 24),
                Size = new Size(360, 26),
                ForeColor = Color.White
            };

            _lblStatus = new Label
            {
                Text = "Scanning directories: 0 files found...",
                Font = _statusFont,
                Location = new Point(88, 54),
                Size = new Size(360, 22),
                ForeColor = Color.FromArgb(170, 210, 255)
            };

            _lblCurrent = new Label
            {
                Text = "",
                Font = _currentFont,
                Location = new Point(88, 78),
                Size = new Size(360, 36),
                ForeColor = Color.FromArgb(140, 150, 168),
                AutoEllipsis = true
            };

            _btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(183, 130),
                Size = new Size(100, 32),
                BackColor = Color.FromArgb(52, 58, 70),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = _cancelFont
            };
            _btnCancel.FlatAppearance.BorderSize = 0;
            _btnCancel.Click += (s, e) => CancelScan();

            CancelButton = _btnCancel;

            Controls.Add(_spinner);
            Controls.Add(_lblTitle);
            Controls.Add(_lblStatus);
            Controls.Add(_lblCurrent);
            Controls.Add(_btnCancel);
        }

        private class ScanTracker
        {
            public long TotalBytes = 0;
        }

        public void StartScanning(
            DeviceConnection srcDev,
            DeviceConnection dstDev,
            string dstDirPath,
            List<FileItemInfo> selectedItems)
        {
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            HasSkippedOrInaccessibleItems = false;

            Task.Run(() =>
            {
                var planList = new List<TransferPlanItem>();
                var tracker = new ScanTracker();
                DateTime lastUiUpdate = DateTime.MinValue;
                SftpClient dstCheckClient = null;
                SftpClient srcScanClient = null;

                void Report(string currentPath)
                {
                    if ((DateTime.UtcNow - lastUiUpdate).TotalMilliseconds >= 50)
                    {
                        lastUiUpdate = DateTime.UtcNow;
                        string sizeStr = FileItemInfo.FormatBytes(tracker.TotalBytes);
                        string statusText = $"Scanning: {planList.Count:N0} files found ({sizeStr})";
                        string curText = string.IsNullOrEmpty(currentPath) ? "" : currentPath;

                        SafeUI(() =>
                        {
                            _lblStatus.Text = statusText;
                            _lblCurrent.Text = curText;
                        });
                    }
                }

                try
                {
                    string targetDirNorm = dstDirPath.TrimEnd('\\', '/');

                    for (int i = 0; i < selectedItems.Count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var item = selectedItems[i];
                        if (item == null || item.IsParentDirectory || item.Extension == ".drive") continue;

                        string itemSourceDir = SftpClientHelper.GetParentDirectoryNormalized(item.FullPath, srcDev.IsLocal);
                        bool sameDev = srcDev.IsLocal == dstDev.IsLocal &&
                                       (srcDev.IsLocal || string.Equals(srcDev.Id, dstDev.Id, StringComparison.OrdinalIgnoreCase) ||
                                        (string.Equals(srcDev.Host, dstDev.Host, StringComparison.OrdinalIgnoreCase) && srcDev.Port == dstDev.Port));
                        bool isSameDir = sameDev && string.Equals(itemSourceDir.Replace('\\', '/'), targetDirNorm.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

                        string rootItemName = item.Name;
                        if (isSameDir)
                        {
                            if (!dstDev.IsLocal && dstCheckClient == null)
                            {
                                dstCheckClient = SftpClientHelper.CreateClient(dstDev);
                                SftpClientHelper.ConnectVerified(dstCheckClient);
                            }

                            rootItemName = SftpClientHelper.BuildUniqueCopyName(item.Name, item.IsDirectory, candidate =>
                            {
                                string safeCand = SafePathHelper.SanitizeFileName(candidate);
                                if (dstDev.IsLocal)
                                {
                                    string localCand = SafePathHelper.SafePathCombine(dstDirPath, safeCand);
                                    return File.Exists(localCand) || Directory.Exists(localCand);
                                }
                                string remoteCand = SafePathHelper.SafeRemotePathCombine(dstDirPath, safeCand);
                                return dstCheckClient != null && dstCheckClient.Exists(remoteCand);
                            });
                        }

                        string safeRootItem = SafePathHelper.SanitizeFileName(rootItemName);
                        string rootTargetItemPath = dstDev.IsLocal
                            ? SafePathHelper.SafePathCombine(dstDirPath, safeRootItem)
                            : SafePathHelper.SafeRemotePathCombine(dstDirPath, safeRootItem);

                        if (!item.IsDirectory)
                        {
                            planList.Add(new TransferPlanItem
                            {
                                SourcePath = item.FullPath,
                                DestinationPath = rootTargetItemPath,
                                IsDirectory = false,
                                FileSize = item.Length
                            });
                            tracker.TotalBytes += item.Length;
                            Report(item.FullPath);
                        }
                        else
                        {
                            if (srcDev.IsLocal)
                            {
                                var localVisited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                ScanLocalDirectoryRecursive(item.FullPath, item.FullPath, rootTargetItemPath, dstDev, planList, tracker, Report, localVisited, 0, ct);
                            }
                            else
                            {
                                if (srcScanClient == null)
                                {
                                    srcScanClient = SftpClientHelper.CreateClient(srcDev);
                                    if (srcScanClient == null)
                                        throw new InvalidOperationException("Could not initialize SFTP client for remote scan.");
                                    SftpClientHelper.ConnectVerified(srcScanClient);
                                }
                                ScanRemoteDirectoryRecursive(srcScanClient, item.FullPath, rootTargetItemPath, dstDev, planList, tracker, Report, ct);
                            }
                        }
                    }

                    ct.ThrowIfCancellationRequested();

                    SafeUI(() =>
                    {
                        ResultPlanItems = planList;
                        DialogResult = DialogResult.OK;
                        Close();
                    });
                }
                catch (OperationCanceledException)
                {
                    SafeUI(() =>
                    {
                        IsCancelled = true;
                        DialogResult = DialogResult.Cancel;
                        Close();
                    });
                }
                catch (Exception ex)
                {
                    SafeUI(() =>
                    {
                        ErrorMessage = $"Preparation failed: {ex.Message}";
                        DialogResult = DialogResult.OK;
                        Close();
                    });
                }
                finally
                {
                    try { dstCheckClient?.Disconnect(); } catch { }
                    try { dstCheckClient?.Dispose(); } catch { }
                    try { srcScanClient?.Disconnect(); } catch { }
                    try { srcScanClient?.Dispose(); } catch { }
                }
            });
        }

        private void ScanLocalDirectoryRecursive(
            string currentDir,
            string rootDir,
            string rootTargetItemPath,
            DeviceConnection dstDev,
            List<TransferPlanItem> planList,
            ScanTracker tracker,
            Action<string> reportProgress,
            HashSet<string> visitedDirs,
            int depth,
            CancellationToken ct)
        {
            const int MaxRecursionDepth = 64;
            ct.ThrowIfCancellationRequested();
            if (depth > MaxRecursionDepth)
            {
                HasSkippedOrInaccessibleItems = true;
                return;
            }
            if (!Directory.Exists(currentDir)) return;

            string normCurrent = Path.GetFullPath(currentDir).TrimEnd('\\', '/');
            if (!visitedDirs.Add(normCurrent))
            {
                HasSkippedOrInaccessibleItems = true;
                return;
            }

            try
            {
                if ((File.GetAttributes(normCurrent) & FileAttributes.ReparsePoint) != 0)
                {
                    HasSkippedOrInaccessibleItems = true;
                    return;
                }
            }
            catch
            {
                HasSkippedOrInaccessibleItems = true;
                return;
            }

            int countBefore = planList.Count;
            var enumOpts = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 };

            try
            {
                foreach (string filePath in Directory.EnumerateFiles(currentDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    if (filePath.EndsWith(ResilientTransferEngine.IncompleteFileExtension, StringComparison.OrdinalIgnoreCase))
                    {
                        HasSkippedOrInaccessibleItems = true;
                        continue;
                    }
                    try
                    {
                        if ((File.GetAttributes(filePath) & FileAttributes.ReparsePoint) != 0)
                        {
                            HasSkippedOrInaccessibleItems = true;
                            continue;
                        }
                        var fi = new FileInfo(filePath);
                        string relative = filePath.Substring(rootDir.Length).TrimStart('\\', '/');
                        string subDest = dstDev.IsLocal
                            ? SafePathHelper.SafePathCombineSanitized(rootTargetItemPath, relative)
                            : SafePathHelper.SafeRemotePathCombine(rootTargetItemPath, relative);

                        planList.Add(new TransferPlanItem
                        {
                            SourcePath = filePath,
                            DestinationPath = subDest,
                            IsDirectory = false,
                            FileSize = fi.Length
                        });
                        tracker.TotalBytes += fi.Length;
                        reportProgress(filePath);
                    }
                    catch
                    {
                        HasSkippedOrInaccessibleItems = true;
                    }
                }
            }
            catch
            {
                HasSkippedOrInaccessibleItems = true;
            }

            try
            {
                foreach (string subDir in Directory.EnumerateDirectories(currentDir, "*", enumOpts))
                {
                    ct.ThrowIfCancellationRequested();
                    ScanLocalDirectoryRecursive(subDir, rootDir, rootTargetItemPath, dstDev, planList, tracker, reportProgress, visitedDirs, depth + 1, ct);
                }
            }
            catch
            {
                HasSkippedOrInaccessibleItems = true;
            }

            if (planList.Count == countBefore)
            {
                string relative = currentDir.Length >= rootDir.Length
                    ? currentDir.Substring(rootDir.Length).TrimStart('\\', '/')
                    : "";
                string subDest = string.IsNullOrEmpty(relative)
                    ? rootTargetItemPath
                    : (dstDev.IsLocal
                        ? SafePathHelper.SafePathCombineSanitized(rootTargetItemPath, relative)
                        : SafePathHelper.SafeRemotePathCombine(rootTargetItemPath, relative));

                planList.Add(new TransferPlanItem
                {
                    SourcePath = currentDir,
                    DestinationPath = subDest,
                    IsDirectory = true,
                    FileSize = 0
                });
            }
        }

        private void ScanRemoteDirectoryRecursive(
            SftpClient sftp,
            string remoteDirPath,
            string rootTargetItemPath,
            DeviceConnection dstDev,
            List<TransferPlanItem> planList,
            ScanTracker tracker,
            Action<string> reportProgress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            string normRemote = remoteDirPath.Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrEmpty(normRemote)) normRemote = "/";
            int countBefore = planList.Count;
            const int MaxRecursionDepth = 64;
            var visitedDirs = new HashSet<string>(StringComparer.Ordinal) { normRemote };

            void RecurseRemote(string curRemote, int depth)
            {
                ct.ThrowIfCancellationRequested();
                if (depth > MaxRecursionDepth)
                {
                    HasSkippedOrInaccessibleItems = true;
                    return;
                }
                IEnumerable<ISftpFile> entries = null;
                try
                {
                    entries = sftp.ListDirectory(curRemote);
                }
                catch
                {
                    HasSkippedOrInaccessibleItems = true;
                    return;
                }

                if (entries == null) return;

                foreach (var entry in entries)
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry.Name == "." || entry.Name == "..") continue;
                    if (entry.IsSymbolicLink || entry.Name.EndsWith(ResilientTransferEngine.IncompleteFileExtension, StringComparison.OrdinalIgnoreCase))
                    {
                        HasSkippedOrInaccessibleItems = true;
                        continue;
                    }

                    try
                    {
                        if (entry.IsDirectory)
                        {
                            string nextDir = entry.FullName.Replace('\\', '/').TrimEnd('/');
                            if (!string.IsNullOrEmpty(nextDir) && visitedDirs.Add(nextDir))
                            {
                                RecurseRemote(entry.FullName, depth + 1);
                            }
                            else
                            {
                                HasSkippedOrInaccessibleItems = true;
                            }
                        }
                        else
                        {
                            string relative = entry.FullName.Length >= normRemote.Length
                                ? entry.FullName.Substring(normRemote.Length).TrimStart('/', '\\')
                                : entry.Name;

                            string subDest = dstDev.IsLocal
                                ? SafePathHelper.SafePathCombineSanitized(rootTargetItemPath, relative)
                                : SafePathHelper.SafeRemotePathCombine(rootTargetItemPath, relative);

                            planList.Add(new TransferPlanItem
                            {
                                SourcePath = entry.FullName,
                                DestinationPath = subDest,
                                IsDirectory = false,
                                FileSize = entry.Length
                            });
                            tracker.TotalBytes += entry.Length;
                            reportProgress(entry.FullName);
                        }
                    }
                    catch
                    {
                        HasSkippedOrInaccessibleItems = true;
                    }
                }
            }

            RecurseRemote(normRemote, 0);

            if (planList.Count == countBefore)
            {
                planList.Add(new TransferPlanItem
                {
                    SourcePath = remoteDirPath,
                    DestinationPath = rootTargetItemPath,
                    IsDirectory = true,
                    FileSize = 0
                });
            }
        }

        private void CancelScan()
        {
            _btnCancel.Enabled = false;
            _btnCancel.Text = "Cancelling...";
            _lblTitle.Text = "Cancelling...";
            _lblStatus.Text = "Stopping preparation...";
            _cts?.Cancel();
        }

        private void SafeUI(Action action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(action); } catch { }
            }
            else
            {
                action();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _ownedIcon?.Dispose();
                _formFont?.Dispose();
                _titleFont?.Dispose();
                _statusFont?.Dispose();
                _currentFont?.Dispose();
                _cancelFont?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
