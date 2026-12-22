# Solin Privacy Policy

Solin collects no personal data and includes no telemetry, analytics, or ads. Everything it stores stays locally on your computer:
settings and notes in `%APPDATA%\DynamicIsland`, chat sessions and logs in `%LOCALAPPDATA%\DynamicIsland`.
Any API key configured for optional voice features is stored encrypted for your Windows user (DPAPI) and is never written to logs.

Solin connects to the internet only for features you actively use, and sends only what each feature requires:

| Feature | Service | What is sent |
|---|---|---|
| Weather | `open-meteo.com`, `nominatim.openstreetmap.org`, `api.met.no` | The city name or coordinates you configure |
| Synchronized song lyrics | `lrclib.net` | Track title and artist name |
| Translation (OCR / text tools) | `translate.googleapis.com` | Text you explicitly choose to translate |
| Voice assistant (optional) | `generativelanguage.googleapis.com` | Microphone audio and your own Gemini key while active |
| AI chat | The chat provider you select | What you type inside that chat view, under that provider's policy |
| Built-in music player | The streaming service you open | Under that service's own privacy policy; cookies stay local |
| Internet radio | `radio-browser.info` and chosen station | Your search query and selected stream |
| Calendar | The ICS URL you add | Nothing |
| Update checks | `api.github.com` (`berxikk/solin`) | Nothing personal — checks latest release tag & SHA-256 digest |

Screenshots, OCR, QR decoding, screen recordings, audio spectrum analysis (WASAPI loopback), and clipboard history are processed **100% locally** and are never uploaded.

Questions or issues: https://github.com/berxikk/solin/issues
