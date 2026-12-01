using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using SyncSecure22.Forms;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22.Controls
{
    public class HomeViewControl : UserControl
    {
        public event Action<DeviceConnection> DeviceSelected;

        private Panel _topBar;
        private PictureBox _picHeaderIcon;
        private Label _lblHeader;
        private Panel _searchWrap;
        private PictureBox _picSearch;
        private TextBox _txtSearch;
        private Button _btnAddRemotePc;
        private Panel _devicesContainer;
        private ToolTip _toolTip;
        private readonly List<Panel> _cards = new();
        private int _selectedCardIndex = 0;
        private readonly Font _cardBoldFont = new("Segoe UI", 9F, FontStyle.Bold);
        private readonly Font _cardSmallBoldFont = new("Segoe UI", 8.5F, FontStyle.Bold);
        private readonly Font _cardTitleFont = new("Segoe UI", 10F, FontStyle.Bold);
        private readonly Font _cardDetailsFont = new("Segoe UI", 8.5F);
        private readonly Font _cardMenuFont = new("Segoe UI", 9F);

        public HomeViewControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint,
                true
            );
            DoubleBuffered = true;
            InitializeComponent();
            DeviceManager.Instance.DevicesChanged += RefreshDeviceList;
            RefreshDeviceList();
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            BackColor = Color.FromArgb(20, 22, 26);
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9F);

            _toolTip = new ToolTip { InitialDelay = 400, ReshowDelay = 150 };

            _topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 50,
                BackColor = Color.FromArgb(28, 30, 36),
                Padding = new Padding(12, 8, 12, 8)
            };

            _picHeaderIcon = new PictureBox
            {
                Size = new Size(20, 20),
                Location = new Point(12, 15),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.LocalComputer, 18, Color.FromArgb(90, 175, 255)),
                BackColor = Color.Transparent
            };

            _lblHeader = new Label
            {
                Text = "Saved Devices",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(38, 14)
            };

            _searchWrap = new Panel
            {
                Height = 28,
                Width = 175,
                BackColor = Color.FromArgb(38, 42, 50),
                BorderStyle = BorderStyle.FixedSingle
            };

            _picSearch = new PictureBox
            {
                Size = new Size(22, 26),
                Location = new Point(2, 0),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Search, 13, Color.FromArgb(145, 155, 170)),
                BackColor = Color.Transparent
            };

            _txtSearch = new TextBox
            {
                Location = new Point(25, 4),
                Width = 144,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(38, 42, 50),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F),
                PlaceholderText = "Filter devices..."
            };
            _txtSearch.TextChanged += (s, e) => RefreshDeviceList();
            _txtSearch.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && !string.IsNullOrEmpty(_txtSearch.Text))
                {
                    _txtSearch.Clear();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Down && _cards.Count > 0)
                {
                    SelectCard(0, focus: true);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Enter && _cards.Count > 0 && _cards[0].Tag is DeviceConnection firstDev)
                {
                    DeviceSelected?.Invoke(firstDev);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            _searchWrap.Controls.Add(_picSearch);
            _searchWrap.Controls.Add(_txtSearch);
            _searchWrap.Resize += (s, e) => _txtSearch.Width = Math.Max(40, _searchWrap.Width - 30);

            _btnAddRemotePc = new Button
            {
                Text = "Add Remote PC",
                Width = 138,
                Height = 32,
                BackColor = Color.FromArgb(16, 130, 230),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Plus, 14, Color.White),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(8, 0, 6, 0)
            };
            _btnAddRemotePc.FlatAppearance.BorderSize = 0;
            _btnAddRemotePc.FlatAppearance.MouseOverBackColor = Color.FromArgb(34, 148, 246);
            _btnAddRemotePc.FlatAppearance.MouseDownBackColor = Color.FromArgb(10, 105, 195);
            _btnAddRemotePc.Click += (s, e) => OpenAddDeviceDialog();

            _topBar.Controls.Add(_picHeaderIcon);
            _topBar.Controls.Add(_lblHeader);
            _topBar.Controls.Add(_searchWrap);
            _topBar.Controls.Add(_btnAddRemotePc);
            _topBar.Resize += (s, e) => LayoutTopBar();
            LayoutTopBar();

            _devicesContainer = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.FromArgb(18, 20, 24),
                Padding = new Padding(12, 10, 12, 10)
            };

            Controls.Add(_devicesContainer);
            Controls.Add(_topBar);
            UiSmoothnessHelper.EnableDoubleBufferingRecursive(this);
            ResumeLayout(false);
        }

        private void LayoutTopBar()
        {
            if (_topBar == null || _btnAddRemotePc == null || _lblHeader == null || _searchWrap == null) return;
            int w = _topBar.ClientSize.Width;
            int h = _topBar.ClientSize.Height;

            _btnAddRemotePc.Left = Math.Max(180, w - _btnAddRemotePc.Width - 12);
            _btnAddRemotePc.Top = (h - _btnAddRemotePc.Height) / 2;

            int headerRight = _lblHeader.Left + _lblHeader.Width + 12;
            int availSearch = _btnAddRemotePc.Left - headerRight - 10;
            if (availSearch >= 90)
            {
                _searchWrap.Visible = true;
                _searchWrap.Width = Math.Min(210, availSearch);
                _searchWrap.Left = _btnAddRemotePc.Left - _searchWrap.Width - 10;
                _searchWrap.Top = (h - _searchWrap.Height) / 2;
            }
            else
            {
                _searchWrap.Visible = false;
            }
        }

        public void RefreshDeviceList()
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                try { Invoke(new Action(RefreshDeviceList)); } catch { }
                return;
            }

            string filter = (_txtSearch?.Text ?? "").Trim();

            using (UiSmoothnessHelper.SuspendPainting(_devicesContainer))
            {
                _devicesContainer.SuspendLayout();
                foreach (Control old in _devicesContainer.Controls)
                {
                    old.Dispose();
                }
                _devicesContainer.Controls.Clear();
                _cards.Clear();

                var allDevices = DeviceManager.Instance.Devices;
                var visible = new List<(DeviceConnection Dev, int Serial)>();

                for (int i = 0; i < allDevices.Count; i++)
                {
                    var d = allDevices[i];
                    if (string.IsNullOrEmpty(filter) ||
                        (d.ComputerName?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (d.Host?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (d.Username?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        visible.Add((d, i + 1));
                    }
                }

                if (visible.Count == 0)
                {
                    var emptyLbl = new Label
                    {
                        Dock = DockStyle.Top,
                        Height = 60,
                        Text = string.IsNullOrEmpty(filter)
                            ? "No saved computers yet. Click 'Add Remote PC' to connect via SFTP."
                            : $"No saved devices match '{filter}'.",
                        ForeColor = Color.FromArgb(145, 155, 170),
                        TextAlign = ContentAlignment.MiddleCenter,
                        Font = new Font("Segoe UI", 9.5F)
                    };
                    _devicesContainer.Controls.Add(emptyLbl);
                }
                else
                {
                    // Render cards in reverse order so DockStyle.Top stacks them top-to-bottom (1, 2, 3...)
                    for (int i = visible.Count - 1; i >= 0; i--)
                    {
                        var (dev, serial) = visible[i];
                        var wrapper = CreateDeviceCard(dev, serial, visible.Count - 1 - i);
                        _devicesContainer.Controls.Add(wrapper);
                    }
                    // _cards were added bottom-up; reverse so index matches top-to-bottom order
                    _cards.Reverse();
                    _selectedCardIndex = Math.Clamp(_selectedCardIndex, 0, Math.Max(0, _cards.Count - 1));
                }

                UiSmoothnessHelper.EnableDoubleBufferingRecursive(_devicesContainer);
                _devicesContainer.ResumeLayout(true);
            }
        }

        private Panel CreateDeviceCard(DeviceConnection dev, int serial, int _)
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(28, 31, 38),
                Padding = new Padding(10, 8, 12, 8),
                Cursor = Cursors.Hand,
                Tag = dev,
                TabStop = true
            };
            _cards.Add(card);

            var actionPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = dev.IsLocal ? 96 : 212,
                BackColor = Color.Transparent
            };

            var btnConnect = new Button
            {
                Text = dev.IsLocal ? "Open" : "Connect",
                Width = dev.IsLocal ? 88 : 90,
                Height = 32,
                BackColor = Color.FromArgb(36, 150, 70),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = _cardBoldFont,
                Cursor = Cursors.Hand,
                Location = new Point(0, 9),
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Link, 14, Color.White),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(6, 0, 4, 0)
            };
            btnConnect.FlatAppearance.BorderSize = 0;
            btnConnect.FlatAppearance.MouseOverBackColor = Color.FromArgb(46, 170, 84);
            btnConnect.Click += (s, e) => DeviceSelected?.Invoke(dev);
            actionPanel.Controls.Add(btnConnect);

            if (!dev.IsLocal)
            {
                var btnEdit = new Button
                {
                    Text = "Edit",
                    Width = 68,
                    Height = 32,
                    BackColor = Color.FromArgb(58, 64, 76),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = _cardSmallBoldFont,
                    Cursor = Cursors.Hand,
                    Location = new Point(96, 9),
                    Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Edit, 13, Color.White),
                    ImageAlign = ContentAlignment.MiddleLeft,
                    TextAlign = ContentAlignment.MiddleCenter,
                    TextImageRelation = TextImageRelation.ImageBeforeText,
                    Padding = new Padding(6, 0, 4, 0)
                };
                btnEdit.FlatAppearance.BorderSize = 0;
                btnEdit.FlatAppearance.MouseOverBackColor = Color.FromArgb(74, 82, 98);
                btnEdit.Click += (s, e) => EditDevice(dev);
                _toolTip.SetToolTip(btnEdit, "Edit connection settings");
                actionPanel.Controls.Add(btnEdit);

                var btnDelete = new Button
                {
                    Text = "",
                    Width = 38,
                    Height = 32,
                    BackColor = Color.FromArgb(168, 42, 52),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Location = new Point(170, 9),
                    Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Delete, 15, Color.White),
                    ImageAlign = ContentAlignment.MiddleCenter
                };
                btnDelete.FlatAppearance.BorderSize = 0;
                btnDelete.FlatAppearance.MouseOverBackColor = Color.FromArgb(198, 54, 65);
                btnDelete.Click += (s, e) => DeleteDevice(dev);
                _toolTip.SetToolTip(btnDelete, "Remove saved device");
                actionPanel.Controls.Add(btnDelete);
            }

            var infoPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            };

            var lblSerial = new Label
            {
                Text = $"#{serial}",
                ForeColor = Color.FromArgb(140, 150, 165),
                Font = _cardBoldFont,
                Location = new Point(2, 16),
                Width = 32,
                TextAlign = ContentAlignment.MiddleCenter
            };

            var picIcon = new PictureBox
            {
                Size = new Size(28, 28),
                Location = new Point(38, 11),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Image = VectorIconHelper.GetCachedBitmap(
                    dev.IsLocal ? VectorIconKind.LocalComputer : VectorIconKind.RemoteServer,
                    22,
                    dev.IsLocal ? Color.FromArgb(90, 220, 140) : Color.FromArgb(120, 185, 255)),
                BackColor = Color.Transparent
            };

            var lblTitle = new Label
            {
                Text = dev.IsLocal ? "Local PC (This Computer)" : dev.ComputerName,
                ForeColor = dev.IsLocal ? Color.FromArgb(90, 220, 140) : Color.White,
                Font = _cardTitleFont,
                Location = new Point(74, 8),
                Height = 20,
                AutoEllipsis = true
            };

            string authMode = !string.IsNullOrEmpty(dev.PrivateKeyPath) ? "Key Auth" : "Password";
            string detailsText = dev.IsLocal
                ? $"Local File System • User: {dev.Username}"
                : $"SFTP ({authMode}) • {dev.Username}@{dev.Host}:{dev.Port}";

            var lblDetails = new Label
            {
                Text = detailsText,
                ForeColor = Color.FromArgb(160, 170, 185),
                Font = _cardDetailsFont,
                Location = new Point(74, 30),
                Height = 18,
                AutoEllipsis = true
            };

            infoPanel.Resize += (s, e) =>
            {
                int labelWidth = Math.Max(60, infoPanel.ClientSize.Width - 78);
                lblTitle.Width = labelWidth;
                lblDetails.Width = labelWidth;
            };

            infoPanel.Controls.Add(lblSerial);
            infoPanel.Controls.Add(picIcon);
            infoPanel.Controls.Add(lblTitle);
            infoPanel.Controls.Add(lblDetails);

            // Context Menu on Card
            var ctx = new ContextMenuStrip
            {
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = _cardMenuFont
            };
            ctx.Items.Add(new ToolStripMenuItem(
                dev.IsLocal ? "Open Tab" : "Connect",
                VectorIconHelper.GetCachedBitmap(VectorIconKind.Link, 15, Color.FromArgb(90, 220, 140)),
                (s, e) => DeviceSelected?.Invoke(dev)));
            if (!dev.IsLocal)
            {
                ctx.Items.Add(new ToolStripMenuItem(
                    "Edit Connection",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Edit, 15, Color.FromArgb(220, 226, 236)),
                    (s, e) => EditDevice(dev)));
                ctx.Items.Add(new ToolStripSeparator());
                ctx.Items.Add(new ToolStripMenuItem(
                    "Delete Device",
                    VectorIconHelper.GetCachedBitmap(VectorIconKind.Delete, 15, Color.FromArgb(245, 110, 110)),
                    (s, e) => DeleteDevice(dev)));
            }
            card.ContextMenuStrip = ctx;
            card.Disposed += (s, e) => ctx.Dispose();

            Action openHandler = () => DeviceSelected?.Invoke(dev);
            card.DoubleClick += (s, e) => openHandler();
            infoPanel.DoubleClick += (s, e) => openHandler();
            picIcon.DoubleClick += (s, e) => openHandler();
            lblTitle.DoubleClick += (s, e) => openHandler();
            lblDetails.DoubleClick += (s, e) => openHandler();

            card.KeyDown += (s, e) =>
            {
                int idx = _cards.IndexOf(card);
                if (e.KeyCode == Keys.Enter)
                {
                    openHandler();
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Down && idx >= 0 && idx + 1 < _cards.Count)
                {
                    SelectCard(idx + 1, focus: true);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Up && idx > 0)
                {
                    SelectCard(idx - 1, focus: true);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Delete && !dev.IsLocal)
                {
                    DeleteDevice(dev);
                    e.Handled = true;
                }
            };

            Color normalBg = Color.FromArgb(28, 31, 38);
            Color hoverBg = Color.FromArgb(38, 43, 54);
            void SetHover(bool hover)
            {
                Color target = (hover || card.Focused) ? hoverBg : normalBg;
                if (card.BackColor != target) card.BackColor = target;
            }
            card.GotFocus += (s, e) => { _selectedCardIndex = _cards.IndexOf(card); SetHover(true); };
            card.LostFocus += (s, e) => SetHover(false);

            foreach (Control c in new Control[] { card, infoPanel, actionPanel, lblSerial, picIcon, lblTitle, lblDetails })
            {
                c.MouseEnter += (s, e) => SetHover(true);
                c.MouseLeave += (s, e) =>
                {
                    if (!card.IsDisposed && !card.ClientRectangle.Contains(card.PointToClient(Cursor.Position)))
                    {
                        SetHover(false);
                    }
                };
            }

            card.Controls.Add(infoPanel);
            card.Controls.Add(actionPanel);

            var wrapper = new Panel
            {
                Dock = DockStyle.Top,
                Height = 74,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, 8)
            };
            wrapper.Controls.Add(card);
            return wrapper;
        }

        private void SelectCard(int idx, bool focus)
        {
            if (idx < 0 || idx >= _cards.Count) return;
            _selectedCardIndex = idx;
            if (focus && _cards[idx].CanFocus)
            {
                _cards[idx].Focus();
            }
        }

        private void OpenAddDeviceDialog()
        {
            using var dlg = new AddDeviceDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                DeviceManager.Instance.AddDevice(dlg.Device);
            }
        }

        private void EditDevice(DeviceConnection dev)
        {
            using var dlg = new AddDeviceDialog(dev);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                DeviceManager.Instance.UpdateDevice(dlg.Device);
            }
        }

        private void DeleteDevice(DeviceConnection dev)
        {
            if (MessageBox.Show(this, $"Are you sure you want to delete '{dev.ComputerName}'?", "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                DeviceManager.Instance.DeleteDevice(dev.Id);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DeviceManager.Instance.DevicesChanged -= RefreshDeviceList;
                _toolTip?.Dispose();
                _cardBoldFont.Dispose();
                _cardSmallBoldFont.Dispose();
                _cardTitleFont.Dispose();
                _cardDetailsFont.Dispose();
                _cardMenuFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
