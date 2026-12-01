# Changelog

All notable changes to **SyncSecure 22** are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [1.0.0] - 2026-12-01

### Initial Public Release & Security-Hardened Build

#### Dual-Panel Architecture & Smooth UI
* **Dual-Panel Resizable File Manager**: Independent Left and Right tab containers with custom GDI+ `ChromeTabStrip` (permanent Home tab, vibrant `#1082E6` active tab highlight, `+` quick-tab creation, smooth double-buffered transitions).
* **Custom Vector Iconography (`VectorIconHelper`)**: Clean antialiased vector icons across Home cards, toolbars, context menus, and tabs with DPI awareness and cached bitmap reuse.
* **Background Scan & Preparation Dialog (`PreparingTransferDialog`)**: Enumerates deep directories on a background worker with instant cancellation and live progress reporting.
* **Dynamic Transfer Queue (`TransferQueueControl`)**: Adaptive columns for File, Size, Transferred, Status/Retry state, and Speed with Pause, Resume, Skip, and Cancel controls.

#### LFTP-Inspired Resilient Transfer Engine
* **SFTP Connection Pooling**: Reuses verified SSH/SFTP sessions across batch transfers without locking UI interactions during network handshakes.
* **Partial Transfer Auto-Resume (`.syncpart`)**: Resumes interrupted uploads, downloads, local copies, and remote-to-remote transfers from exact byte offsets (`StartOffset > 0`).
* **Post-Resume SHA-256 Verification (`FileHashVerificationService`)**: Verifies full SHA-256 checksums (`CryptographicOperations.FixedTimeEquals`) before promoting `.syncpart` files across all transfer paths.
* **Cut/Move Safety Guarantees**: Tracks `HasSkippedOrInaccessibleItems`, propagates `TaskSkipped`, blocks nested self-moves, and preserves source files whenever any sub-item is skipped or inaccessible.

#### Security Hardening & 2-Step App-Bound DPAPI Vault
* **Dual-Layer Credential & Known Hosts Storage**:
  - Inner field-level encryption using Windows DPAPI (`ProtectedData`, `DataProtectionScope.CurrentUser`).
  - Outer App-Bound **AES-256-GCM** authenticated envelope keyed via `IncrementalHash` over Windows `MachineGuid`, Windows `UserSID`, and `SyncSecure22` application identity (`SS22_APPBOUND_V1:`).
  - Atomic `.tmp` writes, `.bak` recovery, fail-closed integrity checks, `.corrupt_*` quarantine, and opt-in legacy migration confirmation.
* **TOFU SSH Host Key Pinning (`KnownHostsManager`)**: Defaults unknown hosts to `No` (`MessageBoxDefaultButton.Button2`), stops transfer/heartbeat retry storms immediately on host-key mismatch or auth rejection, and fails closed when SSH private key files are missing.
* **Path Traversal & Reparse Safety (`SafePathHelper`, `SftpClientHelper`)**: Preserves Windows drive roots (`D:\`), blocks alternate data streams (`:`), enforces depth (`64`) and `FileAttributes.ReparsePoint` bounds, and inspects remote symlinks non-dereferencing via `SSH_FXP_READDIR` before deletion.

#### Packaging & Security Verification
* **Portable & Inno Setup 6 Releases**: Single-file self-contained `win-x64` binary plus modern Inno Setup wizard (`runasoriginaluser`, `FILE_ATTRIBUTE_REPARSE_POINT` uninstall protection, `devices.json*` & `known_hosts.json*` preservation, `SHA256SUMS.txt` manifest).
* **Independent Post-Fix Verification**: All 18 fixable source, cryptographic, concurrency, UI/GDI, diagnostic, and installer findings remediated and verified via [Security Audit Report](docs/SECURITY_AUDIT_REPORT.md) and [PDF Report](docs/SyncSecure22_Security_Audit_Report.pdf).
