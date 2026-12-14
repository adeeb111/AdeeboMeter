# AdeeboMeter 1.1.9 - plan

Started 6 Dec 2026, after 1.1.8 shipped. Branch: **dev-1.1.9**.

## To fix
- [ ] **Terminal (AdeeboShell): "--------" like marks show up when you type something** (Adeeb, 6 Dec, 1.1.8).
  Not reproduced yet - needs a screenshot, or what was typed and whether the marks show while typing or after Enter.
  - Looked at so far: the page is clean before typing (1.1.8, 125% scale, English, light theme). No code prints a dashed
    line while you type; only some commands' output has dashes (`diff`, the ping summary, the certificate output).
  - The input line repainted on its own (what the cursor blink does) matched a full repaint off-screen, Cascadia Mono and
    Consolas, with the window not focused. Not tested: the focused cursor (the green block and its glow), real key presses,
    and the website's Terminal playground (`docs/shell.html`).
  - Code: `src/Ui/TermView.cs` (`OnPaint`, `InvalidateCaret`), `src/Ui/FullView.Shell.cs` (`ShChar`).
  - Add a self-test check with the fix.
