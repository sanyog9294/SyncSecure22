# Security Policy & Cryptographic Model

## Supported Versions

Security updates and vulnerability remediation are actively maintained for:

| Version | Supported | Status |
| :--- | :---: | :--- |
| **1.0.x** | ✅ | Current Stable Release (All 18 Fixable Audit Findings Remediated) |
| **< 1.0.0** | ❌ | Unsupported |

---

## Reporting a Vulnerability

If you discover a security vulnerability in **SyncSecure 22** (cryptography, SFTP handling, credential storage, filesystem traversal, or installer behavior):

1. **Do not open a public GitHub issue.**
2. Report privately via [GitHub Security Advisories](https://github.com/sanyog9294/SyncSecure22/security/advisories/new) or email [195128337+sanyog9294@users.noreply.github.com](mailto:195128337+sanyog9294@users.noreply.github.com).
3. Include component details, OS version, and minimal reproduction steps.

---

## Cryptographic Architecture & Security Boundaries

### 1. 2-Step App-Bound AES-256-GCM + Windows DPAPI Store
Saved connection metadata and trusted SSH host fingerprints (`%APPDATA%\SyncSecure22\devices.json` and `known_hosts.json`) are protected in two layers:
- **Layer 1 (Field-Level DPAPI)**:
  Sensitive secret fields (`EncryptedPassword`) use Windows `ProtectedData.Protect` (`DataProtectionScope.CurrentUser`).
- **Layer 2 (App-Bound AES-256-GCM Authenticated Envelope + Outer DPAPI)**:
  The entire serialized store payload is sealed inside AES-256-GCM using a random nonce and authentication tag (`SS22_APPBOUND_V1:`), with key derivation using `IncrementalHash` over Windows `MachineGuid`, Windows `UserSID`, and `SyncSecure22` application identity, wrapped under Windows DPAPI.
- **Security Boundary**: Provides offline disk-theft protection and OS user-account isolation via `CurrentUser` DPAPI; same-user co-resident Windows processes share user token trust boundaries.
- **Fail-Closed & Tamper Protection**: Unrecognized/tampered stores and missing `MachineGuid`/`UserSID` fail closed (`CryptographicException`), archive corrupt files as `.corrupt_*`, preserve `.bak` backups, and require explicit interactive confirmation before migrating legacy plaintext JSON.

### 2. SFTP Host Verification & Transfer Integrity
- **TOFU Pinning (`KnownHostsManager`)**: First-time connections prompt interactively defaulting to **No** (`MessageBoxDefaultButton.Button2`); host key mismatches fail closed immediately (`HostKeyRejectedException`), aborting transfer retries and heartbeat storms.
- **Fail-Closed Key Authentication**: When a connection specifies `PrivateKeyPath` and the key file is missing, `SftpClientHelper.CreateClient` throws `FileNotFoundException` rather than falling back to password authentication.
- **Post-Resume SHA-256 Verification**: Before finalizing any resumed `.syncpart` file across upload, download, local copy, or remote-to-remote copy, full SHA-256 digest matching via `CryptographicOperations.FixedTimeEquals` is enforced.

### 3. Filesystem Traversal & Cut/Move Safety
- `SafePathHelper` preserves drive roots (`D:\`), blocks alternate data streams (`:`) and rooted subpaths, neutralizes DOS reserved device names, and restricts local recursion (`MaxRecursionDepth = 64`, `FileAttributes.ReparsePoint`, cycle tracking).
- Cut/Move source deletion is disabled whenever any item is skipped or inaccessible during scan or transfer (`HasSkippedOrInaccessibleItems` / `TaskSkipped`).

---

## Security Audit Status

Full white-box static and local verification documentation is available in:
- Markdown Report: [`docs/SECURITY_AUDIT_REPORT.md`](docs/SECURITY_AUDIT_REPORT.md)
- Executive PDF Report: [`docs/SyncSecure22_Security_Audit_Report.pdf`](docs/SyncSecure22_Security_Audit_Report.pdf)

- **Source, Crypto, Concurrency, UI & Packaging**: **18 / 18 fixable confirmed findings remediated & verified (`0` remaining)**
- **Authenticode Signatures (`SS22-BIN-001`)**: `needs_validation` — signing pipeline (`build_release.ps1 -SignThumbprint`, HTTPS timestamp server, `installer.iss` `SignedUninstaller=yes`) is integrated; binaries await signing with an authorized code-signing certificate at release time.
