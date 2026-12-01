using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Renci.SshNet;
using SyncSecure22.Controls;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22.Forms
{
    public class FilePropertiesDialog : Form
    {
        private readonly CancellationTokenSource _cts = new();

        public FilePropertiesDialog(FileItemInfo item, DeviceConnection dev)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            DoubleBuffered = true;
            InitializeComponent(item, dev);
        }

        private void InitializeComponent(FileItemInfo item, DeviceConnection dev)
        {
            Text = $"Properties - {item.Name}";
            ClientSize = new Size(424, 340);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(28, 30, 36);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9F);

            Color iconColor = item.IsDirectory ? Color.FromArgb(245, 198, 70) : Color.FromArgb(145, 195, 250);
            var iconBox = new PictureBox
            {
                Location = new Point(20, 16),
                Size = new Size(40, 40),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Image = VectorIconHelper.GetCachedBitmap(
                    item.IsDirectory ? VectorIconKind.Folder : VectorIconKind.File,
                    32,
                    iconColor),
                BackColor = Color.Transparent
            };

            var nameBox = new TextBox
            {
                Text = item.Name,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Location = new Point(70, 22),
                Width = 330,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = BackColor,
                ForeColor = Color.White,
                TabStop = false
            };

            var sep = new Panel
            {
                Location = new Point(20, 68),
                Width = 384,
                Height = 1,
                BackColor = Color.FromArgb(60, 65, 75)
            };

            int y = 84;
            string typeStr = item.IsDirectory
                ? "File folder"
                : (string.IsNullOrEmpty(item.Extension) ? "File" : $"{item.Extension.TrimStart('.').ToUpperInvariant()} File");

            AddPropRow("Type:", typeStr, ref y, copyable: false);
            AddPropRow("Location:", item.FullPath, ref y, copyable: true);
            AddPropRow("Host / Device:", dev?.ToString() ?? "Unknown", ref y, copyable: true);

            Label sizeValueLabel = AddPropLabelRow("Size:", item.IsDirectory ? "Calculating..." : $"{FileItemInfo.FormatBytes(item.Length)} ({item.Length:N0} bytes)", ref y);

            if (item.IsDirectory && dev != null)
            {
                var ct = _cts.Token;
                Task.Run(() =>
                {
                    if (dev.IsLocal)
                    {
                        CalculateLocalDirectoryStats(item.FullPath, sizeValueLabel, ct);
                    }
                    else
                    {
                        CalculateRemoteDirectoryStats(dev, item.FullPath, sizeValueLabel, ct);
                    }
                }, ct);
            }

            AddPropRow("Modified:", item.LastWriteTime == DateTime.MinValue ? "-" : item.LastWriteTime.ToString("dd MMMM yyyy, HH:mm:ss"), ref y, copyable: false);

            var btnClose = new Button
            {
                Text = "Close",
                Location = new Point(324, 290),
                Width = 80,
                Height = 30,
                BackColor = Color.FromArgb(16, 130, 230),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                DialogResult = DialogResult.Cancel
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => Close();

            AcceptButton = btnClose;
            CancelButton = btnClose;

            Controls.Add(iconBox);
            Controls.Add(nameBox);
            Controls.Add(sep);
            Controls.Add(btnClose);
        }

        private void CalculateLocalDirectoryStats(string rootDir, Label targetLabel, CancellationToken ct)
        {
            try
            {
                long totalBytes = 0;
                int fileCount = 0;
                int dirCount = 0;
                var stack = new Stack<string>();
                stack.Push(rootDir);

                var enumOpts = new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint
                };

                while (stack.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    string cur = stack.Pop();
                    try
                    {
                        foreach (string file in Directory.EnumerateFiles(cur, "*", enumOpts))
                        {
                            ct.ThrowIfCancellationRequested();
                            try
                            {
                                totalBytes += new FileInfo(file).Length;
                                fileCount++;
                            }
                            catch { }
                        }

                        foreach (string sub in Directory.EnumerateDirectories(cur, "*", enumOpts))
                        {
                            ct.ThrowIfCancellationRequested();
                            dirCount++;
                            stack.Push(sub);
                        }
                    }
                    catch { }
                }

                string text = $"{FileItemInfo.FormatBytes(totalBytes)} ({totalBytes:N0} bytes) - {fileCount:N0} files, {dirCount:N0} folders";
                SafeSetLabel(targetLabel, text);
            }
            catch (OperationCanceledException) { }
            catch
            {
                SafeSetLabel(targetLabel, "<Directory>");
            }
        }

        private void CalculateRemoteDirectoryStats(DeviceConnection dev, string remotePath, Label targetLabel, CancellationToken ct)
        {
            SftpClient sftp = null;
            try
            {
                sftp = SftpClientHelper.CreateClient(dev);
                if (sftp == null) return;
                using var cancelReg = ct.Register(() =>
                {
                    try { sftp?.Disconnect(); } catch { }
                });
                SftpClientHelper.ConnectVerified(sftp);

                long totalBytes = 0;
                int fileCount = 0;
                int dirCount = 0;
                var visited = new HashSet<string>(StringComparer.Ordinal);
                var stack = new Stack<(string Path, int Depth)>();
                stack.Push((remotePath.Replace('\\', '/').TrimEnd('/'), 0));

                while (stack.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var (cur, depth) = stack.Pop();
                    if (depth > 64) continue;
                    string queryPath = string.IsNullOrEmpty(cur) ? "/" : cur;
                    if (!visited.Add(queryPath)) continue;

                    try
                    {
                        foreach (var entry in sftp.ListDirectory(queryPath))
                        {
                            ct.ThrowIfCancellationRequested();
                            if (entry.Name == "." || entry.Name == ".." || entry.IsSymbolicLink) continue;
                            if (entry.IsDirectory)
                            {
                                dirCount++;
                                stack.Push((entry.FullName.Replace('\\', '/').TrimEnd('/'), depth + 1));
                            }
                            else
                            {
                                totalBytes += entry.Length;
                                fileCount++;
                            }
                        }
                    }
                    catch { }
                }

                string text = $"{FileItemInfo.FormatBytes(totalBytes)} ({totalBytes:N0} bytes) - {fileCount:N0} files, {dirCount:N0} folders";
                SafeSetLabel(targetLabel, text);
            }
            catch (OperationCanceledException) { }
            catch
            {
                SafeSetLabel(targetLabel, "<Remote Directory>");
            }
            finally
            {
                try { sftp?.Disconnect(); } catch { }
                try { sftp?.Dispose(); } catch { }
            }
        }

        private void SafeSetLabel(Label lbl, string text)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing && !lbl.IsDisposed)
                    {
                        lbl.Text = text;
                    }
                }));
            }
            catch { }
        }

        private void AddPropRow(string title, string value, ref int y, bool copyable)
        {
            var lblTitle = new Label
            {
                Text = title,
                ForeColor = Color.FromArgb(160, 170, 185),
                Location = new Point(20, y),
                Width = 100,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            Controls.Add(lblTitle);

            if (copyable)
            {
                var txtVal = new TextBox
                {
                    Text = value,
                    ForeColor = Color.FromArgb(235, 240, 250),
                    BackColor = BackColor,
                    BorderStyle = BorderStyle.None,
                    ReadOnly = true,
                    Location = new Point(124, y + 1),
                    Width = 280,
                    TabStop = false
                };
                Controls.Add(txtVal);
            }
            else
            {
                var lblVal = new Label
                {
                    Text = value,
                    ForeColor = Color.FromArgb(235, 240, 250),
                    Location = new Point(124, y),
                    Width = 280,
                    AutoEllipsis = true
                };
                Controls.Add(lblVal);
            }

            y += 34;
        }

        private Label AddPropLabelRow(string title, string value, ref int y)
        {
            var lblTitle = new Label
            {
                Text = title,
                ForeColor = Color.FromArgb(160, 170, 185),
                Location = new Point(20, y),
                Width = 100,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            var lblValue = new Label
            {
                Text = value,
                ForeColor = Color.FromArgb(235, 240, 250),
                Location = new Point(124, y),
                Width = 280,
                Height = 32,
                AutoEllipsis = true
            };

            Controls.Add(lblTitle);
            Controls.Add(lblValue);

            y += 38;
            return lblValue;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _cts.Cancel();
                _cts.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
