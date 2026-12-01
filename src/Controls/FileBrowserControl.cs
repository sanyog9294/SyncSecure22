using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Renci.SshNet;
using SyncSecure22.Forms;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22.Controls
{
    public class FileBrowserControl : UserControl
    {
        public DeviceConnection Device { get; }
        public string CurrentPath { get; private set; }

        public event Action<DeviceConnection, List<FileItemInfo>, string> TransferRequested;
        public event Action<DeviceConnection, List<FileItemInfo>, DeviceConnection, string, bool> PasteRequested;

        private Panel _addressBar;
        private TextBox _txtPath;
        private Button _btnBack;
        private Button _btnRefresh;
        private Button _btnNewFolder;
        private Button _btnTransfer;
        private ListView _lvFiles;
        private Panel _statusPanel;
        private Label _lblStatus;

        private ConnectionOverlayControl _overlayPanel;
        private System.Windows.Forms.Timer _heartbeatTimer;
        private bool _isConnectionInterrupted = false;
        private bool _isCheckingHealth = false;

        private ContextMenuStrip _contextMenu;
        private readonly object _sftpLock = new object();
        private CancellationTokenSource _lifecycleCts = new CancellationTokenSource();
        private bool _connectionInitialized = false;
        private Bitmap _newFolderIconBitmap;
        private Font _boldMenuFont;
        private SftpClient _sftpClient;
        private ImageList _imageList;

        private long _totalBytesInDir = 0;
        private int _totalItemCount = 0;

        public FileBrowserControl(DeviceConnection device)
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint,
                true
            );
            DoubleBuffered = true;
            Device = device;
            InitializeComponent();
            SetupContextMenu();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!_connectionInitialized && !DesignMode)
            {
                _connectionInitialized = true;
                InitializeConnection();
            }
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            BackColor = Color.FromArgb(22, 22, 22);
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9F);

            _imageList = CreateFileIconsImageList();

            // Address bar
            _addressBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Color.FromArgb(28, 28, 28),
                Padding = new Padding(6, 5, 6, 5)
            };
            _addressBar.SuspendLayout();

            // Requirement: Centered MS Paint-style Hollow Left Arrow Button
            _btnBack = new Button
            {
                Text = "",
                Width = 36,
                Height = 27,
                BackColor = Color.FromArgb(16, 130, 230), // Vibrant Blue
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Location = new Point(6, 5)
            };
            _btnBack.FlatAppearance.BorderSize = 0;
            _btnBack.FlatAppearance.MouseOverBackColor = Color.FromArgb(40, 150, 245);
            _btnBack.FlatAppearance.MouseDownBackColor = Color.FromArgb(10, 100, 190);
            _btnBack.Click += (s, e) => NavigateUp();
            _btnBack.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                int cx = _btnBack.ClientSize.Width / 2;
                int cy = _btnBack.ClientSize.Height / 2;

                // MS Paint-style hollow block arrow pointing left, centered at (cx, cy)
                var points = new Point[]
                {
                    new Point(cx - 7, cy),      // Left tip
                    new Point(cx - 1, cy - 6),  // Top corner of arrowhead
                    new Point(cx - 1, cy - 3),  // Top inner notch connecting to shaft
                    new Point(cx + 7, cy - 3),  // Top-right corner of shaft
                    new Point(cx + 7, cy + 3),  // Bottom-right corner of shaft
                    new Point(cx - 1, cy + 3),  // Bottom inner notch connecting to shaft
                    new Point(cx - 1, cy + 6)   // Bottom corner of arrowhead
                };

                using (var pen = new Pen(Color.White, 1.8f))
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawPolygon(pen, points);
                }
            };

            _btnRefresh = new Button
            {
                Text = "",
                Width = 34,
                Height = 27,
                BackColor = Color.FromArgb(45, 48, 56),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Refresh, 15, Color.FromArgb(220, 228, 240)),
                ImageAlign = ContentAlignment.MiddleCenter,
                Location = new Point(46, 5)
            };
            _btnRefresh.FlatAppearance.BorderSize = 0;
            _btnRefresh.FlatAppearance.MouseOverBackColor = Color.FromArgb(62, 66, 78);
            _btnRefresh.FlatAppearance.MouseDownBackColor = Color.FromArgb(36, 39, 46);
            _btnRefresh.Click += (s, e) => NavigateTo(CurrentPath);

            _txtPath = new TextBox
            {
                Location = new Point(86, 6),
                Width = 250,
                BackColor = Color.FromArgb(36, 36, 36),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9F)
            };
            _txtPath.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    NavigateTo(_txtPath.Text.Trim());
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    _txtPath.Text = CurrentPath ?? "";
                    FocusFileList();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                else if (e.Control && e.KeyCode == Keys.A)
                {
                    _txtPath.SelectAll();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            _txtPath.Leave += (s, e) =>
            {
                // Revert uncommitted edits back to actual CurrentPath rather than navigating on accidental blur
                if (!string.IsNullOrEmpty(CurrentPath) &&
                    !string.Equals(_txtPath.Text, CurrentPath, StringComparison.Ordinal))
                {
                    _txtPath.Text = CurrentPath;
                }
            };

            _newFolderIconBitmap = CreateNewFolderPlusIcon(16, 16);
            _btnNewFolder = new Button
            {
                Text = "",
                Width = 76,
                Height = 27,
                BackColor = Color.FromArgb(45, 48, 56),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F),
                Location = new Point(344, 5)
            };
            _btnNewFolder.FlatAppearance.BorderSize = 0;
            _btnNewFolder.Click += (s, e) => CreateNewFolder();

            bool isFolderHovered = false;
            bool isFolderPressed = false;
            _btnNewFolder.MouseEnter += (s, e) => { isFolderHovered = true; _btnNewFolder.Invalidate(); };
            _btnNewFolder.MouseLeave += (s, e) => { isFolderHovered = false; isFolderPressed = false; _btnNewFolder.Invalidate(); };
            _btnNewFolder.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { isFolderPressed = true; _btnNewFolder.Invalidate(); } };
            _btnNewFolder.MouseUp += (s, e) => { isFolderPressed = false; _btnNewFolder.Invalidate(); };
            _btnNewFolder.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                Color bg = isFolderPressed ? Color.FromArgb(36, 39, 46) :
                           isFolderHovered ? Color.FromArgb(62, 66, 78) : Color.FromArgb(45, 48, 56);

                using (var brush = new SolidBrush(bg))
                    g.FillRectangle(brush, _btnNewFolder.ClientRectangle);

                // Fixed coordinates - NEVER shifts 1px on focus, click or selection change
                int iconY = (_btnNewFolder.Height - 16) / 2;
                int iconX = 8;
                if (_newFolderIconBitmap != null)
                    g.DrawImage(_newFolderIconBitmap, iconX, iconY, 16, 16);

                int textX = iconX + 16 + 6;
                using (var brushText = new SolidBrush(Color.White))
                using (var sf = new StringFormat
                {
                    Alignment = StringAlignment.Near,
                    LineAlignment = StringAlignment.Center
                })
                {
                    g.DrawString("New", _btnNewFolder.Font, brushText, new RectangleF(textX, 0, _btnNewFolder.Width - textX, _btnNewFolder.Height), sf);
                }
            };

            _btnTransfer = new Button
            {
                Text = "Transfer →",
                Location = new Point(426, 5),
                Width = 114,
                Height = 27,
                BackColor = Color.FromArgb(16, 130, 230),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Transfer, 14, Color.White),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(6, 0, 4, 0)
            };
            _btnTransfer.FlatAppearance.BorderSize = 0;
            _btnTransfer.FlatAppearance.MouseOverBackColor = Color.FromArgb(34, 148, 246);
            _btnTransfer.FlatAppearance.MouseDownBackColor = Color.FromArgb(10, 105, 195);
            _btnTransfer.Click += (s, e) => TriggerTransfer();

            _addressBar.Controls.Add(_btnBack);
            _addressBar.Controls.Add(_btnRefresh);
            _addressBar.Controls.Add(_txtPath);
            _addressBar.Controls.Add(_btnNewFolder);
            _addressBar.Controls.Add(_btnTransfer);

            // Clean Minimalist Status Bar
            _statusPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                BackColor = Color.FromArgb(20, 20, 20),
                Padding = new Padding(8, 3, 8, 3)
            };

            _lblStatus = new Label
            {
                Text = "0 B of 0 B in 0 of 0",
                Dock = DockStyle.Fill,
                ForeColor = Color.FromArgb(190, 195, 205),
                Font = new Font("Segoe UI", 8.5F),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            _statusPanel.Controls.Add(_lblStatus);

            // File list view (NO table grid lines!)
            _lvFiles = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                BackColor = Color.FromArgb(22, 22, 22),
                ForeColor = Color.FromArgb(235, 235, 235),
                BorderStyle = BorderStyle.None,
                SmallImageList = _imageList,
                Font = new Font("Segoe UI", 9F)
            };

            _lvFiles.Columns.Add("Name", 240, HorizontalAlignment.Left);
            _lvFiles.Columns.Add("Size", 85, HorizontalAlignment.Right);
            _lvFiles.Columns.Add("Type", 120, HorizontalAlignment.Left);
            _lvFiles.Columns.Add("Changed", 145, HorizontalAlignment.Left);

            _lvFiles.ColumnClick += HandleColumnClick;
            _lvFiles.DoubleClick += (s, e) => HandleItemDoubleClick();
            _lvFiles.ItemSelectionChanged += (s, e) => UpdateSelectionStatus();
            _lvFiles.Resize += (s, e) => AdjustColumnsToFit();
            _lvFiles.KeyDown += (s, e) =>
            {
                bool handled = true;
                if (e.Control && e.Shift && e.KeyCode == Keys.N) CreateNewFolder();
                else if (e.Control && e.KeyCode == Keys.A) SelectAllItems();
                else if (e.Control && e.KeyCode == Keys.C) CopySelectedItems(isCut: false);
                else if (e.Control && e.KeyCode == Keys.X) CopySelectedItems(isCut: true);
                else if (e.Control && e.KeyCode == Keys.V) PasteItems();
                else if (e.Alt && e.KeyCode == Keys.Enter)
                {
                    if (_lvFiles.SelectedItems.Count > 0) ShowPropertiesForSelected();
                    else ShowPropertiesForCurrentDir();
                }
                else if (e.KeyCode == Keys.F2) RenameSelectedItem();
                else if (e.KeyCode == Keys.Enter) HandleItemDoubleClick();
                else if (e.KeyCode == Keys.Back) NavigateUp();
                else if (e.KeyCode == Keys.F5) NavigateTo(CurrentPath);
                else if (e.KeyCode == Keys.Delete) DeleteSelectedItems();
                else handled = false;

                if (handled)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };

            _addressBar.Resize += (s, e) => LayoutAddressBar();
            LayoutAddressBar();
            UpdateSortColumnHeaders();
            _addressBar.ResumeLayout(false);

            _overlayPanel = new ConnectionOverlayControl
            {
                Visible = false
            };

            Controls.Add(_overlayPanel);
            Controls.Add(_lvFiles);
            Controls.Add(_statusPanel);
            Controls.Add(_addressBar);
            UiSmoothnessHelper.EnableDoubleBufferingRecursive(this);
            ResumeLayout(false);
        }

        private void LayoutAddressBar()
        {
            if (_addressBar == null || _txtPath == null || _btnNewFolder == null || _btnTransfer == null) return;
            int avail = _addressBar.Width - 86 - 202;
            if (avail > 80) _txtPath.Width = avail;
            _btnNewFolder.Left = _txtPath.Right + 6;
            _btnTransfer.Left = _btnNewFolder.Right + 6;
        }

        private void AdjustColumnsToFit()
        {
            if (_lvFiles == null || _lvFiles.Columns.Count < 4) return;
            int fixedWidth = _lvFiles.Columns[1].Width + _lvFiles.Columns[2].Width + _lvFiles.Columns[3].Width;
            int targetNameWidth = _lvFiles.ClientSize.Width - fixedWidth - 6;
            if (targetNameWidth >= 150)
            {
                _lvFiles.Columns[0].Width = targetNameWidth;
            }
        }

        public void FocusFileList()
        {
            if (_lvFiles != null && _lvFiles.CanFocus)
            {
                _lvFiles.Focus();
            }
        }

        public void FocusAddressBar()
        {
            if (_txtPath != null && _txtPath.CanFocus)
            {
                _txtPath.Focus();
                _txtPath.SelectAll();
            }
        }

        private void SetupContextMenu()
        {
            _contextMenu = new ContextMenuStrip
            {
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F),
                ShowImageMargin = true
            };
            _contextMenu.Opening += (s, e) => BuildContextMenuItems();
            _lvFiles.ContextMenuStrip = _contextMenu;
        }

        private void DisposeMenuItems()
        {
            if (_contextMenu == null) return;
            for (int i = _contextMenu.Items.Count - 1; i >= 0; i--)
            {
                var item = _contextMenu.Items[i];
                _contextMenu.Items.RemoveAt(i);
                item.Dispose();
            }
        }

        private void BuildContextMenuItems()
        {
            DisposeMenuItems();
            _boldMenuFont ??= new Font(_contextMenu.Font, FontStyle.Bold);
            Color menuIconColor = Color.FromArgb(220, 226, 236);
            Color accentIconColor = Color.FromArgb(75, 175, 255);

            if (IsThisPC(CurrentPath))
            {
                if (_lvFiles.SelectedItems.Count == 1 && _lvFiles.SelectedItems[0].Tag is FileItemInfo driveItem)
                {
                    var itemOpen = new ToolStripMenuItem(
                        $"Open {driveItem.Name}",
                        VectorIconHelper.GetCachedBitmap(VectorIconKind.Folder, 16, accentIconColor),
                        (s, e) => NavigateTo(driveItem.FullPath))
                    {
                        Font = _boldMenuFont
                    };
                    var itemDriveProps = new ToolStripMenuItem(
                        "Drive Summary",
                        VectorIconHelper.GetCachedBitmap(VectorIconKind.Properties, 16, menuIconColor),
                        (s, e) => ShowDriveSummary(driveItem));
                    _contextMenu.Items.Add(itemOpen);
                    _contextMenu.Items.Add(itemDriveProps);
                    _contextMenu.Items.Add(new ToolStripSeparator());
                }

                var itemRefreshDrives = new ToolStripMenuItem(
                    "Refresh",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Refresh, 16, menuIconColor),
                    (s, e) => NavigateTo(CurrentPath))
                {
                    ShortcutKeyDisplayString = "F5"
                };
                _contextMenu.Items.Add(itemRefreshDrives);
                return;
            }

            if (_lvFiles.SelectedItems.Count > 0)
            {
                bool hasOnlyParentOrDrive = true;
                foreach (ListViewItem lvi in _lvFiles.SelectedItems)
                {
                    if (lvi.Tag is FileItemInfo info && !info.IsParentDirectory && info.Extension != ".drive")
                    {
                        hasOnlyParentOrDrive = false;
                        break;
                    }
                }

                if (hasOnlyParentOrDrive && _lvFiles.SelectedItems.Count == 1)
                {
                    var singleInfo = (FileItemInfo)_lvFiles.SelectedItems[0].Tag;
                    var itemOpenUp = new ToolStripMenuItem(
                        singleInfo.IsParentDirectory ? "Open Parent Directory" : $"Open {singleInfo.Name}",
                        VectorIconHelper.GetCachedBitmap(VectorIconKind.Folder, 16, accentIconColor),
                        (s, e) => NavigateTo(singleInfo.FullPath));
                    _contextMenu.Items.Add(itemOpenUp);
                    return;
                }

                // Item Context Menu
                var itemTransfer = new ToolStripMenuItem(
                    "Transfer to opposite panel",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Transfer, 16, accentIconColor),
                    (s, e) => TriggerTransfer())
                {
                    Font = _boldMenuFont
                };

                var itemCopy = new ToolStripMenuItem(
                    "Copy",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Copy, 16, menuIconColor),
                    (s, e) => CopySelectedItems(isCut: false))
                {
                    ShortcutKeyDisplayString = "Ctrl+C"
                };

                var itemCut = new ToolStripMenuItem(
                    "Cut",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Cut, 16, menuIconColor),
                    (s, e) => CopySelectedItems(isCut: true))
                {
                    ShortcutKeyDisplayString = "Ctrl+X"
                };

                // If a single folder is selected and clipboard has items, allow pasting inside it!
                ToolStripMenuItem itemPasteInto = null;
                if (_lvFiles.SelectedItems.Count == 1)
                {
                    var sel = (FileItemInfo)_lvFiles.SelectedItems[0].Tag;
                    if (sel != null && sel.IsDirectory && !sel.IsParentDirectory && sel.Extension != ".drive" && ClipboardService.HasItems)
                    {
                        itemPasteInto = new ToolStripMenuItem(
                            $"Paste into '{sel.Name}'",
                            VectorIconHelper.GetCachedBitmap(VectorIconKind.Paste, 16, menuIconColor),
                            (s, e) => PasteItems(sel.FullPath));
                    }
                }

                var itemRename = new ToolStripMenuItem(
                    "Rename",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Rename, 16, menuIconColor),
                    (s, e) => RenameSelectedItem())
                {
                    Enabled = _lvFiles.SelectedItems.Count == 1 && !hasOnlyParentOrDrive,
                    ShortcutKeyDisplayString = "F2"
                };

                var itemDelete = new ToolStripMenuItem(
                    "Delete",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Delete, 16, Color.FromArgb(245, 110, 110)),
                    (s, e) => DeleteSelectedItems())
                {
                    ShortcutKeyDisplayString = "Del"
                };

                var itemSelectAll = new ToolStripMenuItem(
                    "Select All",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.SelectAll, 16, menuIconColor),
                    (s, e) => SelectAllItems())
                {
                    ShortcutKeyDisplayString = "Ctrl+A"
                };

                var itemProps = new ToolStripMenuItem(
                    "Properties",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Properties, 16, menuIconColor),
                    (s, e) => ShowPropertiesForSelected())
                {
                    ShortcutKeyDisplayString = "Alt+Enter"
                };

                _contextMenu.Items.Add(itemTransfer);
                _contextMenu.Items.Add(new ToolStripSeparator());
                _contextMenu.Items.Add(itemCopy);
                _contextMenu.Items.Add(itemCut);
                if (itemPasteInto != null)
                {
                    _contextMenu.Items.Add(itemPasteInto);
                }
                _contextMenu.Items.Add(itemRename);
                _contextMenu.Items.Add(itemDelete);
                _contextMenu.Items.Add(itemSelectAll);
                _contextMenu.Items.Add(new ToolStripSeparator());
                _contextMenu.Items.Add(itemProps);
            }
            else
            {
                // Empty Space Context Menu
                var itemPaste = new ToolStripMenuItem(
                    ClipboardService.IsCut ? "Paste (Move)" : "Paste",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Paste, 16, menuIconColor),
                    (s, e) => PasteItems())
                {
                    Enabled = ClipboardService.HasItems,
                    ShortcutKeyDisplayString = "Ctrl+V"
                };
                var itemSelectAll = new ToolStripMenuItem(
                    "Select All",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.SelectAll, 16, menuIconColor),
                    (s, e) => SelectAllItems())
                {
                    ShortcutKeyDisplayString = "Ctrl+A"
                };
                var itemNewFolder = new ToolStripMenuItem(
                    "New Folder",
                    _newFolderIconBitmap ??= CreateNewFolderPlusIcon(16, 16),
                    (s, e) => CreateNewFolder())
                {
                    ShortcutKeyDisplayString = "Ctrl+Shift+N"
                };
                var itemRefresh = new ToolStripMenuItem(
                    "Refresh",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Refresh, 16, menuIconColor),
                    (s, e) => NavigateTo(CurrentPath))
                {
                    ShortcutKeyDisplayString = "F5"
                };
                var itemProps = new ToolStripMenuItem(
                    "Folder Properties",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Properties, 16, menuIconColor),
                    (s, e) => ShowPropertiesForCurrentDir());

                _contextMenu.Items.Add(itemPaste);
                _contextMenu.Items.Add(itemSelectAll);
                _contextMenu.Items.Add(new ToolStripSeparator());
                _contextMenu.Items.Add(itemNewFolder);
                _contextMenu.Items.Add(itemRefresh);
                _contextMenu.Items.Add(new ToolStripSeparator());
                _contextMenu.Items.Add(itemProps);
            }
        }

        private void CopySelectedItems(bool isCut = false)
        {
            if (IsThisPC(CurrentPath))
            {
                UpdateStatusText("Select files inside a drive to copy or cut.");
                return;
            }
            if (_lvFiles.SelectedItems.Count == 0) return;
            var list = new List<FileItemInfo>();
            foreach (ListViewItem item in _lvFiles.SelectedItems)
            {
                var f = (FileItemInfo)item.Tag;
                if (f != null && !f.IsParentDirectory && f.Extension != ".drive") list.Add(f);
            }
            if (list.Count > 0)
            {
                ClipboardService.SetClipboard(list, Device, isCut);
                UpdateStatusText(isCut
                    ? $"Cut {list.Count} item(s) to clipboard (ready to move)."
                    : $"Copied {list.Count} item(s) to clipboard.");
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.L) || keyData == (Keys.Alt | Keys.D))
            {
                FocusAddressBar();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.N))
            {
                CreateNewFolder();
                return true;
            }
            if (keyData == (Keys.Control | Keys.A))
            {
                if (_txtPath != null && _txtPath.Focused)
                {
                    _txtPath.SelectAll();
                    return true;
                }
                SelectAllItems();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void SelectAllItems()
        {
            if (_lvFiles == null || _lvFiles.Items.Count == 0) return;

            _lvFiles.BeginUpdate();
            try
            {
                foreach (ListViewItem item in _lvFiles.Items)
                {
                    if (item.Tag is FileItemInfo info && info.IsParentDirectory)
                    {
                        item.Selected = false;
                    }
                    else
                    {
                        item.Selected = true;
                    }
                }
            }
            finally
            {
                _lvFiles.EndUpdate();
            }

            if (_lvFiles.CanFocus)
            {
                _lvFiles.Focus();
            }
            UpdateSelectionStatus();
        }

        public void PasteItems(string explicitTargetDir = null)
        {
            if (IsThisPC(CurrentPath) && string.IsNullOrWhiteSpace(explicitTargetDir))
            {
                MessageBox.Show("Cannot paste directly into 'This PC'. Please open a drive or folder first.", "Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!ClipboardService.HasItems) return;
            var items = new List<FileItemInfo>(ClipboardService.CopiedItems);
            var srcDev = ClipboardService.SourceDevice;
            bool isCut = ClipboardService.IsCut;
            if (srcDev == null || items.Count == 0) return;

            string targetDir = explicitTargetDir ?? CurrentPath;
            if (isCut)
            {
                ClipboardService.Clear();
            }
            PasteRequested?.Invoke(srcDev, items, Device, targetDir, isCut);
        }

        public void SetTransferDirection(bool toRightPanel)
        {
            if (_btnTransfer != null)
            {
                _btnTransfer.Text = toRightPanel ? "Transfer →" : "← Transfer";
            }
        }

        public void SetTransferButtonText(string text)
        {
            if (_btnTransfer != null)
            {
                _btnTransfer.Text = text;
            }
        }

        public FileItemInfo GetSelectedFolder()
        {
            if (_lvFiles.SelectedItems.Count == 1)
            {
                var item = (FileItemInfo)_lvFiles.SelectedItems[0].Tag;
                if (item != null && item.IsDirectory && !item.IsParentDirectory)
                {
                    return item;
                }
            }
            return null;
        }

        private void ShowDriveSummary(FileItemInfo driveItem)
        {
            if (driveItem == null) return;
            string info = $"Drive: {driveItem.Name}\n" +
                          $"Path: {driveItem.FullPath}\n" +
                          $"Type: {driveItem.CustomType}\n" +
                          $"Capacity: {(string.IsNullOrEmpty(driveItem.CustomSizeText) ? "Not ready" : driveItem.CustomSizeText)}";
            MessageBox.Show(this, info, "Drive Properties", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowPropertiesForSelected()
        {
            if (_lvFiles.SelectedItems.Count == 0) return;
            var item = (FileItemInfo)_lvFiles.SelectedItems[0].Tag;
            if (item == null || item.IsParentDirectory) return;
            if (item.Extension == ".drive" || IsThisPC(CurrentPath))
            {
                ShowDriveSummary(item);
                return;
            }
            using var dlg = new FilePropertiesDialog(item, Device);
            dlg.ShowDialog(this);
        }

        private void ShowPropertiesForCurrentDir()
        {
            if (IsThisPC(CurrentPath))
            {
                MessageBox.Show(this, "This PC displays all local disk drives and volumes.", "This PC", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var dirItem = new FileItemInfo
            {
                Name = Path.GetFileName(CurrentPath.TrimEnd('/', '\\')),
                FullPath = CurrentPath,
                IsDirectory = true,
                LastWriteTime = DateTime.Now
            };
            if (string.IsNullOrEmpty(dirItem.Name)) dirItem.Name = CurrentPath;
            using var dlg = new FilePropertiesDialog(dirItem, Device);
            dlg.ShowDialog(this);
        }

        public static bool IsThisPC(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string p = path.Trim().TrimEnd('\\', '/');
            return string.Equals(p, "This PC", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(p, "My Computer", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetDriveTypeDescription(DriveType type)
        {
            switch (type)
            {
                case DriveType.Fixed: return "Local Disk";
                case DriveType.Removable: return "USB Drive";
                case DriveType.Network: return "Network Drive";
                case DriveType.CDRom: return "CD/DVD Drive";
                case DriveType.Ram: return "RAM Disk";
                default: return "Drive";
            }
        }

        private void RenameSelectedItem()
        {
            if (_lvFiles.SelectedItems.Count == 0) return;
            var item = (FileItemInfo)_lvFiles.SelectedItems[0].Tag;
            if (item == null || item.IsParentDirectory || item.Extension == ".drive" || IsThisPC(CurrentPath)) return;

            using var promptFont = new Font("Segoe UI", 9F);
            using var prompt = new Form
            {
                Width = 380,
                Height = 155,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = "Rename",
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                AutoScaleMode = AutoScaleMode.Dpi,
                BackColor = Color.FromArgb(30, 32, 38),
                ForeColor = Color.White,
                Font = promptFont
            };
            var lbl = new Label { Left = 20, Top = 15, Width = 320, Text = $"Enter new name for '{item.Name}':", AutoEllipsis = true };
            var txt = new TextBox { Left = 20, Top = 40, Width = 320, Text = item.Name, BackColor = Color.FromArgb(45, 49, 58), ForeColor = Color.White };
            var btnOk = new Button { Text = "Rename", Left = 160, Width = 85, Top = 76, DialogResult = DialogResult.OK, BackColor = Color.FromArgb(16, 130, 230), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            var btnCancel = new Button { Text = "Cancel", Left = 255, Width = 85, Top = 76, DialogResult = DialogResult.Cancel, BackColor = Color.FromArgb(60, 64, 72), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            prompt.Controls.AddRange(new Control[] { lbl, txt, btnOk, btnCancel });
            prompt.AcceptButton = btnOk;
            prompt.CancelButton = btnCancel;
            prompt.Shown += (s, e) =>
            {
                txt.Focus();
                if (!item.IsDirectory)
                {
                    int dotIdx = item.Name.LastIndexOf('.');
                    if (dotIdx > 0) txt.Select(0, dotIdx);
                    else txt.SelectAll();
                }
                else
                {
                    txt.SelectAll();
                }
            };

            if (prompt.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(txt.Text) || txt.Text.Trim() == item.Name)
                return;

            string newName = SafePathHelper.SanitizeFileName(txt.Text.Trim());
            if (Device.IsLocal)
            {
                try
                {
                    string parentDir = Path.GetDirectoryName(item.FullPath);
                    string newPath = SafePathHelper.SafePathCombine(parentDir, newName);
                    if (item.IsDirectory) Directory.Move(item.FullPath, newPath);
                    else File.Move(item.FullPath, newPath);
                    NavigateTo(CurrentPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"Rename failed: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                string parent = SftpClientHelper.GetParentDirectoryNormalized(item.FullPath, isLocal: false);
                if (string.IsNullOrEmpty(parent)) parent = "/";
                string newRemotePath = SafePathHelper.SafeRemotePathCombine(parent, newName);
                UpdateStatusText($"Renaming '{item.Name}'...");
                Task.Run(() =>
                {
                    try
                    {
                        var client = GetActiveClientSnapshot();
                        if (client == null || !client.IsConnected)
                            throw new InvalidOperationException("Not connected to remote server.");
                        client.RenameFile(item.FullPath, newRemotePath);
                        SafeInvoke(() => NavigateTo(CurrentPath));
                    }
                    catch (Exception ex)
                    {
                        SafeInvoke(() =>
                        {
                            UpdateStatusText($"Rename failed: {ex.Message}");
                            MessageBox.Show(this, $"Rename failed: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                });
            }
        }

        private void DeleteSelectedItems()
        {
            if (_lvFiles.SelectedItems.Count == 0) return;
            if (IsThisPC(CurrentPath))
            {
                MessageBox.Show("Disk drives cannot be deleted.", "Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var itemsToDelete = new List<FileItemInfo>();
            foreach (ListViewItem lvi in _lvFiles.SelectedItems)
            {
                if (lvi.Tag is FileItemInfo info && !info.IsParentDirectory && info.Extension != ".drive")
                {
                    itemsToDelete.Add(info);
                }
            }

            if (itemsToDelete.Count == 0) return;

            string confirmText = itemsToDelete.Count == 1
                ? $"Are you sure you want to permanently delete '{itemsToDelete[0].Name}'?"
                : $"Are you sure you want to permanently delete {itemsToDelete.Count} selected item(s)?";

            if (MessageBox.Show(this, confirmText, "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            if (Device.IsLocal)
            {
                foreach (var item in itemsToDelete)
                {
                    try
                    {
                        SftpClientHelper.DeleteItem(Device, item);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, $"Failed deleting '{item.Name}': {ex.Message}", "Delete Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                NavigateTo(CurrentPath);
            }
            else
            {
                UpdateStatusText($"Deleting {itemsToDelete.Count} item(s)...");
                Task.Run(() =>
                {
                    var errors = new List<string>();
                    foreach (var item in itemsToDelete)
                    {
                        try
                        {
                            var client = GetActiveClientSnapshot();
                            if (client == null || !client.IsConnected)
                                throw new InvalidOperationException("Not connected to remote server.");
                            SftpClientHelper.DeleteRemotePathRecursive(client, item.FullPath);
                        }
                        catch (Exception ex)
                        {
                            errors.Add($"{item.Name}: {ex.Message}");
                        }
                    }

                    SafeInvoke(() =>
                    {
                        NavigateTo(CurrentPath);
                        if (errors.Count > 0)
                        {
                            MessageBox.Show(this, "Some items could not be deleted:\n\n" + string.Join("\n", errors), "Delete Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    });
                });
            }
        }

        private static ImageList CreateFileIconsImageList()
        {
            var il = new ImageList { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };

            // 1. Folder icon (Yellow Windows style)
            var bmpFolder = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmpFolder))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brushTab = new SolidBrush(Color.FromArgb(235, 175, 45)))
                    g.FillRectangle(brushTab, 1, 2, 6, 4);
                using (var brushBody = new SolidBrush(Color.FromArgb(250, 205, 75)))
                    g.FillRectangle(brushBody, 1, 4, 14, 10);
                using (var penBorder = new Pen(Color.FromArgb(200, 145, 25), 1f))
                    g.DrawRectangle(penBorder, 1, 4, 13, 9);
            }
            il.Images.Add("folder", bmpFolder);

            // 2. Folder Up icon (..)
            var bmpUp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmpUp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brushTab = new SolidBrush(Color.FromArgb(235, 175, 45)))
                    g.FillRectangle(brushTab, 1, 2, 6, 4);
                using (var brushBody = new SolidBrush(Color.FromArgb(250, 205, 75)))
                    g.FillRectangle(brushBody, 1, 4, 14, 10);
                using (var penBorder = new Pen(Color.FromArgb(200, 145, 25), 1f))
                    g.DrawRectangle(penBorder, 1, 4, 13, 9);
                using (var penArrow = new Pen(Color.FromArgb(40, 40, 40), 1.5f))
                {
                    g.DrawLine(penArrow, 8, 6, 8, 11);
                    g.DrawLine(penArrow, 5, 8, 8, 5);
                    g.DrawLine(penArrow, 11, 8, 8, 5);
                }
            }
            il.Images.Add("folder_up", bmpUp);

            // 3. Generic File icon
            var bmpFile = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmpFile))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(Color.FromArgb(235, 238, 245)))
                    g.FillRectangle(brush, 2, 1, 11, 14);
                using (var pen = new Pen(Color.FromArgb(140, 150, 165), 1f))
                    g.DrawRectangle(pen, 2, 1, 11, 13);
                using (var penLine = new Pen(Color.FromArgb(160, 170, 185), 1f))
                {
                    g.DrawLine(penLine, 4, 5, 10, 5);
                    g.DrawLine(penLine, 4, 8, 10, 8);
                    g.DrawLine(penLine, 4, 11, 8, 11);
                }
            }
            il.Images.Add("file", bmpFile);

            // 4. Executable / Application icon (.exe)
            var bmpExe = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmpExe))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(Color.FromArgb(30, 120, 215)))
                    g.FillRectangle(brush, 2, 2, 12, 12);
                using (var pen = new Pen(Color.FromArgb(15, 75, 150), 1f))
                    g.DrawRectangle(pen, 2, 2, 11, 11);
                using (var brushInner = new SolidBrush(Color.White))
                    g.FillRectangle(brushInner, 5, 5, 6, 6);
            }
            il.Images.Add("exe", bmpExe);

            // 5. Hard Drive icon
            var bmpDrive = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmpDrive))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // Metallic Drive body
                using (var brushBody = new SolidBrush(Color.FromArgb(180, 190, 205)))
                    g.FillRectangle(brushBody, 1, 4, 14, 8);
                using (var penBorder = new Pen(Color.FromArgb(100, 110, 125), 1f))
                    g.DrawRectangle(penBorder, 1, 4, 13, 8);
                // Drive slot line
                using (var penSlot = new Pen(Color.FromArgb(70, 80, 95), 1f))
                    g.DrawLine(penSlot, 3, 7, 9, 7);
                // Green LED light
                using (var brushLed = new SolidBrush(Color.FromArgb(50, 215, 75)))
                    g.FillEllipse(brushLed, 11, 6, 2, 2);
            }
            il.Images.Add("drive", bmpDrive);

            // 6. Partial / Incomplete File icon (.syncpart)
            var bmpPart = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmpPart))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // Gray document body
                using (var brush = new SolidBrush(Color.FromArgb(185, 190, 200)))
                    g.FillRectangle(brush, 2, 1, 11, 14);
                using (var pen = new Pen(Color.FromArgb(130, 135, 145), 1f))
                    g.DrawRectangle(pen, 2, 1, 11, 13);
                // Orange badge in bottom-right corner denoting partial/incomplete status
                using (var brushBadge = new SolidBrush(Color.FromArgb(245, 150, 30)))
                    g.FillEllipse(brushBadge, 7, 7, 8, 8);
                using (var penBadge = new Pen(Color.White, 1f))
                    g.DrawEllipse(penBadge, 7, 7, 8, 8);
                // White exclamation mark inside badge
                using (var penEx = new Pen(Color.White, 1.2f))
                    g.DrawLine(penEx, 11, 9, 11, 11);
                using (var brushEx = new SolidBrush(Color.White))
                    g.FillRectangle(brushEx, 10.4f, 12.8f, 1.2f, 1.2f);
            }
            il.Images.Add("syncpart", bmpPart);

            return il;
        }

        private CancellationToken GetLifecycleToken()
        {
            lock (_sftpLock)
            {
                return _lifecycleCts?.Token ?? new CancellationToken(true);
            }
        }

        private SftpClient GetActiveClientSnapshot()
        {
            lock (_sftpLock)
            {
                return _sftpClient;
            }
        }

        private bool TrySwapClient(SftpClient newClient, CancellationToken ct, bool replaceConnected = false)
        {
            SftpClient old = null;
            lock (_sftpLock)
            {
                if (ct.IsCancellationRequested || IsDisposed || Disposing)
                    return false;
                if (!replaceConnected && _sftpClient != null && _sftpClient.IsConnected)
                    return false;
                old = _sftpClient;
                _sftpClient = newClient;
            }
            // Only tear down previously disconnected/dead client when replacing; keep active refs safe.
            if (old != null && (!old.IsConnected || replaceConnected))
            {
                try { old.Disconnect(); } catch { }
                try { old.Dispose(); } catch { }
            }
            return true;
        }

        private void StopHeartbeatMonitor()
        {
            SafeInvoke(() =>
            {
                _heartbeatTimer?.Stop();
                _heartbeatTimer?.Dispose();
                _heartbeatTimer = null;
            });
        }

        private void InitializeConnection()
        {
            if (Device.IsLocal)
            {
                CurrentPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                NavigateTo(CurrentPath);
            }
            else
            {
                ShowOverlay(
                    "Connecting to remote computer...",
                    $"Connecting to {Device.ComputerName} ({Device.Host}:{Device.Port})...",
                    isWarning: false
                );

                var ct = GetLifecycleToken();
                Task.Run(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    SftpClient client = null;
                    try
                    {
                        UpdateStatusText($"Connecting to {Device.ComputerName}...");
                        client = SftpClientHelper.CreateClient(Device);
                        SftpClientHelper.ConnectVerified(client);
                        string home = client.WorkingDirectory;
                        if (!TrySwapClient(client, ct))
                        {
                            try { client.Disconnect(); } catch { }
                            try { client.Dispose(); } catch { }
                            client = null;
                            return;
                        }
                        client = null;

                        SafeInvoke(() =>
                        {
                            HideOverlay();
                            NavigateTo(home);
                            StartHeartbeatMonitor();
                        });
                    }
                    catch (Exception ex)
                    {
                        try { client?.Disconnect(); } catch { }
                        try { client?.Dispose(); } catch { }
                        if (ct.IsCancellationRequested) return;
                        SafeInvoke(() =>
                        {
                            HideOverlay();
                            UpdateStatusText($"[Connection Failed] {ex.Message}");
                            ShowTopMostErrorDialog(
                                "Connection Failed",
                                $"Unable to connect to remote computer '{Device.ComputerName}'.\n\n" +
                                $"Host: {Device.Host}:{Device.Port}\n" +
                                $"User: {Device.Username}\n\n" +
                                $"Reason:\n{ex.Message}\n\n" +
                                $"Please verify that the remote computer is online, network/VPN is active, and credentials are correct."
                            );
                        });
                    }
                });
            }
        }

        public void NavigateTo(string path)
        {
            if (string.IsNullOrEmpty(path)) return;

            bool isSameDir = !string.IsNullOrEmpty(CurrentPath) &&
                             string.Equals(CurrentPath.TrimEnd('\\', '/'), path.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

            string previousPath = CurrentPath;

            if (!isSameDir && !Device.IsLocal)
            {
                UpdateStatusText($"Loading {path}...");
            }
            _txtPath.Text = path;
            CurrentPath = path;

            if (Device.IsLocal)
            {
                try
                {
                    var items = LoadLocalItems(path);
                    PopulateListView(items, isSameDirRefresh: isSameDir);
                }
                catch (Exception ex)
                {
                    if (!isSameDir && !string.IsNullOrEmpty(previousPath))
                    {
                        CurrentPath = previousPath;
                        _txtPath.Text = previousPath;
                    }
                    UpdateStatusText($"Error loading '{path}': {ex.Message}");
                    if (!isSameDir)
                    {
                        MessageBox.Show(this, $"Cannot open folder:\n\n{path}\n\n{ex.Message}", "Navigation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    var items = LoadRemoteItems(path);
                    SafeInvoke(() =>
                    {
                        if (_isConnectionInterrupted)
                        {
                            _isConnectionInterrupted = false;
                            HideOverlay();
                        }
                        PopulateListView(items, isSameDirRefresh: isSameDir);
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(() =>
                    {
                        if (ResilientTransferEngine.IsPermissionDeniedException(ex))
                        {
                            if (!isSameDir && !string.IsNullOrEmpty(previousPath))
                            {
                                CurrentPath = previousPath;
                                _txtPath.Text = previousPath;
                            }
                            UpdateStatusText($"[Access Denied] Permission denied for {path}");
                            MessageBox.Show(this, $"Permission denied to open folder:\n\n{path}\n\nYou do not have read access to this directory.", "Permission Denied", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        else if (SftpClientHelper.IsPathNotFoundException(ex))
                        {
                            if (!isSameDir && !string.IsNullOrEmpty(previousPath))
                            {
                                CurrentPath = previousPath;
                                _txtPath.Text = previousPath;
                            }
                            UpdateStatusText($"[Not Found] Path does not exist: {path}");
                            MessageBox.Show(this, $"Remote folder does not exist:\n\n{path}", "Path Not Found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        else if (SftpClientHelper.IsHostKeyRejected(ex) || ex is Renci.SshNet.Common.SshAuthenticationException)
                        {
                            StopHeartbeatMonitor();
                            _isConnectionInterrupted = true;
                            UpdateStatusText($"[Connection Rejected] {ex.Message}");
                            ShowOverlay(
                                "Connection Stopped",
                                "Authentication or host key verification failed.\nAuto-reconnect paused — verify credentials or host key.",
                                isWarning: false
                            );
                            ShowTopMostErrorDialog("Connection Rejected", ex.Message);
                        }
                        else
                        {
                            TriggerConnectionInterrupted(ex.Message);
                        }
                    });
                }
            });
        }

        public bool ShouldRefreshForTask(TransferTask task)
        {
            if (task == null || Device == null || string.IsNullOrEmpty(CurrentPath)) return false;

            // Only refresh if this browser's device matches the destination device (or source on Move)!
            bool matchesDest = Device.Id == task.DestinationDevice?.Id;
            bool matchesSource = Device.Id == task.SourceDevice?.Id;
            if (!matchesDest && !matchesSource) return false;

            string normCurrent = CurrentPath.TrimEnd('\\', '/').Replace('\\', '/');

            if (matchesDest)
            {
                string dstPath = (task.DestinationPath ?? "").Replace('\\', '/').TrimEnd('/');
                string dstDir = SftpClientHelper.GetParentDirectoryNormalized(task.DestinationPath, Device.IsLocal).Replace('\\', '/');

                if (!string.IsNullOrEmpty(dstDir) && string.Equals(normCurrent, dstDir, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (string.Equals(normCurrent, dstPath, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(normCurrent) && dstPath.StartsWith(normCurrent + "/", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            if (matchesSource)
            {
                string srcDir = SftpClientHelper.GetParentDirectoryNormalized(task.SourcePath, Device.IsLocal).Replace('\\', '/');
                if (!string.IsNullOrEmpty(srcDir) && string.Equals(normCurrent, srcDir, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private DateTime _lastSilentRefresh = DateTime.MinValue;
        private System.Windows.Forms.Timer _refreshDebounceTimer;

        public void RefreshCurrentDirectory(bool silent = true)
        {
            if (string.IsNullOrEmpty(CurrentPath)) return;

            if (!silent)
            {
                NavigateTo(CurrentPath);
                return;
            }

            // Silent throttled refresh to prevent blinking & CPU spikes during rapid file transfers
            SafeInvoke(() =>
            {
                var elapsed = (DateTime.Now - _lastSilentRefresh).TotalMilliseconds;
                if (elapsed > 200)
                {
                    _lastSilentRefresh = DateTime.Now;
                    ExecuteSilentRefresh();
                }
                else
                {
                    if (_refreshDebounceTimer == null)
                    {
                        _refreshDebounceTimer = new System.Windows.Forms.Timer { Interval = 200 };
                        _refreshDebounceTimer.Tick += (s, e) =>
                        {
                            _refreshDebounceTimer.Stop();
                            _lastSilentRefresh = DateTime.Now;
                            ExecuteSilentRefresh();
                        };
                    }
                    _refreshDebounceTimer.Stop();
                    _refreshDebounceTimer.Start();
                }
            });
        }

        private void ExecuteSilentRefresh()
        {
            if (string.IsNullOrEmpty(CurrentPath)) return;

            if (Device.IsLocal)
            {
                try
                {
                    var items = LoadLocalItems(CurrentPath);
                    PopulateListView(items, isSameDirRefresh: true);
                }
                catch { }
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    var items = LoadRemoteItems(CurrentPath);
                    SafeInvoke(() => PopulateListView(items, isSameDirRefresh: true));
                }
                catch { }
            });
        }

        private List<FileItemInfo> LoadLocalItems(string dirPath)
        {
            var list = new List<FileItemInfo>();

            if (IsThisPC(dirPath))
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        string driveLetter = drive.Name.TrimEnd('\\');
                        string driveLabel = "";
                        long totalSize = 0;
                        long freeSpace = 0;
                        string driveFormat = "";

                        if (drive.IsReady)
                        {
                            totalSize = drive.TotalSize;
                            freeSpace = drive.TotalFreeSpace;
                            driveLabel = drive.VolumeLabel;
                            driveFormat = drive.DriveFormat;
                        }

                        string typeDesc = GetDriveTypeDescription(drive.DriveType);
                        string displayName = !string.IsNullOrWhiteSpace(driveLabel)
                            ? $"{driveLabel} ({driveLetter})"
                            : $"{typeDesc} ({driveLetter})";

                        string sizeDesc = (drive.IsReady && totalSize > 0)
                            ? $"{FileItemInfo.FormatBytes(freeSpace)} free of {FileItemInfo.FormatBytes(totalSize)}"
                            : (drive.IsReady ? "0 B" : "");

                        list.Add(new FileItemInfo
                        {
                            Name = displayName,
                            FullPath = drive.RootDirectory.FullName,
                            IsDirectory = true,
                            IsParentDirectory = false,
                            Length = totalSize,
                            Extension = ".drive",
                            CustomType = drive.IsReady && !string.IsNullOrEmpty(driveFormat) ? $"{typeDesc} ({driveFormat})" : typeDesc,
                            CustomSizeText = sizeDesc,
                            LastWriteTime = DateTime.MinValue
                        });
                    }
                    catch
                    {
                        string driveLetter = drive.Name.TrimEnd('\\');
                        list.Add(new FileItemInfo
                        {
                            Name = $"Drive ({driveLetter})",
                            FullPath = drive.Name,
                            IsDirectory = true,
                            IsParentDirectory = false,
                            Length = 0,
                            Extension = ".drive",
                            CustomType = "Drive",
                            CustomSizeText = "",
                            LastWriteTime = DateTime.MinValue
                        });
                    }
                }
                return list;
            }

            var parent = Directory.GetParent(dirPath);
            if (parent != null)
            {
                list.Add(new FileItemInfo
                {
                    Name = "..",
                    FullPath = parent.FullName,
                    IsDirectory = true,
                    IsParentDirectory = true,
                    Length = 0,
                    LastWriteTime = DateTime.MinValue
                });
            }
            else
            {
                // Reached drive root (e.g. C:\) -> show ".." to navigate up to "This PC"
                list.Add(new FileItemInfo
                {
                    Name = "..",
                    FullPath = "This PC",
                    IsDirectory = true,
                    IsParentDirectory = true,
                    Length = 0,
                    LastWriteTime = DateTime.MinValue
                });
            }

            var dirInfo = new DirectoryInfo(dirPath);
            var dirs = new List<FileItemInfo>();
            try
            {
                foreach (var d in dirInfo.GetDirectories())
                {
                    dirs.Add(new FileItemInfo
                    {
                        Name = d.Name,
                        FullPath = d.FullName,
                        IsDirectory = true,
                        Length = 0,
                        LastWriteTime = d.LastWriteTime
                    });
                }
                dirs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            }
            catch { }

            var files = new List<FileItemInfo>();
            try
            {
                foreach (var f in dirInfo.GetFiles())
                {
                    files.Add(new FileItemInfo
                    {
                        Name = f.Name,
                        FullPath = f.FullName,
                        IsDirectory = false,
                        Length = f.Length,
                        LastWriteTime = f.LastWriteTime,
                        Extension = f.Extension
                    });
                }
                files.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            }
            catch { }

            list.AddRange(dirs);
            list.AddRange(files);

            return list;
        }

        private List<FileItemInfo> LoadRemoteItems(string dirPath)
        {
            var list = new List<FileItemInfo>();
            var ct = GetLifecycleToken();
            var activeClient = GetActiveClientSnapshot();
            if (activeClient == null || !activeClient.IsConnected)
            {
                SftpClient client = null;
                try
                {
                    client = SftpClientHelper.CreateClient(Device);
                    SftpClientHelper.ConnectVerified(client);
                    if (TrySwapClient(client, ct))
                    {
                        activeClient = client;
                        client = null;
                    }
                    else
                    {
                        if (ct.IsCancellationRequested || IsDisposed || Disposing)
                            throw new OperationCanceledException("Control closed while connecting.");
                        activeClient = GetActiveClientSnapshot();
                    }
                }
                finally
                {
                    if (client != null)
                    {
                        try { client.Disconnect(); } catch { }
                        try { client.Dispose(); } catch { }
                    }
                }
            }

            string normalizedPath = dirPath.Replace('\\', '/');
            if (string.IsNullOrEmpty(normalizedPath)) normalizedPath = "/";

            if (normalizedPath != "/" && normalizedPath.Length > 1)
            {
                int lastSlash = normalizedPath.TrimEnd('/').LastIndexOf('/');
                string parent = lastSlash >= 0 ? normalizedPath.Substring(0, lastSlash + 1) : "/";
                if (string.IsNullOrEmpty(parent)) parent = "/";
                list.Add(new FileItemInfo
                {
                    Name = "..",
                    FullPath = parent,
                    IsDirectory = true,
                    IsParentDirectory = true,
                    Length = 0,
                    LastWriteTime = DateTime.MinValue
                });
            }

            var remoteEntries = activeClient.ListDirectory(normalizedPath);
            var dirs = new List<FileItemInfo>();
            var files = new List<FileItemInfo>();

            foreach (var entry in remoteEntries)
            {
                if (entry.Name == "." || entry.Name == "..") continue;

                var item = new FileItemInfo
                {
                    Name = entry.Name,
                    FullPath = entry.FullName,
                    IsDirectory = entry.IsDirectory,
                    Length = entry.Length,
                    LastWriteTime = entry.LastWriteTime,
                    Extension = Path.GetExtension(entry.Name)
                };

                if (entry.IsDirectory)
                {
                    if (entry.Name.EndsWith(":") || (entry.Name.StartsWith("/") && entry.Name.Length <= 3 && entry.Name.Contains(':')))
                    {
                        item.Extension = ".drive";
                        item.CustomType = "Remote Drive";
                    }
                    dirs.Add(item);
                }
                else
                {
                    files.Add(item);
                }
            }

            // Always sort directories and files alphabetically (case-insensitive)
            dirs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            files.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            list.AddRange(dirs);
            list.AddRange(files);

            return list;
        }

        private int _sortColumn = 0;
        private bool _sortAscending = true;
        private static readonly string[] _baseColumnTitles = { "Name", "Size", "Type", "Changed" };

        private void UpdateSortColumnHeaders()
        {
            if (_lvFiles == null || _lvFiles.Columns.Count < 4) return;
            for (int i = 0; i < 4; i++)
            {
                string suffix = (i == _sortColumn) ? (_sortAscending ? " ▲" : " ▼") : "";
                string target = _baseColumnTitles[i] + suffix;
                if (_lvFiles.Columns[i].Text != target)
                {
                    _lvFiles.Columns[i].Text = target;
                }
            }
        }

        private void HandleColumnClick(object sender, ColumnClickEventArgs e)
        {
            if (e.Column == _sortColumn)
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _sortColumn = e.Column;
                _sortAscending = true;
            }

            UpdateSortColumnHeaders();
            SortListViewItems(_sortColumn, _sortAscending);
        }

        private int CompareFileItems(FileItemInfo infoA, FileItemInfo infoB, int columnIndex, bool ascending)
        {
            if (infoA == null && infoB == null) return 0;
            if (infoA == null) return -1;
            if (infoB == null) return 1;

            if (infoA.IsParentDirectory != infoB.IsParentDirectory)
                return infoA.IsParentDirectory ? -1 : 1;

            // Folders always precede files
            if (infoA.IsDirectory != infoB.IsDirectory)
                return infoA.IsDirectory ? -1 : 1;

            int result;
            switch (columnIndex)
            {
                case 0: // Name
                    result = string.Compare(infoA.Name, infoB.Name, StringComparison.OrdinalIgnoreCase);
                    break;
                case 1: // Size
                    result = infoA.Length.CompareTo(infoB.Length);
                    break;
                case 2: // Type
                    string typeA = GetItemTypeDisplay(infoA);
                    string typeB = GetItemTypeDisplay(infoB);
                    result = string.Compare(typeA, typeB, StringComparison.OrdinalIgnoreCase);
                    break;
                case 3: // Changed
                    result = infoA.LastWriteTime.CompareTo(infoB.LastWriteTime);
                    break;
                default:
                    result = string.Compare(infoA.Name, infoB.Name, StringComparison.OrdinalIgnoreCase);
                    break;
            }

            int ordered = ascending ? result : -result;
            if (ordered != 0) return ordered;

            return string.Compare(infoA.Name, infoB.Name, StringComparison.OrdinalIgnoreCase);
        }

        private string GetItemTypeDisplay(FileItemInfo item)
        {
            if (item == null) return "";
            if (item.IsParentDirectory) return "Parent directory";
            if (item.Extension == ".drive") return !string.IsNullOrEmpty(item.CustomType) ? item.CustomType : "Drive";
            if (item.IsDirectory) return "File folder";
            string ext = (item.Extension ?? "").ToLowerInvariant();
            return !string.IsNullOrEmpty(item.CustomType) ? item.CustomType : GetTypeDescription(ext);
        }

        private static string FormatFileRowSize(long length)
        {
            if (length <= 0) return "0 B";
            long kb = Math.Max(1, (long)Math.Ceiling(length / 1024.0));
            return $"{kb:N0} KB";
        }

        private void SortListViewItems(int columnIndex, bool ascending)
        {
            _lvFiles.BeginUpdate();
            try
            {
                var items = new List<ListViewItem>();
                ListViewItem parentItem = null;

                foreach (ListViewItem lvi in _lvFiles.Items)
                {
                    if (lvi.Tag is FileItemInfo info && info.IsParentDirectory)
                    {
                        parentItem = lvi;
                    }
                    else
                    {
                        items.Add(lvi);
                    }
                }

                items.Sort((a, b) => CompareFileItems(a.Tag as FileItemInfo, b.Tag as FileItemInfo, columnIndex, ascending));

                _lvFiles.Items.Clear();
                if (parentItem != null) _lvFiles.Items.Add(parentItem);
                _lvFiles.Items.AddRange(items.ToArray());
            }
            finally
            {
                _lvFiles.EndUpdate();
            }
        }

        private ListViewItem CreateListViewItem(FileItemInfo item)
        {
            var lvi = new ListViewItem(item.Name);
            lvi.Tag = item;

            if (item.IsParentDirectory)
            {
                lvi.ImageKey = "folder_up";
                lvi.SubItems.Add("");
                lvi.SubItems.Add("Parent directory");
                lvi.SubItems.Add(item.LastWriteTime == DateTime.MinValue ? "" : item.LastWriteTime.ToString("dd-MM-yyyy HH:mm:ss"));
            }
            else if (item.Extension == ".drive")
            {
                lvi.ImageKey = "drive";
                if (!string.IsNullOrEmpty(item.CustomSizeText))
                {
                    lvi.SubItems.Add(item.CustomSizeText);
                }
                else if (item.Length > 0)
                {
                    lvi.SubItems.Add(FileItemInfo.FormatBytes(item.Length));
                }
                else
                {
                    lvi.SubItems.Add("");
                }
                lvi.SubItems.Add(!string.IsNullOrEmpty(item.CustomType) ? item.CustomType : "Drive");
                lvi.SubItems.Add("");
            }
            else if (item.IsDirectory)
            {
                lvi.ImageKey = "folder";
                lvi.SubItems.Add("");
                lvi.SubItems.Add("File folder");
                lvi.SubItems.Add(item.LastWriteTime == DateTime.MinValue ? "" : item.LastWriteTime.ToString("dd-MM-yyyy HH:mm:ss"));
            }
            else
            {
                string ext = (item.Extension ?? "").ToLower();
                if (ext == ".exe") lvi.ImageKey = "exe";
                else if (ext == ".syncpart") lvi.ImageKey = "syncpart";
                else lvi.ImageKey = "file";

                lvi.SubItems.Add(FormatFileRowSize(item.Length));

                string typeDesc = !string.IsNullOrEmpty(item.CustomType) ? item.CustomType : GetTypeDescription(ext);
                lvi.SubItems.Add(typeDesc);
                lvi.SubItems.Add(item.LastWriteTime == DateTime.MinValue ? "" : item.LastWriteTime.ToString("dd-MM-yyyy HH:mm:ss"));
            }

            return lvi;
        }

        private void PopulateListView(List<FileItemInfo> items, bool isSameDirRefresh = false)
        {
            if (items == null) items = new List<FileItemInfo>();
            if (!IsThisPC(CurrentPath))
            {
                items.Sort((a, b) => CompareFileItems(a, b, _sortColumn, _sortAscending));
            }
            UpdateSortColumnHeaders();

            if (!isSameDirRefresh || _lvFiles.Items.Count == 0)
            {
                _lvFiles.BeginUpdate();
                try
                {
                    _lvFiles.Items.Clear();
                    _totalBytesInDir = 0;
                    _totalItemCount = 0;

                    foreach (var item in items)
                    {
                        if (!item.IsParentDirectory)
                        {
                            _totalItemCount++;
                            if (!item.IsDirectory) _totalBytesInDir += item.Length;
                        }
                        var lvi = CreateListViewItem(item);
                        _lvFiles.Items.Add(lvi);
                    }
                }
                finally
                {
                    _lvFiles.EndUpdate();
                }
                UpdateSelectionStatus();
                return;
            }

            // --- IN-PLACE RECONCILIATION FOR SAME DIRECTORY REFRESH (ZERO BLINK!) ---
            _lvFiles.BeginUpdate();
            try
            {
                var existingMap = new Dictionary<string, ListViewItem>(StringComparer.OrdinalIgnoreCase);
                foreach (ListViewItem lvi in _lvFiles.Items)
                {
                    if (lvi.Tag is FileItemInfo info && !string.IsNullOrEmpty(info.Name))
                    {
                        existingMap[info.Name] = lvi;
                    }
                }

                var newNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _totalBytesInDir = 0;
                _totalItemCount = 0;

                foreach (var item in items)
                {
                    newNames.Add(item.Name);
                    if (!item.IsParentDirectory)
                    {
                        _totalItemCount++;
                        if (!item.IsDirectory) _totalBytesInDir += item.Length;
                    }
                }

                // 1. Remove files that were deleted/moved
                for (int j = _lvFiles.Items.Count - 1; j >= 0; j--)
                {
                    var lvi = _lvFiles.Items[j];
                    if (lvi.Tag is FileItemInfo info && !string.IsNullOrEmpty(info.Name))
                    {
                        if (!newNames.Contains(info.Name))
                        {
                            _lvFiles.Items.RemoveAt(j);
                        }
                    }
                }

                // 2. Reconcile and position items at exact sorted index
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];

                    if (existingMap.TryGetValue(item.Name, out var existingLvi))
                    {
                        existingLvi.Tag = item;
                        if (!item.IsDirectory && !item.IsParentDirectory)
                        {
                            string sizeStr = FormatFileRowSize(item.Length);
                            if (existingLvi.SubItems.Count > 1 && existingLvi.SubItems[1].Text != sizeStr)
                            {
                                existingLvi.SubItems[1].Text = sizeStr;
                            }
                        }
                        string dateStr = item.LastWriteTime == DateTime.MinValue ? "" : item.LastWriteTime.ToString("dd-MM-yyyy HH:mm:ss");
                        if (existingLvi.SubItems.Count > 3 && existingLvi.SubItems[3].Text != dateStr)
                        {
                            existingLvi.SubItems[3].Text = dateStr;
                        }

                        if (existingLvi.Index != i)
                        {
                            _lvFiles.Items.Remove(existingLvi);
                            if (i < _lvFiles.Items.Count)
                            {
                                _lvFiles.Items.Insert(i, existingLvi);
                            }
                            else
                            {
                                _lvFiles.Items.Add(existingLvi);
                            }
                        }
                    }
                    else
                    {
                        var newLvi = CreateListViewItem(item);
                        if (i < _lvFiles.Items.Count)
                        {
                            _lvFiles.Items.Insert(i, newLvi);
                        }
                        else
                        {
                            _lvFiles.Items.Add(newLvi);
                        }
                    }
                }
            }
            finally
            {
                _lvFiles.EndUpdate();
            }

            UpdateSelectionStatus();
        }

        private string GetTypeDescription(string ext)
        {
            switch (ext)
            {
                case ".exe": return "Application";
                case ".md": return "MD File";
                case ".txt": return "Text Document";
                case ".dll": return "Application extension";
                case ".log": return "Text Document";
                case ".json": return "JSON File";
                case ".cs": return "C# Source File";
                case ".zip":
                case ".7z":
                case ".tar":
                case ".gz": return "Compressed Archive";
                case ".syncpart": return "Incomplete Transfer (.syncpart)";
                default:
                    return string.IsNullOrEmpty(ext) ? "File" : ext.TrimStart('.').ToUpper() + " File";
            }
        }

        private void UpdateSelectionStatus()
        {
            if (IsThisPC(CurrentPath))
            {
                int selDrives = _lvFiles.SelectedItems.Count;
                int totDrives = _lvFiles.Items.Count;
                if (selDrives > 0)
                {
                    _lblStatus.Text = $"{selDrives} drive(s) selected of {totDrives}";
                }
                else
                {
                    _lblStatus.Text = $"{totDrives} drive(s) available";
                }
                return;
            }

            long selectedBytes = 0;
            int selectedCount = 0;

            foreach (ListViewItem item in _lvFiles.SelectedItems)
            {
                var f = (FileItemInfo)item.Tag;
                if (!f.IsParentDirectory)
                {
                    selectedCount++;
                    if (!f.IsDirectory)
                    {
                        selectedBytes += f.Length;
                    }
                }
            }

            string selBytesStr = FormatBytesMinimal(selectedBytes);
            string totBytesStr = FormatBytesMinimal(_totalBytesInDir);

            _lblStatus.Text = $"{selBytesStr} of {totBytesStr} in {selectedCount} of {_totalItemCount}";
        }

        private static string FormatBytesMinimal(long bytes)
        {
            return FileItemInfo.FormatBytes(bytes);
        }

        private void HandleItemDoubleClick()
        {
            if (_lvFiles.SelectedItems.Count == 0) return;
            var item = (FileItemInfo)_lvFiles.SelectedItems[0].Tag;

            if (item.IsDirectory)
            {
                NavigateTo(item.FullPath);
            }
        }

        private void NavigateUp()
        {
            if (Device.IsLocal)
            {
                if (IsThisPC(CurrentPath)) return;

                var parent = Directory.GetParent(CurrentPath);
                if (parent != null)
                {
                    NavigateTo(parent.FullName);
                }
                else
                {
                    NavigateTo("This PC");
                }
            }
            else
            {
                string p = CurrentPath.TrimEnd('/', '\\');
                int idx = p.LastIndexOfAny(new[] { '/', '\\' });
                string up = idx > 0 ? p.Substring(0, idx) : "/";
                if (p.EndsWith(":") || (p.Length <= 3 && p.Contains(':')))
                {
                    up = "/";
                }
                NavigateTo(up);
            }
        }

        private static Bitmap CreateNewFolderPlusIcon(int width = 18, int height = 18)
        {
            var bmp = new Bitmap(width, height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // Folder tab
                using (var brushTab = new SolidBrush(Color.FromArgb(230, 160, 30)))
                    g.FillRectangle(brushTab, 1, 2, 7, 4);

                // Folder body
                using (var brushBody = new SolidBrush(Color.FromArgb(250, 200, 60)))
                    g.FillRectangle(brushBody, 1, 5, width - 3, height - 7);

                using (var penBorder = new Pen(Color.FromArgb(195, 140, 20), 1f))
                    g.DrawRectangle(penBorder, 1, 5, width - 4, height - 8);

                // Plus sign '+' in the middle of the folder
                int cx = width / 2;
                int cy = (height + 3) / 2;
                int arm = 4;

                // Crisp outline for '+' so it stands out distinctly
                using (var penShadow = new Pen(Color.FromArgb(255, 255, 255, 200), 3.2f))
                {
                    penShadow.StartCap = LineCap.Round;
                    penShadow.EndCap = LineCap.Round;
                    g.DrawLine(penShadow, cx - arm, cy, cx + arm, cy);
                    g.DrawLine(penShadow, cx, cy - arm, cx, cy + arm);
                }

                using (var penPlus = new Pen(Color.FromArgb(24, 28, 36), 2f))
                {
                    penPlus.StartCap = LineCap.Round;
                    penPlus.EndCap = LineCap.Round;
                    g.DrawLine(penPlus, cx - arm, cy, cx + arm, cy);
                    g.DrawLine(penPlus, cx, cy - arm, cx, cy + arm);
                }
            }
            return bmp;
        }

        private bool CheckItemExistsInCurrentPath(string name)
        {
            if (string.IsNullOrWhiteSpace(CurrentPath) || string.IsNullOrWhiteSpace(name))
                return false;

            // 1. Check in ListView items
            foreach (ListViewItem lvi in _lvFiles.Items)
            {
                if (lvi.Tag is FileItemInfo info && !info.IsParentDirectory)
                {
                    if (string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            // 2. Check in Local filesystem or Remote SFTP
            try
            {
                if (Device != null && Device.IsLocal)
                {
                    string target = Path.Combine(CurrentPath, name);
                    return Directory.Exists(target) || File.Exists(target);
                }
                else
                {
                    var activeClient = GetActiveClientSnapshot();
                    if (activeClient != null && activeClient.IsConnected)
                    {
                        string remoteTarget = CurrentPath.TrimEnd('/') + "/" + name;
                        return activeClient.Exists(remoteTarget);
                    }
                }
            }
            catch { }

            return false;
        }

        private string GetNextAvailableFolderName(string baseName = "Folder")
        {
            if (string.IsNullOrWhiteSpace(baseName)) baseName = "Folder";

            // If baseName doesn't exist, use baseName
            if (!CheckItemExistsInCurrentPath(baseName))
            {
                return baseName;
            }

            // If baseName exists, start with baseName 1, then 2, 3...
            int counter = 1;
            while (CheckItemExistsInCurrentPath($"{baseName} {counter}"))
            {
                counter++;
            }
            return $"{baseName} {counter}";
        }

        private void CreateNewFolder()
        {
            if (IsThisPC(CurrentPath))
            {
                MessageBox.Show("Cannot create a folder in 'This PC'. Please open a drive first.", "Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string defaultName = GetNextAvailableFolderName("Folder");

            using var prompt = new Form
            {
                Width = 350,
                Height = 150,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = "Create New Folder",
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(30, 32, 38),
                ForeColor = Color.White
            };
            var lbl = new Label { Left = 20, Top = 15, Text = "Folder Name:", AutoSize = true };
            var txt = new TextBox { Left = 20, Top = 38, Width = 290, Text = defaultName, BackColor = Color.FromArgb(45, 49, 58), ForeColor = Color.White };
            var btnOk = new Button { Text = "Create", Left = 140, Width = 80, Top = 72, DialogResult = DialogResult.OK, BackColor = Color.FromArgb(16, 130, 230), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            var btnCancel = new Button { Text = "Cancel", Left = 230, Width = 80, Top = 72, DialogResult = DialogResult.Cancel, BackColor = Color.FromArgb(60, 64, 72), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            prompt.Controls.Add(lbl);
            prompt.Controls.Add(txt);
            prompt.Controls.Add(btnOk);
            prompt.Controls.Add(btnCancel);
            prompt.AcceptButton = btnOk;
            prompt.CancelButton = btnCancel;

            prompt.Shown += (s, e) =>
            {
                txt.Focus();
                txt.SelectAll();
            };

            if (prompt.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(txt.Text))
                return;

            string folderName = SafePathHelper.SanitizeFileName(txt.Text.Trim());

            // Check if folder name already exists - if so, append 1 (or next counter)
            if (CheckItemExistsInCurrentPath(folderName))
            {
                folderName = SafePathHelper.SanitizeFileName(GetNextAvailableFolderName(folderName));
            }

            if (Device.IsLocal)
            {
                try
                {
                    string target = SafePathHelper.SafePathCombine(CurrentPath, folderName);
                    Directory.CreateDirectory(target);
                    NavigateTo(CurrentPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"Could not create folder: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                string remoteTarget = SafePathHelper.SafeRemotePathCombine(CurrentPath, folderName);
                UpdateStatusText($"Creating folder '{folderName}'...");
                Task.Run(() =>
                {
                    try
                    {
                        var activeClient = GetActiveClientSnapshot();
                        if (activeClient == null || !activeClient.IsConnected)
                            throw new InvalidOperationException("Not connected to remote server.");
                        activeClient.CreateDirectory(remoteTarget);
                        SafeInvoke(() => NavigateTo(CurrentPath));
                    }
                    catch (Exception ex)
                    {
                        SafeInvoke(() =>
                        {
                            UpdateStatusText($"Could not create folder: {ex.Message}");
                            MessageBox.Show(this, $"Could not create folder: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                });
            }
        }

        private void TriggerTransfer()
        {
            if (IsThisPC(CurrentPath))
            {
                MessageBox.Show("Please open a drive first to select files for transfer.", "Information", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_lvFiles.SelectedItems.Count == 0)
            {
                MessageBox.Show("Please select one or more files or folders to transfer.", "Select Files", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var items = new List<FileItemInfo>();
            foreach (ListViewItem item in _lvFiles.SelectedItems)
            {
                var f = (FileItemInfo)item.Tag;
                if (!f.IsParentDirectory) items.Add(f);
            }

            if (items.Count > 0)
            {
                TransferRequested?.Invoke(Device, items, CurrentPath);
            }
        }

        private void UpdateStatusText(string text)
        {
            SafeInvoke(() => _lblStatus.Text = text);
        }

        private void SafeInvoke(Action action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try
                {
                    if (!IsDisposed && !Disposing && IsHandleCreated)
                        Invoke(action);
                }
                catch { }
            }
            else
            {
                action();
            }
        }

        private void StartHeartbeatMonitor()
        {
            SafeInvoke(() =>
            {
                if (_heartbeatTimer != null || Device.IsLocal) return;
                _heartbeatTimer = new System.Windows.Forms.Timer { Interval = 5000 };
                _heartbeatTimer.Tick += async (s, e) => await CheckConnectionHealthAsync();
                _heartbeatTimer.Start();
            });
        }

        private async Task CheckConnectionHealthAsync()
        {
            var ct = GetLifecycleToken();
            if (_isCheckingHealth || Device.IsLocal || IsDisposed || Disposing || ct.IsCancellationRequested) return;
            _isCheckingHealth = true;

            try
            {
                if (_isConnectionInterrupted)
                {
                    // Auto-reconnect retry every 5s
                    await Task.Run(() =>
                    {
                        if (ct.IsCancellationRequested) return;
                        SftpClient client = null;
                        try
                        {
                            client = SftpClientHelper.CreateClient(Device);
                            SftpClientHelper.ConnectVerified(client);

                            // Reconnection successful!
                            if (!TrySwapClient(client, ct))
                            {
                                try { client.Disconnect(); } catch { }
                                try { client.Dispose(); } catch { }
                                client = null;
                                return;
                            }
                            client = null;

                            SafeInvoke(() =>
                            {
                                _isConnectionInterrupted = false;
                                HideOverlay();
                                UpdateStatusText($"Connection restored to {Device.ComputerName}.");
                                NavigateTo(CurrentPath);
                            });
                        }
                        catch (Exception ex) when (SftpClientHelper.IsHostKeyRejected(ex) || ex is Renci.SshNet.Common.SshAuthenticationException)
                        {
                            StopHeartbeatMonitor();
                            SafeInvoke(() =>
                            {
                                _isConnectionInterrupted = true;
                                UpdateStatusText($"[Connection Rejected] {ex.Message}");
                                ShowOverlay(
                                    "Connection Stopped",
                                    "Authentication or host key verification failed.\nAuto-reconnect paused — verify credentials or host key.",
                                    isWarning: false
                                );
                                ShowTopMostErrorDialog("Connection Rejected", ex.Message);
                            });
                        }
                        catch
                        {
                            // Still unreachable, retain overlay and wait for next tick
                        }
                        finally
                        {
                            if (client != null)
                            {
                                try { client.Disconnect(); } catch { }
                                try { client.Dispose(); } catch { }
                            }
                        }
                    });
                }
                else
                {
                    var activeClient = GetActiveClientSnapshot();
                    if (activeClient == null || !activeClient.IsConnected)
                    {
                        TriggerConnectionInterrupted("Connection to server was lost.");
                        return;
                    }

                    // Fast non-blocking probe
                    await Task.Run(() =>
                    {
                        if (ct.IsCancellationRequested) return;
                        try
                        {
                            activeClient.GetStatus(CurrentPath ?? "/");
                        }
                        catch (Exception ex)
                        {
                            if (ResilientTransferEngine.IsPermissionDeniedException(ex))
                            {
                                // Permission denied is not a network failure! Probe root "/" instead
                                try
                                {
                                    activeClient.GetStatus("/");
                                    return; // Connection is alive and healthy!
                                }
                                catch (Exception innerEx)
                                {
                                    if (ResilientTransferEngine.IsPermissionDeniedException(innerEx))
                                    {
                                        return; // Still a permission response, connection is alive!
                                    }
                                    SafeInvoke(() => TriggerConnectionInterrupted(innerEx.Message));
                                    return;
                                }
                            }
                            SafeInvoke(() => TriggerConnectionInterrupted(ex.Message));
                        }
                    });
                }
            }
            catch { }
            finally
            {
                _isCheckingHealth = false;
            }
        }

        private void TriggerConnectionInterrupted(string reason)
        {
            if (_isConnectionInterrupted || Device.IsLocal || IsDisposed || Disposing) return;
            _isConnectionInterrupted = true;

            UpdateStatusText($"[Waiting for connection] {Device.ComputerName} disconnected.");
            ShowOverlay(
                "Waiting for connection...",
                $"Connection to '{Device.ComputerName}' was interrupted.\nRetrying automatically every 5s...",
                isWarning: true
            );
        }

        public void ShowOverlay(string title, string subtitle, bool isWarning = false)
        {
            SafeInvoke(() =>
            {
                if (_overlayPanel == null || IsDisposed || Disposing) return;
                UpdateOverlayBounds();
                _overlayPanel.Title = title;
                _overlayPanel.Subtitle = subtitle;
                _overlayPanel.IsWarning = isWarning;
                _overlayPanel.BringToFront();
                _overlayPanel.Visible = true;
                _overlayPanel.StartAnimation();
            });
        }

        public void HideOverlay()
        {
            SafeInvoke(() =>
            {
                if (_overlayPanel == null || IsDisposed || Disposing) return;
                _overlayPanel.StopAnimation();
                _overlayPanel.Visible = false;
            });
        }

        private void UpdateOverlayBounds()
        {
            if (_overlayPanel == null) return;
            int top = _addressBar != null ? _addressBar.Bottom : 0;
            int bottom = _statusPanel != null ? _statusPanel.Top : ClientSize.Height;
            _overlayPanel.Bounds = new Rectangle(0, top, ClientSize.Width, Math.Max(0, bottom - top));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateOverlayBounds();
        }

        private void ShowTopMostErrorDialog(string title, string message)
        {
            using var form = new Form
            {
                Text = title,
                Size = new Size(520, 260),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = true,
                TopMost = true,
                BackColor = Color.FromArgb(28, 30, 36),
                ForeColor = Color.White
            };

            using var errBitmap = SystemIcons.Error.ToBitmap();
            using var msgFont = new Font("Segoe UI", 9.5F);
            using var btnFont = new Font("Segoe UI", 9F, FontStyle.Bold);

            var iconBox = new PictureBox
            {
                Location = new Point(20, 25),
                Size = new Size(36, 36),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Image = errBitmap
            };

            var lblMsg = new Label
            {
                Location = new Point(70, 20),
                Size = new Size(415, 145),
                Text = message,
                Font = msgFont,
                ForeColor = Color.FromArgb(235, 235, 240)
            };

            var btnOk = new Button
            {
                Text = "OK",
                DialogResult = DialogResult.OK,
                Size = new Size(100, 32),
                Location = new Point(form.ClientSize.Width - 120, form.ClientSize.Height - 45),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                BackColor = Color.FromArgb(16, 130, 230),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = btnFont,
                Cursor = Cursors.Hand
            };
            btnOk.FlatAppearance.BorderSize = 0;

            form.Controls.Add(iconBox);
            form.Controls.Add(lblMsg);
            form.Controls.Add(btnOk);
            form.AcceptButton = btnOk;

            var parentForm = FindForm();
            if (parentForm != null)
            {
                form.ShowDialog(parentForm);
            }
            else
            {
                form.ShowDialog();
            }
        }

        public void Disconnect()
        {
            try
            {
                _refreshDebounceTimer?.Stop();
                _refreshDebounceTimer?.Dispose();
                _refreshDebounceTimer = null;
                _heartbeatTimer?.Stop();
                _heartbeatTimer?.Dispose();
                _heartbeatTimer = null;
                _overlayPanel?.StopAnimation();

                SftpClient clientToClose = null;
                lock (_sftpLock)
                {
                    try { _lifecycleCts?.Cancel(); } catch { }
                    clientToClose = _sftpClient;
                    _sftpClient = null;
                }
                try { clientToClose?.Disconnect(); } catch { }
                try { clientToClose?.Dispose(); } catch { }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Disconnect();
                lock (_sftpLock)
                {
                    _lifecycleCts?.Dispose();
                    _lifecycleCts = null;
                }
                _newFolderIconBitmap?.Dispose();
                _newFolderIconBitmap = null;
                _boldMenuFont?.Dispose();
                _boldMenuFont = null;
                DisposeMenuItems();
                _imageList?.Dispose();
                _contextMenu?.Dispose();
            }
            base.Dispose(disposing);
        }

        private class ConnectionOverlayControl : Panel
        {
            private System.Windows.Forms.Timer _animTimer;
            private float _spinnerAngle = 0f;
            [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
            public string Title { get; set; } = "Waiting for connection...";
            [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
            public string Subtitle { get; set; } = "Network connection interrupted. Retrying automatically...";
            [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
            public bool IsWarning { get; set; } = false;

            public ConnectionOverlayControl()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
                DoubleBuffered = true;
                BackColor = Color.FromArgb(20, 22, 28);
                Visible = false;

                _animTimer = new System.Windows.Forms.Timer { Interval = 35 };
                _animTimer.Tick += (s, e) =>
                {
                    _spinnerAngle = (_spinnerAngle + 12f) % 360f;
                    Invalidate();
                };
            }

            public void StartAnimation()
            {
                if (!_animTimer.Enabled)
                {
                    _spinnerAngle = 0f;
                    _animTimer.Start();
                }
            }

            public void StopAnimation()
            {
                _animTimer.Stop();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                // Dark background backdrop
                using (var bgBrush = new SolidBrush(BackColor))
                {
                    g.FillRectangle(bgBrush, ClientRectangle);
                }

                int cx = Width / 2;
                int cy = Math.Max(50, Height / 2 - 35);

                // Spinner ring
                int spinnerSize = 44;
                var spinnerRect = new Rectangle(cx - spinnerSize / 2, cy - spinnerSize / 2, spinnerSize, spinnerSize);

                // Track ring
                using (var trackPen = new Pen(Color.FromArgb(40, 255, 255, 255), 3.5f))
                {
                    g.DrawEllipse(trackPen, spinnerRect);
                }

                // Rotating arc
                Color arcColor = IsWarning ? Color.FromArgb(255, 180, 50) : Color.FromArgb(20, 145, 245);
                using (var arcPen = new Pen(arcColor, 3.5f))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    g.DrawArc(arcPen, spinnerRect, _spinnerAngle, 100f);
                }

                // Title
                using (var titleFont = new Font("Segoe UI", 12F, FontStyle.Bold))
                using (var titleBrush = new SolidBrush(Color.FromArgb(240, 240, 245)))
                {
                    var sf = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    var titleRect = new RectangleF(10, cy + spinnerSize / 2 + 15, Width - 20, 28);
                    g.DrawString(Title, titleFont, titleBrush, titleRect, sf);
                }

                // Subtitle
                using (var subFont = new Font("Segoe UI", 9F))
                using (var subBrush = new SolidBrush(Color.FromArgb(170, 175, 185)))
                {
                    var sf = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    var subRect = new RectangleF(20, cy + spinnerSize / 2 + 45, Width - 40, 40);
                    g.DrawString(Subtitle, subFont, subBrush, subRect, sf);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _animTimer?.Stop();
                    _animTimer?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
