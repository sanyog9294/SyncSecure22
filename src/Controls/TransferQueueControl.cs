using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22.Controls
{
    public class TransferQueueControl : UserControl
    {
        private Panel _topBar;
        private PictureBox _picStatus;
        private Label _lblStatus;
        private Label _lblOverallTitle;
        private ProgressBar _pbOverall;
        private Label _lblOverallEta;
        private Label _lblFileTitle;
        private ProgressBar _pbFile;
        private Label _lblFileEta;
        private Button _btnSkipFile;
        private Button _btnCancelAll;
        private Label _lblSpeed;
        private Button _btnClear;
        private Button _btnToggle;
        private ListView _lvQueue;
        private ContextMenuStrip _queueMenu;
        private ToolTip _toolTip;
        private bool _isExpanded = false;

        private TransferTask _lastActiveTask;
        private string _activeBatchId;
        private DateTime _batchStartTime = DateTime.MinValue;
        private long _batchStartTransferredBytes = 0;
        private double _smoothedOverallSpeed = 0;
        private DateTime _fileStartTime = DateTime.MinValue;
        private string _currentFileKey;
        private long _fileSessionStartBytes = 0;
        private double _smoothedFileSpeed = 0;
        private System.Windows.Forms.Timer _etaTimer;

        private Action<TransferTask> _onTaskAdded;
        private Action<TransferTask> _onTaskProgress;
        private Action<TransferTask> _onTaskStatusChanged;
        private Action<TransferTask> _onTaskCompleted;
        private Action<TransferTask, Exception> _onTaskFailed;
        private Action<TransferTask> _onTaskSkipped;
        private Action _onAllCancelled;

        public TransferQueueControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint,
                true
            );
            DoubleBuffered = true;
            InitializeComponent();
            RegisterEvents();
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            BackColor = Color.FromArgb(26, 28, 34);
            Dock = DockStyle.Bottom;
            Height = 44;
            Font = new Font("Segoe UI", 9F);

            _topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = Color.FromArgb(32, 35, 42),
                Padding = new Padding(8, 6, 8, 6)
            };
            _topBar.SuspendLayout();

            _picStatus = new PictureBox
            {
                Size = new Size(16, 16),
                Location = new Point(10, 14),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Transfer, 14, Color.FromArgb(100, 195, 255)),
                BackColor = Color.Transparent
            };

            _lblStatus = new Label
            {
                Text = "Transfer Engine: Idle",
                Location = new Point(30, 13),
                Width = 220,
                ForeColor = Color.FromArgb(220, 225, 235),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                AutoEllipsis = true
            };

            _lblFileTitle = new Label
            {
                Text = "File:",
                Location = new Point(255, 13),
                Width = 34,
                ForeColor = Color.FromArgb(160, 185, 215),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };

            _pbFile = new ProgressBar
            {
                Location = new Point(292, 12),
                Width = 120,
                Height = 20,
                Style = ProgressBarStyle.Continuous
            };

            _lblFileEta = new Label
            {
                Text = "ETA: --",
                Location = new Point(418, 13),
                Width = 86,
                ForeColor = Color.FromArgb(120, 230, 160),
                Font = new Font("Segoe UI", 8.5F),
                AutoEllipsis = true
            };

            _btnSkipFile = new Button
            {
                Text = "Skip",
                Width = 64,
                Height = 24,
                BackColor = Color.FromArgb(48, 54, 66),
                ForeColor = Color.FromArgb(230, 235, 245),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Skip, 12, Color.FromArgb(230, 235, 245)),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(4, 0, 2, 0),
                Visible = false,
                Enabled = false
            };
            _btnSkipFile.FlatAppearance.BorderSize = 0;
            _btnSkipFile.Click += (s, e) => ResilientTransferEngine.Instance.SkipCurrentFile();

            _lblOverallTitle = new Label
            {
                Text = "Overall:",
                Location = new Point(510, 13),
                Width = 54,
                ForeColor = Color.FromArgb(160, 185, 215),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };

            _pbOverall = new ProgressBar
            {
                Location = new Point(568, 12),
                Width = 120,
                Height = 20,
                Style = ProgressBarStyle.Continuous
            };

            _lblOverallEta = new Label
            {
                Text = "ETA: --",
                Location = new Point(694, 13),
                Width = 86,
                ForeColor = Color.FromArgb(120, 200, 255),
                Font = new Font("Segoe UI", 8.5F),
                AutoEllipsis = true
            };

            _btnCancelAll = new Button
            {
                Text = "Cancel",
                Width = 72,
                Height = 24,
                BackColor = Color.FromArgb(115, 34, 44),
                ForeColor = Color.FromArgb(255, 215, 215),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Stop, 12, Color.FromArgb(255, 215, 215)),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(4, 0, 2, 0),
                Visible = false,
                Enabled = false
            };
            _btnCancelAll.FlatAppearance.BorderSize = 0;
            _btnCancelAll.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "Cancel the entire transfer and all remaining queued files?", "Cancel Transfer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    ResilientTransferEngine.Instance.CancelAllTransfers();
                }
            };

            _lblSpeed = new Label
            {
                Text = "0.0 KB/s",
                Location = new Point(780, 13),
                Width = 90,
                ForeColor = Color.FromArgb(80, 210, 130),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                AutoEllipsis = true
            };

            _btnClear = new Button
            {
                Text = "Clear Done",
                Location = new Point(870, 9),
                Width = 86,
                Height = 26,
                BackColor = Color.FromArgb(50, 54, 65),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.5F)
            };
            _btnClear.FlatAppearance.BorderSize = 0;
            _btnClear.Click += (s, e) => ClearFinishedTasks();

            _btnToggle = new Button
            {
                Text = "▲ Details",
                Location = new Point(970, 9),
                Width = 82,
                Height = 26,
                BackColor = Color.FromArgb(16, 130, 230),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold)
            };
            _btnToggle.FlatAppearance.BorderSize = 0;
            _btnToggle.Click += (s, e) => ToggleExpansion();

            _toolTip = new ToolTip();
            _toolTip.SetToolTip(_lblFileTitle, "Current file transfer progress");
            _toolTip.SetToolTip(_pbFile, "Transfer progress of currently active file");
            _toolTip.SetToolTip(_lblFileEta, "Estimated Time Remaining for currently active file");
            _toolTip.SetToolTip(_btnSkipFile, "Skip the currently transferring file and continue remaining files");
            _toolTip.SetToolTip(_lblOverallTitle, "Overall batch transfer progress across all files");
            _toolTip.SetToolTip(_pbOverall, "Overall batch progress across all files");
            _toolTip.SetToolTip(_lblOverallEta, "Estimated Time Remaining for overall batch");
            _toolTip.SetToolTip(_btnCancelAll, "Cancel the active batch and abort all remaining queued files");
            _toolTip.SetToolTip(_lblSpeed, "Current active throughput");

            _topBar.Controls.Add(_picStatus);
            _topBar.Controls.Add(_lblStatus);
            _topBar.Controls.Add(_lblFileTitle);
            _topBar.Controls.Add(_pbFile);
            _topBar.Controls.Add(_lblFileEta);
            _topBar.Controls.Add(_btnSkipFile);
            _topBar.Controls.Add(_lblOverallTitle);
            _topBar.Controls.Add(_pbOverall);
            _topBar.Controls.Add(_lblOverallEta);
            _topBar.Controls.Add(_btnCancelAll);
            _topBar.Controls.Add(_lblSpeed);
            _topBar.Controls.Add(_btnClear);
            _topBar.Controls.Add(_btnToggle);

            _lvQueue = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                BackColor = Color.FromArgb(20, 22, 26),
                ForeColor = Color.FromArgb(235, 240, 250),
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 8.5F)
            };

            _lvQueue.Columns.Add("Item #", 70, HorizontalAlignment.Center);
            _lvQueue.Columns.Add("Source File", 160, HorizontalAlignment.Left);
            _lvQueue.Columns.Add("Source", 250, HorizontalAlignment.Left);
            _lvQueue.Columns.Add("Destination", 250, HorizontalAlignment.Left);
            _lvQueue.Columns.Add("Size", 90, HorizontalAlignment.Right);
            _lvQueue.Columns.Add("Transferred", 135, HorizontalAlignment.Right);
            _lvQueue.Columns.Add("Status & Retry Message", 260, HorizontalAlignment.Left);
            _lvQueue.Columns.Add("Speed", 95, HorizontalAlignment.Right);

            SetupQueueContextMenu();

            Controls.Add(_lvQueue);
            Controls.Add(_topBar);

            _etaTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _etaTimer.Tick += (s, e) =>
            {
                if (_lastActiveTask != null &&
                    (_lastActiveTask.Status == TransferStatus.Transferring ||
                     _lastActiveTask.Status == TransferStatus.Retrying))
                {
                    UpdateProgressAndEtas(_lastActiveTask);
                }
            };

            _topBar.Resize += (s, e) => LayoutTopBarControls();
            LayoutTopBarControls();
            _topBar.ResumeLayout(false);
            UiSmoothnessHelper.EnableDoubleBufferingRecursive(this);
            ResumeLayout(false);
        }

        private void SetupQueueContextMenu()
        {
            _queueMenu = new ContextMenuStrip
            {
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F)
            };
            _queueMenu.Opening += (s, e) =>
            {
                _queueMenu.Items.Clear();
                Color iconCol = Color.FromArgb(220, 226, 236);

                if (_lvQueue.SelectedItems.Count == 1 && _lvQueue.SelectedItems[0].Tag is TransferTask task)
                {
                    if (task.Status == TransferStatus.Failed ||
                        task.Status == TransferStatus.Cancelled ||
                        task.Status == TransferStatus.Skipped)
                    {
                        _queueMenu.Items.Add(new ToolStripMenuItem(
                            "Retry Transfer",
                            VectorIconHelper.GetCachedBitmap(VectorIconKind.Refresh, 15, Color.FromArgb(100, 200, 255)),
                            (s2, e2) => RetryTask(task)));
                        _queueMenu.Items.Add(new ToolStripSeparator());
                    }

                    _queueMenu.Items.Add(new ToolStripMenuItem(
                        "Copy Source Path",
                        VectorIconHelper.GetCachedBitmap(VectorIconKind.Copy, 15, iconCol),
                        (s2, e2) => SafeClipboardSet(task.SourcePath)));

                    _queueMenu.Items.Add(new ToolStripMenuItem(
                        "Copy Destination Path",
                        VectorIconHelper.GetCachedBitmap(VectorIconKind.Copy, 15, iconCol),
                        (s2, e2) => SafeClipboardSet(task.DestinationPath)));

                    _queueMenu.Items.Add(new ToolStripMenuItem(
                        "Copy Status Message",
                        VectorIconHelper.GetCachedBitmap(VectorIconKind.Properties, 15, iconCol),
                        (s2, e2) => SafeClipboardSet(task.StatusMessage)));

                    if (!task.DestinationIsRemote && !string.IsNullOrEmpty(task.DestinationPath))
                    {
                        _queueMenu.Items.Add(new ToolStripMenuItem(
                            "Open Local Destination Folder",
                            VectorIconHelper.GetCachedBitmap(VectorIconKind.Folder, 15, Color.FromArgb(245, 200, 75)),
                            (s2, e2) => OpenLocalFolderForPath(task.DestinationPath)));
                    }

                    _queueMenu.Items.Add(new ToolStripSeparator());
                }

                _queueMenu.Items.Add(new ToolStripMenuItem(
                    "Clear Finished Tasks",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Delete, 15, iconCol),
                    (s2, e2) => ClearFinishedTasks()));
            };
            _lvQueue.ContextMenuStrip = _queueMenu;
        }

        private static void SafeClipboardSet(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); } catch { }
        }

        private void OpenLocalFolderForPath(string filePath)
        {
            try
            {
                string dir = Directory.Exists(filePath) ? filePath : Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                }
            }
            catch { }
        }

        private static void RetryTask(TransferTask oldTask)
        {
            if (oldTask?.SourceDevice == null || oldTask.DestinationDevice == null) return;
            ResilientTransferEngine.Instance.EnqueueTransfer(
                oldTask.SourceDevice,
                oldTask.SourcePath,
                oldTask.DestinationDevice,
                oldTask.DestinationPath,
                oldTask.IsDirectory,
                1,
                1,
                oldTask.TotalBytes,
                Guid.NewGuid().ToString("N"),
                oldTask.TotalBytes);
        }

        private void LayoutTopBarControls()
        {
            if (_topBar == null) return;
            int clientWidth = _topBar.ClientSize.Width;
            int clientHeight = _topBar.ClientSize.Height;
            int centerY = clientHeight / 2;

            // Right-aligned fixed controls
            int rightEdge = clientWidth - 8;
            _btnToggle.Location = new Point(rightEdge - _btnToggle.Width, centerY - _btnToggle.Height / 2);
            _btnClear.Location = new Point(_btnToggle.Left - _btnClear.Width - 6, centerY - _btnClear.Height / 2);
            _lblSpeed.Location = new Point(_btnClear.Left - _lblSpeed.Width - 6, centerY - _lblSpeed.Height / 2);

            _picStatus.Location = new Point(10, centerY - _picStatus.Height / 2);
            int statusLeft = _picStatus.Right + 6;
            int rightBoundary = _lblSpeed.Left - 10;
            int totalContentWidth = rightBoundary - statusLeft;

            if (totalContentWidth < 430)
            {
                // Ultra-narrow fallback: keep status + toggle controls clean without overlapping
                _lblFileTitle.Visible = false;
                _pbFile.Visible = false;
                _lblFileEta.Visible = false;
                _lblOverallTitle.Visible = false;
                _pbOverall.Visible = false;
                _lblOverallEta.Visible = false;

                int btnRight = rightBoundary;
                if (_btnCancelAll.Visible)
                {
                    _btnCancelAll.Location = new Point(btnRight - _btnCancelAll.Width, centerY - _btnCancelAll.Height / 2);
                    btnRight = _btnCancelAll.Left - 6;
                }
                if (_btnSkipFile.Visible)
                {
                    _btnSkipFile.Location = new Point(btnRight - _btnSkipFile.Width, centerY - _btnSkipFile.Height / 2);
                    btnRight = _btnSkipFile.Left - 6;
                }
                _lblStatus.Location = new Point(statusLeft, centerY - _lblStatus.Height / 2);
                _lblStatus.Width = Math.Max(60, btnRight - statusLeft);
                return;
            }

            _lblFileTitle.Visible = true;
            _pbFile.Visible = true;
            _lblFileEta.Visible = true;
            _lblOverallTitle.Visible = true;
            _pbOverall.Visible = true;
            _lblOverallEta.Visible = true;

            int fileTitleWidth = 32;
            int overallTitleWidth = 52;
            int etaWidth = totalContentWidth >= 780 ? 86 : 68;
            int skipFileWidth = _btnSkipFile.Visible ? _btnSkipFile.Width : 0;
            int cancelAllWidth = _btnCancelAll.Visible ? _btnCancelAll.Width : 0;

            int itemGap = 4;
            int etaGap = 6;
            int btnGap = 6;
            int sectionGap = totalContentWidth >= 760 ? 14 : 8;

            int fixedSection1 = fileTitleWidth + itemGap + etaGap + etaWidth + (_btnSkipFile.Visible ? (btnGap + skipFileWidth) : 0);
            int fixedSection2 = overallTitleWidth + itemGap + etaGap + etaWidth + (_btnCancelAll.Visible ? (btnGap + cancelAllWidth) : 0);
            int fixedProgressArea = fixedSection1 + fixedSection2 + sectionGap;

            int minStatusWidth = totalContentWidth >= 780 ? 150 : 96;
            int maxPbTotal = Math.Max(100, totalContentWidth - fixedProgressArea - minStatusWidth - 8);
            int pbWidth = Math.Clamp(maxPbTotal / 2, 50, 190);

            int sec2Width = fixedSection2 + pbWidth;
            int sec1Width = fixedSection1 + pbWidth;

            int sec2Right = rightBoundary;
            int sec2Left = sec2Right - sec2Width;
            int sec1Right = sec2Left - sectionGap;
            int sec1Left = sec1Right - sec1Width;

            int statusWidth = Math.Max(minStatusWidth, sec1Left - statusLeft - 10);
            _lblStatus.Location = new Point(statusLeft, centerY - _lblStatus.Height / 2);
            _lblStatus.Width = statusWidth;

            // Section 1: File Progress
            _lblFileTitle.Width = fileTitleWidth;
            _lblFileTitle.Location = new Point(sec1Left, centerY - _lblFileTitle.Height / 2);

            _pbFile.Location = new Point(_lblFileTitle.Right + itemGap, centerY - _pbFile.Height / 2);
            _pbFile.Width = pbWidth;

            _lblFileEta.Location = new Point(_pbFile.Right + etaGap, centerY - _lblFileEta.Height / 2);
            _lblFileEta.Width = etaWidth;

            if (_btnSkipFile.Visible)
            {
                _btnSkipFile.Location = new Point(_lblFileEta.Right + btnGap, centerY - _btnSkipFile.Height / 2);
            }

            // Section 2: Overall Progress
            _lblOverallTitle.Width = overallTitleWidth;
            _lblOverallTitle.Location = new Point(sec2Left, centerY - _lblOverallTitle.Height / 2);

            _pbOverall.Location = new Point(_lblOverallTitle.Right + itemGap, centerY - _pbOverall.Height / 2);
            _pbOverall.Width = pbWidth;

            _lblOverallEta.Location = new Point(_pbOverall.Right + etaGap, centerY - _lblOverallEta.Height / 2);
            _lblOverallEta.Width = etaWidth;

            if (_btnCancelAll.Visible)
            {
                _btnCancelAll.Location = new Point(_lblOverallEta.Right + btnGap, centerY - _btnCancelAll.Height / 2);
            }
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

        private void RegisterEvents()
        {
            var eng = ResilientTransferEngine.Instance;
            _onTaskAdded = task => SafeUI(() => AddOrUpdateTaskItem(task));
            _onTaskProgress = task => SafeUI(() => UpdateTaskProgress(task));
            _onTaskStatusChanged = task => SafeUI(() => UpdateTaskStatus(task));
            _onTaskCompleted = task => SafeUI(() => UpdateTaskCompleted(task));
            _onTaskFailed = (task, ex) => SafeUI(() => UpdateTaskFailed(task, ex));
            _onTaskSkipped = task => SafeUI(() => UpdateTaskSkipped(task));
            _onAllCancelled = () => SafeUI(() => UpdateAllTransfersCancelled());

            eng.TaskAdded += _onTaskAdded;
            eng.TaskProgress += _onTaskProgress;
            eng.TaskStatusChanged += _onTaskStatusChanged;
            eng.TaskCompleted += _onTaskCompleted;
            eng.TaskFailed += _onTaskFailed;
            eng.TaskSkipped += _onTaskSkipped;
            eng.AllTransfersCancelled += _onAllCancelled;
        }

        public event Action<bool> RequestToggleHeight;

        public void ExpandQueue()
        {
            if (!_isExpanded)
            {
                _isExpanded = true;
                _btnToggle.Text = "▼ Hide";
                RequestToggleHeight?.Invoke(false);
                AutoAdjustDetailColumns();
            }
        }

        private void ToggleExpansion()
        {
            _isExpanded = !_isExpanded;
            _btnToggle.Text = _isExpanded ? "▼ Hide" : "▲ Details";
            RequestToggleHeight?.Invoke(!_isExpanded);
            if (_isExpanded)
            {
                AutoAdjustDetailColumns();
            }
        }

        private void AddOrUpdateTaskItem(TransferTask task)
        {
            var lvi = FindItemByTask(task);
            if (lvi == null)
            {
                string itemNum = task.TotalFiles > 1 ? $"{task.FileIndex} of {task.TotalFiles}" : "1 of 1";
                string srcFileName = Path.GetFileName(task.SourcePath);
                if (string.IsNullOrEmpty(srcFileName)) srcFileName = task.SourcePath;

                string srcDisplay = FormatPathWithDevice(task.SourceDevice, task.SourcePath, task.SourceIsRemote);
                string dstDisplay = FormatPathWithDevice(task.DestinationDevice, task.DestinationPath, task.DestinationIsRemote);

                lvi = new ListViewItem(itemNum) { Tag = task };
                lvi.SubItems.Add(srcFileName);
                lvi.SubItems.Add(srcDisplay);
                lvi.SubItems.Add(dstDisplay);
                lvi.SubItems.Add(FileItemInfo.FormatBytes(task.TotalBytes));
                lvi.SubItems.Add(FileItemInfo.FormatBytes(task.TransferredBytes));
                lvi.SubItems.Add(task.StatusMessage);
                lvi.SubItems.Add(FileItemInfo.FormatSpeed(task.SpeedBytesPerSec));
                _lvQueue.Items.Add(lvi);
            }
            else
            {
                UpdateItemValues(lvi, task);
            }
            UpdateHeader(task);
        }

        private void UpdateTaskProgress(TransferTask task)
        {
            var lvi = FindItemByTask(task);
            if (lvi != null) UpdateItemValues(lvi, task);
            UpdateHeader(task);
        }

        private void UpdateTaskStatus(TransferTask task)
        {
            var lvi = FindItemByTask(task);
            if (lvi != null) UpdateItemValues(lvi, task);
            UpdateHeader(task);
        }

        private void UpdateTaskCompleted(TransferTask task)
        {
            var lvi = FindItemByTask(task);
            if (lvi != null)
            {
                UpdateItemValues(lvi, task);
                lvi.ForeColor = Color.FromArgb(80, 220, 120);
            }
            string prefix = task.TotalFiles > 1 ? $"[{task.FileIndex} of {task.TotalFiles}] " : "";
            string fileName = Path.GetFileName(task.SourcePath);
            if (string.IsNullOrEmpty(fileName)) fileName = task.SourcePath;

            SetStatusVisual(VectorIconKind.Transfer, Color.FromArgb(80, 220, 120));
            _lblStatus.ForeColor = Color.FromArgb(220, 225, 235);

            if (task.StatusMessage != null && task.StatusMessage.Contains("Already there"))
            {
                _lblStatus.Text = $"{prefix}Already there: {fileName} (Hash verified)";
            }
            else
            {
                _lblStatus.Text = $"{prefix}Transferred: {fileName} (Complete)";
            }
            UpdateProgressAndEtas(task);
        }

        private void UpdateTaskFailed(TransferTask task, Exception ex)
        {
            var lvi = FindItemByTask(task);
            if (lvi != null)
            {
                UpdateItemValues(lvi, task);
                lvi.ForeColor = Color.FromArgb(255, 95, 95);
            }
            string prefix = task.TotalFiles > 1 ? $"[{task.FileIndex} of {task.TotalFiles}] " : "";
            string name = Path.GetFileName(task.SourcePath);
            if (string.IsNullOrEmpty(name)) name = task.SourcePath;
            SetStatusVisual(VectorIconKind.Warning, Color.FromArgb(255, 95, 95));
            _lblStatus.ForeColor = Color.FromArgb(255, 130, 130);
            _lblStatus.Text = $"{prefix}Failed: {name} ({ex.Message})";
            _lblSpeed.Text = "Failed";
            _lblFileEta.Text = "Error";
            UpdateProgressAndEtas(task);
            ExpandQueue();
        }

        private void UpdateTaskSkipped(TransferTask task)
        {
            var lvi = FindItemByTask(task);
            if (lvi != null)
            {
                UpdateItemValues(lvi, task);
                lvi.ForeColor = Color.FromArgb(255, 175, 75);
            }
            string prefix = task.TotalFiles > 1 ? $"[{task.FileIndex} of {task.TotalFiles}] " : "";
            string name = Path.GetFileName(task.SourcePath);
            if (string.IsNullOrEmpty(name)) name = task.SourcePath;
            SetStatusVisual(VectorIconKind.Skip, Color.FromArgb(255, 175, 75));
            _lblStatus.ForeColor = Color.FromArgb(255, 200, 120);
            if (!string.IsNullOrEmpty(task.StatusMessage) && task.StatusMessage.Contains("Permission Denied"))
            {
                _lblStatus.Text = $"{prefix}Skipped (Permission Denied): {name}";
            }
            else
            {
                _lblStatus.Text = $"{prefix}Skipped: {name}";
            }
            _lblFileEta.Text = "Skipped";
            UpdateProgressAndEtas(task);
        }

        private void UpdateAllTransfersCancelled()
        {
            SetStatusVisual(VectorIconKind.Stop, Color.FromArgb(220, 110, 110));
            _lblStatus.ForeColor = Color.FromArgb(220, 110, 110);
            _lblStatus.Text = "All Transfers Cancelled";
            _lblFileEta.Text = "Cancelled";
            _lblOverallEta.Text = "Cancelled";
            _lblSpeed.Text = "Idle";
            _lblSpeed.ForeColor = Color.FromArgb(160, 160, 160);
            _etaTimer?.Stop();
            _batchStartTime = DateTime.MinValue;
            _smoothedOverallSpeed = 0;
            _smoothedFileSpeed = 0;
            _lastActiveTask = null;
            _btnSkipFile.Visible = false;
            _btnCancelAll.Visible = false;
            _btnSkipFile.Enabled = false;
            _btnCancelAll.Enabled = false;
            LayoutTopBarControls();

            foreach (ListViewItem lvi in _lvQueue.Items)
            {
                if (lvi.Tag is TransferTask t && (t.Status == TransferStatus.Cancelled || t.Status == TransferStatus.Queued || t.Status == TransferStatus.Retrying || t.Status == TransferStatus.Transferring || t.Status == TransferStatus.Connecting))
                {
                    t.Status = TransferStatus.Cancelled;
                    t.StatusMessage = "Cancelled by user";
                    UpdateItemValues(lvi, t);
                    lvi.ForeColor = Color.FromArgb(220, 110, 110);
                }
            }
        }

        private void SetStatusVisual(VectorIconKind kind, Color color)
        {
            if (_picStatus == null) return;
            var bmp = VectorIconHelper.GetCachedBitmap(kind, 14, color);
            if (_picStatus.Image != bmp)
            {
                _picStatus.Image = bmp;
            }
        }

        private static void SetSubItemText(ListViewItem lvi, int index, string text)
        {
            if (index < lvi.SubItems.Count)
            {
                if (lvi.SubItems[index].Text != text)
                {
                    lvi.SubItems[index].Text = text;
                }
            }
            else
            {
                lvi.SubItems.Add(text);
            }
        }

        public static string FormatPathWithDevice(DeviceConnection device, string path, bool isRemoteFallback)
        {
            if (string.IsNullOrEmpty(path)) return "";

            string machinePrefix;
            if (device != null)
            {
                if (device.IsLocal)
                {
                    machinePrefix = "Local PC: ";
                }
                else
                {
                    string host = !string.IsNullOrWhiteSpace(device.Host) ? device.Host : device.ComputerName;
                    machinePrefix = $"{host}: ";
                }
            }
            else
            {
                machinePrefix = isRemoteFallback ? "Remote: " : "Local PC: ";
            }

            return machinePrefix + path;
        }

        private void UpdateItemValues(ListViewItem lvi, TransferTask task)
        {
            string itemNum = task.TotalFiles > 1 ? $"{task.FileIndex} of {task.TotalFiles}" : "1 of 1";
            string srcFileName = Path.GetFileName(task.SourcePath);
            if (string.IsNullOrEmpty(srcFileName)) srcFileName = task.SourcePath;

            string srcDisplay = FormatPathWithDevice(task.SourceDevice, task.SourcePath, task.SourceIsRemote);
            string dstDisplay = FormatPathWithDevice(task.DestinationDevice, task.DestinationPath, task.DestinationIsRemote);
            string sizeStr = FileItemInfo.FormatBytes(task.TotalBytes);
            string transStr = $"{FileItemInfo.FormatBytes(task.TransferredBytes)} ({task.ProgressPercentage:F0}%)";

            SetSubItemText(lvi, 0, itemNum);
            SetSubItemText(lvi, 1, srcFileName);
            SetSubItemText(lvi, 2, srcDisplay);
            SetSubItemText(lvi, 3, dstDisplay);
            SetSubItemText(lvi, 4, sizeStr);
            SetSubItemText(lvi, 5, transStr);

            if (task.Status == TransferStatus.Retrying)
            {
                string retryMsg = !string.IsNullOrWhiteSpace(task.StatusMessage)
                    ? task.StatusMessage
                    : "Connection interrupted - retrying...";
                SetSubItemText(lvi, 6, retryMsg);
                SetSubItemText(lvi, 7, "Waiting...");
                if (lvi.ForeColor != Color.FromArgb(255, 175, 45))
                    lvi.ForeColor = Color.FromArgb(255, 175, 45);
            }
            else
            {
                SetSubItemText(lvi, 6, task.StatusMessage);
                SetSubItemText(lvi, 7, FileItemInfo.FormatSpeed(task.SpeedBytesPerSec));

                Color targetColor;
                if (task.Status == TransferStatus.Failed)
                    targetColor = Color.FromArgb(240, 80, 80);
                else if (task.Status == TransferStatus.Transferring || task.Status == TransferStatus.Connecting)
                    targetColor = Color.FromArgb(120, 185, 255);
                else if (task.Status == TransferStatus.Completed)
                    targetColor = Color.FromArgb(80, 220, 120);
                else if (task.Status == TransferStatus.Skipped)
                    targetColor = Color.FromArgb(255, 175, 75);
                else if (task.Status == TransferStatus.Cancelled)
                    targetColor = Color.FromArgb(220, 110, 110);
                else
                    targetColor = Color.FromArgb(235, 240, 250);

                if (lvi.ForeColor != targetColor)
                    lvi.ForeColor = targetColor;
            }
        }

        private void UpdateHeader(TransferTask task)
        {
            string prefix = task.TotalFiles > 1 ? $"[{task.FileIndex} of {task.TotalFiles}] " : "";
            if (task.Status == TransferStatus.Retrying)
            {
                SetStatusVisual(VectorIconKind.Warning, Color.FromArgb(255, 175, 45));
                _lblStatus.ForeColor = Color.FromArgb(255, 175, 45);
                string retryMsg = !string.IsNullOrWhiteSpace(task.StatusMessage)
                    ? task.StatusMessage
                    : "Connection Interrupted: Retrying...";
                _lblStatus.Text = $"{prefix}{retryMsg}";
                _lblSpeed.ForeColor = Color.FromArgb(255, 175, 45);
                _lblSpeed.Text = "Waiting...";
            }
            else if (task.Status == TransferStatus.Failed)
            {
                SetStatusVisual(VectorIconKind.Warning, Color.FromArgb(255, 95, 95));
                _lblStatus.ForeColor = Color.FromArgb(255, 130, 130);
                _lblStatus.Text = $"{prefix}{task.StatusMessage}";
            }
            else
            {
                SetStatusVisual(VectorIconKind.Transfer, Color.FromArgb(100, 195, 255));
                _lblStatus.ForeColor = Color.FromArgb(220, 220, 220);
                _lblStatus.Text = $"{prefix}{task.StatusMessage}";
                _lblSpeed.ForeColor = Color.FromArgb(100, 210, 255);
            }
            UpdateProgressAndEtas(task);
        }

        private string FormatETA(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0)
                return "--";

            var ts = TimeSpan.FromSeconds(seconds);
            if (ts.TotalHours >= 1)
            {
                int hours = (int)ts.TotalHours;
                int mins = ts.Minutes;
                return mins > 0 ? $"{hours}h {mins}m" : $"{hours}h";
            }
            else if (ts.TotalMinutes >= 1)
            {
                int mins = ts.Minutes;
                int secs = ts.Seconds;
                return secs > 0 ? $"{mins}m {secs}s" : $"{mins}m";
            }
            else
            {
                int secs = Math.Max(1, (int)Math.Round(seconds));
                return $"{secs}s";
            }
        }

        private void UpdateProgressAndEtas(TransferTask currentTask)
        {
            if (currentTask == null)
            {
                _pbOverall.Value = 0;
                _pbFile.Value = 0;
                _lblOverallEta.Text = "ETA: --";
                _lblFileEta.Text = "ETA: --";
                _lblSpeed.Text = "0.0 KB/s";
                _etaTimer?.Stop();
                _batchStartTime = DateTime.MinValue;
                _smoothedOverallSpeed = 0;
                _smoothedFileSpeed = 0;
                _lastActiveTask = null;
                if (_btnSkipFile.Visible || _btnCancelAll.Visible)
                {
                    _btnSkipFile.Visible = false;
                    _btnCancelAll.Visible = false;
                    LayoutTopBarControls();
                }
                return;
            }

            _lastActiveTask = currentTask;
            string curBatchId = currentTask.BatchId ?? "";

            // Aggregate overall batch status across all items in the queue
            long batchTotalBytes = currentTask.BatchTotalBytes;
            long batchTransferredBytes = 0;
            int batchTotalCount = Math.Max(1, currentTask.TotalFiles);
            int batchCompletedCount = 0;
            int batchActiveCount = 0;

            if (batchTotalBytes <= 0)
            {
                long sumBytes = 0;
                foreach (ListViewItem lvi in _lvQueue.Items)
                {
                    if (lvi.Tag is TransferTask t && (string.IsNullOrEmpty(curBatchId) || t.BatchId == curBatchId))
                    {
                        sumBytes += t.TotalBytes;
                    }
                }
                batchTotalBytes = sumBytes;
            }

            foreach (ListViewItem lvi in _lvQueue.Items)
            {
                if (lvi.Tag is TransferTask t)
                {
                    bool inBatch = string.IsNullOrEmpty(curBatchId) || t.BatchId == curBatchId;
                    if (inBatch)
                    {
                        batchTransferredBytes += t.TransferredBytes;
                        if (t.Status == TransferStatus.Completed ||
                            t.Status == TransferStatus.Skipped ||
                            t.Status == TransferStatus.Failed ||
                            t.Status == TransferStatus.Cancelled)
                        {
                            batchCompletedCount++;
                        }
                        else if (t.Status == TransferStatus.Queued ||
                                 t.Status == TransferStatus.Connecting ||
                                 t.Status == TransferStatus.Transferring ||
                                 t.Status == TransferStatus.Retrying)
                        {
                            batchActiveCount++;
                        }
                    }
                }
            }

            if (_activeBatchId != curBatchId || _batchStartTime == DateTime.MinValue)
            {
                _activeBatchId = curBatchId;
                _batchStartTime = DateTime.UtcNow;
                // Record pre-existing resumed bytes as baseline so resumed chunks never inflate ETA speed
                _batchStartTransferredBytes = batchTransferredBytes;
                _smoothedOverallSpeed = currentTask.SpeedBytesPerSec > 0 ? currentTask.SpeedBytesPerSec : 0;
            }

            double totalBatchElapsed = (DateTime.UtcNow - _batchStartTime).TotalSeconds;
            double batchBytesDelta = Math.Max(0, batchTransferredBytes - _batchStartTransferredBytes);
            double avgBatchSpeed = totalBatchElapsed > 0.3 ? (batchBytesDelta / totalBatchElapsed) : 0;

            if (currentTask.SpeedBytesPerSec > 0)
            {
                _smoothedOverallSpeed = _smoothedOverallSpeed <= 0
                    ? currentTask.SpeedBytesPerSec
                    : (_smoothedOverallSpeed * 0.7 + currentTask.SpeedBytesPerSec * 0.3);
            }
            else if (currentTask.Status == TransferStatus.Retrying)
            {
                _smoothedOverallSpeed *= 0.85;
            }
            else if (avgBatchSpeed > 0)
            {
                _smoothedOverallSpeed = _smoothedOverallSpeed <= 0
                    ? avgBatchSpeed
                    : (_smoothedOverallSpeed * 0.85 + avgBatchSpeed * 0.15);
            }

            double activeSpeed = _smoothedOverallSpeed > 0
                ? _smoothedOverallSpeed
                : (avgBatchSpeed > 0 ? avgBatchSpeed : currentTask.SpeedBytesPerSec);

            // --- 1. Per-File Progress and ETA ---
            int filePct = (int)Math.Min(100, Math.Max(0, currentTask.ProgressPercentage));
            _pbFile.Value = filePct;

            string taskKey = currentTask.Id;
            if (_currentFileKey != taskKey)
            {
                _currentFileKey = taskKey;
                _fileStartTime = DateTime.UtcNow;
                _fileSessionStartBytes = currentTask.TransferredBytes;
                _smoothedFileSpeed = activeSpeed > 0 ? activeSpeed : currentTask.SpeedBytesPerSec;
            }

            double fileElapsed = (DateTime.UtcNow - _fileStartTime).TotalSeconds;
            long fileSessionBytes = Math.Max(0, currentTask.TransferredBytes - _fileSessionStartBytes);

            if (currentTask.SpeedBytesPerSec > 0)
            {
                _smoothedFileSpeed = _smoothedFileSpeed <= 0
                    ? currentTask.SpeedBytesPerSec
                    : (_smoothedFileSpeed * 0.65 + currentTask.SpeedBytesPerSec * 0.35);
            }
            else if (fileElapsed > 0.3 && fileSessionBytes > 0)
            {
                double instSpeed = fileSessionBytes / fileElapsed;
                _smoothedFileSpeed = _smoothedFileSpeed <= 0
                    ? instSpeed
                    : (_smoothedFileSpeed * 0.75 + instSpeed * 0.25);
            }

            double effectiveFileSpeed = _smoothedFileSpeed > 0
                ? _smoothedFileSpeed
                : (activeSpeed > 0 ? activeSpeed : currentTask.SpeedBytesPerSec);

            long fileRemainingBytes = Math.Max(0, currentTask.TotalBytes - currentTask.TransferredBytes);

            if (currentTask.Status == TransferStatus.Completed)
            {
                _pbFile.Value = 100;
                _lblFileEta.Text = "Done";
            }
            else if (currentTask.Status == TransferStatus.Failed)
            {
                _lblFileEta.Text = "Error";
            }
            else if (currentTask.Status == TransferStatus.Cancelled)
            {
                _lblFileEta.Text = "Cancelled";
            }
            else if (currentTask.Status == TransferStatus.Skipped)
            {
                _lblFileEta.Text = "Skipped";
            }
            else if (currentTask.Status == TransferStatus.Retrying)
            {
                _lblFileEta.Text = "Waiting...";
            }
            else if (currentTask.Status == TransferStatus.Transferring)
            {
                if (effectiveFileSpeed > 0 && fileRemainingBytes > 0)
                {
                    double fileEtaSec = fileRemainingBytes / effectiveFileSpeed;
                    _lblFileEta.Text = $"ETA: {FormatETA(fileEtaSec)}";
                }
                else if (fileRemainingBytes == 0 && currentTask.TotalBytes > 0)
                {
                    _lblFileEta.Text = "Done";
                }
                else
                {
                    _lblFileEta.Text = "ETA: --";
                }
            }
            else
            {
                _lblFileEta.Text = "ETA: --";
            }

            // --- 2. Overall Batch Progress and ETA ---
            double overallPct = 0;
            if (batchTotalBytes > 0)
            {
                overallPct = (double)batchTransferredBytes / batchTotalBytes * 100.0;
            }
            else if (batchTotalCount > 0)
            {
                double fileFraction = currentTask.ProgressPercentage / 100.0;
                overallPct = ((batchCompletedCount + fileFraction) / batchTotalCount) * 100.0;
            }
            overallPct = Math.Min(100.0, Math.Max(0.0, overallPct));
            _pbOverall.Value = (int)overallPct;

            long batchRemainingBytes = Math.Max(0, batchTotalBytes - batchTransferredBytes);
            bool isAllDone = batchCompletedCount >= batchTotalCount && batchActiveCount == 0;

            if (isAllDone)
            {
                _pbOverall.Value = 100;
                _lblOverallEta.Text = "Done";
                _etaTimer?.Stop();
                _batchStartTime = DateTime.MinValue;
                _smoothedOverallSpeed = 0;
            }
            else if (currentTask.Status == TransferStatus.Retrying)
            {
                _lblOverallEta.Text = "Waiting...";
            }
            else if (activeSpeed > 0 && batchRemainingBytes > 0)
            {
                double overallEtaSec = batchRemainingBytes / activeSpeed;
                _lblOverallEta.Text = $"ETA: {FormatETA(overallEtaSec)}";
            }
            else if (batchRemainingBytes == 0 && batchTotalBytes > 0)
            {
                _lblOverallEta.Text = "Done";
            }
            else
            {
                _lblOverallEta.Text = "ETA: --";
            }

            // Timer management
            if (currentTask.Status == TransferStatus.Transferring || currentTask.Status == TransferStatus.Retrying)
            {
                if (!_etaTimer.Enabled) _etaTimer.Start();
            }
            else if (isAllDone && _etaTimer.Enabled)
            {
                _etaTimer.Stop();
            }

            // Speed display
            if (currentTask.Status == TransferStatus.Retrying)
            {
                _lblSpeed.ForeColor = Color.FromArgb(255, 175, 45);
                _lblSpeed.Text = "Waiting...";
            }
            else if (activeSpeed > 0 && currentTask.Status == TransferStatus.Transferring)
            {
                _lblSpeed.ForeColor = Color.FromArgb(100, 210, 255);
                _lblSpeed.Text = FileItemInfo.FormatSpeed(activeSpeed);
            }
            else if (isAllDone)
            {
                _lblSpeed.ForeColor = Color.FromArgb(160, 160, 160);
                _lblSpeed.Text = "Idle";
            }

            // Button states and dynamic visibility (keep Skip/Cancel active during Retrying and Connecting too!)
            bool canSkipCurrent = currentTask.Status == TransferStatus.Transferring ||
                                  currentTask.Status == TransferStatus.Retrying ||
                                  currentTask.Status == TransferStatus.Connecting;
            bool isBatchActive = !isAllDone && (batchActiveCount > 0 || canSkipCurrent || currentTask.Status == TransferStatus.Queued);

            bool shouldShowButtons = isBatchActive || canSkipCurrent;
            bool visibilityChanged = false;

            if (_btnSkipFile.Visible != shouldShowButtons)
            {
                _btnSkipFile.Visible = shouldShowButtons;
                visibilityChanged = true;
            }
            if (_btnCancelAll.Visible != shouldShowButtons)
            {
                _btnCancelAll.Visible = shouldShowButtons;
                visibilityChanged = true;
            }

            _btnSkipFile.Enabled = canSkipCurrent;
            _btnCancelAll.Enabled = isBatchActive;

            if (visibilityChanged)
            {
                LayoutTopBarControls();
            }
        }

        private ListViewItem FindItemByTask(TransferTask task)
        {
            foreach (ListViewItem item in _lvQueue.Items)
            {
                if (item.Tag == task) return item;
            }
            return null;
        }

        public void AutoAdjustDetailColumns()
        {
            if (_lvQueue == null || _lvQueue.Columns.Count < 8 || IsDisposed || Disposing) return;

            int[] defaultMins = { 68, 150, 220, 220, 86, 130, 250, 90 };
            int[] maxCaps = { 100, 320, 420, 420, 140, 200, 460, 150 };

            try
            {
                using var g = _lvQueue.CreateGraphics();
                for (int col = 0; col < 8; col++)
                {
                    var header = _lvQueue.Columns[col];
                    int maxRequired = Math.Max(defaultMins[col], TextRenderer.MeasureText(g, header.Text, _lvQueue.Font).Width + 28);

                    foreach (ListViewItem item in _lvQueue.Items)
                    {
                        if (col < item.SubItems.Count)
                        {
                            string text = item.SubItems[col].Text;
                            if (!string.IsNullOrEmpty(text))
                            {
                                int textWidth = TextRenderer.MeasureText(g, text, _lvQueue.Font).Width + 28;
                                if (textWidth > maxRequired)
                                {
                                    maxRequired = textWidth;
                                }
                            }
                        }
                    }

                    int capped = Math.Min(maxCaps[col], maxRequired);
                    if (header.Width < capped)
                    {
                        header.Width = capped;
                    }
                }
            }
            catch { }
        }

        private void ClearFinishedTasks()
        {
            _lvQueue.BeginUpdate();
            try
            {
                for (int i = _lvQueue.Items.Count - 1; i >= 0; i--)
                {
                    var task = (TransferTask)_lvQueue.Items[i].Tag;
                    if (task.Status == TransferStatus.Completed ||
                        task.Status == TransferStatus.Skipped ||
                        task.Status == TransferStatus.Cancelled ||
                        task.Status == TransferStatus.Failed)
                    {
                        _lvQueue.Items.RemoveAt(i);
                    }
                }
            }
            finally
            {
                _lvQueue.EndUpdate();
            }

            bool hasActive = false;
            foreach (ListViewItem item in _lvQueue.Items)
            {
                if (item.Tag is TransferTask t &&
                    (t.Status == TransferStatus.Queued ||
                     t.Status == TransferStatus.Connecting ||
                     t.Status == TransferStatus.Transferring ||
                     t.Status == TransferStatus.Retrying))
                {
                    hasActive = true;
                    break;
                }
            }

            if (!hasActive)
            {
                _etaTimer?.Stop();
                _batchStartTime = DateTime.MinValue;
                _smoothedOverallSpeed = 0;
                _smoothedFileSpeed = 0;
                _lastActiveTask = null;
                _btnSkipFile.Visible = false;
                _btnCancelAll.Visible = false;
                _btnSkipFile.Enabled = false;
                _btnCancelAll.Enabled = false;
                LayoutTopBarControls();
            }

            if (_lvQueue.Items.Count == 0)
            {
                SetStatusVisual(VectorIconKind.Transfer, Color.FromArgb(100, 195, 255));
                _lblStatus.ForeColor = Color.FromArgb(220, 225, 235);
                _lblStatus.Text = "Transfer Engine: Idle";
                _pbOverall.Value = 0;
                _pbFile.Value = 0;
                _lblOverallEta.Text = "ETA: --";
                _lblFileEta.Text = "ETA: --";
                _lblSpeed.ForeColor = Color.FromArgb(80, 210, 130);
                _lblSpeed.Text = "0.0 KB/s";
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                var eng = ResilientTransferEngine.Instance;
                if (_onTaskAdded != null) eng.TaskAdded -= _onTaskAdded;
                if (_onTaskProgress != null) eng.TaskProgress -= _onTaskProgress;
                if (_onTaskStatusChanged != null) eng.TaskStatusChanged -= _onTaskStatusChanged;
                if (_onTaskCompleted != null) eng.TaskCompleted -= _onTaskCompleted;
                if (_onTaskFailed != null) eng.TaskFailed -= _onTaskFailed;
                if (_onTaskSkipped != null) eng.TaskSkipped -= _onTaskSkipped;
                if (_onAllCancelled != null) eng.AllTransfersCancelled -= _onAllCancelled;

                _etaTimer?.Stop();
                _etaTimer?.Dispose();
                _toolTip?.Dispose();
                _queueMenu?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
