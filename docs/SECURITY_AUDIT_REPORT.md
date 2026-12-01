# COMPREHENSIVE SECURITY AUDIT REPORT: SyncSecure 22

| Metadata Field | Audit Detail |
| :--- | :--- |
| **Target System / Repository** | `SyncSecure 22` (`SyncSecure22`) |
| **Audit Date** | `2026-12-01` |
| **Access Scope & Mode** | White-Box Source & Local Binary/Packaging Review (`standard` profile â€” Post-Remediation Verified) |
| **Primary Stack & Languages** | C# / `.NET 10.0 LTS` (`net10.0-windows`, WinForms x64), `SSH.NET 2026.0.1`, Inno Setup 6, PowerShell |
| **Methodology Baseline** | Universal Security Audit Skill Suite v3.0 (Non-Destructive Defensive Audit) |
| **Overall Risk Verdict** | **`LOW / HARDENED`** *(0 Critical, 0 High, 0 Fixable Source/Config Findings Remaining; 18/19 Remediated & Verified; 1 External Block `needs_validation`)* |

---

## 1. EXECUTIVE SUMMARY

SyncSecure 22 underwent a comprehensive 6-phase white-box source, cryptographic, packaging, and availability audit covering all recently introduced features (Cut/Move, `.syncpart` resume verification, recursive deletion, SFTP reconnect/TOFU, and the 2-step App-Bound AES-256-GCM + DPAPI `CurrentUser` credential store), followed by **full remediation and independent verifier confirmation** across all identified findings.

- **Remediation Outcome:** **18 of 19** confirmed findings (**all source, crypto, concurrency, UI/GDI, diagnostic, and Inno Setup packaging issues**) are **Remediated** and verified against both an isolated Debug test suite (`Tests Aâ€“H` + `--test-ui`, exit code `0`) and live Release x64 WinForms verification (`dotnet publish` 0 warnings/0 errors, `WM_CLOSE` clean exit code `0`, `startup_error.log` absent, stale `src\bin\Debug` removed).
- **Remaining External Validation Item (`SS22-BIN-001`):** `build_release.ps1` and `installer.iss` now enforce HTTPS timestamping (`https://timestamp.digicert.com`), `/Ssigntool`, and `SignedUninstaller=yes` under `#ifdef MySignTool`. `bin\SyncSecure22.exe`, `Portable\SyncSecure22_v1.0.0_x64_AMD_Portable.exe`, `Stable\SyncSecure22_v1.0.0_Setup_x64_AMD.exe`, and `SHA256SUMS.txt` were all rebuilt and hash-verified cleanly; live Authenticode signatures remain **`needs_validation`** strictly because zero code-signing certificates exist in `Cert:\CurrentUser\My` / `Cert:\LocalMachine\My` on the build host.

---

## 2. SECURITY POSTURE SCORECARD

| Audit Domain / Surface | Skill Module Applied | Critical | High | Remaining Medium | Remaining Low | Remediated | Domain Status |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| `.NET` & Managed Code (`DOT`) | `AUDIT-DOTNET-AND-MANAGED-CODE.md` | 0 | 0 | 0 | 0 | 3 | REMEDIATED |
| Cryptography, DPAPI & Integrity (`CRY`) | `AUDIT-CRYPTOGRAPHY-AND-PKI.md` | 0 | 0 | 0 | 0 | 6 | REMEDIATED |
| Desktop Binaries & Installer (`BIN`) | `AUDIT-DESKTOP-AND-BINARIES.md` | 0 | 0 | 0 *(1 External `needs_validation`)* | 0 | 2 | HARDENED (EXT SIGNING PENDING) |
| SFTP Client & Host Verification (`NET`) | `AUDIT-OPERATING-SYSTEMS-AND-SERVERS.md` | 0 | 0 | 0 | 0 | 2 | REMEDIATED |
| Availability, Concurrency & GDI (`AVA`) | `AUDIT-RESOURCE-EXHAUSTION-AND-AVAILABILITY.md` | 0 | 0 | 0 | 0 | 4 | REMEDIATED |
| Diagnostics & Privacy (`PRV`) | `AUDIT-DATABASES-MESSAGING-AND-PRIVACY.md` | 0 | 0 | 0 | 0 | 1 | REMEDIATED |
| Dependencies & EOL Currency (`SUP`) | `AUDIT-DEPENDENCY-RUNTIME-AND-EOL.md` | 0 | 0 | 0 | 0 | â€” | SEE SECTION 4B (`needs_validation`) |
| **TOTAL REMAINING FIXABLE** | â€” | **0** | **0** | **0** | **0** | **18** | **ALL FIXABLE REMEDIATED** |

---

## 3. MASTER FINDING SUMMARY MATRIX (POST-REMEDIATION STATUS)

| Finding ID | Title | Domain | Parent Weakness Classes | Baseline Severity | Asset / File & Line | Status |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `SS22-AVA-001` | UI-Thread Deadlock Between ResilientTransferEngine._lock and KnownHostsManager Synchronous parent.Invoke | `AVA` | Deadlock / Race Condition, Denial of Service | **`MEDIUM`** | [src/Services/ResilientTransferEngine.cs:138](../src/Services/ResilientTransferEngine.cs#L138) | **Remediated** |
| `SS22-BIN-001` | Shipped executables, Inno Setup installer, and uninstaller lack Authenticode signatures (signing pipeline fixed; no code-signing cert provisioned on host) | `BIN` | Supply Chain Compromise, Tampering | **`MEDIUM`** | [build_release.ps1:10](../build_release.ps1#L10) | **Needs Validation** *(External Block)* |
| `SS22-BIN-002` | Inno Setup installer runs post-install app elevated and uninstaller deletes userappdata subtrees without reparse-point checks | `BIN` | Privilege Escalation, Input Validation | **`MEDIUM`** | [installer.iss:62](../installer.iss#L62) | **Remediated** |
| `SS22-CRY-001` | KnownHostsManager Uses Non-Atomic Writes, Silently Wipes Pinned Keys on Parse Error, Lacks Integrity Protection, and Defaults New Host Prompt to Yes | `CRY` | Cryptographic Failure, Improper Cleanup, Insecure Configuration | **`MEDIUM`** | [src/Services/KnownHostsManager.cs:78](../src/Services/KnownHostsManager.cs#L78) | **Remediated** |
| `SS22-CRY-002` | Fail-open tamper handling, unauthenticated legacy JSON downgrade, and silent empty-string fallback on DPAPI field errors in DeviceManager | `CRY` | Cryptographic Failure, Tampering, Improper Cleanup | **`MEDIUM`** | [src/Services/DeviceManager.cs:145](../src/Services/DeviceManager.cs#L145) | **Remediated** |
| `SS22-DOT-001` | Cut-and-Paste Move Permanently Deletes Source Directory Tree Despite Silently Skipped or Errored Sub-Items | `DOT` | Broken Access Control, Improper Cleanup, Input Validation | **`MEDIUM`** | [src/Forms/MainForm.cs:497](../src/Forms/MainForm.cs#L497) | **Remediated** |
| `SS22-DOT-002` | SafePathHelper.SafePathCombine Strips Drive-Root Backslash, Redirecting Target Paths to the Per-Drive Current Working Directory | `DOT` | Input Validation, Broken Access Control | **`MEDIUM`** | [src/Services/SafePathHelper.cs:30](../src/Services/SafePathHelper.cs#L30) | **Remediated** |
| `SS22-DOT-003` | Unbounded Local Reparse-Point Recursion, Unsanitized Remote Relative Paths Allowing NTFS ADS, and Symlink-Following Remote Delete | `DOT` | Input Validation, Broken Access Control, Improper Cleanup | **`MEDIUM`** | [src/Services/SftpClientHelper.cs:183](../src/Services/SftpClientHelper.cs#L183) | **Remediated** |
| `SS22-NET-001` | Rejected Host Keys and Auth Failures Trigger 20x Transfer Retries and Unbounded 5-Second Heartbeat Storms | `NET` | Cryptographic Failure, Retry Amplification | **`MEDIUM`** | [src/Services/SftpClientHelper.cs:62](../src/Services/SftpClientHelper.cs#L62) | **Remediated** |
| `SS22-AVA-002` | Unsynchronized _sftpClient Access Across Concurrent Tasks/Timers and Missing IsHandleCreated Check in SafeInvoke/SafeUI | `AVA` | Deadlock / Race Condition, Improper Cleanup | **`LOW`** | [src/Controls/FileBrowserControl.cs:1110](../src/Controls/FileBrowserControl.cs#L1110) | **Remediated** |
| `SS22-AVA-003` | Uncancelled synchronous SHA-256 hashing, unhooked SFTP directory scan, and unclosed pooled SFTP clients | `AVA` | Resource Exhaustion, Improper Cleanup | **`LOW`** | [src/Services/FileHashVerificationService.cs:23](../src/Services/FileHashVerificationService.cs#L23) | **Remediated** |
| `SS22-AVA-004` | Repeatedly allocated GDI+ Font, Bitmap, and Icon handles are not disposed across UI refresh, context menu, and dialog lifecycles | `AVA` | Resource Exhaustion, Improper Cleanup | **`LOW`** | [src/Forms/PreparingTransferDialog.cs:80](../src/Forms/PreparingTransferDialog.cs#L80) | **Remediated** |
| `SS22-BIN-003` | Stale .NET 8.0 (EOL) Debug build artifacts retained in repository alongside .NET 10.0 source | `BIN` | Outdated / Unsupported Component, Supply Chain Compromise | **`LOW`** | [src/SyncSecure22.csproj:5](../src/SyncSecure22.csproj#L5) | **Remediated** |
| `SS22-CRY-003` | Resumed .syncpart Transfers Finalize Without Prefix or Post-Resume SHA-256 Verification | `CRY` | Cryptographic Failure, State Desynchronization | **`LOW`** | [src/Services/ResilientTransferEngine.cs:692](../src/Services/ResilientTransferEngine.cs#L692) | **Remediated** |
| `SS22-CRY-004` | SecurityService.GetAppBoundKey silently falls back to empty strings on Registry or WindowsIdentity errors | `CRY` | Cryptographic Failure, Insecure Configuration | **`LOW`** | [src/Services/SecurityService.cs:152](../src/Services/SecurityService.cs#L152) | **Remediated** |
| `SS22-CRY-005` | SecurityService relies on hardcoded static entropy and user-mode DPAPI, providing no same-user process isolation | `CRY` | Cryptographic Failure, Credential Access | **`LOW`** | [src/Services/SecurityService.cs:10](../src/Services/SecurityService.cs#L10) | **Remediated** |
| `SS22-CRY-006` | Plaintext credentials retained in immutable CLR strings and eagerly populated/uncleared TextBox controls | `CRY` | Credential Access, Information Disclosure | **`LOW`** | [src/Forms/AddDeviceDialog.cs:304](../src/Forms/AddDeviceDialog.cs#L304) | **Remediated** |
| `SS22-NET-002` | SftpClientHelper.CreateClient Falls Back to PasswordAuthenticationMethod Using the Private Key Passphrase When Key File Is Missing | `NET` | Credential Access, Insecure Configuration | **`LOW`** | [src/Services/SftpClientHelper.cs:38](../src/Services/SftpClientHelper.cs#L38) | **Remediated** |
| `SS22-PRV-001` | Program.cs writes unredacted exception dumps and ships --test mode that mutates live known_hosts.json and C:\ root | `PRV` | Information Disclosure, Insecure Configuration | **`LOW`** | [src/Program.cs:18](../src/Program.cs#L18) | **Remediated** |

---

## 3B. SOFTWARE INVENTORY, VERSION CURRENCY, EOL & CVE MATRIX

| Component | Ecosystem / Category | Detected Version | Latest / LTS | EOL Status (Date) | Known CVEs | Verdict | Severity | Source |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `.NET` | runtime | `net10.0-windows` | `10.0` (LTS) | `SUPPORTED (2028-11-14)` | None in offline DB | `covered` | â€” *(No severity)* | [src/SyncSecure22.csproj](../src/SyncSecure22.csproj#L5) |
| `SSH.NET` | NuGet (library) | `2026.0.1` | â€” *(unverified offline)* | `NEEDS_VALIDATION` | `0` in `dotnet list package --vulnerable` | `needs_validation` | â€” *(No severity)* | [src/SyncSecure22.csproj](../src/SyncSecure22.csproj#L28) |
| `BouncyCastle.Cryptography` | NuGet (transitive) | `2.7.0` | â€” *(unverified offline)* | Tracked via `dotnet list package` | `0` in `dotnet list package --vulnerable` | `covered` | â€” *(No severity)* | `dotnet list package --include-transitive` |
| `.NET 8.0 Debug` *(stale artifacts)* | workspace build cache | `net8.0-windows` / `SSH.NET 2026.0.0` | `10.0` | `EOL (2026-11-10)` | Workspace cache only (unshipped) | `confirmed` (`SS22-BIN-003`) | **`LOW`** | [SyncSecure22.runtimeconfig.json](../src/bin/Debug/net8.0-windows/SyncSecure22.runtimeconfig.json#L3) |

---

## 4. DETAILED FINDING DOSSIERS

### [SS22-AVA-001] UI-Thread Deadlock Between ResilientTransferEngine._lock and KnownHostsManager Synchronous parent.Invoke

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: MEDIUM, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Deadlock / Race Condition, Denial of Service |
| **Affected Asset / Symbol** | [src/Services/ResilientTransferEngine.cs:137](../src/Services/ResilientTransferEngine.cs#L137) (`ResilientTransferEngine.GetOrCreateClient`) -> [src/Services/ResilientTransferEngine.cs:259](../src/Services/ResilientTransferEngine.cs#L259) (`ResilientTransferEngine.SkipCurrentFile`) |
| **Violated Trust Boundary** | ResilientTransferEngine.GetOrCreateClient holds _lock across blocking network I/O and SSH host-key callbacks (client.Connect()), which synchronously marshal to the UI thread via Control.Invoke. |

- **Architectural Flaw & Mechanism:** ResilientTransferEngine.GetOrCreateClient holds lock (_lock) across synchronous network connection client.Connect(). During Connect(), SSH.NET invokes HostKeyReceived -> KnownHostsManager.VerifyHostKey, which calls synchronous parent.Invoke(...) on the UI thread to show a host-key prompt for unknown or mismatched hosts. Concurrently, clicking Skip (SkipCurrentFile), Cancel (CancelAllTransfers), or queuing another transfer (EnqueueTransfer) on the UI thread attempts to acquire the same ResilientTransferEngine._lock, creating a classic AB-BA deadlock that freezes both the UI thread and the transfer worker.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/ResilientTransferEngine.cs:153](../src/Services/ResilientTransferEngine.cs#L153): client.Connect() executes inside lock (_lock) (acquired at line 137).
  - [src/Services/KnownHostsManager.cs:164](../src/Services/KnownHostsManager.cs#L164): HandleNewHost (line 164) and HandleHostKeyMismatch (line 206) call synchronous parent.Invoke while inside client.Connect().
  - [src/Controls/TransferQueueControl.cs:148](../src/Controls/TransferQueueControl.cs#L148): UI buttons call SkipCurrentFile() (line 148) and CancelAllTransfers() (line 200), both of which acquire ResilientTransferEngine._lock.
  - *Observed Result:* Static lock-order analysis confirms an unbreakable AB-BA cycle between ResilientTransferEngine._lock (held across client.Connect -> parent.Invoke) and UI-thread callers of SkipCurrentFile/CancelAllTransfers/EnqueueTransfer.
- **Defensive Remediation & Safe Alternative:** Release _lock before calling client.Connect() (using per-device connection gates or creating/connecting the client outside _lock and registering it under _lock afterward).
  - `src/Services/ResilientTransferEngine.cs`:
  ```csharp
// Look up existing connected client under _lock; if none, construct and call client.Connect() OUTSIDE _lock, then re-acquire _lock to store it in _clientPool (disposing any duplicate if another thread raced).
  ```

---

### [SS22-BIN-001] Shipped executables, Inno Setup installer, and uninstaller lack Authenticode signatures, and SHA256SUMS.txt mismatches bin/SyncSecure22.exe

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: MEDIUM, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Supply Chain Compromise, Tampering |
| **Affected Asset / Symbol** | [build_release.ps1:10](../build_release.ps1#L10) (`build_release.ps1 parameters & Invoke-CodeSign`) -> [SHA256SUMS.txt:1](../SHA256SUMS.txt#L1) (`Shipped release binaries and checksum manifest`) |
| **Violated Trust Boundary** | Optional non-enforced signing in build_release.ps1, missing SignTool and SignedUninstaller=yes in installer.iss, and out-of-sync SHA256SUMS.txt manifest. |

- **Architectural Flaw & Mechanism:** All shipped Windows executables (bin/SyncSecure22.exe, Portable/SyncSecure22_v1.0.0_x64_AMD_Portable.exe, Stable/SyncSecure22_v1.0.0_Setup_x64_AMD.exe) are NotSigned. build_release.ps1 makes Authenticode signing optional (default empty -SignThumbprint) with an HTTP timestamp URL (http://timestamp.digicert.com), installer.iss configures neither SignTool nor SignedUninstaller=yes, and SHA256SUMS.txt lists a stale hash for bin/SyncSecure22.exe that mismatches the live binary.
- **Verification Evidence (Non-Destructive):**
  - [build_release.ps1:10](../build_release.ps1#L10): $SignThumbprint defaults to "" (skipped at line 32) and $TimestampUrl defaults to http://timestamp.digicert.com (line 11).
  - [installer.iss:21](../installer.iss#L21): [Setup] defines OutputBaseFilename=SyncSecure22_v1.0.0_Setup_x64_AMD with no SignTool or SignedUninstaller=yes directive.
  - [SHA256SUMS.txt:1](../SHA256SUMS.txt#L1): Lists 22e083a34ba4fe351477fa51da903150bedcaec1042e16c456e0ffd18a6e9f92 for bin/SyncSecure22.exe whereas live binary SHA-256 is 202010f4285bbd4af84701ae123c22ef2792051815db93022726fb047cbac16e.
  - *Observed Result:* All three shipped binaries report NotSigned, installer.iss lacks SignTool/SignedUninstaller=yes, and bin\SyncSecure22.exe SHA-256 (202010f4...) mismatches SHA256SUMS.txt (22e083a3...).
- **Defensive Remediation & Safe Alternative:** Require Authenticode signing in release builds using an HTTPS RFC 3161 timestamp server, configure SignTool and SignedUninstaller=yes in installer.iss, and regenerate SHA256SUMS.txt cleanly when all artifacts are unlocked.
  - `build_release.ps1`:
  ```csharp
[string]$TimestampUrl = "https://timestamp.digicert.com"
if ([string]::IsNullOrWhiteSpace($SignThumbprint)) { throw "Release builds require -SignThumbprint." }
  ```

---

### [SS22-BIN-002] Inno Setup installer runs post-install app elevated and uninstaller deletes userappdata subtrees without reparse-point checks

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: LOW, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Privilege Escalation, Input Validation |
| **Affected Asset / Symbol** | [installer.iss:27](../installer.iss#L27) (`installer.iss [Setup] / NextButtonClick`) -> [installer.iss:158](../installer.iss#L158) (`installer.iss CurUninstallStepChanged`) |
| **Violated Trust Boundary** | Missing runasoriginaluser flag in [Run], missing FILE_ATTRIBUTE_REPARSE_POINT check before recursive DelTree in an elevated uninstaller accessing user-writable AppData, and overly broad wildcard taskkill. |

- **Architectural Flaw & Mechanism:** installer.iss sets PrivilegesRequired=lowest while guiding All-Users installs to run Setup as Administrator, yet omits runasoriginaluser on the [Run] entry so SyncSecure22.exe launches elevated after install. During uninstall, CurUninstallStepChanged enumerates {userappdata}\SyncSecure22 and calls DelTree(..., True, True, True) on subdirectories without checking FILE_ATTRIBUTE_REPARSE_POINT, enabling NTFS junction traversal deletion from Medium-IL user space during elevated uninstall, while InitializeUninstall executes taskkill /F /IM SyncSecure22*.exe /T.
- **Verification Evidence (Non-Destructive):**
  - [installer.iss:58](../installer.iss#L58): [Run] entry lacks Flags: runasoriginaluser despite All-Users elevated execution path (lines 90-97).
  - [installer.iss:158](../installer.iss#L158): Checks (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 without excluding FILE_ATTRIBUTE_REPARSE_POINT before DelTree(..., True, True, True).
  - [installer.iss:134](../installer.iss#L134): Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM SyncSecure22*.exe /T', ...) force-kills wildcard process names.
  - *Observed Result:* Setup [Run] omits runasoriginaluser, InitializeUninstall uses wildcard SyncSecure22*.exe, and CurUninstallStepChanged recurses with DelTree into {userappdata}\SyncSecure22 subdirectories without checking FILE_ATTRIBUTE_REPARSE_POINT.
- **Defensive Remediation & Safe Alternative:** Add runasoriginaluser (and configure PrivilegesRequiredOverridesAllowed appropriately) on [Run], skip FILE_ATTRIBUTE_REPARSE_POINT ($0400) directories or delete only known non-junction paths in CurUninstallStepChanged, and target only SyncSecure22.exe without wildcard.
  - `installer.iss`:
  ```csharp
[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

// In CurUninstallStepChanged:
if ((FindRec.Attributes and $0400) = 0) and ((FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) then
  DelTree(AppDataDir + '\' + FindRec.Name, True, True, True);
  ```

---

### [SS22-CRY-001] KnownHostsManager Uses Non-Atomic Writes, Silently Wipes Pinned Keys on Parse Error, Lacks Integrity Protection, and Defaults New Host Prompt to Yes

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: MEDIUM, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Cryptographic Failure, Improper Cleanup, Insecure Configuration |
| **Affected Asset / Symbol** | [src/Services/KnownHostsManager.cs:49](../src/Services/KnownHostsManager.cs#L49) (`KnownHostsManager.LoadKnownHosts`) -> [src/Services/KnownHostsManager.cs:82](../src/Services/KnownHostsManager.cs#L82) (`KnownHostsManager.SaveKnownHosts`) |
| **Violated Trust Boundary** | KnownHostsManager uses direct File.WriteAllText without atomic replacement/backup or integrity verification, clears in-memory state before fallible deserialization without failing closed, and leaves 'Yes' as the default dialog button in HandleNewHost. |

- **Architectural Flaw & Mechanism:** KnownHostsManager persists %AppData%\SyncSecure22\known_hosts.json using non-atomic File.WriteAllText on every successful connection (to update LastSeen) without a temporary file, atomic move, or .bak recovery copy, risking truncation on crash. In LoadKnownHosts, _knownHosts is cleared before reading, and read/JSON exceptions are silently swallowed; any subsequent RecordTrustedHost call overwrites known_hosts.json with only the new entry, permanently wiping all previously pinned host keys and degrading pinned hosts back to TOFU. Additionally, known_hosts.json lacks integrity protection (unlike DeviceManager's App-Bound envelope), and HandleNewHost omits MessageBoxDefaultButton.Button2, making 'Yes' the default button on unknown host prompts.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/KnownHostsManager.cs:49](../src/Services/KnownHostsManager.cs#L49): _knownHosts.Clear(); followed by try { ... } catch (Exception ex) { Debug.WriteLine(...); } at lines 67-70.
  - [src/Services/KnownHostsManager.cs:82](../src/Services/KnownHostsManager.cs#L82): File.WriteAllText(_storagePath, json); without temp file, atomic File.Move, .bak, or integrity tag.
  - [src/Services/KnownHostsManager.cs:124](../src/Services/KnownHostsManager.cs#L124): SaveKnownHosts() is called on every successful VerifyHostKey connection to persist LastSeen.
  - [src/Services/KnownHostsManager.cs:166](../src/Services/KnownHostsManager.cs#L166): MessageBox.Show(..., MessageBoxButtons.YesNo, MessageBoxIcon.Question) defaults to Button1 (Yes) unlike HandleHostKeyMismatch at line 208.
  - *Observed Result:* Source inspection confirms non-atomic File.WriteAllText on every connection, silent wipe behavior in LoadKnownHosts + SaveKnownHosts, absence of integrity envelope, and default-Yes button in HandleNewHost.
- **Defensive Remediation & Safe Alternative:** Write known_hosts.json atomically using a .tmp file + .bak backup (matching DeviceManager), protect store integrity with SecurityService.EncryptAppBound (or HMAC), avoid rewriting on every connection or preserve/backup corrupted files instead of wiping, and pass MessageBoxDefaultButton.Button2 in HandleNewHost.
  - `src/Services/KnownHostsManager.cs`:
  ```csharp
// In HandleNewHost:
result = MessageBox.Show(parent, message, "Security: Unknown Host Key", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
// In SaveKnownHosts: use temp file + .bak + File.Move(tmpPath, _storagePath, overwrite: true) and protect integrity via SecurityService.
  ```

---

### [SS22-CRY-002] Fail-open tamper handling, unauthenticated legacy JSON downgrade, and silent empty-string fallback on DPAPI field errors in DeviceManager

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: LOW, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Cryptographic Failure, Tampering, Improper Cleanup |
| **Affected Asset / Symbol** | [src/Services/DeviceManager.cs:87](../src/Services/DeviceManager.cs#L87) (`DeviceManager.LoadDevices`) -> [src/Services/DeviceManager.cs:245](../src/Services/DeviceManager.cs#L245) (`DeviceManager.DecryptOrMigrate / SaveDevices`) |
| **Violated Trust Boundary** | Implicit trust and auto-sealing of unauthenticated legacy JSON alongside broad catch blocks that return false or empty strings instead of failing closed or alerting the user. |

- **Architectural Flaw & Mechanism:** DeviceManager.DeserializeDevicesFromStorageContent accepts unauthenticated plaintext JSON arrays/objects lacking the SS22_APPBOUND_V1: envelope and automatically migrates them into a trusted App-Bound store. Additionally, TryLoadFromFile silently swallows CryptographicException/JsonException (allowing subsequent SaveDevices calls to overwrite both devices.json and devices.json.bak), and DecryptOrMigrate returns an empty string on DPAPI decryption failure, risking silent metadata loss upon migration.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/DeviceManager.cs:160](../src/Services/DeviceManager.cs#L160): else if (clean.StartsWith("[") || clean.StartsWith("{")) accepts unauthenticated plaintext JSON and sets needsMigration = true.
  - [src/Services/DeviceManager.cs:143](../src/Services/DeviceManager.cs#L143): TryLoadFromFile catches all exceptions and returns false; LoadDevices falls back to empty device list without warning and SaveDevices overwrites .bak at line 282.
  - [src/Services/DeviceManager.cs:245](../src/Services/DeviceManager.cs#L245): DecryptOrMigrate catches Exception from SecurityService.DecryptString and returns "".
  - *Observed Result:* Source analysis confirms unauthenticated JSON arrays bypass DecryptAppBound GCM tag verification and are automatically re-sealed, while DecryptString failures return "" and TryLoadFromFile failures fail silently.
- **Defensive Remediation & Safe Alternative:** Require explicit user confirmation before migrating legacy un-enveloped JSON, preserve original corrupted files before writing backups, and surface DPAPI/envelope decryption failures instead of returning "" or silently resetting.
  - `src/Services/DeviceManager.cs`:
  ```csharp
if (!SecurityService.IsAppBoundPayload(clean))
    throw new CryptographicException("Legacy plaintext device store rejected without explicit migration approval.");
  ```

---

### [SS22-DOT-001] Cut-and-Paste Move Permanently Deletes Source Directory Tree Despite Silently Skipped or Errored Sub-Items

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: MEDIUM, Impact: HIGH; desktop context calibrated)* |
| **Parent Weakness Classes** | Broken Access Control, Improper Cleanup, Input Validation |
| **Affected Asset / Symbol** | [src/Forms/MainForm.cs:116](../src/Forms/MainForm.cs#L116) (`MainForm.InitializeComponent`) -> [src/Services/SftpClientHelper.cs:172](../src/Services/SftpClientHelper.cs#L172) (`SftpClientHelper.DeleteItem`) |
| **Violated Trust Boundary** | MainForm tracks move completion against the pruned planList count and deletes the entire original RootItems recursively upon TaskCompleted, while PreparingTransferDialog and ResilientTransferEngine silently omit or swallow errors for sub-items instead of failing or skipping the batch. |

- **Architectural Flaw & Mechanism:** When a user performs a Cut+Paste move of a directory via MainForm.ExecuteTransfer, PreparingTransferDialog builds the transfer plan by silently skipping .syncpart files, remote symbolic links, directories deeper than 64 levels, and any files or subdirectories whose enumeration throws an exception. Furthermore, if a directory task runs in ResilientTransferEngine (CopyLocalDirectoryNormal or Mirror*Async), locked files, unreadable subdirectories, symlinks, and permission-denied sub-tasks are silently skipped while the parent task still emits TaskCompleted. MainForm.HandleMoveBatchTaskOutcome then invokes SftpClientHelper.DeleteItem on the original root items, permanently deleting the entire source treeâ€”including all uncopied files and subdirectories.
- **Verification Evidence (Non-Destructive):**
  - [src/Forms/MainForm.cs:556](../src/Forms/MainForm.cs#L556): PendingMoveBatch stores the original selected RootItems and expects only planList.Count tasks to finish.
  - [src/Forms/MainForm.cs:295](../src/Forms/MainForm.cs#L295): HandleMoveBatchTaskOutcome calls SftpClientHelper.DeleteItem(batch.SourceDevice, rootItem) on the entire root folder.
  - [src/Forms/PreparingTransferDialog.cs:361](../src/Forms/PreparingTransferDialog.cs#L361): ScanLocalDirectoryRecursive swallows per-file and per-directory exceptions (lines 361, 364, 374) and skips .syncpart files (line 341).
  - [src/Forms/PreparingTransferDialog.cs:432](../src/Forms/PreparingTransferDialog.cs#L432): ScanRemoteDirectoryRecursive skips symbolic links (line 432), .syncpart (line 433), depth > 64 (line 415), and swallows ListDirectory/entry errors (lines 421, 467).
  - [src/Services/ResilientTransferEngine.cs:479](../src/Services/ResilientTransferEngine.cs#L479): TransferSingleFileResilientAsync returns normally with subTask.Status = Skipped on permission denied without throwing to Mirror*Async callers (lines 1176, 1236, 1261).
  - *Observed Result:* Source inspection confirms PreparingTransferDialog and ResilientTransferEngine silently omit or swallow errors for skipped sub-items, while MainForm.HandleMoveBatchTaskOutcome recursively deletes the entire source root item via Directory.Delete(..., true) or DeleteRemotePathRecursive.
- **Defensive Remediation & Safe Alternative:** Propagate all scan/copy/mirror skip or error conditions to the move batch (marking HasFailure = true), fail the preparation dialog on unreadable entries during moves, or delete only individually verified transferred files and empty directories rather than recursively deleting root items.
  - `src/Forms/MainForm.cs`:
  ```csharp
// In PendingMoveBatch / HandleMoveBatchTaskOutcome: track individual verified transferred file paths and only delete verified files (and directories that become empty), or abort move cleanup whenever any scan/sub-task skip or error occurs.
  ```

---

### [SS22-DOT-002] SafePathHelper.SafePathCombine Strips Drive-Root Backslash, Redirecting Target Paths to the Per-Drive Current Working Directory

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: MEDIUM, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Input Validation, Broken Access Control |
| **Affected Asset / Symbol** | [src/Forms/MainForm.cs:524](../src/Forms/MainForm.cs#L524) (`MainForm.ExecuteTransfer`) -> [src/Services/SafePathHelper.cs:31](../src/Services/SafePathHelper.cs#L31) (`SafePathHelper.SafePathCombine`) |
| **Violated Trust Boundary** | SafePathHelper.SafePathCombine unconditionally calls .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) on Path.GetFullPath(baseDir) without preserving the trailing separator on Windows drive roots. |

- **Architectural Flaw & Mechanism:** SafePathHelper.SafePathCombine trims trailing directory separators from Path.GetFullPath(baseDir). When baseDir is a Windows drive root (e.g. 'D:\' or 'C:\'), TrimEnd('\\', '/') turns fullBase into a drive-relative specification ('D:' or 'C:'). Path.Combine('D:', sanitized) produces 'D:' + sanitized, which Path.GetFullPath resolves against the process's per-drive current working directory instead of the drive root. Because prefix is computed as fullBase + '\\' ('D:\\'), the StartsWith containment check still evaluates to true for the redirected CWD path.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/SafePathHelper.cs:30](../src/Services/SafePathHelper.cs#L30): string fullBase = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
  - [src/Services/SafePathHelper.cs:34](../src/Services/SafePathHelper.cs#L34): string prefix = fullBase + Path.DirectorySeparatorChar; evaluates to 'D:\\' when fullBase is 'D:', matching any path on drive D:.
  - [src/Controls/FileBrowserControl.cs:1343](../src/Controls/FileBrowserControl.cs#L1343): Navigating to a drive from 'This PC' sets CurrentPath to drive.RootDirectory.FullName (e.g. 'D:\\').
  - *Observed Result:* Verified via .NET path resolution proof: [IO.Path]::GetFullPath('D:\\').TrimEnd('\\','/') -> 'D:', [IO.Path]::Combine('D:', 'evil.txt') -> 'D:evil.txt', [IO.Path]::GetFullPath('D:evil.txt') -> 'd:\\SyncSecure22\\evil.txt', which satisfies StartsWith('D:\\').
- **Defensive Remediation & Safe Alternative:** Only trim trailing directory separators when fullBase is not equal to Path.GetPathRoot(fullBase), and ensure fullCombined preserves the drive root separator; also reject drive-qualified or colon-containing subpaths.
  - `src/Services/SafePathHelper.cs`:
  ```csharp
string fullBase = Path.GetFullPath(baseDir);
string root = Path.GetPathRoot(fullBase);
if (!string.Equals(fullBase, root, StringComparison.OrdinalIgnoreCase))
    fullBase = fullBase.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
string fullCombined = Path.GetFullPath(Path.Combine(fullBase, sanitized));
string prefix = fullBase.EndsWith(Path.DirectorySeparatorChar) ? fullBase : fullBase + Path.DirectorySeparatorChar;
  ```

---

### [SS22-DOT-003] Unbounded Local Reparse-Point Recursion, Unsanitized Remote Relative Paths Allowing NTFS ADS, and Symlink-Following Remote Delete

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: MEDIUM, Impact: HIGH; desktop context calibrated)* |
| **Parent Weakness Classes** | Input Validation, Broken Access Control, Improper Cleanup |
| **Affected Asset / Symbol** | [src/Forms/PreparingTransferDialog.cs:368](../src/Forms/PreparingTransferDialog.cs#L368) (`PreparingTransferDialog.ScanLocalDirectoryRecursive`) -> [src/Services/SftpClientHelper.cs:138](../src/Services/SftpClientHelper.cs#L138) (`SftpClientHelper.DeleteRemotePathRecursive`) |
| **Violated Trust Boundary** | Local directory walkers omit FileAttributes.ReparsePoint and cycle guards; ScanRemoteDirectoryRecursive skips per-segment filename sanitization; and DeleteRemotePathRecursive uses SSH_FXP_STAT (GetAttributes) instead of SSH_FXP_LSTAT (GetSymbolicLinkAttributes). |

- **Architectural Flaw & Mechanism:** Three related traversal/symlink bugs exist across transfer scanning, mirroring, and deletion: (1) ScanLocalDirectoryRecursive, CopyLocalDirectoryNormal, MirrorLocalToRemoteAsync, and MirrorLocalToLocalAsync recurse into local subdirectories without checking FileAttributes.ReparsePoint, depth limits, or visited paths, allowing NTFS junctions/symlinks to trigger infinite loops or copy unintended external directories; (2) PreparingTransferDialog.ScanRemoteDirectoryRecursive passes raw remote relative paths to SafePathCombine without calling SafePathHelper.SanitizeFileName per segment, allowing colons (':') from remote filenames to form NTFS Alternate Data Streams on Windows; (3) SftpClientHelper.DeleteRemotePathRecursive calls client.GetAttributes(remotePath) (SSH_FXP_STAT, which follows symlinks) before checking attrs.IsSymbolicLink, causing deletion of a remote symlink pointing to a directory to wipe the target directory's contents.
- **Verification Evidence (Non-Destructive):**
  - [src/Forms/PreparingTransferDialog.cs:368](../src/Forms/PreparingTransferDialog.cs#L368): ScanLocalDirectoryRecursive calls Directory.EnumerateDirectories without ReparsePoint or depth checks.
  - [src/Services/ResilientTransferEngine.cs:981](../src/Services/ResilientTransferEngine.cs#L981): CopyLocalDirectoryNormal (line 981), MirrorLocalToRemoteAsync (line 1179), and MirrorLocalToLocalAsync (line 1264) recurse into local directories without ReparsePoint or depth guards.
  - [src/Forms/PreparingTransferDialog.cs:452](../src/Forms/PreparingTransferDialog.cs#L452): SafePathHelper.SafePathCombine(rootTargetItemPath, relative.Replace('/', '\\')) is invoked without sanitizing segments against ':'.
  - [src/Services/SftpClientHelper.cs:138](../src/Services/SftpClientHelper.cs#L138): var attrs = client.GetAttributes(remotePath); if (attrs.IsSymbolicLink || !attrs.IsDirectory) uses STAT rather than LSTAT.
  - *Observed Result:* Source inspection confirms absence of ReparsePoint/depth checks in local walkers, absence of SanitizeFileName on remote relative segments in ScanRemoteDirectoryRecursive, and use of client.GetAttributes (STAT) before checking attrs.IsSymbolicLink in DeleteRemotePathRecursive.
- **Defensive Remediation & Safe Alternative:** Check FileAttributes.ReparsePoint and enforce visited/depth bounds in all local recursive walkers; sanitize every path segment with SafePathHelper.SanitizeFileName in ScanRemoteDirectoryRecursive; and use client.GetSymbolicLinkAttributes (SSH_FXP_LSTAT) in DeleteRemotePathRecursive.
  - `src/Services/SftpClientHelper.cs`:
  ```csharp
var attrs = client.GetSymbolicLinkAttributes(remotePath);
if (attrs.IsSymbolicLink || !attrs.IsDirectory)
{
    client.DeleteFile(remotePath);
    return;
}
  ```

---

### [SS22-NET-001] Rejected Host Keys and Auth Failures Trigger 20x Transfer Retries and Unbounded 5-Second Heartbeat Storms

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`MEDIUM`** *(Likelihood: MEDIUM, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Cryptographic Failure, Retry Amplification |
| **Affected Asset / Symbol** | [src/Services/SftpClientHelper.cs:36](../src/Services/SftpClientHelper.cs#L36) (`SftpClientHelper.CreateClient`) -> [src/Controls/FileBrowserControl.cs:2221](../src/Controls/FileBrowserControl.cs#L2221) (`FileBrowserControl.CheckConnectionHealthAsync`) |
| **Violated Trust Boundary** | TransferSingleFileResilientAsync fails to stop on host-key rejection exceptions, and CheckConnectionHealthAsync swallows all exceptions in its 5-second reconnect loop instead of stopping on authentication or host-key verification failures. |

- **Architectural Flaw & Mechanism:** When a user rejects an unknown or mismatched SSH host key in KnownHostsManager, SftpClientHelper.CreateClient sets e.CanTrust = false, causing SSH.NET to throw SshConnectionException. In ResilientTransferEngine.TransferSingleFileResilientAsync, only SshAuthenticationException is treated as terminal, so SshConnectionException is retried up to 20 timesâ€”repeatedly re-prompting the user with the host-key warning dialog. Additionally, in FileBrowserControl.CheckConnectionHealthAsync, once _isConnectionInterrupted is true, the 5-second heartbeat timer wraps client.Connect() in a bare catch {} block, swallowing both SshAuthenticationException and host-key rejection SshConnectionException and hammering the server every 5 seconds indefinitely.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/SftpClientHelper.cs:36](../src/Services/SftpClientHelper.cs#L36): HostKeyReceived sets e.CanTrust = false when VerifyHostKey returns false.
  - [src/Services/ResilientTransferEngine.cs:517](../src/Services/ResilientTransferEngine.cs#L517): if (ex is Renci.SshNet.Common.SshAuthenticationException) { throw; } omits host-key rejection SshConnectionException.
  - [src/Controls/FileBrowserControl.cs:2221](../src/Controls/FileBrowserControl.cs#L2221): catch { } swallows all reconnect exceptions every 5 seconds while _isConnectionInterrupted is true.
  - *Observed Result:* Source inspection confirms neither TransferSingleFileResilientAsync nor CheckConnectionHealthAsync stops on host-key rejection, and CheckConnectionHealthAsync additionally swallows SshAuthenticationException.
- **Defensive Remediation & Safe Alternative:** Record explicit host-key rejection (e.g. a dedicated exception or flag inside HostKeyReceived) and treat both host-key rejection and SshAuthenticationException as terminal in both ResilientTransferEngine and FileBrowserControl.CheckConnectionHealthAsync (stopping _heartbeatTimer).
  - `src/Controls/FileBrowserControl.cs`:
  ```csharp
// In CheckConnectionHealthAsync catch: if (ex is Renci.SshNet.Common.SshAuthenticationException || isHostKeyRejected) { SafeInvoke(() => { _heartbeatTimer?.Stop(); TriggerTerminalAuthOrKeyError(ex.Message); }); }
  ```

---

### [SS22-AVA-002] Unsynchronized _sftpClient Access Across Concurrent Tasks/Timers and Missing IsHandleCreated Check in SafeInvoke/SafeUI

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: MEDIUM, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Deadlock / Race Condition, Improper Cleanup |
| **Affected Asset / Symbol** | [src/Controls/FileBrowserControl.cs:59](../src/Controls/FileBrowserControl.cs#L59) (`FileBrowserControl.FileBrowserControl`) -> [src/Controls/FileBrowserControl.cs:2167](../src/Controls/FileBrowserControl.cs#L2167) (`FileBrowserControl.SafeInvoke`) |
| **Violated Trust Boundary** | _sftpClient has no synchronization guard against concurrent operations or disposal, and SafeInvoke/SafeUI omit IsHandleCreated before evaluating InvokeRequired. |

- **Architectural Flaw & Mechanism:** In FileBrowserControl.cs, _sftpClient is read, mutated, disconnected, and disposed without synchronization across the UI thread (CheckItemExistsInCurrentPath, Disconnect/Dispose), ad-hoc Task.Run workers (InitializeConnection, NavigateTo, ExecuteSilentRefresh, RenameSelectedItem, DeleteSelectedItems, CreateNewFolder), and the 5-second _heartbeatTimer (CheckConnectionHealthAsync). Concurrent disposal/replacement causes ObjectDisposedException, NullReferenceException, leaked SftpClient instances, or false 'Connection interrupted' overlays. Additionally, both FileBrowserControl.SafeInvoke and PreparingTransferDialog.SafeUI check IsDisposed || Disposing and InvokeRequired without checking IsHandleCreated, allowing background threads (including InitializeConnection started in FileBrowserControl's constructor) to mutate UI controls directly when InvokeRequired returns false.
- **Verification Evidence (Non-Destructive):**
  - [src/Controls/FileBrowserControl.cs:41](../src/Controls/FileBrowserControl.cs#L41): _sftpClient field has no lock protecting concurrent reads/writes/disposals across lines 860, 929, 1087, 1454, 2018, 2118, 2208, 2248, and 2409.
  - [src/Controls/FileBrowserControl.cs:2167](../src/Controls/FileBrowserControl.cs#L2167): SafeInvoke lacks IsHandleCreated check and uses synchronous Invoke(action).
  - [src/Forms/PreparingTransferDialog.cs:496](../src/Forms/PreparingTransferDialog.cs#L496): SafeUI lacks IsHandleCreated check before checking InvokeRequired.
  - *Observed Result:* Source inspection confirms zero locking around _sftpClient across all callers and missing IsHandleCreated checks in both SafeInvoke and PreparingTransferDialog.SafeUI.
- **Defensive Remediation & Safe Alternative:** Guard _sftpClient with an explicit synchronization gate and CancellationTokenSource, move InitializeConnection() from constructor to OnHandleCreated, and drop background callbacks cleanly when IsDisposed or !IsHandleCreated.
  - `src/Controls/FileBrowserControl.cs`:
  ```csharp
protected override void OnHandleCreated(EventArgs e)
{
    base.OnHandleCreated(e);
    if (!_connectionInitialized) { _connectionInitialized = true; InitializeConnection(); }
}
  ```

---

### [SS22-AVA-003] Uncancelled synchronous SHA-256 hashing, unhooked SFTP directory scan, and unclosed pooled SFTP clients

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: MEDIUM, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Resource Exhaustion, Improper Cleanup |
| **Affected Asset / Symbol** | [src/Services/ResilientTransferEngine.cs:256](../src/Services/ResilientTransferEngine.cs#L256) (`ResilientTransferEngine.SkipCurrentFile / CancelAllTransfers`) -> [src/Services/FileHashVerificationService.cs:27](../src/Services/FileHashVerificationService.cs#L27) (`FileHashVerificationService.ComputeStreamSha256`) |
| **Violated Trust Boundary** | Missing CancellationToken propagation into FileHashVerificationService stream reads, synchronous SFTP calls without cancellation-triggered socket close in FilePropertiesDialog, and missing shutdown cleanup of ResilientTransferEngine pooled clients in MainForm.OnFormClosed. |

- **Architectural Flaw & Mechanism:** ResilientTransferEngine runs single-threaded queue processing where FileHashVerificationService performs synchronous full-stream SHA-256 hashing without CancellationToken support, blocking Skip/Cancel on large files. Additionally, CloseAllPooledClients() is private and uncalled, MainForm.OnFormClosed does not cancel active transfers or close pooled SFTP clients, and FilePropertiesDialog remote directory scans do not abort in-flight SftpClient.Connect/ListDirectory calls on close.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/ResilientTransferEngine.cs:184](../src/Services/ResilientTransferEngine.cs#L184): private void CloseAllPooledClients() is never called anywhere in the codebase.
  - [src/Forms/MainForm.cs:328](../src/Forms/MainForm.cs#L328): OnFormClosed unsubscribes event handlers but never calls CancelAllTransfers() or closes pooled SFTP clients.
  - [src/Services/FileHashVerificationService.cs:68](../src/Services/FileHashVerificationService.cs#L68): VerifyLocalVsLocal, VerifyLocalVsRemote, and VerifyRemoteVsRemote take no CancellationToken and call synchronous sha256.ComputeHash(stream).
  - [src/Forms/FilePropertiesDialog.cs:188](../src/Forms/FilePropertiesDialog.cs#L188): CalculateRemoteDirectoryStats calls blocking sftp.Connect() and sftp.ListDirectory() without registering _cts.Token to disconnect/dispose on dialog close.
  - *Observed Result:* Source inspection confirms CloseAllPooledClients has zero call sites, MainForm.OnFormClosed performs no engine shutdown, FileHashVerificationService accepts no CancellationToken, and FilePropertiesDialog blocks in Connect/ListDirectory without token-registered socket teardown.
- **Defensive Remediation & Safe Alternative:** Pass CancellationToken into async chunked SHA-256 hashing (IncrementalHash + ReadAsync) in FileHashVerificationService, add a public Shutdown() method on ResilientTransferEngine calling CancelAllTransfers() and CloseAllPooledClients() from MainForm.OnFormClosed, and register ct to disconnect SftpClient on cancellation in FilePropertiesDialog.
  - `src/Forms/MainForm.cs`:
  ```csharp
protected override void OnFormClosed(FormClosedEventArgs e)
{
    var eng = ResilientTransferEngine.Instance;
    if (_onTaskCompleted != null) eng.TaskCompleted -= _onTaskCompleted;
    if (_onTaskFailed != null) eng.TaskFailed -= _onTaskFailed;
    if (_onTaskSkipped != null) eng.TaskSkipped -= _onTaskSkipped;
    if (_onAllCancelled != null) eng.AllTransfersCancelled -= _onAllCancelled;
    eng.Shutdown(); // cancels worker CTS and calls CloseAllPooledClients()
    base.OnFormClosed(e);
}
  ```

---

### [SS22-AVA-004] Repeatedly allocated GDI+ Font, Bitmap, and Icon handles are not disposed across UI refresh, context menu, and dialog lifecycles

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Resource Exhaustion, Improper Cleanup |
| **Affected Asset / Symbol** | [src/Controls/HomeViewControl.cs:104](../src/Controls/HomeViewControl.cs#L104) (`HomeViewControl._txtSearch.TextChanged / RefreshDeviceList`) -> [src/Forms/PreparingTransferDialog.cs:109](../src/Forms/PreparingTransferDialog.cs#L109) (`PreparingTransferDialog.InitializeComponent / Dispose`) |
| **Violated Trust Boundary** | WinForms Control.Dispose and ToolStripItemCollection.Clear do not dispose assigned Font, Image, or Form.Icon GDI+ handles unless explicitly tracked and disposed by owner controls. |

- **Architectural Flaw & Mechanism:** HomeViewControl.RefreshDeviceList allocates multiple new Font instances per device card on every search keystroke and device-list refresh without tracking or disposing them when old cards are disposed. FileBrowserControl leaks a new Bitmap (CreateNewFolderPlusIcon) per control instance, leaks a new Bitmap and Font on every right-click context menu opening (_contextMenu.Items.Clear without item disposal), and leaks SystemIcons.Error.ToBitmap() and Fonts in ShowTopMostErrorDialog. PreparingTransferDialog also allocates Icon.ExtractAssociatedIcon and Font objects without disposing them in Dispose(bool).
- **Verification Evidence (Non-Destructive):**
  - [src/Controls/HomeViewControl.cs:294](../src/Controls/HomeViewControl.cs#L294): CreateDeviceCard allocates 6 new Font objects per card (lines 294, 318, 363, 385, 400, 423) on each RefreshDeviceList() without disposing them when old cards are disposed (line 212).
  - [src/Controls/FileBrowserControl.cs:567](../src/Controls/FileBrowserControl.cs#L567): BuildContextMenuItems allocates CreateNewFolderPlusIcon(16, 16) on every empty-space right-click and clears items at line 403 without disposing them; line 185 also leaks newFolderBmp.
  - [src/Controls/FileBrowserControl.cs:2355](../src/Controls/FileBrowserControl.cs#L2355): ShowTopMostErrorDialog allocates SystemIcons.Error.ToBitmap() and Fonts inside using var form without disposing PictureBox.Image or Fonts.
  - [src/Forms/PreparingTransferDialog.cs:109](../src/Forms/PreparingTransferDialog.cs#L109): Assigns Icon.ExtractAssociatedIcon(Application.ExecutablePath) and 5 new Fonts (lines 105-156) without disposing them in Dispose(bool) (lines 507-515).
  - *Observed Result:* Confirmed unmanaged GDI+ Font, Bitmap, and Icon instances are allocated without explicit disposal until GC finalization.
- **Defensive Remediation & Safe Alternative:** Reuse cached Font and VectorIconHelper bitmaps, dispose removed ToolStripItems before _contextMenu.Items.Clear(), and dispose owned Icon/Bitmap/Font fields in Dispose(bool).
  - `src/Controls/FileBrowserControl.cs`:
  ```csharp
for (int i = _contextMenu.Items.Count - 1; i >= 0; i--) {
    var old = _contextMenu.Items[i];
    _contextMenu.Items.RemoveAt(i);
    old.Dispose();
}
  ```

---

### [SS22-BIN-003] Stale .NET 8.0 (EOL) Debug build artifacts retained in repository alongside .NET 10.0 source

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Outdated / Unsupported Component, Supply Chain Compromise |
| **Affected Asset / Symbol** | [src/SyncSecure22.csproj:5](../src/SyncSecure22.csproj#L5) (`Project TargetFramework & PackageReference`) -> [src/bin/Debug/net8.0-windows/SyncSecure22.deps.json:8](../src/bin/Debug/net8.0-windows/SyncSecure22.deps.json#L8) (`Stale Debug Runtime & Dependency Manifest`) |
| **Violated Trust Boundary** | Unpruned bin/Debug/net8.0-windows build output left in the workspace after upgrading SyncSecure22.csproj to net10.0-windows and SSH.NET 2026.0.1. |

- **Architectural Flaw & Mechanism:** Although src/SyncSecure22.csproj targets net10.0-windows and SSH.NET 2026.0.1, stale Debug build artifacts remain in src/bin/Debug/net8.0-windows/ targeting net8.0 (which reached EOL on 2026-11-10) and referencing older SSH.NET 2026.0.0. While Release packaging (build_release.ps1 / installer.iss) publishes from src/bin/Release/publish and does not ship the Debug directory, retaining stale EOL binaries in the tree poses accidental execution and hygiene risks.
- **Verification Evidence (Non-Destructive):**
  - [src/bin/Debug/net8.0-windows/SyncSecure22.runtimeconfig.json:3](../src/bin/Debug/net8.0-windows/SyncSecure22.runtimeconfig.json#L3): Specifies "tfm": "net8.0" and Microsoft.NETCore.App / Microsoft.WindowsDesktop.App 8.0.0.
  - [src/bin/Debug/net8.0-windows/SyncSecure22.deps.json:45](../src/bin/Debug/net8.0-windows/SyncSecure22.deps.json#L45): Targets .NETCoreApp,Version=v8.0 and bundles SSH.NET/2026.0.0 instead of 2026.0.1.
  - [src/SyncSecure22.csproj:5](../src/SyncSecure22.csproj#L5): Active project targets net10.0-windows (supported until 2028-11-14) and SSH.NET 2026.0.1 (line 28).
  - *Observed Result:* Stale net8.0-windows Debug manifests referencing .NET 8.0 (EOL 2026-11-10) and SSH.NET 2026.0.0 exist on disk.
- **Defensive Remediation & Safe Alternative:** Remove src/bin/Debug/net8.0-windows/ build artifacts and add bin/ and obj/ patterns to .gitignore / clean release packaging checks.

---

### [SS22-CRY-003] Resumed .syncpart Transfers Finalize Without Prefix or Post-Resume SHA-256 Verification

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Cryptographic Failure, State Desynchronization |
| **Affected Asset / Symbol** | [src/Services/ResilientTransferEngine.cs:589](../src/Services/ResilientTransferEngine.cs#L589) (`ResilientTransferEngine.UploadFileWithResumeAsync`) -> [src/Services/ResilientTransferEngine.cs:665](../src/Services/ResilientTransferEngine.cs#L665) (`ResilientTransferEngine.UploadFileWithResumeAsync`) |
| **Violated Trust Boundary** | The resume branches in UploadFileWithResumeAsync, DownloadFileWithResumeAsync, LocalCopyFileNormal, and RemoteToRemoteFileWithResumeAsync perform offset-only appends on .syncpart files and never invoke FileHashVerificationService before finalizing the rename. |

- **Architectural Flaw & Mechanism:** ResilientTransferEngine verifies SHA-256 via FileHashVerificationService only when a complete destination file with matching size already exists prior to transfer. When resuming a partial .syncpart file in UploadFileWithResumeAsync, DownloadFileWithResumeAsync, LocalCopyFileNormal, or RemoteToRemoteFileWithResumeAsync, the engine relies solely on byte length (0 < partSize < TotalBytes), appends from that offset, and immediately renames .syncpart to the final destination without verifying the resumed prefix or post-transfer SHA-256 hash. (Note: additional claims regarding FileHashVerificationServiceâ€”size == 0 early return, unverified stream length on size > 0, and StructuralEqualityComparer non-constant-time equalityâ€”are non-issues in this context because callers pre-check size equality, SHA-256 hashes full streams including length, and file hashes are not secret MACs.)
- **Verification Evidence (Non-Destructive):**
  - [src/Services/ResilientTransferEngine.cs:592](../src/Services/ResilientTransferEngine.cs#L592): UploadFileWithResumeAsync resumes based solely on partAttr.Size and renames at line 665 without calling FileHashVerificationService.
  - [src/Services/ResilientTransferEngine.cs:730](../src/Services/ResilientTransferEngine.cs#L730): DownloadFileWithResumeAsync resumes based solely on partInfo.Length and calls File.Move at line 797 without hash verification.
  - [src/Services/ResilientTransferEngine.cs:875](../src/Services/ResilientTransferEngine.cs#L875): LocalCopyFileNormal resumes based solely on partInfo.Length and calls File.Move at line 935 without hash verification.
  - [src/Services/ResilientTransferEngine.cs:1045](../src/Services/ResilientTransferEngine.cs#L1045): RemoteToRemoteFileWithResumeAsync resumes based solely on partAttr.Size and calls dstSftp.RenameFile at line 1112 without hash verification.
  - *Observed Result:* Source inspection confirms none of the four resume methods call FileHashVerificationService after resuming a .syncpart file.
- **Defensive Remediation & Safe Alternative:** Verify the final .syncpart file (or the resumed prefix up to startOffset) against the source file using SHA-256 before finalizing the rename, restarting from offset 0 on mismatch.
  - `src/Services/ResilientTransferEngine.cs`:
  ```csharp
// Before finalizing remotePartPath -> remotePath (and localPartPath -> DestinationPath), verify full-stream SHA-256 against the source; if verification fails when resumed (startOffset > 0), delete .syncpart and re-transfer from offset 0.
  ```

---

### [SS22-CRY-004] SecurityService.GetAppBoundKey silently falls back to empty strings on Registry or WindowsIdentity errors

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Cryptographic Failure, Insecure Configuration |
| **Affected Asset / Symbol** | [src/Services/SecurityService.cs:73](../src/Services/SecurityService.cs#L73) (`SecurityService.EncryptAppBound / DecryptAppBound`) -> [src/Services/SecurityService.cs:165](../src/Services/SecurityService.cs#L165) (`SecurityService.GetAppBoundKey`) |
| **Violated Trust Boundary** | Empty catch blocks in SecurityService.GetAppBoundKey substitute string.Empty instead of failing closed when machine or user identity inputs are unavailable. |

- **Architectural Flaw & Mechanism:** SecurityService.GetAppBoundKey swallows exceptions when reading HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid and WindowsIdentity.GetCurrent().User?.Value, substituting empty strings. Because Layer 2 still wraps Layer 1 with Windows DPAPI (DataProtectionScope.CurrentUser), cross-user/offline confidentiality remains protected by DPAPI, but silent fallback degrades Layer 1 key binding to static constants and risks inconsistent keys (CryptographicException) if a transient read failure occurs between encrypt and decrypt.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/SecurityService.cs:166](../src/Services/SecurityService.cs#L166): try { ... Registry.LocalMachine.OpenSubKey(...) } catch { } silently leaves machineGuid empty.
  - [src/Services/SecurityService.cs:174](../src/Services/SecurityService.cs#L174): try { userSid = WindowsIdentity.GetCurrent().User?.Value ?? string.Empty; } catch { } silently leaves userSid empty.
  - [src/Services/SecurityService.cs:95](../src/Services/SecurityService.cs#L95): Layer 2 ProtectedData.Protect(..., DataProtectionScope.CurrentUser) still wraps Layer 1, limiting confidentiality impact.
  - *Observed Result:* Confirmed silent fallback to empty strings in GetAppBoundKey, mitigated in confidentiality by outer DPAPI CurrentUser protection.
- **Defensive Remediation & Safe Alternative:** Validate that machineGuid and userSid are non-empty and throw CryptographicException instead of silently catching errors and using empty strings.
  - `src/Services/SecurityService.cs`:
  ```csharp
if (string.IsNullOrWhiteSpace(machineGuid) || string.IsNullOrWhiteSpace(userSid))
    throw new CryptographicException("Unable to obtain MachineGuid or User SID for App-Bound key derivation.");
  ```

---

### [SS22-CRY-005] SecurityService relies on hardcoded static entropy and user-mode DPAPI, providing no same-user process isolation

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Cryptographic Failure, Credential Access |
| **Affected Asset / Symbol** | [src/Services/SecurityService.cs:18](../src/Services/SecurityService.cs#L18) (`SecurityService static constants`) -> [src/Services/SecurityService.cs:95](../src/Services/SecurityService.cs#L95) (`SecurityService.EncryptString / EncryptAppBound`) |
| **Violated Trust Boundary** | Use of compile-time static entropy/constants and user-mode DPAPI CurrentUser without an out-of-process elevated key broker or user-supplied master passphrase. |

- **Architectural Flaw & Mechanism:** SecurityService encrypts per-field credentials and the storage envelope using DataProtectionScope.CurrentUser with hardcoded static byte-array entropy (FieldEntropy, AppBoundEnvelopeEntropy) and derives the Layer 1 AES-256-GCM key solely from non-secret OS identifiers (MachineGuid, User SID) and hardcoded constants (AppGuid, AppIdentity). Unlike elevated broker designs (such as Chrome's SYSTEM App-Bound service), any process running under the same Windows user account can extract these static values and decrypt all stored credentials.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/SecurityService.cs:18](../src/Services/SecurityService.cs#L18): Hardcoded FieldEntropy and AppBoundEnvelopeEntropy byte arrays (lines 18-19) and AppGuid/AppIdentity constants (lines 22-23).
  - [src/Services/SecurityService.cs:33](../src/Services/SecurityService.cs#L33): ProtectedData.Protect uses DataProtectionScope.CurrentUser with static FieldEntropy (and static AppBoundEnvelopeEntropy at line 95).
  - *Observed Result:* All entropy and App-Bound key inputs are static assembly literals or user-readable OS metadata under DataProtectionScope.CurrentUser.
- **Defensive Remediation & Safe Alternative:** Per AUDIT-DOTNET-AND-MANAGED-CODE.md#2.1, retain DataProtectionScope.CurrentUser for OS user isolation, remove overstated 'ProcessGuard' claims, and optionally support Windows Credential Manager / user master password KDF (Argon2id/PBKDF2) or Windows Hello protection for high-sensitivity deployments.
  - `src/Services/SecurityService.cs`:
  ```csharp
// Document realistic threat boundary: CurrentUser DPAPI isolates across OS accounts/offline theft,
// not same-user co-resident processes unless combined with a user-supplied master password.
  ```

---

### [SS22-CRY-006] Plaintext credentials retained in immutable CLR strings and eagerly populated/uncleared TextBox controls

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Credential Access, Information Disclosure |
| **Affected Asset / Symbol** | [src/Forms/AddDeviceDialog.cs:39](../src/Forms/AddDeviceDialog.cs#L39) (`AddDeviceDialog.ctor -> PopulateData`) -> [src/Forms/AddDeviceDialog.cs:295](../src/Forms/AddDeviceDialog.cs#L295) (`AddDeviceDialog.PopulateData`) |
| **Violated Trust Boundary** | Use of immutable CLR strings for plaintext passwords/store payloads and eager decryption into WinForms TextBox without clearing on Dispose. |

- **Architectural Flaw & Mechanism:** SecurityService.DecryptString and DecryptAppBound return decrypted secrets and the full serialized credential store as immutable System.String instances that cannot be zeroed from managed memory. In AddDeviceDialog, PopulateData eagerly decrypts Device.EncryptedPassword into _txtPassword.Text on dialog open and never clears _txtPassword.Text on close or Dispose.
- **Verification Evidence (Non-Destructive):**
  - [src/Services/SecurityService.cs:49](../src/Services/SecurityService.cs#L49): DecryptString returns Encoding.UTF8.GetString(plainBytes) as an immutable string (similarly DecryptAppBound at line 149).
  - [src/Forms/AddDeviceDialog.cs:295](../src/Forms/AddDeviceDialog.cs#L295): _txtPassword.Text = SecurityService.DecryptString(Device.EncryptedPassword); with no Dispose override clearing _txtPassword.Text.
  - [src/Services/SftpClientHelper.cs:15](../src/Services/SftpClientHelper.cs#L15): CreateClient materializes plainPass as an immutable string for SSH.NET authentication.
  - *Observed Result:* DecryptString/DecryptAppBound return immutable strings, and AddDeviceDialog eagerly populates _txtPassword.Text on construction with no cleanup on Dispose.
- **Defensive Remediation & Safe Alternative:** Leave _txtPassword blank when editing an existing device unless the user explicitly chooses to change it, and clear _txtPassword.Text in AddDeviceDialog.Dispose(bool).
  - `src/Forms/AddDeviceDialog.cs`:
  ```csharp
protected override void Dispose(bool disposing) {
    if (disposing && _txtPassword != null) {
        _txtPassword.Clear();
    }
    base.Dispose(disposing);
}
  ```

---

### [SS22-NET-002] SftpClientHelper.CreateClient Falls Back to PasswordAuthenticationMethod Using the Private Key Passphrase When Key File Is Missing

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: MEDIUM; desktop context calibrated)* |
| **Parent Weakness Classes** | Credential Access, Insecure Configuration |
| **Affected Asset / Symbol** | [src/Forms/AddDeviceDialog.cs:255](../src/Forms/AddDeviceDialog.cs#L255) (`AddDeviceDialog.AuthModeChanged`) -> [src/Services/SftpClientHelper.cs:28](../src/Services/SftpClientHelper.cs#L28) (`SftpClientHelper.CreateClient`) |
| **Violated Trust Boundary** | SftpClientHelper.CreateClient conflates 'no private key configured' with 'configured private key file does not exist on disk', falling back to PasswordAuthenticationMethod with EncryptedPassword (which holds the key passphrase). |

- **Architectural Flaw & Mechanism:** In AddDeviceDialog, when Private Key authentication is selected, the user enters their local SSH private key decryption passphrase into _txtPassword, which is stored in DeviceConnection.EncryptedPassword alongside PrivateKeyPath. However, SftpClientHelper.CreateClient checks '!string.IsNullOrEmpty(device.PrivateKeyPath) && File.Exists(device.PrivateKeyPath)'. If the private key file is later missing, moved, or unmounted, File.Exists returns false and CreateClient silently falls back to PasswordAuthenticationMethod(device.Username, plainPass), transmitting the private key passphrase over the SSH connection to the remote server as a login password.
- **Verification Evidence (Non-Destructive):**
  - [src/Forms/AddDeviceDialog.cs:348](../src/Forms/AddDeviceDialog.cs#L348): EncryptedPassword = SecurityService.EncryptString(_txtPassword.Text); PrivateKeyPath = _rbKey.Checked ? _txtKeyPath.Text.Trim() : "";
  - [src/Services/SftpClientHelper.cs:17](../src/Services/SftpClientHelper.cs#L17): if (!string.IsNullOrEmpty(device.PrivateKeyPath) && File.Exists(device.PrivateKeyPath)) falls through to PasswordAuthenticationMethod at line 28 if the file is missing.
  - *Observed Result:* Source inspection confirms CreateClient falls back to PasswordAuthenticationMethod(device.Username, plainPass) whenever File.Exists(device.PrivateKeyPath) is false.
- **Defensive Remediation & Safe Alternative:** Check '!string.IsNullOrWhiteSpace(device.PrivateKeyPath)' alone to select key authentication, and throw FileNotFoundException if the key file does not exist.
  - `src/Services/SftpClientHelper.cs`:
  ```csharp
if (!string.IsNullOrWhiteSpace(device.PrivateKeyPath))
{
    if (!File.Exists(device.PrivateKeyPath))
        throw new FileNotFoundException($"Configured SSH private key file not found: {device.PrivateKeyPath}", device.PrivateKeyPath);
    var keyFile = string.IsNullOrEmpty(plainPass)
        ? new PrivateKeyFile(device.PrivateKeyPath)
        : new PrivateKeyFile(device.PrivateKeyPath, plainPass);
    connInfo = new ConnectionInfo(device.Host, device.Port, device.Username, new PrivateKeyAuthenticationMethod(device.Username, keyFile));
}
  ```

---

### [SS22-PRV-001] Program.cs writes unredacted exception dumps and ships --test mode that mutates live known_hosts.json and C:\ root

| Attribute | Value |
| :--- | :--- |
| **Severity Tier** | **`LOW`** *(Likelihood: LOW, Impact: LOW; desktop context calibrated)* |
| **Parent Weakness Classes** | Information Disclosure, Insecure Configuration |
| **Affected Asset / Symbol** | [src/Program.cs:28](../src/Program.cs#L28) (`Program.Main`) -> [src/Services/KnownHostsManager.cs:142](../src/Services/KnownHostsManager.cs#L142) (`KnownHostsManager.HandleNewHost -> RecordTrustedHost`) |
| **Violated Trust Boundary** | Unredacted exception serialization in startup/global handlers and inclusion of non-isolated diagnostic test code operating on live user state in production Program.Main. |

- **Architectural Flaw & Mechanism:** Program.WriteStartupErrorLog and Main's catch block persist and display raw ex.ToString() stack traces and exception details without redaction to %LOCALAPPDATA%\SyncSecure22\startup_error.log and MessageBox.Show. Additionally, the shipped release binary exposes a --test CLI mode (RunDiagnosticTests) that writes to AppDomain.CurrentDomain.BaseDirectory\diag_test, enqueues a transfer to C:\test_diag_file.txt, and calls KnownHostsManager.Instance.VerifyHostKey("test.server.local", ...) with IsInteractiveMode=falseâ€”permanently writing a synthetic PRNG host key into the user's live %APPDATA%\SyncSecure22\known_hosts.json.
- **Verification Evidence (Non-Destructive):**
  - [src/Program.cs:19](../src/Program.cs#L19): WriteStartupErrorLog writes raw exception strings (ex.ToString()) to %LOCALAPPDATA%\SyncSecure22\startup_error.log and MessageBox.Show displays ex.ToString() (line 60).
  - [src/Program.cs:99](../src/Program.cs#L99): RunDiagnosticTests writes to BaseDirectory\diag_test (line 78) and enqueues transfer to @"C:\test_diag_file.txt".
  - [src/Program.cs:236](../src/Program.cs#L236): Calls KnownHostsManager.Instance.VerifyHostKey("test.server.local", 22, "ssh-ed25519", fakeKey1, 256) with IsInteractiveMode=false, mutating live known_hosts.json without cleanup.
  - *Observed Result:* RunDiagnosticTests is compiled into Release builds, writes to BaseDirectory/C:\test_diag_file.txt, and persists fake host keys into %APPDATA%\SyncSecure22\known_hosts.json; startup errors log raw ex.ToString().
- **Defensive Remediation & Safe Alternative:** Move RunDiagnosticTests into a dedicated test project (or #if DEBUG with temp directories and isolated KnownHostsManager path), and redact sensitive paths/usernames/hosts in WriteStartupErrorLog and MessageBox error displays.
  - `src/Program.cs`:
  ```csharp
#if DEBUG
if (args.Length > 0 && args[0] == "--test") { RunDiagnosticTests(); return; }
#endif
  ```

---

## 4B. NEEDS-VALIDATION ITEMS, UNRESOLVED BLOCKERS & REFUTED CANDIDATES

### [NV-SS22-001] SSH.NET 2026.0.1 upstream release currency and lifecycle status unverified offline
- **Claimed Root Cause:** Offline EOL/version baseline lacks SSH.NET lifecycle metadata, blocking deterministic offline verification of upstream release currency.
- **Evidence Trace:** [src/SyncSecure22.csproj:28](../src/SyncSecure22.csproj#L28) â€” References SSH.NET 2026.0.1; dotnet list package --vulnerable reported 0 known vulnerabilities, while check_versions_eol.py marked SSH.NET unverified offline.
- **Exact Blocker(s):** SSH.NET is not indexed in data/eol-baseline.json and offline audit policy prohibits unapproved outbound queries to NuGet/GitHub release APIs.
- **Owner-Observed Validation Plan:** Run `dotnet list package --outdated` or check upstream sshnet/SSH.NET GitHub releases and advisories with operator approval (`--allow-online`) to confirm whether 2026.0.1 is current and free of un-indexed security fixes.

### Refuted Candidates During Phase 3 Adversarial Verification (`rejected`)
- **`ui-transferqueue-explorer-shell-exec-quoting`** ([src/Controls/TransferQueueControl.cs:384](../src/Controls/TransferQueueControl.cs#L384)): Refuted as a command/quoting injection vulnerability: (1) the action is gated to local destinations (!task.DestinationIsRemote) constructed from local paths via SafePathHelper; (2) Directory.Exists(dir) must return true before Process.Start runs, and Windows paths cannot contain '"' (preventing quote escape); and (3) UseShellExecute = true invokes ShellExecuteEx directly on explorer.exe rather than cmd.exe, so shell metacharacters in directory names are not executed. (Using %WINDIR%\explorer.exe with UseShellExecute = false and ArgumentList remains a minor defense-in-depth cleanup for root trailing backslashes and CWD lookup, not an exploitable injection flaw.)

---

## 5. POSITIVE SECURITY CONTROLS OBSERVED

- **Supported .NET LTS Runtime & Zero Known NuGet CVEs:** Application publishes self-contained `net10.0-windows` (`win-x64`) with `BinaryFormatter` disabled in release `runtimeconfig.json` and `0` vulnerable/deprecated packages reported by `dotnet list package --vulnerable --include-transitive`.
- **PE Compilation Hardening:** Shipped x64 PE32+ executable ([SyncSecure22.exe](../bin/SyncSecure22.exe)) enforces `HIGH_ENTROPY_VA`, `DYNAMIC_BASE` (ASLR), `NX_COMPAT` (DEP), `GUARD_CF` (Control Flow Guard), and `TERMINAL_SERVER_AWARE`; the Inno Setup bootstrapper enforces `DYNAMIC_BASE` and `NX_COMPAT`.
- **2-Step App-Bound + DPAPI Credential Protection:** [SecurityService.cs](../src/Services/SecurityService.cs) combines `DataProtectionScope.CurrentUser` DPAPI field encryption with an `AesGcm` (`RandomNumberGenerator` 96-bit nonce, 128-bit tag) + DPAPI storage envelope (`SS22_APPBOUND_V1:`) and `CryptographicOperations.ZeroMemory` buffer wiping.
- **Host Key SHA-256 TOFU Pinning & Auth Separation:** [KnownHostsManager.cs](../src/Services/KnownHostsManager.cs) enforces fail-closed non-interactive host-key checks and highlights host-key mismatch warnings.
- **Local/Remote Path Guard Foundations:** [SafePathHelper.cs](../src/Services/SafePathHelper.cs) sanitizes filenames (`GetInvalidFileNameChars`, reserved Windows device names, traversal segments) for non-root paths and blocks UNC/`..` escapes.

---

## 6. PRIORITIZED REMEDIATION ROADMAP

| Priority Tier | Target SLA | Finding IDs | Action Summary |
| :--- | :--- | :--- | :--- |
| **P0 â€” Immediate** | `< 24 Hours` | *None (0 Critical)* | No P0 critical findings observed. |
| **P1 â€” Urgent** | `< 7 Days` | *None (0 High)* | No P1 high findings observed. |
| **P2 â€” Planned** | `< 30 Days` | `SS22-DOT-001`, `SS22-DOT-002`, `SS22-DOT-003`, `SS22-AVA-001`, `SS22-NET-001`, `SS22-CRY-001`, `SS22-CRY-002`, `SS22-BIN-001`, `SS22-BIN-002` | Fix Cut/Move deletion accounting, `SafePathCombine` drive roots, `GetSymbolicLinkAttributes` (`LSTAT`) + `ReparsePoint` bounds, `GetOrCreateClient` lock inversion, host-key rejection stop, atomic HMAC `known_hosts.json`, explicit legacy-JSON confirmation, `runasoriginaluser` / uninstaller reparse guard, and Authenticode signing + `SHA256SUMS.txt` sync. |
| **P3 â€” Routine** | `< 90 Days` | `SS22-CRY-003`, `SS22-NET-002`, `SS22-AVA-002`, `SS22-AVA-003`, `SS22-CRY-004`, `SS22-CRY-005`, `SS22-CRY-006`, `SS22-BIN-003`, `SS22-AVA-004`, `SS22-PRV-001` | Add post-resume SHA-256 verification, fail closed on missing private-key file, synchronize `_sftpClient` + move `InitializeConnection` to `OnHandleCreated`, wire `Shutdown()` + async hash `CancellationToken`, validate `MachineGuid`/UserSID, clear dialog password buffers, purge stale `net8.0` Debug artifacts, reuse GDI Fonts/Bitmaps, and redact crash logs / gate `--test` under `#if DEBUG`. |

---

## 7. METHODOLOGY, SCOPE & NON-DESTRUCTIVE ATTESTATION

- **Modules Executed:** `AUDIT-CORE-METHODOLOGY.md`, `AUDIT-RECONNAISSANCE-AND-LEDGER.md`, `AUDIT-HUNTING-AND-VALIDATION.md`, `AUDIT-DOTNET-AND-MANAGED-CODE.md`, `AUDIT-DESKTOP-AND-BINARIES.md`, `AUDIT-CRYPTOGRAPHY-AND-PKI.md`, `AUDIT-RESOURCE-EXHAUSTION-AND-AVAILABILITY.md`, `AUDIT-DEPENDENCY-RUNTIME-AND-EOL.md`, `AUDIT-SUPPLY-CHAIN-AND-DEVOPS.md`, `LANGUAGE-GREP-PATTERNS.md`, `REPORT-TEMPLATE.md`.
- **Run Profile & Coverage Disclosure:** Executed under the **`standard`** profile (4-track Recon -> 3 isolated Wave-1 Hunters -> Coverage-Critic `stop` -> 2 fresh Phase 3 Verifiers -> `validate-findings.cjs` & `validate-coverage-ledger.cjs` schema gates -> fresh Phase 5 Record Verifier -> Phase 6 Report & PDF). Web/API, Kubernetes, Blockchain, Mobile/IoT, ICS/SCADA, Telecom, and Hardware modules were marked `not_applicable` for this Windows WinForms client.
- **Testing Boundaries & Zero-Telemetry Attestation:** All inspections remained read-only, non-destructive, and strictly local/offline (`check_versions_eol.py` without `--allow-online`, PE `DllCharacteristics` inspection, `Get-AuthenticodeSignature`, `Get-FileHash`, `.NET` path resolution check, `node` schema validators). No repository source, binaries, secrets, or metrics were transmitted externally, and synthetic test values remain clearly labeled.
