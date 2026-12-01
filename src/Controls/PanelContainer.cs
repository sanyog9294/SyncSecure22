using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using SyncSecure22.Models;

namespace SyncSecure22.Controls
{
    public class PanelContainer : UserControl
    {
        public ChromeTabStrip TabStrip { get; private set; }
        public Panel ContentPanel { get; private set; }
        public HomeViewControl HomeView { get; private set; }

        public event Action<DeviceConnection, List<FileItemInfo>, string> FileTransferRequested;
        public event Action<DeviceConnection, List<FileItemInfo>, DeviceConnection, string, bool> FilePasteRequested;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsRightPanel { get; set; }

        private readonly Dictionary<ChromeTabItem, Control> _tabViews = new Dictionary<ChromeTabItem, Control>();

        public FileBrowserControl ActiveBrowser
        {
            get
            {
                var activeTab = TabStrip.ActiveTab;
                if (activeTab != null && _tabViews.TryGetValue(activeTab, out var view) && view is FileBrowserControl fbc)
                {
                    return fbc;
                }
                return null;
            }
        }

        public PanelContainer()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint,
                true
            );
            DoubleBuffered = true;
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(20, 22, 26);

            TabStrip = new ChromeTabStrip
            {
                Dock = DockStyle.Top
            };

            ContentPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(24, 26, 30)
            };

            HomeView = new HomeViewControl
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            HomeView.DeviceSelected += OpenDeviceInNewTab;

            ContentPanel.Controls.Add(HomeView);
            Controls.Add(ContentPanel);
            Controls.Add(TabStrip);

            // Add Permanent "Home" Tab
            var homeTab = TabStrip.AddTab("Home", "home", canClose: false, tag: "HOME", select: false, tooltipText: "Home — Local PC & Saved Devices");
            _tabViews[homeTab] = HomeView;

            TabStrip.TabSelected += OnTabSelected;
            TabStrip.TabCloseRequested += OnTabCloseRequested;
            TabStrip.NewTabRequested += OnNewTabRequested;

            TabStrip.SelectTab(homeTab);
            UiSmoothnessHelper.EnableDoubleBufferingRecursive(this);
            ResumeLayout(false);
        }

        public void OpenDeviceInNewTab(DeviceConnection device)
        {
            OpenDeviceInNewTab(device, forceNewTab: ModifierKeys.HasFlag(Keys.Control));
        }

        public void OpenDeviceInNewTab(DeviceConnection device, bool forceNewTab)
        {
            if (device == null) return;

            if (!forceNewTab)
            {
                foreach (var existingTab in TabStrip.Tabs)
                {
                    if (existingTab.CanClose && existingTab.Tag is DeviceConnection existingDev &&
                        string.Equals(existingDev.Id, device.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        TabStrip.SelectTab(existingTab);
                        return;
                    }
                }
            }

            // Clone device connection so each tab operates independently on both panels
            var tabDevice = new DeviceConnection
            {
                Id = device.Id,
                ComputerName = device.ComputerName,
                Host = device.Host,
                Port = device.Port,
                Protocol = device.Protocol,
                Username = device.Username,
                EncryptedPassword = device.EncryptedPassword,
                PrivateKeyPath = device.PrivateKeyPath,
                IsLocal = device.IsLocal
            };

            string icon = tabDevice.IsLocal ? "local" : "remote";
            string title = tabDevice.IsLocal ? "Local PC" : tabDevice.ComputerName;
            string tip = tabDevice.IsLocal
                ? "Local Computer Drives & Files"
                : $"{tabDevice.ComputerName} ({tabDevice.Username}@{tabDevice.Host}:{tabDevice.Port})";

            var browser = new FileBrowserControl(tabDevice)
            {
                Dock = DockStyle.Fill,
                Visible = false,
                Size = ContentPanel.ClientSize
            };
            if (IsRightPanel)
            {
                browser.SetTransferDirection(toRightPanel: false);
            }
            else
            {
                browser.SetTransferDirection(toRightPanel: true);
            }

            browser.TransferRequested += (srcDev, items, currPath) =>
            {
                FileTransferRequested?.Invoke(srcDev, items, currPath);
            };
            browser.PasteRequested += (srcDev, items, dstDev, targetDir, isCut) =>
            {
                FilePasteRequested?.Invoke(srcDev, items, dstDev, targetDir, isCut);
            };

            UiSmoothnessHelper.EnableDoubleBufferingRecursive(browser);

            // Keep view permanently parented in ContentPanel to eliminate clear/re-add layout flicker
            using (UiSmoothnessHelper.SuspendPainting(ContentPanel))
            {
                ContentPanel.SuspendLayout();
                ContentPanel.Controls.Add(browser);
                var tab = TabStrip.AddTab(title, icon, canClose: true, tag: tabDevice, select: false, tooltipText: tip);
                _tabViews[tab] = browser;
                ContentPanel.ResumeLayout(false);
                TabStrip.SelectTab(tab);
            }
        }

        private void OnTabSelected(ChromeTabItem tab)
        {
            ShowViewForTab(tab);
        }

        private void ShowViewForTab(ChromeTabItem tab)
        {
            if (tab == null || !_tabViews.TryGetValue(tab, out var targetView)) return;

            using (UiSmoothnessHelper.SuspendPainting(ContentPanel))
            {
                ContentPanel.SuspendLayout();
                if (!ContentPanel.Controls.Contains(targetView))
                {
                    targetView.Dock = DockStyle.Fill;
                    ContentPanel.Controls.Add(targetView);
                }

                // Show target first, then hide previous views so ContentPanel never flashes blank
                targetView.Visible = true;
                targetView.BringToFront();

                foreach (Control ctrl in ContentPanel.Controls)
                {
                    if (ctrl != targetView && ctrl.Visible)
                    {
                        ctrl.Visible = false;
                    }
                }
                ContentPanel.ResumeLayout(true);
            }

            if (targetView is FileBrowserControl activeBrowser)
            {
                activeBrowser.FocusFileList();
            }
        }

        private void OnTabCloseRequested(ChromeTabItem tab)
        {
            if (_tabViews.TryGetValue(tab, out var view))
            {
                if (view is FileBrowserControl fbc)
                {
                    fbc.Disconnect();
                }
                ContentPanel.Controls.Remove(view);
                view.Dispose();
                _tabViews.Remove(tab);
            }
        }

        private void OnNewTabRequested()
        {
            // When + is clicked, switch to Home tab so user can pick/add a computer
            var homeTab = TabStrip.Tabs[0];
            TabStrip.SelectTab(homeTab);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.W))
            {
                TabStrip.CloseActiveTabIfAllowed();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Tab))
            {
                TabStrip.SelectNextTab();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.Tab))
            {
                TabStrip.SelectPreviousTab();
                return true;
            }
            if (keyData == (Keys.Control | Keys.A) && !IsTextInputFocused())
            {
                var browser = ActiveBrowser;
                if (browser != null)
                {
                    browser.SelectAllItems();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool IsTextInputFocused()
        {
            Control c = ActiveControl;
            while (c is ContainerControl cc && cc.ActiveControl != null)
            {
                c = cc.ActiveControl;
            }
            return c is TextBoxBase;
        }
    }
}
