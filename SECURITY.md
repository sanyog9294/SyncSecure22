# Security Policy & Cryptographic Model

## Supported Versions

Security updates and maintenance are provided for:

| Version | Supported | Status |
| :--- | :---: | :--- |
| **1.0.x** | ✅ | Current Stable Release |
| **< 1.0.0** | ❌ | Unsupported |

---

## Reporting a Vulnerability

If you discover a security vulnerability in **SyncSecure 22** (cryptography, SFTP handling, credential storage, filesystem traversal, or installer behavior):

1. **Do not open a public GitHub issue.**
2. Report privately via [GitHub Security Advisories](https://github.com/sanyog9294/SyncSecure22/security/advisories/new) or email [195128337+sanyog9294@users.noreply.github.com](mailto:195128337+sanyog9294@users.noreply.github.com).
3. Include component details, OS version, and minimal reproduction steps.

---

## Cryptographic Architecture & Security Features

### 1. 2-Step App-Bound AES-256-GCM + Windows DPAPI Store
Saved connection metadata (`devices.json`) and trusted SSH host fingerprints (`known_hosts.json`) are protected in two layers:
- **Layer 1 (Field-Level DPAPI)**:
  Sensitive secret fields (`EncryptedPassword`) use Windows `ProtectedData.Protect` (`DataProtectionScope.CurrentUser`).
- **Layer 2 (App-Bound AES-256-GCM Authenticated Envelope + Outer DPAPI)**:
  The entire serialized store payload is sealed inside AES-256-GCM using a random nonce and authentication tag (`SS22_APPBOUND_V1:`), with key derivation using `IncrementalHash` over Windows `MachineGuid`, Windows `UserSID`, and `SyncSecure22` application identity, wrapped under Windows DPAPI.
- **Security Boundary**: Provides offline disk-theft protection and OS user-account isolation via `CurrentUser` DPAPI; co-resident processes running under the same Windows user session share user token trust boundaries.
- **Fail-Closed Integrity Protection**: Unrecognized or tampered stores fail closed (`CryptographicException`), quarantine unreadable files as `.corrupt_*`, preserve `.bak` backups, and require explicit interactive user confirmation before migrating legacy formats.

### 2. SFTP Host Verification & Transfer Integrity
- **TOFU Pinning (`KnownHostsManager`)**: First-time connections prompt interactively defaulting to **No** (`MessageBoxDefaultButton.Button2`); host key mismatches fail closed immediately (`HostKeyRejectedException`), halting transfer retries and heartbeat storms.
- **Fail-Closed Key Authentication**: When a connection specifies `PrivateKeyPath` and the key file is missing, `SftpClientHelper.CreateClient` throws `FileNotFoundException` rather than falling back to password authentication.
- **Post-Resume SHA-256 Verification**: Before promoting any resumed `.syncpart` file across upload, download, local copy, or remote-to-remote copy, full chunked SHA-256 digest verification via `CryptographicOperations.FixedTimeEquals` is enforced.

### 3. Filesystem Traversal, Memory Hygiene & Deployment Controls
- `SafePathHelper` preserves drive roots (`D:\`), blocks alternate data streams (`:`) and rooted subpaths, neutralizes DOS reserved device names, and enforces recursion (`MaxRecursionDepth = 64`) and `FileAttributes.ReparsePoint` bounds.
- Remote deletions inspect parent directory metadata non-dereferencing via `SSH_FXP_READDIR` before deleting links or subtrees.
- Cut/Move preserves source files whenever any nested item is skipped or inaccessible (`HasSkippedOrInaccessibleItems` / `TaskSkipped`).
- Edit dialogs never eagerly populate decrypted passwords into text inputs and clear secret inputs on `Dispose`; startup error logs scrub usernames, home paths, and secret patterns.

---

## Security Architecture Documentation

Full security architecture and verification details are available in:
- Markdown Report: [`docs/SECURITY_AUDIT_REPORT.md`](docs/SECURITY_AUDIT_REPORT.md)
- PDF Report: [`docs/SyncSecure22_Security_Audit_Report.pdf`](docs/SyncSecure22_Security_Audit_Report.pdf)
