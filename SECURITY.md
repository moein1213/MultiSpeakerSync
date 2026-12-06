# Security Policy

## Scope & Architecture Security Notes

- **Per-User Least Privilege:** Both `MultiSpeaker.exe` and `MultiSpeaker-Setup.exe` run with `<requestedExecutionLevel level="asInvoker" />`. No Administrator elevation is requested or required.
- **Setup Integrity Verification:** `MultiSpeaker-Setup.exe` embeds a compressed GZip payload and verifies every extracted file byte-for-byte with SHA-256 checksums before writing, enforcing strict path-traversal canonicalization checks (`Path.GetFullPath`).
- **Privacy & Telemetry:** Zero telemetry, analytics, or outbound network connections are made by the application or installer. Settings and diagnostic logs remain strictly local under `%LocalAppData%\MultiSpeakerSync\`.

## Reporting a Vulnerability

If you discover a security issue or binary-packaging concern, please open a GitHub Security Advisory (Private Vulnerability Reporting) or contact the repository maintainer before public disclosure.
