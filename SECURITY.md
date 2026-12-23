# Security

## Reporting a problem

Please don't open a public issue for a security problem. [Report it privately](https://github.com/itmesato/WorkLapse/security/advisories/new) instead, with the version you use and the steps to reproduce it.

WorkLapse is maintained by one person in their free time. Only the [latest version](https://github.com/itmesato/WorkLapse/releases/latest) gets fixes.

## What WorkLapse does to stay safe

- It runs without administrator rights.
- It goes online only for updates and, if you ask, to download FFmpeg. Both come from GitHub.
- Each download is checked against a SHA-256 value and refused if it doesn't match.
- Snapshots stay on your PC. They aren't encrypted, so anyone who can open your Pictures folder can see them.

The installer isn't signed, so Windows can't confirm who made it. Download it only from the [releases page](https://github.com/itmesato/WorkLapse/releases).
