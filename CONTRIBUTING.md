# Contributing to SyncSecure 22

Thank you for your interest in contributing to **SyncSecure 22**! We welcome bug reports, security hardening suggestions, UI smoothness refinements, and code contributions.

---

## Code of Conduct

All contributors are expected to uphold a welcoming, respectful, and harassment-free environment for everyone. Please read our [Code of Conduct](CODE_OF_CONDUCT.md) before participating.

---

## How Can I Contribute?

### 1. Reporting Bugs
- Before submitting an issue, check existing issues to see if the problem has already been reported.
- When filing a bug, include:
  - Windows version (e.g., Windows 11 24H2 x64).
  - SyncSecure 22 edition/version (`Portable` or `Setup`).
  - Clear, step-by-step reproduction steps.
  - Redacted error details (never include passwords, key passphrases, real host IPs, or personal user paths).

### 2. Submitting Pull Requests (PRs)
- Fork the repository and create a branch from `main`:
  ```bash
  git checkout -b feature/your-feature-name
  ```
- Follow existing coding conventions:
  - C# / `.NET 10.0` (`net10.0-windows`): 4 spaces indent, `PascalCase` for public symbols, `camelCase` for local variables.
  - **Double Buffering & Smoothness**: Keep WinForms panels and custom controls double-buffered (`OptimizedDoubleBuffer`, `AllPaintingInWmPaint`) with crisp DPI-aware vector icons (`VectorIconHelper`).
  - **Resource Hygiene**: Reuse cached fonts/bitmaps and dispose GDI+ handles (`Font`, `Bitmap`, `Icon`, `StringFormat`) deterministically in `Dispose(bool)`.
  - **Security Discipline**: Never write plaintext credentials or host fingerprints to disk; enforce fail-closed path validation (`SafePathHelper`), authenticated App-Bound + DPAPI envelopes (`SecurityService`), and verified SFTP host keys (`SftpClientHelper.ConnectVerified`).
- Verify clean compilation and passing tests before submitting:
  ```powershell
  dotnet build src/SyncSecure22.csproj -c Debug
  & "src/bin/Debug/net10.0-windows/win-x64/SyncSecure22.exe" --test
  dotnet publish src/SyncSecure22.csproj -c Release -r win-x64 -o publish
  ```

---

## Development Setup

- **OS**: Windows 10/11 or Windows Server (x64)
- **SDK**: .NET 10.0 SDK (`net10.0-windows`)
- **Packaging (Optional)**: Inno Setup 6 (`ISCC.exe`)
- **Dependencies**: `SSH.NET` (`2026.0.1`) via NuGet restore

---

## Licensing

By contributing to SyncSecure 22, you agree that your contributions will be licensed under the project's [MIT License](LICENSE).
