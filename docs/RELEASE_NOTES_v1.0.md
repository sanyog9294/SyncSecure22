# SyncSecure 22 - Release Notes (Version 1.0.0)
**Official Public Launch Ready Edition**

### 🌟 What's New in Version 1.0.0:

1. **3D Brand Identity & Application Icon:**
   - 3D Gold Padlock centered on a rich cobalt-blue solid security shield.
   - Dual high-speed arrows extending toward Top-Right (`↗`) and Bottom-Left (`↙`).
   - Multi-resolution Windows ICO embedded directly into executable PE headers.

2. **Resilient High-Speed Transfer Engine:**
   - **SFTP Connection Pooling:** Reuses active SSH sessions across files in a batch, removing connection delays and preventing speed drops.
   - **Cryptographic Tri-Factor Verification:** Checks Name, exact Size, and cryptographic MD5 hash (with multi-block 3-point sample for large files) to mark existing identical files with `⚡ Already there (Hash verified)`.
   - **Auto-Resume for Interrupted Transfers:** Partial files are preserved on cancellation and automatically resumed byte-for-byte on the next transfer attempt.
   - **Network Error Auto-Retry:** Automatically reconnects and resumes without restarting the entire batch.

3. **Background Preparation Dialog:**
   - Deep recursive folder scanning runs in a background thread.
   - Elegant dark modal dialog with a circular spinner and an instant "Cancel" button.
   - Main window remains locked during preparation to prevent UI state corruption.

4. **Dynamic Adaptive Queue Table:**
   - Four key columns (**Size**, **Transferred**, **Status & Retry Message**, and **Speed**) automatically expand to fit the widest text.
   - Generous margins on both sides ensure no text is truncated or clipped with ellipsis (`...`).

5. **Enhanced Device & Folder Management:**
   - Simplified Add Device dialog with streamlined SFTP protocol selection.
   - Single "✏️ Edit" action button for saved connections.
   - Custom "New Folder" icon with center plus (`+`) badge.
   - Intelligent default folder naming (`Folder`, `Folder 1`, `Folder 2`, etc.) with conflict pre-checking.

6. **Packaging & Distribution:**
   - **Portable Edition:** Zero-install standalone executable for USB drives and portable workflows.
   - **Stable Edition:** Windows Setup Wizard installer with Desktop & Start Menu shortcuts, Windows Uninstall integration, and EULA/Terms acceptance.

