# Windows 8.1 x64 compatibility and delivery

## Target

Mazan Invoice Studio 1.4.0 is built as a WPF desktop application targeting .NET Framework 4.8 (`net48`) and x64. The Core library targets .NET Standard 2.0. The Windows build workflow compiles the application and packages an x64 Inno Setup installer.

## Windows 8.1 prerequisites

Before installation on Windows 8.1 Pro x64, verify:

- Windows 8.1 Update (KB2919355) is installed.
- .NET Framework 4.8 Runtime is installed.
- The machine is x64 and has current applicable servicing updates.
- The user has permission to install software and write to the application's per-user data directory.

The installer does not bundle the .NET Framework runtime. It must not be described as a fully self-contained offline installer unless a separately tested prerequisite bundle is added.

## Validation boundary

The GitHub Actions workflow currently uses `windows-latest`. It validates compilation, tests, application smoke behavior, installer creation, install/uninstall and upgrade paths on the hosted Windows runner. This is not equivalent to executing the installer on a real Windows 8.1 machine.

A final Windows 8.1 acceptance test is required on a clean Windows 8.1 Pro x64 VM or physical device, including first launch, database creation, invoice entry, preview/printing through an installed Windows printer driver, upgrade with existing user data, and uninstall while preserving user data.

## Release integrity

Use only the installer artifact from a successful workflow run whose commit SHA matches the intended source. Verify the SHA-256 sidecar and `build-provenance.json`. Do not distribute an artifact from a failed, cancelled, or different-commit run.

## Google Drive mirror

Google Drive mirroring is not configured in this repository. Add a dedicated repository secret (for example `GOOGLE_DRIVE_SERVICE_ACCOUNT_JSON`) only after the owner has enabled and authorized a supported Drive integration or supplied a suitable service-account workflow. Never commit OAuth tokens, service-account keys, or refresh tokens. Until then, GitHub Releases and Actions Artifacts remain the authoritative delivery locations.
