"""Runs as a standard account: starts the program, asks everything, and what Windows itself refuses this account."""
import json, os, subprocess, time
D = os.path.dirname(os.path.abspath(__file__)); O = D + r"\out"; run = lambda c, t=120: subprocess.run(c, capture_output=True, timeout=t).stdout.decode("utf8", "replace").strip()
p = subprocess.Popen([D + r"\AdeeboMeter.exe"], cwd=D); time.sleep(45); r = {"who": run(["whoami", "/groups"]) if p.poll() is None else "ended", "answers": {}, "windows": {}}
for n, a in json.load(open(D + r"\asks.json")):
    x = subprocess.run([D + r"\AdeeboMeter.exe", "--tool", n] + ["%s=%s" % i for i in a.items()], capture_output=True, timeout=200); t = x.stdout.decode("utf8", "replace").strip()
    if x.returncode == 3 and "limit" in t[:200].lower(): time.sleep(62); x = subprocess.run([D + r"\AdeeboMeter.exe", "--tool", n] + ["%s=%s" % i for i in a.items()], capture_output=True, timeout=200); t = x.stdout.decode("utf8", "replace").strip()
    r["answers"][n + " " + json.dumps(a)] = "[exit %d] %s" % (x.returncode, t); json.dump(r, open(O + r"\answers.json", "w", encoding="utf8"), indent=1, ensure_ascii=False)
for k, c in {"disk health": "Get-PhysicalDisk | Get-StorageReliabilityCounter | select Temperature,Wear | fl", "security log": "Get-WinEvent -LogName Security -MaxEvents 1", "bitlocker": "Get-BitLockerVolume C:", "minidumps": "Get-ChildItem C:\\Windows\\Minidump", "tpm": "Get-Tpm"}.items():
    x = subprocess.run(["powershell", "-NoProfile", "-Command", c], capture_output=True, timeout=90); r["windows"][k] = (x.stdout + x.stderr).decode("utf8", "replace").strip()[:300]
json.dump(r, open(O + r"\answers.json", "w", encoding="utf8"), indent=1, ensure_ascii=False); p.kill()
