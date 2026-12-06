# Handover - PC session, 5 Dec 2026 (dev-1.1.8)

For a Claude session on Adeeb's Windows PC (`C:\Users\ahasa\AdeeboMeter`). Read `CLAUDE.md` first. Everything below is
committed and pushed on **dev-1.1.8**; GitHub's Windows build and self-test are green on it.

## 1. The open bug - do this first

**English -> Bangla (or Arabic) -> English leaves the text in a Segoe-UI-looking type instead of Barlow.**
Seen only on Adeeb's Windows PC. It switched through Settings > General > Language (the top-bar picker takes the
same path: `PickLanguage` -> `ApplyLanguage`, `src/Ui/FullView.Lang.cs`). His last screenshot shows the whole
Settings page in the lighter type, after a build that has every fix below.

What the code does now (`src/Ui/Theme.cs`, class `Draw`):
- Font sets are cached by **scale and type** (`SetKey`, `FontKey`). The type is "" for Barlow, "windows" for
  Settings > Text = Windows, or the script's face (Arabic `Segoe UI`, Bangla `Nirmala UI`, Chinese `Microsoft YaHei`).
- Every `Draw.Use(scale)` re-checks the type. The corner widget calls it every second (`AppCtx` ~line 1010,
  screen scale <-> window zoom). `UseLanguageFonts()` is `Use(S)`.
- `PickFamilies()` picks Barlow or Segoe from `Cfg.TextFont`. `Init` builds a set through `Ui()`, which uses
  `LangFamily` for ar/bn/zh.
- On a language change, `Draw.SwapFonts` moves every control's Font object to the same role in the new set. It
  matches by object, not by value, and covers the window, the section tabs kept off-screen and other open windows.
- The self-test "language fonts: ..." passes on Mono and on GitHub's Windows runner. It covers: English -> Arabic
  -> English; two scales; Bangla and back; a chip made in Bangla; Text = Windows and back.

So the logic passes in tests but fails in the real app. **Get evidence before changing code:**
1. Check the settings: `Select-String .\AdeeboMeter.settings -Pattern '^font=|^lang=|^zoom='`.
   If it says `font=windows`, the Segoe look is the user's Text choice, not the bug. Check Settings > General > Text.
2. A new log line was added for exactly this: `fonts: new set|kept set lang=.. text=.. key=.. scale=.. body=<family size>
   btn=.. uifam=.. brand=loaded|none`. Close the app, build, start it, then switch English -> Bangla -> English. Run
   `Select-String .\AdeeboMeter.log -Pattern '^.*fonts:' | Select-Object -Last 20`.
   - `body=Barlow SemiBold` after the switch back, but the page still looks Segoe: the page isn't using `Draw.f*`.
     Look for fonts cached elsewhere, e.g. `Kit`, the Settings canvas, measurement cache keys.
   - `body=Segoe UI` or `Nirmala UI` with `lang=en`: the type key or `PickFamilies` is wrong. Check `UiFam` in the log
     line and `brand=`.
   - `brand=none`: Barlow never loaded (`LoadBrand`), so it was never Barlow.
3. Compare with a fresh start in English (restart, no switch): is the first `fonts:` line Barlow?
4. Fix, add a self-test check that reproduces it, then `build_exe.cmd` (every check must pass on Windows),
   `python3 tools\ci_checks.py`, commit and push to dev-1.1.8.

## 2. What was done today (all on dev-1.1.8)

```
fixes:  tab/chip grey frames (g.Clear) · Processes header strip · memory calm-down
        fonts per scale+type · Settings > Text (Barlow / Segoe UI) · captions relabel from English
        settings import applies language fully · tray fonts · heart moved into Settings
new:    AI assistants (MCP)  AdeeboMeter.exe --mcp  ->  named pipe  ->  running app
```

| Area | Where | Notes |
|---|---|---|
| Grey frames on tabs and chips | `Controls.cs` and 4 others | `FillRectangle` under anti-aliasing half-painted the top and left edges. Now `g.Clear` (11 places). |
| Processes ghost headers | `FullView.cs`, `FullView.Procs.cs` | The header is its own strip `procHead`; it follows `procList.ClientSizeChanged`. |
| Memory warning that never cleared | `Monitor.cs` `MemCalm` | 10-minute calm-down for any amber caused by memory alone. Starts at the first amber, restarts on red, ends under 75% or after 10 min below amber. |
| Fonts | `Theme.cs`, `FullView.Lang.cs`, `Paper.cs`, `FullView.Sports.cs`, `AppCtx.LanguageTick` | See section 1. |
| Settings > General > Text | `FullView.Settings.cs`, `FullView.Zoom.cs` `SetTextFont` | `Cfg.TextFont`, key `font`. The window reopens when it changes. |
| Language switch | `FullView.Lang.cs` `ApplyLanguage` | Fonts, captions (also from English), title, sidebar side, other open windows. The settings import uses it too. |
| Support heart | `FullView.Settings.cs` (under Export/Import), Ctrl+K | Removed from the sidebar, along with the glow code. |
| AI assistants (MCP) | `src/Mcp.cs`, `AppCtx.WireMcp`, `FullView.Remote.cs` `McpCatalog` | See below. |

Two senior review rounds (a tester and an independent reviewer, twice) were done. All their findings are fixed.
Still open from them, low priority:
- The stream overlay keeps its own fonts in Bangla and Chinese until it's reopened.
- These need a look on Windows: tabs and chips without frames, the Processes header with a scroll bar, the
  Settings heart row in Arabic, and the phone page.

## 3. AI assistants (MCP) - how it works

- `AdeeboMeter.exe --mcp`: an MCP server over stdin/stdout with no window. It forwards each question to the
  running app through the pipe `AdeeboMeter.mcp.<user SID>`, which only this Windows user can open. No network
  port, no admin rights.
- **Settings > General > AI assistants**: Off (default) / Look / Look and run checks / Act. `Cfg.McpLevel`, key `mcp`.
  Turning it on copies the Claude Desktop setup text to the clipboard.
- **Ask before acting** (shown only at Act): In the window / Pop-up / Don't ask. `Cfg.McpAsk`, key `mcpask`.
  - The pop-up is the one exception in `CLAUDE.md`'s no-pop-up rule.
  - "Don't ask" has a warning in Settings and a confirmation card.
  - Approval cards default to No, and no answer within 60 s counts as No.
- **Tools** (`Mcp.Tools`; the 4th column is the level each one needs):
  - Look: `status`, `pc_report`, `recent_events`, `my_internet`, `history_day`, `list_checks`.
  - Look and run checks: `whats_wrong`, `where_is_the_break`, `check_destination`, `run_check` (the ~140
    Toolbox checks the phone may run, through the same `RemoteOk` gate, in the hidden runner view).
  - Act: `flush_dns`, `pin_destination`, `unpin_destination`.
- **Limits**: 30 questions a minute, 3 heavy checks per 10 minutes, one check at a time, 6 minutes per check.
- **Not done yet**: Packet Journey (it needs a capture; starting one would be a new Act tool). Renewing the IP
  address is left out because it needs admin rights.
- **To test with Claude Desktop**: set Look, paste the clipboard into `claude_desktop_config.json`, restart Claude
  Desktop, ask "How's my internet?". The config looks like
  `{"mcpServers": {"adeebometer": {"command": "C:\\Users\\ahasa\\AdeeboMeter\\AdeeboMeter.exe", "args": ["--mcp"]}}}`.
  If AdeeboMeter gets installed elsewhere, copy the setup again from the installed copy.

## 4. Still pending (from earlier)

- IDEA-002 (design and mockups first) and IDEA-004 (the soak and tab-switch tests).
- Memory budget: `CLAUDE.md` says 99 MB (changed by the ProjectONE session), but IDEA-003's target was 64 MB.
  Adeeb hasn't decided. The measured widget alone is about 37 MB, so either passes.
- The `PLAN-1.1.8.md` "Saturday 5 Dec - fix order" list.

## 5. Commands

```powershell
cd C:\Users\ahasa\AdeeboMeter
Get-Process AdeeboMeter -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 2
git pull origin dev-1.1.8
git --no-pager log --oneline -3
.\build_exe.cmd
Select-String -Path .\AdeeboMeter-selftest.txt -Pattern "^FAIL" -CaseSensitive
.\AdeeboMeter.exe
```

Adeeb's `git` output sometimes doesn't show in PowerShell; `--no-pager` helps. A self-test timing failure right after
a build (a page drawing in 54 ms against a 50 ms limit) was noise; rerun `.\AdeeboMeter.exe --selftest` on an idle PC.
