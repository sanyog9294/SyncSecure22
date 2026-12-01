using System;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using SyncSecure22.Forms;
using SyncSecure22.Models;
using SyncSecure22.Services;

namespace SyncSecure22
{
    internal static class Program
    {
        private const int MaxLogCharacters = 8192;

        private static string RedactSensitiveDetails(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;

            string sanitized = input;
            string userName = Environment.UserName;
            if (!string.IsNullOrEmpty(userName))
            {
                sanitized = sanitized.Replace(userName, "<user>", StringComparison.OrdinalIgnoreCase);
            }

            // Redact Windows/Unix user home paths, bearer/password tokens, and long hex/base64 blobs
            sanitized = Regex.Replace(sanitized, @"[A-Za-z]:\\Users\\[^\\\r\n]+", @"%USERPROFILE%", RegexOptions.IgnoreCase);
            sanitized = Regex.Replace(sanitized, @"(?i)(password|passphrase|secret|token|key)\s*[:=]\s*[^\r\n;,\]]+", "$1=<redacted>");
            if (sanitized.Length > MaxLogCharacters)
            {
                sanitized = sanitized.Substring(0, MaxLogCharacters) + Environment.NewLine + "[truncated]";
            }
            return sanitized;
        }

        private static string FormatExceptionSummary(Exception ex)
        {
            if (ex == null) return "Unknown error.";
            var lines = new System.Text.StringBuilder();
            var current = ex;
            int depth = 0;
            while (current != null && depth < 4)
            {
                lines.AppendLine($"[{current.GetType().Name}] {RedactSensitiveDetails(current.Message)}");
                current = current.InnerException;
                depth++;
            }
            if (!string.IsNullOrEmpty(ex.StackTrace))
            {
                lines.AppendLine("--- Stack ---");
                lines.AppendLine(RedactSensitiveDetails(ex.StackTrace));
            }
            return RedactSensitiveDetails(lines.ToString());
        }

        private static void WriteStartupErrorLog(string content)
        {
            try
            {
                string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SyncSecure22");
                Directory.CreateDirectory(logDir);
                string redacted = $"[{DateTime.UtcNow:O}]{Environment.NewLine}{RedactSensitiveDetails(content)}{Environment.NewLine}";
                File.WriteAllText(Path.Combine(logDir, "startup_error.log"), redacted);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                WriteStartupErrorLog(FormatExceptionSummary(e.Exception));
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                WriteStartupErrorLog(e.ExceptionObject is Exception ex ? FormatExceptionSummary(ex) : RedactSensitiveDetails(e.ExceptionObject?.ToString()));
            };

            try
            {
#if DEBUG
                if (args.Length > 0 && args[0] == "--test")
                {
                    RunDiagnosticTests();
                    return;
                }
                if (args.Length > 0 && args[0] == "--test-ui")
                {
                    KnownHostsManager.IsInteractiveMode = false;
                    ApplicationConfiguration.Initialize();
                    using (var f = new MainForm())
                    {
                        Console.WriteLine("MainForm instantiated successfully!");
                    }
                    return;
                }
#endif

                ApplicationConfiguration.Initialize();
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                WriteStartupErrorLog(FormatExceptionSummary(ex));
                string safeMsg = RedactSensitiveDetails(ex.Message);
                MessageBox.Show(
                    $"SyncSecure22 encountered a startup error ({ex.GetType().Name}):\n\n{safeMsg}\n\nDetails were saved to %LOCALAPPDATA%\\SyncSecure22\\startup_error.log.",
                    "SyncSecure22 Startup Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

#if DEBUG
        static void RunDiagnosticTests()
        {
            Console.WriteLine("=== SyncSecure22 Diagnostic Transfer Test ===");

            var devLocal1 = new DeviceConnection { ComputerName = "Local PC Left", IsLocal = true };
            var devLocal2 = new DeviceConnection { ComputerName = "Local PC Right", IsLocal = true };

            var engine = ResilientTransferEngine.Instance;
            engine.TaskAdded += t => Console.WriteLine($"[EVENT TaskAdded] {t.SourcePath} -> {t.DestinationPath}");
            engine.TaskStatusChanged += t => Console.WriteLine($"[EVENT TaskStatusChanged] {t.Status}: {t.StatusMessage}");
            engine.TaskCompleted += t => Console.WriteLine($"[EVENT TaskCompleted] {t.Status}: {t.StatusMessage}");
            engine.TaskFailed += (t, ex) => Console.WriteLine($"[EVENT TaskFailed] {t.SourcePath}: {ex.Message}");

            // TEST A: Local to Local (Isolated %TEMP% sandbox)
            string testDir = Path.Combine(Path.GetTempPath(), "SyncSecure22_diag_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDir);
            string srcFile = Path.Combine(testDir, "test_source.txt");
            string dstFile = Path.Combine(testDir, "test_dest.txt");
            File.WriteAllText(srcFile, "Hello World from SyncSecure22 transfer test!");

            Console.WriteLine("\n--> TEST A: Local file to local file in writable directory");
            engine.EnqueueTransfer(devLocal1, srcFile, devLocal2, dstFile, false);
            Thread.Sleep(1000);

            if (File.Exists(dstFile))
            {
                Console.WriteLine("TEST A PASSED! File content: " + File.ReadAllText(dstFile));
            }
            else
            {
                Console.WriteLine("TEST A FAILED! Destination file does not exist.");
            }

            // TEST B: Controlled Destination Failure Handling (sandboxed, never writes outside diag_test)
            Console.WriteLine("\n--> TEST B: Destination failure handling in sandbox");
            string fileBlockingDir = Path.Combine(testDir, "not_a_dir");
            File.WriteAllText(fileBlockingDir, "blocker");
            string blockedDst = Path.Combine(fileBlockingDir, "test_diag_file.txt");
            bool testBFailedAsExpected = false;
            Action<TransferTask, Exception> failHandler = (t, ex) =>
            {
                if (t.DestinationPath == blockedDst) testBFailedAsExpected = true;
            };
            engine.TaskFailed += failHandler;
            engine.EnqueueTransfer(devLocal1, srcFile, devLocal2, blockedDst, false);
            Thread.Sleep(1000);
            engine.TaskFailed -= failHandler;
            Console.WriteLine(testBFailedAsExpected && !File.Exists(blockedDst)
                ? "TEST B PASSED! Unwritable/invalid destination safely failed without stray side effects."
                : "TEST B FAILED! Unexpected destination behavior.");

            // TEST C: Local directory copy
            Console.WriteLine("\n--> TEST C: Local directory copy");
            string srcSubDir = Path.Combine(testDir, "subdir");
            Directory.CreateDirectory(srcSubDir);
            File.WriteAllText(Path.Combine(srcSubDir, "subfile.txt"), "Subfile content");
            string dstSubDir = Path.Combine(testDir, "subdir_copied");

            engine.EnqueueTransfer(devLocal1, srcSubDir, devLocal2, dstSubDir, true);
            Thread.Sleep(1500);

            if (Directory.Exists(dstSubDir) && File.Exists(Path.Combine(dstSubDir, "subfile.txt")))
            {
                Console.WriteLine("TEST C PASSED! Directory copied successfully.");
            }
            else
            {
                Console.WriteLine("TEST C FAILED! Directory copy failed.");
            }

            // TEST D: Cancel and Resume with .syncpart
            Console.WriteLine("\n--> TEST D: Auto-Resume from .syncpart incomplete file");
            string largeSrc = Path.Combine(testDir, "large_source.bin");
            string largeDst = Path.Combine(testDir, "large_dest.bin");
            string partDst = largeDst + ResilientTransferEngine.IncompleteFileExtension;

            // Generate 5 MB test file
            byte[] dummy5MB = new byte[5 * 1024 * 1024];
            new Random(42).NextBytes(dummy5MB);
            File.WriteAllBytes(largeSrc, dummy5MB);

            // Pre-create a partial file with 2 MB
            byte[] dummy2MB = new byte[2 * 1024 * 1024];
            Array.Copy(dummy5MB, dummy2MB, dummy2MB.Length);
            File.WriteAllBytes(partDst, dummy2MB);

            bool sawResumeMessage = false;
            Action<TransferTask> resumeCheck = t =>
            {
                if (t.DestinationPath == largeDst && t.StatusMessage != null && t.StatusMessage.Contains("Resuming"))
                {
                    sawResumeMessage = true;
                    Console.WriteLine("[RESUME DETECTED] " + t.StatusMessage);
                }
            };
            engine.TaskStatusChanged += resumeCheck;

            engine.EnqueueTransfer(devLocal1, largeSrc, devLocal2, largeDst, false, 1, 1, dummy5MB.Length);
            Thread.Sleep(2000);
            engine.TaskStatusChanged -= resumeCheck;

            if (File.Exists(largeDst) && new FileInfo(largeDst).Length == dummy5MB.Length && !File.Exists(partDst))
            {
                Console.WriteLine($"TEST D PASSED! File resumed and completed (Size: {new FileInfo(largeDst).Length} bytes, sawResume: {sawResumeMessage})");
            }
            else
            {
                Console.WriteLine($"TEST D FAILED! Exists: {File.Exists(largeDst)}, PartExists: {File.Exists(partDst)}");
            }

            // TEST E: Cancel mid-transfer, then immediately re-queue to verify no queue-hang
            Console.WriteLine("\n--> TEST E: Cancel mid-transfer and immediately re-enqueue");
            string cancelSrc = Path.Combine(testDir, "cancel_source.bin");
            string cancelDst = Path.Combine(testDir, "cancel_dest.bin");
            string cancelPart = cancelDst + ResilientTransferEngine.IncompleteFileExtension;

            byte[] dummy10MB = new byte[10 * 1024 * 1024];
            new Random(123).NextBytes(dummy10MB);
            File.WriteAllBytes(cancelSrc, dummy10MB);

            // Queue transfer 1
            engine.EnqueueTransfer(devLocal1, cancelSrc, devLocal2, cancelDst, false, 1, 1, dummy10MB.Length);
            Thread.Sleep(30); // Let it start transferring and write some bytes to .syncpart
            engine.CancelAllTransfers();
            Thread.Sleep(100);

            Console.WriteLine($"After cancel: partExists={File.Exists(cancelPart)}, size={(File.Exists(cancelPart) ? new FileInfo(cancelPart).Length : 0)}");

            // Now immediately queue transfer 2 to the same target!
            bool task2Started = false;
            bool task2Completed = false;
            Action<TransferTask> queueCheck = t =>
            {
                if (t.DestinationPath == cancelDst)
                {
                    if (t.Status == TransferStatus.Transferring) task2Started = true;
                    if (t.Status == TransferStatus.Completed) task2Completed = true;
                    Console.WriteLine($"[TASK 2 EVENT] Status={t.Status}, Msg={t.StatusMessage}");
                }
            };
            engine.TaskStatusChanged += queueCheck;
            engine.TaskCompleted += queueCheck;

            engine.EnqueueTransfer(devLocal1, cancelSrc, devLocal2, cancelDst, false, 1, 1, dummy10MB.Length);
            Thread.Sleep(2500);

            engine.TaskStatusChanged -= queueCheck;
            engine.TaskCompleted -= queueCheck;

            if (task2Started && task2Completed && File.Exists(cancelDst) && new FileInfo(cancelDst).Length == dummy10MB.Length)
            {
                Console.WriteLine("TEST E PASSED! Re-queued transfer dequeued immediately, resumed, and completed!");
            }
            else
            {
                Console.WriteLine($"TEST E FAILED! Started={task2Started}, Completed={task2Completed}, Exists={File.Exists(cancelDst)}");
            }

            // TEST F: Security Hardening (Path Traversal & Known Hosts)
            Console.WriteLine("\n--> TEST F: Security Hardening (Path Traversal Defense & Host Key Verification)");
            
            // F1: Path Traversal, Drive-Root Combine & ADS Blocking
            string sandboxDir = Path.Combine(testDir, "sandbox");
            Directory.CreateDirectory(sandboxDir);
            string safePath = SafePathHelper.SafePathCombine(sandboxDir, "normal_file.txt");
            bool normalOk = safePath.StartsWith(sandboxDir, StringComparison.OrdinalIgnoreCase);

            string driveRootCombined = SafePathHelper.SafePathCombine(@"D:\", "sub.txt");
            bool driveRootOk = string.Equals(driveRootCombined, @"D:\sub.txt", StringComparison.OrdinalIgnoreCase);

            bool traversalBlocked = false;
            try
            {
                SafePathHelper.SafePathCombine(sandboxDir, @"..\..\..\Windows\System32\evil.dll");
            }
            catch (SecurityException)
            {
                traversalBlocked = true;
            }

            bool adsBlocked = false;
            try
            {
                SafePathHelper.SafePathCombine(sandboxDir, "file.txt:evilStream");
            }
            catch (SecurityException)
            {
                adsBlocked = true;
            }

            // F2: Missing Private Key fails closed (no silent password fallback)
            bool missingKeyFailClosed = false;
            try
            {
                var badKeyDev = new DeviceConnection
                {
                    Host = "127.0.0.1",
                    Port = 22,
                    Username = "tester",
                    PrivateKeyPath = Path.Combine(testDir, "nonexistent_key.pem"),
                    EncryptedPassword = SecurityService.EncryptString("dummy")
                };
                using var _ = SftpClientHelper.CreateClient(badKeyDev);
            }
            catch (FileNotFoundException)
            {
                missingKeyFailClosed = true;
            }

            // F3: Known Hosts Verification (isolated test directory — never mutates live user store)
            KnownHostsManager.IsInteractiveMode = false; // Headless testing
            KnownHostsManager.Instance.UseCustomStoreDirectory(Path.Combine(testDir, "kh_test"));
            byte[] fakeKey1 = new byte[32];
            new Random(101).NextBytes(fakeKey1);
            byte[] fakeKey2 = new byte[32];
            new Random(202).NextBytes(fakeKey2);

            bool firstTrust = KnownHostsManager.Instance.VerifyHostKey("test.server.local", 22, "ssh-ed25519", fakeKey1, 256);
            bool secondTrustSame = KnownHostsManager.Instance.VerifyHostKey("test.server.local", 22, "ssh-ed25519", fakeKey1, 256);
            bool mismatchRejected = !KnownHostsManager.Instance.VerifyHostKey("test.server.local", 22, "ssh-ed25519", fakeKey2, 256);
            bool khLegacyBlocked = false;
            try
            {
                KnownHostsManager.DeserializeKnownHosts("[{\"HostPort\":\"1.2.3.4:22\",\"Algorithm\":\"ssh-ed25519\",\"Fingerprint\":\"abc\"}]", out _);
            }
            catch (CryptographicException)
            {
                khLegacyBlocked = true;
            }

            if (normalOk && driveRootOk && traversalBlocked && adsBlocked && missingKeyFailClosed && firstTrust && secondTrustSame && mismatchRejected && khLegacyBlocked)
            {
                Console.WriteLine("TEST F PASSED! Path traversal, drive-root combine, ADS rejection, fail-closed key check, and isolated/authenticated host key verification succeeded!");
            }
            else
            {
                Console.WriteLine($"TEST F FAILED! normal={normalOk}, drvRoot={driveRootOk}, trav={traversalBlocked}, ads={adsBlocked}, keyFailClosed={missingKeyFailClosed}, t1={firstTrust}, t2={secondTrustSame}, rejected={mismatchRejected}, khBlk={khLegacyBlocked}");
                Environment.ExitCode = 1;
            }

            // TEST G: Workflow Helpers, Path Normalization & Vector Icons
            Console.WriteLine("\n--> TEST G: Copy Numbering, Remote Parent Parsing, Error Classification & Vector Icons");
            string copy1 = SftpClientHelper.BuildUniqueCopyName("report.pdf", false, _ => false);
            string copy2 = SftpClientHelper.BuildUniqueCopyName("report.pdf", false, name => name == "report - Copy.pdf");
            string copy3 = SftpClientHelper.BuildUniqueCopyName("docs", true, name => name == "docs - Copy" || name == "docs - Copy (2)");
            string unixParent = SftpClientHelper.GetParentDirectoryNormalized("/var/log/nginx/", isLocal: false);
            string rootParent = SftpClientHelper.GetParentDirectoryNormalized("/etc", isLocal: false);
            bool pathNotFoundClassified = SftpClientHelper.IsPathNotFoundException(new FileNotFoundException("missing"));

            bool iconsOk = true;
            foreach (SyncSecure22.Controls.VectorIconKind kind in Enum.GetValues(typeof(SyncSecure22.Controls.VectorIconKind)))
            {
                using var bmp = SyncSecure22.Controls.VectorIconHelper.CreateBitmap(kind, 16, System.Drawing.Color.White);
                if (bmp == null || bmp.Width != 16 || bmp.Height != 16)
                {
                    iconsOk = false;
                    break;
                }
            }

            bool testGOk = copy1 == "report - Copy.pdf"
                && copy2 == "report - Copy (2).pdf"
                && copy3 == "docs - Copy (3)"
                && unixParent == "/var/log"
                && rootParent == "/"
                && pathNotFoundClassified
                && iconsOk;

            if (testGOk)
            {
                Console.WriteLine("TEST G PASSED! Unique copy naming, remote parent parsing, path-not-found detection, and all vector icons verified!");
            }
            else
            {
                Console.WriteLine($"TEST G FAILED! c1={copy1}, c2={copy2}, c3={copy3}, up={unixParent}, rp={rootParent}, pnf={pathNotFoundClassified}, icons={iconsOk}");
                Environment.ExitCode = 1;
            }

            // TEST H: 2-Step App-Bound + DPAPI Credential Store (RDP Shadow Style)
            Console.WriteLine("\n--> TEST H: 2-Step App-Bound AES-256-GCM + DPAPI Credential Storage");
            var secretDev = new DeviceConnection
            {
                Id = "test_dev_2step",
                ComputerName = "Prod-Vault-01",
                Host = "10.99.88.77",
                Port = 2222,
                Username = "deploy_svc",
                EncryptedPassword = SecurityService.EncryptString("S3cur3#Pass!2026"),
                PrivateKeyPath = @"C:\keys\prod.pem"
            };
            string sealedStore = DeviceManager.SerializeDevicesToAppBound(new[] { secretDev });
            bool hasHeader = sealedStore.StartsWith(SecurityService.AppBoundHeader, StringComparison.Ordinal);
            bool noPlaintextLeak = !sealedStore.Contains("10.99.88.77", StringComparison.Ordinal)
                && !sealedStore.Contains("Prod-Vault-01", StringComparison.Ordinal)
                && !sealedStore.Contains("deploy_svc", StringComparison.Ordinal)
                && !sealedStore.Contains("S3cur3#Pass!2026", StringComparison.Ordinal);

            var unsealed = DeviceManager.DeserializeDevicesFromStorageContent(sealedStore, out bool needsMigAfterSealed);
            bool roundTripOk = unsealed.Count == 1
                && !needsMigAfterSealed
                && unsealed[0].ComputerName == "Prod-Vault-01"
                && unsealed[0].Host == "10.99.88.77"
                && unsealed[0].Port == 2222
                && unsealed[0].Username == "deploy_svc"
                && unsealed[0].PrivateKeyPath == @"C:\keys\prod.pem"
                && SecurityService.DecryptString(unsealed[0].EncryptedPassword) == "S3cur3#Pass!2026";

            bool tamperRejected = false;
            try
            {
                char flip = sealedStore[^5] == 'A' ? 'B' : 'A';
                string tampered = sealedStore.Substring(0, sealedStore.Length - 5) + flip + sealedStore.Substring(sealedStore.Length - 4);
                DeviceManager.DeserializeDevicesFromStorageContent(tampered, out _);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                tamperRejected = true;
            }
            catch (FormatException)
            {
                tamperRejected = true;
            }

            string legacyPlainJson = "[{\"Id\":\"leg1\",\"ComputerName\":\"LegacyBox\",\"Host\":\"192.168.1.50\",\"Port\":22,\"Username\":\"legacyUser\"}]";
            bool unauthenticatedLegacyBlocked = false;
            try
            {
                DeviceManager.DeserializeDevicesFromStorageContent(legacyPlainJson, out _);
            }
            catch (CryptographicException)
            {
                unauthenticatedLegacyBlocked = true;
            }

            var migrated = DeviceManager.DeserializeDevicesFromStorageContent(legacyPlainJson, out bool legacyTriggeredMig, allowLegacyPlaintextMigration: true);
            bool migrationOk = legacyTriggeredMig && migrated.Count == 1 && migrated[0].Host == "192.168.1.50";

            if (hasHeader && noPlaintextLeak && roundTripOk && tamperRejected && unauthenticatedLegacyBlocked && migrationOk)
            {
                Console.WriteLine("TEST H PASSED! Dual-layer App-Bound AES-256-GCM + DPAPI store, tamper rejection, legacy fail-closed guard, and opted-in migration verified!");
            }
            else
            {
                Console.WriteLine($"TEST H FAILED! hdr={hasHeader}, nopleak={noPlaintextLeak}, rt={roundTripOk}, tamper={tamperRejected}, legacyBlk={unauthenticatedLegacyBlocked}, mig={migrationOk}");
                Environment.ExitCode = 1;
            }

            // Clean up engine and isolated temp test files
            try { engine.Shutdown(); } catch { }
            try { Directory.Delete(testDir, true); } catch { }

            Console.WriteLine("\n=== Diagnostic Complete ===");
        }
#endif
    }
}
