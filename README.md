<div align="center">

<img src="assets/app_icon.png" width="108" height="108" alt="SyncSecure 22 Logo" />

# SyncSecure 22

### Dual-Panel Resilient SFTP & Local File Transfer Utility for Windows

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform: Windows](https://img.shields.io/badge/Platform-Windows%20x64%20(.NET%2010.0)-0078D7?logo=windows&logoColor=white)](src/)
[![Security: Verified Architecture](https://img.shields.io/badge/Security-AES--256--GCM%20%2B%20DPAPI-2ea44f?logo=security&logoColor=white)](docs/SECURITY_AUDIT_REPORT.md)
[![Release: v1.0.0](https://img.shields.io/badge/Release-v1.0.0-success.svg)](Stable/)

**SyncSecure 22** is a high-reliability, dual-panel SFTP and local file transfer utility built for Windows (`.NET 10.0 LTS` WinForms x64). Inspired by **LFTP** and **WinSCP**, it pairs a clean Chrome-tabbed dual-panel explorer with resilient `.syncpart` byte-offset resume, SHA-256 integrity verification, and a 2-step App-Bound AES-256-GCM + Windows DPAPI credential and host-key store.

[Screenshots](#-screenshots) • [Key Features](#-key-features) • [Security Architecture](#-security--cryptographic-architecture) • [Downloads](#-downloads--installation-windows-x64--amd64) • [Building from Source](#-building-from-source) • [Documentation](#-documentation)

---

</div>

## 📸 Screenshots

### Dual-Panel Workspace & Home Saved Devices
![SyncSecure 22 Home & Local File Panel](assets/screenshots/home-dual-panel.png)

### Side-by-Side Local ↔ Remote SFTP Transfer & `.syncpart` Auto-Resume
![SyncSecure 22 Dual-Panel SFTP Transfer](assets/screenshots/dual-panel-transfer.png)

### Remote SFTP Connection Vault (App-Bound AES-256-GCM + DPAPI)
![SyncSecure 22 Add Remote PC Dialog](assets/screenshots/add-device-vault.png)

---

## 🚀 Key Features

### 📑 1. Dual-Panel Explorer & Custom `ChromeTabStrip`
- **Left & Right Independent Panels**: Open any combination of Local PC and multiple remote SFTP servers simultaneously.
- **Chrome-Style Tab Strip**: Smooth antialiased custom tab rendering with permanent Home tabs, vibrant `#1082E6` active highlight, and `+` tab button.
- **Flicker-Free Rendering**: Double-buffered panels, crisp vector icons (`VectorIconHelper`), and background directory preparation (`PreparingTransferDialog`).

### ⚡ 2. LFTP-Inspired Resilient Transfer Engine
- **Auto-Resume (`.syncpart`)**: Interrupted uploads, downloads, local copies, and remote-to-remote transfers automatically resume from the exact byte offset (`StartOffset > 0`).
- **SHA-256 Post-Resume Verification**: Every resumed `.syncpart` file passes full SHA-256 comparison (`CryptographicOperations.FixedTimeEquals`) before promotion to final filename.
- **Cut/Move Completeness Guards**: Disables source deletion automatically if any nested item is skipped, inaccessible, or blocked, and prevents self-nested directory moves.
- **Connection Pooling & Exponential Retry**: Reuses verified SFTP sessions across batch transfers without locking the UI during network I/O, while halting immediately on SSH host-key mismatches or auth failures.

### 🛡️ 3. Security & Cryptographic Architecture
- **Dual-Layer App-Bound AES-256-GCM + DPAPI (`SecurityService`)**:
  Seals `devices.json` and `known_hosts.json` under AES-256-GCM (`SS22_APPBOUND_V1:`) keyed via `IncrementalHash` over Windows `MachineGuid`, Windows `UserSID`, and application identity wrapped in Windows DPAPI (`CurrentUser`), with fail-closed integrity verification, atomic writes, and `.bak` recovery.
- **TOFU Host Key Pinning (`KnownHostsManager`)**: Prompts interactively defaulting to **No** on unrecognized hosts and halts immediately on key mismatches.
- **Fail-Closed Key Authentication**: Enforces explicit SSH key file presence (`FileNotFoundException`) without falling back to password authentication.
- **Path & Link Safety (`SafePathHelper`, `SftpClientHelper`)**: Preserves drive roots (`D:\`), neutralizes DOS reserved names and NTFS ADS (`:`), enforces `ReparsePoint` & recursion bounds (`64`), and inspects remote symlinks non-dereferencing via `SSH_FXP_READDIR` before deletion.
- **Memory & Log Hygiene**: Avoids pre-populating plaintext secrets into edit dialogs, clears password fields on `Dispose`, and redacts usernames, home paths, and credential patterns in error logs.

---

## 💻 Architecture

```mermaid
flowchart TD
    User([User]) --> UI[SyncSecure 22 Dual-Panel UI]

    subgraph UI_Layer [Presentation & Tab Layer]
        UI --> HomeTab[HomeViewControl: Device Cards & Search]
        UI --> LeftRight[PanelContainer: Left & Right ChromeTabStrips]
        UI --> Prep[PreparingTransferDialog: Background Scan]
        UI --> Queue[TransferQueueControl: Pause / Skip / Cancel]
    end

    subgraph Core_Services [Resilient Transfer & Security Services]
        LeftRight --> Browser[FileBrowserControl: Local & SFTP Explorer]
        UI --> Engine[ResilientTransferEngine: Resume & Retry Queue]
        Engine --> HashSvc[FileHashVerificationService: SHA-256]
        Engine --> SftpHelper[SftpClientHelper: Host-Verified SFTP Pool]
        HomeTab --> DevMgr[DeviceManager: AES-256-GCM + DPAPI]
        SftpHelper --> HostsMgr[KnownHostsManager: TOFU Host Verification]
    end
```

---

## 📦 Downloads & Installation (Windows x64 / AMD64)

| Distribution | Description | Path |
| :--- | :--- | :--- |
| **Setup Installer** | Inno Setup 6 Modern Wizard with In-Wizard Scope Selection (Current User / All Users), EULA, `runasoriginaluser` launch, reparse-safe uninstall preserving `devices.json*` & `known_hosts.json*` | [SyncSecure22_v1.0.0_Setup_x64_AMD.exe](Stable/SyncSecure22_v1.0.0_Setup_x64_AMD.exe) |
| **Portable Edition** | Standalone zero-install self-contained single-file executable (`.NET 10.0` bundled) | [SyncSecure22_v1.0.0_x64_AMD_Portable.exe](Portable/SyncSecure22_v1.0.0_x64_AMD_Portable.exe) |
| **SHA-256 Checksums** | Cryptographic hashes for released executables and setup wizard | [SHA256SUMS.txt](SHA256SUMS.txt) |

> **Authenticode Signing Support**: [`build_release.ps1`](build_release.ps1) and [`installer.iss`](installer.iss) support enterprise code signing via `-SignThumbprint` (SHA-256 digests, HTTPS DigiCert timestamping, and Inno Setup `SignedUninstaller`).

---

## 🛠️ Building from Source

**Prerequisites**:
- Windows 10/11 or Windows Server (x64)
- [.NET 10.0 SDK](https://dotnet.microsoft.com/) (`net10.0-windows`)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`, optional for installer packaging)

```powershell
# 1. Clone the repository
git clone https://github.com/sanyog9294/SyncSecure22.git
cd SyncSecure22

# 2. Run Debug diagnostic tests (Tests A-H & UI instantiation)
dotnet build src/SyncSecure22.csproj -c Debug
& "src\bin\Debug\net10.0-windows\win-x64\SyncSecure22.exe" --test
& "src\bin\Debug\net10.0-windows\win-x64\SyncSecure22.exe" --test-ui

# 3. Publish Release x64 Portable + Inno Setup Installer + SHA256SUMS.txt
powershell -ExecutionPolicy Bypass -File .\build_release.ps1
```

---

## 📂 Repository Layout

```
SyncSecure22/
├── .github/                  <-- CI workflow (.NET 10 build + tests), Dependabot, templates
├── assets/                   <-- Application icon (app.ico & app_icon.png)
├── docs/                     <-- Release notes & Security Architecture Report (MD + PDF)
├── Portable/                 <-- Standalone x64 Portable binary
├── Stable/                   <-- Inno Setup 6 x64 Setup Wizard
├── src/                      <-- C# .NET 10.0 WinForms source code
│   ├── SyncSecure22.csproj
│   ├── Program.cs
│   ├── Controls/             <-- ChromeTabStrip, FileBrowserControl, HomeViewControl, TransferQueueControl
│   ├── Forms/                <-- MainForm, AddDeviceDialog, PreparingTransferDialog, FilePropertiesDialog
│   ├── Models/               <-- DeviceConnection, FileItemInfo, TransferPlanItem, TransferTask
│   └── Services/             <-- SecurityService, DeviceManager, KnownHostsManager, ResilientTransferEngine
├── build_release.ps1         <-- Automated publish, optional signing, Inno Setup & SHA-256 pipeline
├── installer.iss             <-- Inno Setup 6 installer script
└── SHA256SUMS.txt            <-- SHA-256 checksum manifest
```

---

## 📑 Documentation

- [Release Notes (v1.0.0)](docs/RELEASE_NOTES_v1.0.md)
- [Security Policy & Cryptographic Model](SECURITY.md)
- [Security Architecture & Verification Report (PDF)](docs/SyncSecure22_Security_Audit_Report.pdf)
- [Security Architecture & Verification Report (Markdown)](docs/SECURITY_AUDIT_REPORT.md)
- [Contributing Guidelines](CONTRIBUTING.md)
- [Changelog](CHANGELOG.md)
- [Terms & Conditions](TERMS_AND_CONDITIONS.txt)

---

## ⚖️ License

Licensed under the **[MIT License](LICENSE)**.
