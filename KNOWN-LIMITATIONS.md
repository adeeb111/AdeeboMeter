# Known limitations of 1.1.9

What this version doesn't do well yet, or what wasn't tested, and what you can do.

## Doesn't always get it right
- **Finding the cause:** with a real fault, the diagnosis isn't always right yet. In our last fault test it named the right cause in 12 of 16 clear faults (75%; our goal is 90%) and raised a false alarm in 2 of 9 healthy periods (22%; our goal is under 5%). No wrong answer was marked as sure. The same cases again on the finished version, one of them left out because the test itself was faulty: 11 of 15 right (73%), 1 false alarm in 9, and one wrong "All quiet" marked as sure while name lookups (DNS) failed on and off. A driver problem can hide a second drive that is full or busy. After several faults close together, an outage can be shown as starting earlier than it did. It is weakest at a busy second drive, and at 10-20% packet loss in its first minutes. Open the evidence under the answer, and run Check again before you call your provider.
- **Windows warnings:** Microsoft Defender's machine-learning check flagged unsigned test builds. Download only from adeebometer.com or the GitHub release, and check that the file is signed by Open Source Developer MdAhasanul Adeeb Khan. If yours is flagged, don't switch Defender off; report it to us.
- **Checking where a file came from:** GitHub's build proof (`gh attestation verify`) works on the file as GitHub built it, not on the signed one you download. Compare the SHA-256 with the release page and look at the signature instead.
- **Ask:** a pilot, English only, and it needs Microsoft's WebView2 Runtime. If it doesn't open, use the search (Ctrl+K) or the Toolbox.
- **A router or line that stops answering ping:** it can be shown as a problem while everything works. If pages open normally, ignore it.
- **Name lookups on Home:** the number is an average, so it can lag about a minute behind a sudden slowdown.
- **Memory with a screen reader:** in normal use the window peaked at 65-79 MB in our tests (95 MB on one real PC, then back to 82), and 67-71 MB five minutes after closing it (our goal there is 64). When a screen reader or another program reads its pages, it went up to 125 MB, over our own 99 MB limit. Close the window when you are done with it.
- **Packet loss on networks that block ping:** the internet check uses a connection there, which resends what is lost by itself. When several checks take about a second longer than usual, AdeeboMeter says packets may be getting lost. It can't measure how many, so the loss figure counts only checks that never got through.
- **Opening about 50 Toolbox tools in a row:** memory reached 120 MB in one test, over the 99 MB limit. The test read the window all the time, as a screen reader does, so it isn't known how much is the tools alone. Accepted for 1.1.9.
- **The long test can fail on drawing objects:** opening all 254 tools a second time left 0 to 8 more than the first time (the test allows 5). Windows allows 10,000.
- **During a PC diagnosis on a very busy PC:** the window can stand still for a moment.
- **200% scaling on a small screen:** at 1600 pixels wide, the View button covers part of the Language button. Use 175% or a wider screen.
- **Recording switched off:** the AI page and its answers still show those minutes until you close AdeeboMeter; they are never saved.
- **The terminal from PowerShell:** `AdeeboMeter.exe ... > file` writes an empty file; use `| Out-String` instead. Errors come on the normal output.
- **Kept answers:** a page can open with an answer from earlier today or yesterday. Look at its time, and press Check again for a live one.
- **Connections:** very short connections can be missed, and where UDP and QUIC traffic goes isn't shown. For a full record, use a live capture with Wireshark.
- **Theory of Everything:** the PDF and the website slides still describe 1.1.8. For what is new, read What's new.

## Not tested on the real thing
- **A headset in a real call:** if the headset check doesn't match what you hear, trust your ears and tell us.
- **USB 3 in a slow port:** if the full-speed check says a port is slow, try another port before you buy anything.
- **The charger check:** if it says your charger is weak, compare the watts printed on it with what your laptop needs.
- **Walk my home in three rooms:** walk the same route twice, and believe a weak room only if it is weak both times.
- **An installed Microsoft Store copy:** if something is wrong there, use the zip from the release page.
- **A real phone:** if the phone page looks or acts wrong, use the full window on the PC.
- **A work PC in a domain:** company rules can block parts of it. Ask your IT team first, and try it on one PC.
- **72 hours without a stop:** if it gets slow or uses more memory after days, close it from the tray and start it again, then tell us.

Report a problem: <https://github.com/adeeb111/AdeeboMeter/issues/new/choose>
