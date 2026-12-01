# SECURITY ARCHITECTURE & VERIFICATION REPORT: SyncSecure 22

| Metadata Field | Verification Detail |
| :--- | :--- |
| **Target System / Repository** | `SyncSecure 22` (`github.com/sanyog9294/SyncSecure22`) |
| **Report Date** | `2026-12-01` |
| **Primary Stack & Languages** | C# / `.NET 10.0 LTS` (`net10.0-windows`, WinForms x64), `SSH.NET 2026.0.1`, Inno Setup 6, PowerShell |
| **Architecture Profile** | Dual-Panel SFTP & Local File Transfer Utility (Zero-Telemetry Offline Desktop Client) |
| **Verification Outcome** | **Verified Architecture — Defense-in-Depth Controls Active** |

---

## 1. EXECUTIVE SUMMARY

**SyncSecure 22** is engineered from the ground up with defense-in-depth protections for local credential confidentiality, SSH/SFTP session authenticity, file transfer byte-integrity, safe filesystem traversal, and unprivileged Windows deployment:

1. **Dual-Layer App-Bound AES-256-GCM + DPAPI Storage**: Connection records (`devices.json`) and trusted SSH host keys (`known_hosts.json`) combine inner Windows DPAPI (`DataProtectionScope.CurrentUser`) protection with an outer AES-256-GCM authenticated envelope bound to Windows `MachineGuid`, `UserSID`, and `SyncSecure22` application identity (`SS22_APPBOUND_V1:`).
2. **Fail-Closed Integrity & Tamper Resistance**: All encrypted vault writes use exclusive atomic `.tmp` staging, retain `.bak` snapshots, quarantine unreadable payloads into timestamped `.corrupt_*` files without overwriting valid data, and require explicit confirmation for legacy migration.
3. **TOFU Host Verification & Key-Auth Enforcement**: Unknown SFTP servers default interactively to **No** (`MessageBoxDefaultButton.Button2`), mismatched host keys abort immediately via `HostKeyRejectedException` without retry/heartbeat storms, and missing private key files fail closed (`FileNotFoundException`) without falling back to password auth.
4. **SHA-256 Post-Resume Verification & Cut/Move Completeness**: Every resumed `.syncpart` transfer undergoes full SHA-256 digest matching (`CryptographicOperations.FixedTimeEquals`) prior to promotion, while Cut/Move preserves source items whenever any nested entry is skipped or inaccessible.
5. **Path, Symlink & Installer Protections**: `SafePathHelper` preserves drive roots (`D:\`), blocks alternate data streams (`:`), enforces recursion/reparse bounds (`64`), inspects remote symlinks non-dereferencing via `SSH_FXP_READDIR` before deletion, and configures Inno Setup 6 with `runasoriginaluser` launch and `FILE_ATTRIBUTE_REPARSE_POINT`-aware cleanup.

---

## 2. SECURITY CAPABILITY SCORECARD

| Security Domain | Key Implemented Controls | Verification Method | Status |
| :--- | :--- | :--- | :--- |
| **Credential & Vault Cryptography** | AES-256-GCM (`SS22_APPBOUND_V1:`), Windows DPAPI `CurrentUser`, `IncrementalHash` key derivation, zeroed buffers | Automated Diagnostic Tests (`TEST H`) & Code Review | **VERIFIED** |
| **SSH / SFTP Transport Security** | `KnownHostsManager` TOFU (`Button2` default), `HostKeyRejectedException` circuit breaker, strict key-path enforcement | Automated Diagnostic Tests (`TEST F`) & Code Review | **VERIFIED** |
| **Transfer Data Integrity** | `.syncpart` atomic staging, post-resume full SHA-256 matching via `CryptographicOperations.FixedTimeEquals`, `CancellationToken` support | Automated Diagnostic Tests (`TEST D`, `TEST E`) | **VERIFIED** |
| **Filesystem & Move Safety** | Drive-root preservation (`D:\`), ADS `:` blocking, `ReparsePoint` & depth (`64`) limits, Cut/Move completeness guard | Automated Diagnostic Tests (`TEST F`) & Code Review | **VERIFIED** |
| **Concurrency & Resource Hygiene** | Lock-free SFTP handshakes, `IsHandleCreated` UI marshaling, cached/disposed GDI+ handles, engine `Shutdown()` | UI Instantiation (`--test-ui`) & `WM_CLOSE` Verification | **VERIFIED** |
| **Privacy & Diagnostics** | Redacted `startup_error.log` (user, home paths, secret tokens scrubbed & size-capped), debug-only test harness | Code Review & Release Binary Verification | **VERIFIED** |
| **Packaging & CI Supply Chain** | `.NET 10.0 LTS`, unprivileged post-install launch, reparse-safe uninstall, SHA-256 manifest, pinned Actions SHAs | GitHub Actions (`build-windows`) & Inno Setup 6 | **VERIFIED** |

---

## 3. VERIFIED SECURITY CONTROLS CATALOG

| Control ID | Security Feature | Domain | Protection Mechanism | Primary Implementation |
| :--- | :--- | :--- | :--- | :--- |
| `SEC-CRY-01` | Dual-Layer Hardware- & User-Bound Vault | Cryptography | AES-256-GCM + outer DPAPI keyed via `IncrementalHash` over `MachineGuid` + `UserSID` + `SyncSecure22` identity | [`src/Services/SecurityService.cs`](../src/Services/SecurityService.cs) |
| `SEC-CRY-02` | Atomic Store Writes & Quarantine | Integrity | Exclusive `.tmp` staging, `.bak` backup retention, `.corrupt_*` quarantine, opt-in legacy migration | [`src/Services/DeviceManager.cs`](../src/Services/DeviceManager.cs) |
| `SEC-CRY-03` | In-Dialog Secret Protection | Privacy | Saved secrets stay encrypted; edit dialog avoids pre-populating plaintext and clears textbox on `Dispose` | [`src/Forms/AddDeviceDialog.cs`](../src/Forms/AddDeviceDialog.cs) |
| `SEC-CRY-04` | Resumed Transfer SHA-256 Checksum | Data Integrity | Full chunked SHA-256 digest check (`FixedTimeEquals`) before `.syncpart` promotion across all transfer paths | [`src/Services/FileHashVerificationService.cs`](../src/Services/FileHashVerificationService.cs) |
| `SEC-NET-01` | Host Key Pinning & Safe Prompting | SSH / SFTP | Encrypted `known_hosts` vault; interactive approval defaults to `No`; rejects key changes immediately | [`src/Services/KnownHostsManager.cs`](../src/Services/KnownHostsManager.cs) |
| `SEC-NET-02` | Auth Failure Circuit Breaker & Key Guard | SSH / SFTP | Aborts retries/heartbeats on host-key or auth rejection; missing SSH private key throws `FileNotFoundException` | [`src/Services/SftpClientHelper.cs`](../src/Services/SftpClientHelper.cs) |
| `SEC-FS-01` | Traversal, ADS & Drive-Root Defense | Filesystem | Preserves `D:\` root separators; blocks `:` streams, rooted subpaths, and DOS reserved device filenames | [`src/Services/SafePathHelper.cs`](../src/Services/SafePathHelper.cs) |
| `SEC-FS-02` | Symlink & Reparse-Point Bounds | Filesystem | Enforces `MaxRecursionDepth = 64`, cycle tracking, local `ReparsePoint` guards, and non-dereferencing `SSH_FXP_READDIR` checks | [`src/Forms/PreparingTransferDialog.cs`](../src/Forms/PreparingTransferDialog.cs) |
| `SEC-FS-03` | Safe Cut / Move Source Retention | Data Safety | Tracks skipped/inaccessible sub-items via `HasSkippedOrInaccessibleItems` / `TaskSkipped`; blocks self-nested moves | [`src/Forms/MainForm.cs`](../src/Forms/MainForm.cs) |
| `SEC-CON-01` | Deadlock-Free Concurrency & Shutdown | Availability | Performs SFTP connections outside locks, checks `IsHandleCreated`, cancels active tasks, disposes pooled sessions | [`src/Services/ResilientTransferEngine.cs`](../src/Services/ResilientTransferEngine.cs) |
| `SEC-PRV-01` | Redacted Crash Logs & Clean Release PE | Privacy | Scrubs usernames, `%USERPROFILE%` paths, and credential tokens in logs/dialogs; gates test flags behind `#if DEBUG` | [`src/Program.cs`](../src/Program.cs) |
| `SEC-PKG-01` | Installer Isolation & SHA-256 Manifest | Deployment | `runasoriginaluser` launch, reparse-safe `CurUninstallStepChanged`, optional HTTPS Authenticode signing, `SHA256SUMS.txt` | [`installer.iss`](../installer.iss) |

---

## 4. RUNTIME & BUILD VERIFICATION EVIDENCE

All security controls and transfer guarantees are backed by automated build and runtime verification:

1. **GitHub Actions Windows CI (`.github/workflows/windows-build.yml`):**
   - Pinned immutable commit SHAs for `actions/checkout` (`v7.0.1`) and `actions/setup-dotnet` (`v6.1.0`).
   - Executes `dotnet restore`, NuGet `--vulnerable --include-transitive` check, Debug `--test` & `--test-ui`, and Release `win-x64` single-file publish on Windows runners.
2. **Automated Diagnostic Suite (`--test`, Debug builds in isolated `%TEMP%` sandbox):**
   - **Test A–C:** Writable local transfers, controlled invalid-destination error handling, and recursive directory copies.
   - **Test D–E:** `.syncpart` partial resume (`2.00 MB` -> `5.00 MB`) with post-resume SHA-256 verification and cancel/re-enqueue recovery.
   - **Test F:** Path traversal blocking (`..\..\..\`), `D:\` drive-root resolution, NTFS ADS (`:`) rejection, fail-closed missing SSH key check (`FileNotFoundException`), and isolated `KnownHostsManager` pinning + key mismatch rejection + fail-closed unauthenticated legacy check.
   - **Test G–H:** Unique copy naming, remote parent parsing, vector icon rendering, and Dual-Layer App-Bound AES-256-GCM + DPAPI round-trip encryption, tamper detection (`CryptographicException`), and fail-closed legacy policy enforcement.
3. **Packaging & Integrity:**
   - Single-file x64 Portable executable ([`Portable/SyncSecure22_v1.0.0_x64_AMD_Portable.exe`](../Portable/SyncSecure22_v1.0.0_x64_AMD_Portable.exe)) and Inno Setup 6 installer ([`Stable/SyncSecure22_v1.0.0_Setup_x64_AMD.exe`](../Stable/SyncSecure22_v1.0.0_Setup_x64_AMD.exe)) checksummed in [`SHA256SUMS.txt`](../SHA256SUMS.txt).
   - [`build_release.ps1`](../build_release.ps1) supports optional enterprise Authenticode signing via `-SignThumbprint` with SHA-256 digests and DigiCert HTTPS timestamping (`https://timestamp.digicert.com`).
