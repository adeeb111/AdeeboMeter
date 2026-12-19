# PC test handover - dev-1.1.9 (19 Dec 2026)

For the Claude session on Adeeb's Windows PC. Branch **dev-1.1.9** at `53fa517b` or later. Every commit since 1.1.8 has
passed the full self-test on GitHub's Windows runner (ALL PASSED, 76-79 MB private memory after opening every page).
That run can't see a real network, real hardware, a work PC or how pages look at Adeeb's scale - that's this test.

```
GitHub runner (done)            Adeeb's PC (this test)                 back to the cloud session
 self-test ALL PASSED   ──►   build · self-test · look at pages   ──►   PASS / FAIL list + screenshots
                               home PC  +  work PC (no admin)            in PC-TEST-RESULTS.md on dev-1.1.9
```

## 1. Get it and build
```
cd <your AdeeboMeter folder>
git fetch origin
git checkout dev-1.1.9
git pull --ff-only origin dev-1.1.9
taskkill /im AdeeboMeter.exe /f
build_exe.cmd
```
`build_exe.cmd` builds and runs the self-test; exit code 0 = all pass. On Windows every check must pass. Send the whole
`AdeeboMeter-selftest.txt` if anything fails. Run the same on the work PC (standard account, no admin).

## 2. What changed since the last PC test - look at these
Use `AdeeboMeter.exe --view <page>` to open a page directly.

**New**
- [ ] **Text choice** (Settings › General › Text, the language card under the globe, welcome step 3 "Changing things"):
  AdeeboMeter (Barlow) · Windows (Segoe UI) · **Easy to read** (Atkinson Hyperlegible). Pick each one: the window reopens
  in it, nothing is cut or overlaps on Home, Toolbox, Settings, the widget and the tray menu. Live numbers must not
  jitter in Easy to read. In Bangla, Arabic and Chinese the three chips are hidden.
- [ ] **Privacy page** (`docs/privacy.html`, all six languages): the uninstall paragraph lists what stays.

**Cleanup (needs a real PC)**
- [ ] Toolbox › Hardware nerds › **Disk speed vs its ceiling** with Long test = yes; kill AdeeboMeter in Task Manager mid-test. The
  `AdeeboMeter-disktest-*.tmp` file (up to 8 GB) is left in TEMP or the drive root. Change its date to 2 days ago
  (or wait a day), start AdeeboMeter: within a minute (45 s later on a light PC) it's gone.
- [ ] Open the Network Lab a few times, close it. `%LOCALAPPDATA%\AdeeboMeter\lab\edge-profile` stays small (its caches
  are cleared above 20 MB while the lab is closed); your diagrams are still on the Lab page.

**Hunt 19 (877 findings, all fixed or answered - `.projectone/intake/hunt19-status.md`)**. The ones worth a look:
- [ ] My PC › blue screens, crashes, "what changed", 802.1X decoder, event search: when Windows has more events than
  were read, the row says "at least" / "+N more" - never a capped count as the total.
- [ ] Charts placed by time (gaps show as gaps): History replay "+10 min" buttons, the case/report chart, the stream test
  chart, "it felt slow" (Ctrl+Alt+S). Sleep the PC 10 minutes in the middle of one and check.
- [ ] Link page: "WI-FI DROPS" and "DHCP TROUBLE" draw 12 rows and say "+N more · N in all".
- [ ] Speed test server picker with many servers (add a few dozen in `speedservers.txt`): it scrolls, nothing is under
  the screen edge, arrow keys follow.
- [ ] Phone page: drop 3 files at once - it says "one at a time, none sent"; drop one - it goes.
- [ ] SNMP interfaces on a real switch, twice, 5 minutes apart: first run grey "since it started", second amber only for
  ports whose errors grew.

**Still open from the plan**
- [ ] **Terminal dashes** (PLAN-1.1.9 "To fix"): type in the Terminal at 125% and 150%, focused and not. Fixed on
  suspicion, never reproduced. A screenshot if the "--------" marks still show.
- [ ] **H9-7**: My storage and My apps in **Arabic** - does the right-to-left layout hold (bars, names, sizes)? Screenshot.
- [ ] OneDrive "In the cloud" card and Google Drive's letter on My storage (PLAN-1.1.9 line 71).
- [ ] **Work PC**: AdeeboMeter no longer jumps between 1.1.5 / 1.1.8 copies at sign-in (Start with Windows belongs to the
  newest copy, `1012d5ec`). Sign out and in twice; the version in the bottom bar stays the newest.

## 3. Rules for this session
- Report, don't fix big things on the PC: write what failed, the page, steps and a screenshot. Small, clear fixes are fine;
  commit them to dev-1.1.9 only after `build_exe.cmd` passes, as Adeeb, never force-push.
- Don't run `tools/site.sh` or `tools/learnsite.py`. Nothing goes to `main`. No packages or zips unless Adeeb asks.
- Clean up at the end: test files, kill-test leftovers, screenshots not needed.

## 4. Send back
Write `PC-TEST-RESULTS.md` (one line per box above: PASS / FAIL / can't tell + a note), put screenshots in
`pc-test-shots/`, then:
```
git add PC-TEST-RESULTS.md pc-test-shots
git commit -m "PC test 19 Dec: results"
git push origin dev-1.1.9
```
