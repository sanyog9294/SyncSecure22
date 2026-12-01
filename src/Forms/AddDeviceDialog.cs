using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using SyncSecure22.Controls;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22.Forms
{
    public class AddDeviceDialog : Form
    {
        public DeviceConnection Device { get; private set; }

        private TextBox _txtName;
        private TextBox _txtHost;
        private NumericUpDown _numPort;
        private ComboBox _cbProtocol;
        private TextBox _txtUsername;
        private RadioButton _rbPassword;
        private RadioButton _rbKey;
        private Label _lblPassword;
        private TextBox _txtPassword;
        private TextBox _txtKeyPath;
        private Button _btnBrowseKey;
        private Button _btnTest;
        private Button _btnSave;
        private Button _btnCancel;
        private Label _lblTestResult;
        private bool _isTesting;
        private bool _hasExistingSavedSecret;

        public AddDeviceDialog(DeviceConnection existing = null)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            DoubleBuffered = true;
            Device = existing ?? new DeviceConnection();
            InitializeComponent();
            PopulateData();
        }

        private void InitializeComponent()
        {
            bool isNew = string.IsNullOrEmpty(Device.Host) && !Device.IsLocal;
            Text = Device.Id == "local_pc_primary" ? "Device Configuration" : (isNew ? "Add Remote PC" : "Edit Remote PC");
            ClientSize = new Size(466, 425);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(28, 30, 36);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9F);

            int y = 18;
            int inputWidth = 286;
            int leftInput = 158;

            AddLabel("Computer Name:", 20, y);
            _txtName = CreateTextBox(leftInput, y, inputWidth);
            Controls.Add(_txtName);
            y += 36;

            AddLabel("Protocol:", 20, y);
            _cbProtocol = new ComboBox
            {
                Location = new Point(leftInput, y),
                Width = inputWidth,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(40, 44, 52),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _cbProtocol.Items.Add("SFTP (SSH File Transfer)");
            _cbProtocol.SelectedIndex = 0;
            Controls.Add(_cbProtocol);
            y += 36;

            AddLabel("Host / IP Address:", 20, y);
            _txtHost = CreateTextBox(leftInput, y, inputWidth);
            Controls.Add(_txtHost);
            y += 36;

            AddLabel("Port:", 20, y);
            _numPort = new NumericUpDown
            {
                Location = new Point(leftInput, y),
                Width = 90,
                Minimum = 1,
                Maximum = 65535,
                Value = 22,
                BackColor = Color.FromArgb(40, 44, 52),
                ForeColor = Color.White
            };
            Controls.Add(_numPort);
            y += 36;

            AddLabel("Username:", 20, y);
            _txtUsername = CreateTextBox(leftInput, y, inputWidth);
            Controls.Add(_txtUsername);
            y += 36;

            AddLabel("Authentication:", 20, y);
            _rbPassword = new RadioButton
            {
                Text = "Password",
                Location = new Point(leftInput, y),
                AutoSize = true,
                Checked = true,
                ForeColor = Color.White
            };
            _rbKey = new RadioButton
            {
                Text = "Private Key (.pem / .ppk)",
                Location = new Point(leftInput + 98, y),
                AutoSize = true,
                ForeColor = Color.White
            };
            _rbPassword.CheckedChanged += AuthModeChanged;
            _rbKey.CheckedChanged += AuthModeChanged;
            Controls.Add(_rbPassword);
            Controls.Add(_rbKey);
            y += 34;

            _lblPassword = AddLabel("Password:", 20, y);
            _txtPassword = CreateTextBox(leftInput, y, inputWidth);
            _txtPassword.UseSystemPasswordChar = true;
            Controls.Add(_txtPassword);
            y += 36;

            AddLabel("Private Key File:", 20, y);
            _txtKeyPath = CreateTextBox(leftInput, y, inputWidth - 86);
            _btnBrowseKey = new Button
            {
                Text = "Browse...",
                Location = new Point(leftInput + inputWidth - 80, y - 1),
                Width = 80,
                Height = 25,
                BackColor = Color.FromArgb(50, 54, 64),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _btnBrowseKey.FlatAppearance.BorderSize = 0;
            _btnBrowseKey.Click += BrowsePrivateKey;
            Controls.Add(_txtKeyPath);
            Controls.Add(_btnBrowseKey);
            y += 40;

            _lblTestResult = new Label
            {
                Location = new Point(20, y),
                Width = 424,
                Height = 44,
                ForeColor = Color.FromArgb(200, 200, 200),
                Text = "Ready to test or save.",
                AutoEllipsis = true
            };
            Controls.Add(_lblTestResult);
            y += 50;

            _btnTest = new Button
            {
                Text = "Test Connection",
                Location = new Point(20, y),
                Width = 144,
                Height = 32,
                BackColor = Color.FromArgb(50, 56, 70),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Search, 14, Color.FromArgb(145, 200, 255)),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(8, 0, 6, 0)
            };
            _btnTest.FlatAppearance.BorderSize = 0;
            _btnTest.Click += TestConnectionClick;

            _btnSave = new Button
            {
                Text = "Save",
                Location = new Point(242, y),
                Width = 112,
                Height = 32,
                BackColor = Color.FromArgb(16, 130, 230),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Image = VectorIconHelper.GetCachedBitmap(VectorIconKind.Save, 14, Color.White),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(10, 0, 8, 0)
            };
            _btnSave.FlatAppearance.BorderSize = 0;
            _btnSave.Click += SaveClick;

            _btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(364, y),
                Width = 80,
                Height = 32,
                BackColor = Color.FromArgb(60, 64, 72),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                DialogResult = DialogResult.Cancel
            };
            _btnCancel.FlatAppearance.BorderSize = 0;
            _btnCancel.Click += (s, e) => DialogResult = DialogResult.Cancel;

            AcceptButton = _btnSave;
            CancelButton = _btnCancel;

            Controls.Add(_btnTest);
            Controls.Add(_btnSave);
            Controls.Add(_btnCancel);
        }

        private Label AddLabel(string text, int x, int y)
        {
            var lbl = new Label
            {
                Text = text,
                Location = new Point(x, y + 3),
                Width = 134,
                ForeColor = Color.FromArgb(200, 205, 215),
                AutoEllipsis = true
            };
            Controls.Add(lbl);
            return lbl;
        }

        private static TextBox CreateTextBox(int x, int y, int width)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Width = width,
                BackColor = Color.FromArgb(40, 44, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private void AuthModeChanged(object sender, EventArgs e)
        {
            bool useKey = _rbKey.Checked;
            _lblPassword.Text = useKey ? "Key Passphrase:" : "Password:";
            if (_hasExistingSavedSecret && string.IsNullOrEmpty(_txtPassword.Text))
            {
                _txtPassword.PlaceholderText = useKey
                    ? "(Saved — leave blank to keep existing passphrase)"
                    : "(Saved — leave blank to keep existing password)";
            }
            else
            {
                _txtPassword.PlaceholderText = useKey ? "Optional passphrase if key is encrypted" : "";
            }
            _txtPassword.Enabled = true;
            _txtKeyPath.Enabled = useKey;
            _btnBrowseKey.Enabled = useKey;
        }

        private void BrowsePrivateKey(object sender, EventArgs e)
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Select SSH Private Key File",
                Filter = "Key Files (*.pem;*.ppk;*.key;id_rsa;id_ed25519)|*.pem;*.ppk;*.key;id_rsa;id_ed25519|All Files (*.*)|*.*"
            };
            if (ofd.ShowDialog(this) == DialogResult.OK)
            {
                _txtKeyPath.Text = ofd.FileName;
            }
        }

        private void PopulateData()
        {
            _txtName.Text = Device.ComputerName;
            _txtHost.Text = Device.Host;
            _numPort.Value = Device.Port > 0 ? Device.Port : 22;
            _txtUsername.Text = Device.Username;
            _cbProtocol.SelectedIndex = 0;

            if (!string.IsNullOrEmpty(Device.PrivateKeyPath))
            {
                _rbKey.Checked = true;
                _txtKeyPath.Text = Device.PrivateKeyPath;
            }
            else
            {
                _rbPassword.Checked = true;
            }

            // Never eagerly decrypt saved secrets into a plain TextBox in memory.
            _txtPassword.Text = "";
            _hasExistingSavedSecret = !string.IsNullOrEmpty(Device.EncryptedPassword);
            AuthModeChanged(null, null);
            if (_hasExistingSavedSecret)
            {
                _txtPassword.PlaceholderText = _rbKey.Checked
                    ? "(Saved — leave blank to keep existing passphrase)"
                    : "(Saved — leave blank to keep existing password)";
            }
        }

        private bool ValidateInputs(bool requireComputerName, out string error)
        {
            if (requireComputerName && string.IsNullOrWhiteSpace(_txtName.Text))
            {
                error = "Please specify a Computer Name.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(_txtHost.Text))
            {
                error = "Please specify Host / IP address for SFTP.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(_txtUsername.Text))
            {
                error = "Please specify Username for SFTP login.";
                return false;
            }
            if (_rbKey.Checked)
            {
                string keyPath = _txtKeyPath.Text.Trim();
                if (string.IsNullOrWhiteSpace(keyPath) || !File.Exists(keyPath))
                {
                    error = "Please select an existing SSH Private Key file.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        private DeviceConnection BuildDeviceFromInputs()
        {
            return new DeviceConnection
            {
                Id = Device.Id,
                ComputerName = string.IsNullOrWhiteSpace(_txtName.Text) ? "Remote Server" : _txtName.Text.Trim(),
                Host = _txtHost.Text.Trim(),
                Port = (int)_numPort.Value,
                Protocol = "SFTP",
                Username = _txtUsername.Text.Trim(),
                EncryptedPassword = string.IsNullOrEmpty(_txtPassword.Text) && _hasExistingSavedSecret
                    ? Device.EncryptedPassword
                    : SecurityService.EncryptString(_txtPassword.Text),
                PrivateKeyPath = _rbKey.Checked ? _txtKeyPath.Text.Trim() : "",
                IsLocal = Device.IsLocal && Device.Id == "local_pc_primary",
                CreatedAt = Device.CreatedAt,
                LastConnected = Device.LastConnected
            };
        }

        private async void TestConnectionClick(object sender, EventArgs e)
        {
            if (_isTesting) return;

            if (!ValidateInputs(requireComputerName: false, out string valErr))
            {
                _lblTestResult.Text = valErr;
                _lblTestResult.ForeColor = Color.FromArgb(255, 175, 65);
                return;
            }

            _isTesting = true;
            _btnTest.Enabled = false;
            _btnSave.Enabled = false;
            _lblTestResult.Text = "Testing connection to SFTP host...";
            _lblTestResult.ForeColor = Color.FromArgb(245, 210, 90);

            try
            {
                var dev = BuildDeviceFromInputs();
                var res = await Task.Run(() => SftpClientHelper.TestConnection(dev));
                if (IsDisposed || Disposing) return;

                _lblTestResult.Text = res.Message;
                _lblTestResult.ForeColor = res.Success ? Color.FromArgb(80, 220, 120) : Color.FromArgb(240, 80, 80);
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                {
                    _lblTestResult.Text = $"Connection test failed: {ex.Message}";
                    _lblTestResult.ForeColor = Color.FromArgb(240, 80, 80);
                }
            }
            finally
            {
                _isTesting = false;
                if (!IsDisposed && !Disposing)
                {
                    _btnTest.Enabled = true;
                    _btnSave.Enabled = true;
                }
            }
        }

        private void SaveClick(object sender, EventArgs e)
        {
            if (!ValidateInputs(requireComputerName: true, out string valErr))
            {
                MessageBox.Show(this, valErr, "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Device = BuildDeviceFromInputs();
            DialogResult = DialogResult.OK;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _txtPassword?.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
