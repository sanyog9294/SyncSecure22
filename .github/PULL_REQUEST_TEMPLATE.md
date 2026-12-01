## Description
Provide a concise explanation of what this pull request changes and why.

## Type of Change
- [ ] Bug fix (non-breaking change fixing an issue)
- [ ] New feature (non-breaking change adding functionality)
- [ ] Security hardening
- [ ] Documentation update

## Checklist
- [ ] My code follows the project's coding standards.
- [ ] I have verified that all GDI+ resources (`Pen`, `Brush`, `Font`, `Bitmap`, `Icon`) are properly disposed.
- [ ] I have verified that saved device credentials and `known_hosts` stay encrypted using the 2-step App-Bound AES-256-GCM + DPAPI store.
- [ ] The project publishes cleanly with 0 warnings and 0 errors (`dotnet publish src/SyncSecure22.csproj -c Release -r win-x64`).
- [ ] I have run diagnostic tests (`--test` / `--test-ui` in Debug) and verified clean exit.
