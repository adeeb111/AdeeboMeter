# Contributing

Thanks for wanting to make AdeeboMeter better.

- **Ideas and questions** → [Discussions](https://github.com/adeeb111/AdeeboMeter/discussions) (or the suggestion box on the [website](https://adeeb111.github.io/AdeeboMeter/#feedback)).
- **Something broken** → [Report a problem](https://github.com/adeeb111/AdeeboMeter/issues/new/choose). The self-test output helps a lot.
- **Security** → privately, see [SECURITY.md](SECURITY.md).

## Changing the code

The source is in `src/` (one file per part) and the explanations in `knowledge/`, built by the C# compiler that ships
with Windows — double-click `build_exe.cmd`. It builds, prints the SHA256 and runs the self-test (`AdeeboMeter.exe --selftest`).

A change is welcome when it keeps the promises:

1. **Offline** — no cloud, no telemetry, no update check, never a listening port. Anything that sends a packet is listed in *About* and can be switched off.
2. **No administrator rights** — if Windows says no, that part simply doesn't show.
3. **Penny-light** — heavy work only while the user is looking, and it stops by itself.
4. **Safe** — no shell; Windows tools by full System32 path; inputs validated; TLS 1.2+ with Windows' certificate checks.
5. **Readable source, plain C# 5** — it must build with Windows' own `csc.exe` (.NET Framework 4.x).
6. **Plain English** — every new label gets an explanation for the **?** hover card.

Add a line to `CHANGELOG.md` under the next version, and keep the self-test passing.

## Releasing (maintainer)

1. On the dev branch: `python3 tools/version.py <version>` - it changes `Program.Version` and every place that states
   the version (download links, the site's version, the Store listing). Add a `## <version> (date)` section to
   `CHANGELOG.md`. Run `python3 tools/site_cache.py` and `python3 tools/ci_checks.py`; the self-test must pass on Windows.
2. Merge the dev branch into `main` (main is the live website too), then publish a GitHub release tagged `v<version>`.
   GitHub Actions builds the files on a clean Windows machine and attaches them, unsigned.
3. On the maintainer's PC (SimplySign logged in, `gh auth login` done once):
   `powershell -ExecutionPolicy Bypass -File tools\finish-release.ps1`. It signs `AdeeboMeter.exe`, rebuilds the zip
   around it, writes new `SHA256SUMS` and notes, uploads them over GitHub's files, checks every fingerprint again, and
   writes the winget manifest to submit to microsoft/winget-pkgs.
   The release workflow never puts unsigned files back over signed ones; a release with the exe but not the full set
   fails until `finish-release.ps1` completes it.
4. The Microsoft Store package is built by the same workflow (`store/pack.ps1`) and submitted by hand.
