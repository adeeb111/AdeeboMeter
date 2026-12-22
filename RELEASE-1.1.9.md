# Releasing 1.1.9 - what you do, in order

**Why not the 1.1.8 way.** Then, the release was published first and signed after: the unsigned files were public from GitHub's
upload until signing ended. For 1.1.9 the files go into a **draft**, are signed there, and are published last. No script changes.

```
your OK -> trial run -> tag -> draft + GitHub build -> YOU sign -> YOU check + scan -> YOU send to Microsoft
                                                                                              |
                                       winget, Store <- website (main) <- YOU publish <-------+
```

| At this moment | The public can get |
|---|---|
| Now, and after every push to dev | The source. GitHub also keeps the unsigned test builds under Actions > Artifacts, for anyone signed in to GitHub |
| After the tag | The same, plus GitHub's own source zip of the tag. The website and "latest release" still say 1.1.8 |
| Draft, before and after signing | Nothing new on the release page: only people who can write to the repository see a draft |
| After Publish | The signed files. The app's weekly check and the website's download window start to offer 1.1.9 |
| After main is updated | The new website |

## Steps

1. **You:** say OK, after your own test.
2. **Claude: trial run, before the tag.** The first release run failed for 1.1.7 and for 1.1.8, and a `v*` tag can't be moved or deleted here.
   Push the commit to dev-1.1.9, then `gh workflow run build.yml --ref dev-1.1.9 -f tag=dev-1.1.9`. The **build** job (self-test and
   deep test; the whole 1.1.8 run took about 25 minutes) must be green. The **release** job then stops on purpose with "not a release tag"; it uploads nothing to a release.
3. **Claude: tag, draft, build.** Same commit, nothing added:
   ```
   git tag v1.1.9 <commit>
   git push origin v1.1.9
   gh release create v1.1.9 -R adeeb111/AdeeboMeter --draft --verify-tag --title "AdeeboMeter 1.1.9" --notes "Being prepared"
   gh workflow run build.yml -R adeeb111/AdeeboMeter --ref v1.1.9 -f tag=v1.1.9
   ```
   Wait until the run is green and the draft has 4 files. Don't publish, and don't update main yet: main is the live website.
4. **You: sign.** Open SimplySign Desktop and log in with the code from the phone app. In the repository folder:
   `powershell -ExecutionPolicy Bypass -File tools\finish-release.ps1 1.1.9`
   It must end with "Done: v1.1.9 is signed". It works on the draft and leaves it a draft.
5. **You: check the signature** of the copy it downloaded back:
   ```
   $f = "$env:TEMP\adeebometer-release-1.1.9\check\AdeeboMeter.exe"
   Get-AuthenticodeSignature $f | Format-List Status, SignerCertificate, TimeStamperCertificate
   Get-FileHash $f
   ```
   Status is `Valid`, the signer is Open Source Developer MdAhasanul Adeeb Khan, a time stamp is there, and the hash is the one in the draft's notes.
6. **You: scan that file.** Windows Security > Virus & threat protection > Check for updates. Then right-click the file > Scan with
   Microsoft Defender. Found something: don't publish; note the exact name and go to step 7. Found nothing is good, but not a promise:
   another PC can still get a different answer from Microsoft's cloud.
7. **You: send the same file to Microsoft:** <https://www.microsoft.com/en-us/wdsi/filesubmission>, choose **Software developer**. Sign in, so you
   can follow it at <https://www.microsoft.com/wdsi/submissionhistory>. The fields are below.
8. **You: decide and publish.** Safest is to wait for Microsoft's answer ("Closed"); it can take days. Then:
   `gh release edit v1.1.9 -R adeeb111/AdeeboMeter --draft=false --latest`
   GitHub builds once more and leaves your signed files alone. Its "Discovery consistency" check goes red until step 9; run it again after.
9. **Claude, when you say "publish the website":** `git fetch origin`, then `git push origin "v1.1.9^{commit}:refs/heads/main"`. This puts all of the new
   website live. If it is refused, main got a commit in between: stop and look. Then open adeebometer.com and press Download.
10. **You, after that:** send `%TEMP%\adeebometer-release-1.1.9\out\winget\1.1.9` to microsoft/winget-pkgs. For the Store, download
    **AdeeboMeter-store** from step 3's run and upload it in Partner Center (Microsoft signs that one).

## Microsoft's form

Read on the page and on [Microsoft's guide](https://learn.microsoft.com/en-us/defender-xdr/submission-guide), 22 Dec 2026. What you see may differ a little by customer type.

| Field | Put |
|---|---|
| Microsoft security product | Microsoft Defender Antivirus for your Windows (pick it from the list) |
| Company name | Your name, as on the certificate |
| File (50 MB at most) | The `check\AdeeboMeter.exe` from step 5, not a zip |
| What do you believe this file is? | Incorrectly detected as malware/malicious |
| Detection name | `Program:Win32/Contebrew.A!ml` |
| Definition version | Windows Security > Virus & threat protection > Protection updates |
| Submission priority | Medium. The page keeps High for active malware emergencies |
| Additional information | The text below (English, 1,900 characters at most) |

You accept Microsoft's terms and do the "I'm human" check yourself. If you disagree with the answer, use the developer contact form that comes with the result.

**Paste this.** Keep one of the two lines in brackets, whichever is true after step 6:

```
I am the developer of AdeeboMeter, a free, open-source network and PC monitor for Windows 10 and 11. It tells home users whether a problem is their PC, Wi-Fi, router or internet provider.

Unsigned test builds of version 1.1.9 were detected as Program:Win32/Contebrew.A!ml. I believe this is an incorrect detection. The attached file is the release build, code-signed by Open Source Developer MdAhasanul Adeeb Khan (Certum) and timestamped.
[This signed file is also detected on my PC.]
[This signed file is not detected on my PC; please confirm its status.]

What may look unusual, and why it is there:
- One exe that installs itself for the current user in %LOCALAPPDATA%\Programs\AdeeboMeter. No administrator rights.
- It can start with Windows through the current user's Run key. The user can turn this off, and uninstall in Settings > Apps.
- It reads the list of processes, connections, Wi-Fi details and Windows counters to show them to the user.
- It pings the router and one internet address and does DNS lookups to measure the connection. Tools the user starts contact the address the user typed.
- Compressed resources inside the exe are its texts, fonts and help pages.

It has no telemetry, ads or account and installs no other software. It does not record the keyboard: it asks Windows whether Esc or a mouse button is held only to handle its own windows. Links to AI assistants are off until the user turns them on.

Source code (GPL-3.0): https://github.com/adeeb111/AdeeboMeter
Website and privacy policy: https://adeebometer.com
The release is built from that source by GitHub Actions, then signed.
```

## If something goes wrong

- **Trial run fails:** nothing is public. Fix, push, run it again.
- **The run in step 3 fails:** the tag stays. A chance failure: run it again. A real bug: the next number, 1.1.10.
- **SimplySign stops half way:** log in again and run step 4 again.
- **A problem after publishing:** `gh release edit v1.1.9 -R adeeb111/AdeeboMeter --draft` hides it again; 1.1.8 becomes the latest.
