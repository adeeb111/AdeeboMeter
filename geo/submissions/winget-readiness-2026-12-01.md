# WinGet distribution readiness — 1 December 2026

Status: researched packaging handoff, NOT an install-tested manifest or upstream submission. No app binary was run/installed during this SEO pass.

## Verified public release metadata

Version: 1.1.7
Release: https://github.com/adeeb111/AdeeboMeter/releases/tag/v1.1.7
EXE: https://github.com/adeeb111/AdeeboMeter/releases/download/v1.1.7/AdeeboMeter.exe
GitHub release API digest: e5a8394cfd1ab6d413aae76235738c3a351ee51d5afe46432b21bbdb96ddbab7
Windows ZIP: https://github.com/adeeb111/AdeeboMeter/releases/download/v1.1.7/AdeeboMeter-1.1.7-win64.zip
GitHub release API digest: 4a618ee467d3b8cf8a9d8a98709429d0272e8fab09f88c1ed311d98c551fa1dd
These are API-provided SHA-256 digests, not independently recomputed local binary hashes or a fresh signature validation.

Current website: https://adeebometer.com/
Store product ID: 9PFGXJPL9CLJ
Current license: GPL-3.0
Proposed description: Free, local-first Windows network monitor and troubleshooter. Compare PC and network evidence, investigate intermittent connection problems, and share a visual report. No required account; no administrator rights for core use.

## Actual blocker

The released source's src/Setup.cs describes the EXE as its own installer and provides an interactive first-start offer. src/Program.cs exposes --uninstall and honors an adjacent AdeeboMeter.portable marker outside Downloads. No unattended installation switch was established by this review. Do not invent /S, /silent or --install support, or publish a portable manifest whose first launch unexpectedly offers self-installation. The contents and first-run behavior of the released ZIP have not been verified here.

Development handoff: select one supported route and test on a disposable Windows machine, not the owner's active installed app:

1. A proper portable artifact including its marker and expected data behavior, with documented launch/update/remove behavior; or
2. A verified unattended install and uninstall interface with stable registration and exit codes; or
3. Confirm the existing Store route's WinGet msstore availability using its actual product ID, without assuming it is present.

Verify download availability, hash, signature, architecture and dependencies. Choose the actual publisher/package identifier after an upstream duplicate search. Validate the manifest and exercise installation/update/removal in Windows Sandbox. Capture logs. Only then prepare an upstream microsoft/winget-pkgs PR for owner approval. Never disable security controls or auto-accept package/source agreements during an SEO check.

## Primary submission requirements

https://learn.microsoft.com/en-us/windows/package-manager/package/manifest
https://learn.microsoft.com/en-us/windows/package-manager/package/repository
https://learn.microsoft.com/en-us/windows/package-manager/winget/install

Microsoft's documented workflow includes manifest validation and sandbox testing. A public search found no AdeeboMeter result; that is not proof no existing manifest or Store entry exists. A guessed repository path returned 404 and was not treated as a complete duplicate search.
