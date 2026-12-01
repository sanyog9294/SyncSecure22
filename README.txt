========================================================================
                      SyncSecure 22 - Version 1.0.0
       High-Performance Resilient Secure File Transfer & Synchronization
========================================================================

SyncSecure 22 is a modern, high-speed, dual-panel file management and transfer
utility designed for Windows. It provides resilient, high-speed SFTP and local
file transfers with automatic auto-resume, multi-point cryptographic hash
verification, and zero-telemetry local security.

KEY FEATURES:
------------------------------------------------------------------------
- Dual-Panel Architecture:
  Clean, high-contrast dark theme with side-by-side local and remote navigation.

- Resilient High-Speed Transfer Engine:
  - Smart Differential Sync: Automatically detects files already present on the
    destination and verifies byte-for-byte identity via full-stream SHA-256 hashing.
  - Auto-Resume: Automatically resumes partially transferred or interrupted files
    exactly where they left off, even inside deep folder trees.
  - SFTP Connection Pooling: Reuses authenticated SSH sessions across thousands
    of files, eliminating connection handshake latency and eliminating stalls.
  - Infinite Auto-Retry: Automatically reconnects and resumes on network hiccups.

- Non-Blocking Deep Folder Preparation:
  Calculates folder hierarchies and byte counts in the background with a circular
  spinner dialog and instant cancel button.

- Modern UI & Minimalist Chrome Tabs:
  Multi-tab device browsing, responsive ETA tracking, adaptive queue columns,
  and sleek folder management with smart auto-naming.

- Bank-Grade Security:
  All credentials stored on disk are hardware-bound and encrypted using Microsoft
  Windows DPAPI (Data Protection API). Zero external tracking or telemetry.

SYSTEM REQUIREMENTS:
------------------------------------------------------------------------
- Operating System: Windows 10, Windows 11, or Windows Server 2016+ (64-bit)
- Architecture: x64
- Runtime: Self-contained (No .NET installation required)
- Storage: ~75 MB free disk space

PACKAGE EDITIONS:
------------------------------------------------------------------------
1. PORTABLE EDITION:
   - Standalone single-file executable (SyncSecure22_v1.0.0_x64_AMD_Portable.exe).
   - Runs directly from any USB flash drive, external drive, or folder.
   - Leaves zero footprint on the system registry.

2. STABLE / INSTALLED EDITION (Inno Setup 6):
   - Full Windows Setup Wizard (SyncSecure22_v1.0.0_Setup_x64_AMD.exe).
   - In-wizard Installation Scope selection:
     * Install for me only (%LOCALAPPDATA%\Programs\SyncSecure 22)
     * Install for all users (C:\Program Files\SyncSecure 22, requires Admin)
   - Creates Start Menu and optional Desktop shortcuts.
   - Clean Windows Apps & Features uninstaller that closes running instances
     and strictly preserves your saved devices.json & known_hosts.json.

SUPPORT & FEEDBACK:
------------------------------------------------------------------------
For updates, feedback, or documentation, visit the project repository.
Copyright (c) 2026 SyncSecure. All rights reserved.

