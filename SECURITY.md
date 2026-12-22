# Security Policy

## Reporting a Vulnerability

Please **do not open a public issue** for a security vulnerability. Use GitHub's
**[private vulnerability report](https://github.com/berxikk/solin/security/advisories/new)**
(Security tab → *Report a vulnerability*) with details and reproduction steps.

## Built-in Protections

| Area | Protection |
|---|---|
| **Verified Updates** | Solin only checks releases from `github.com/berxikk/solin`, requires HTTPS from `github.com`, and verifies the downloaded installer against GitHub's published **SHA-256 digest** before running it. Updates never install without user confirmation. |
| **Opening Links** | Only `http://` and `https://` URLs are passed to the OS shell. Text from QR codes, OCR, and the command bar cannot launch arbitrary executables or custom protocol handlers. |
| **Embedded WebViews** | Non-web URI schemes are blocked, DevTools and host objects are disabled, and local wallpaper rendering runs completely offline. |
| **Local Data Only** | Zero telemetry. Audio loopback analysis, OCR, screenshots, and clipboard history stay on your device. |

## Supported Versions

Only the latest published release receives security updates.
