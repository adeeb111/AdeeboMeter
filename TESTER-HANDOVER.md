# AdeeboMeter 1.1.8 - Windows tester handover

For a Claude session (or a person) testing the PC app on a real Windows PC before release.
You test and report. You don't change code, commit or push.

## 1. Start

In PowerShell (no admin needed):

```powershell
cd $HOME\AdeeboMeter              # or wherever the repo is cloned
git fetch origin
git checkout dev-1.1.8
git pull origin dev-1.1.8
claude
```

If the repo isn't on this PC yet:

```powershell
cd $HOME
git clone https://github.com/adeeb111/AdeeboMeter.git
cd AdeeboMeter
git checkout dev-1.1.8
claude
```

If `claude` isn't recognised:

1. Install it for this user: `irm https://claude.ai/install.ps1 | iex`
2. Open a new PowerShell window and run `claude` again.

First message to Claude: `Read TESTER-HANDOVER.md and CLAUDE.md, then run the test plan.`

## 2. Rules

- Branch dev-1.1.8 only. Don't edit code, commit or push. Don't touch main.
- No admin rights, no Defender exclusions.
- Never open or print `secrets\hof.key` or `HALL-OF-FAME-SETUP.txt`.
- Never run `tools\site.sh` or `tools\learnsite.py`.
- Put a timeout on anything long. If something hangs for more than 5 minutes, stop it and write it down.
- Close AdeeboMeter (tray icon > Exit) before building. Don't build while a self-test is running.
- Save screenshots to `%USERPROFILE%\Desktop\am118-test\` with short names (`01-home.png`...).
- Back up `%LOCALAPPDATA%\AdeeboMeter\AdeeboMeter.settings` before any fresh-profile test, and put it back afterwards.

## 3. What changed in 1.1.8 (where bugs are most likely)

| Area | What's new |
|---|---|
| Home | One onboarding card at a time (setup, then welcome with a 4-part bar); the Esc tip and the "Classic tabs?" question come after it |
| What's wrong? | One list; the item that fits the live problem first, ringed, tagged "Fits now"; "+9 more problems" |
| PC Care | No ring: a verdict line plus a thin 8-part bar; per-check threads with 90 s / 30 s limits |
| Headers | One page header (icon, name, status line) on PC Care, Doctor, Outages, Toolbox, Streaming, Gamer |
| Headlines | Plain words first, e.g. "Sites won't open by name - DNS isn't answering." |
| Network | VPN on/off = new network; router blamed only if it's a home address and 3 pings in a row are missed; Windows' own "internet?" answer is used for sign-in pages; proxy lookup never pauses pings |
| Saving | Settings are written in the background (`.bak` kept); damaged files are moved aside as `.damaged` |
| Arabic | Sidebar on the right, mirrored rows, Back points right |
| Languages | Missing translations added; Chinese and Bengali headlines are shortened in the sidebar |

## 4. Test plan

### A. Build and self-test

Run `build_exe.cmd`.

- The exit code must be 0.
- Every line of `AdeeboMeter-selftest.txt` must pass. There is no allowed-failure list on Windows.
- Report any FAILED line word for word.

### B. Performance (budget: about 0% CPU; memory around 64 MB and never above 99 MB, with only the corner widget)

Paste this once in PowerShell. It defines a counter for GDI and USER objects:

```powershell
Add-Type 'using System;using System.Runtime.InteropServices;public class G{[DllImport("user32.dll")]public static extern int GetGuiResources(IntPtr h,int f);}'
```

Then run this whenever you need a reading (CPU seconds, private MB, handles, GDI, USER):

```powershell
$p=Get-Process AdeeboMeter; "{0:N1}s cpu  {1:N0} MB  {2} handles  GDI {3}  USER {4}" -f $p.CPU,($p.PrivateMemorySize64/1MB),$p.HandleCount,[G]::GetGuiResources($p.Handle,0),[G]::GetGuiResources($p.Handle,1)
```

1. Widget only, 10 minutes: take a reading every 2 minutes. CPU seconds should barely move.
2. Open the full window and visit every page once. Close it, wait 6 minutes, then take a reading. GDI and USER counts must come back near where they started.
3. Full window on Home for 5 minutes: CPU stays low in Task Manager.
4. Right after a fresh login, open World Outages. It should say "Reading the last 7 days..." and never freeze.
5. Click several settings quickly (theme, widget style). The window must never stutter.

### C. Pages

Open each page with `AdeeboMeter.exe --view <page>`: home, guide, care, doctor, outages, stream, gamer, trade, sports, toolbox, settings.

Check each at 100% and 150% scaling, and at a narrow window of about 1000x760. On every page:

- no text cut off or overlapping;
- modern-looking scrollbars;
- the restrained palette.

Then on these pages:

1. **Home, fresh profile:**
   - Setup comes alone.
   - Then the welcome card with a 4-part bar.
   - Only after "Done" does the Esc tip appear, under the header and beside the sidebar, never across the top.
   - The "Classic tabs?" question never appears together with the tip.
2. **What's wrong?:**
   - One grid ending in "+9 more problems".
   - During a live problem, the matching item is first, ringed, and says "Fits now".
   - Start a checkup, then start a check from Home: the new result shows, never the old one. Two runs never go at once.
3. **PC Care:**
   - A verdict line, a thin bar of 8 parts (grey = not checked), and Check again.
   - Time a full check.
   - Press Check again while it's still running.
   - Temp cleanup: only files older than 7 days in your own `%LOCALAPPDATA%\Temp` are counted.

### D. Network (no admin)

1. Wi-Fi off, then back on:
   - The headline goes red, then recovers.
   - Outages marks the gap as "you" or "no network", not a provider outage.
2. Switch networks (another Wi-Fi, or cable to Wi-Fi). It starts fresh, with no leftover "router not answering".
3. If you have a work VPN:
   - Connect it and stay 5 minutes. No outage gets logged.
   - Disconnect and reconnect it 3 times. No fake outages.
4. Wi-Fi with a sign-in page (hotel, café, a hotspot with a portal): before you sign in, the headline is not green ("isn't confirmed yet"). After you sign in, it turns green.
5. Behind a work proxy: never red just because ping is blocked, and router pings never pause.

### E. Languages

1. Switch to Arabic in the language picker, without restarting:
   - Sidebar on the right, with icons, Your phone, Settings, the heart and the meter mirrored.
   - What's wrong? grid reads from the right.
   - Back points right.
2. Switch to French, Chinese and Bengali. Check that:
   - no English is left on screen (headline, PC/LAN/Internet chips, PC Care, What's wrong?, Streaming);
   - the sidebar shows a short problem name, not a whole sentence;
   - "Your phone" isn't cut off in French.

### F. Files and recovery

1. Close the app. Overwrite `AdeeboMeter.settings` with random text and start the app:
   - Your settings come back from `.bak`.
   - A `.damaged` file appears.
   - The `.bak` stays good after you change a setting.
2. Change a setting, then quit straight away from the tray. The change is still there after restart.

## 5. Report (short, one line each)

- **Verdict:** Ready or Not ready.
- **Self-test:** how many passed, plus any FAILED lines word for word.
- **Performance:** the readings from section B, and anything that grew and didn't come back.
- **Bugs, most serious first:** page or scenario, what happened, what you expected, screenshot name.
- **Looks:** anything cluttered, ugly or too colourful.

Save the report as `%USERPROFILE%\Desktop\am118-test\REPORT.md`.
