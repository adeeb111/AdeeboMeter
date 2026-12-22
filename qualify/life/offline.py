"""8. No network: twice, while it runs and from the start. What can't be measured is unknown, never 0 or fine."""
from life import *
ASK = [("status", {}), ("my_internet", {}), ("whats_wrong", {}), ("where_is_the_break", {}), ("hardware_now", {}), ("gpu_now", {}), ("agents", {}), ("agent_passport", {}), ("workload_plan", {}), ("readiness", {}), ("snapshot", {}), ("networks", {}), ("compare", {"metric": "internet_ms"}), ("compare", {"metric": "cpu"}), ("devices_and_drivers", {}), ("security_events", {}), ("pc_report", {}), ("diagnose", {"family": "pc"}), ("diagnose", {"family": "net"})] + [("run_check", {"id": i}) for i in ("disk", "pressure", "crash", "bsod", "pcsecure", "drivers", "winupdate", "svcfail", "startup", "endurance", "gateway", "dupip", "pcwhy", "events", "speedtest", "mtu")]
guards = []
def cable(on):
    if on: return ps("Get-NetAdapter -Physical | Enable-NetAdapter -Confirm:$false; Start-Sleep 25; Test-NetConnection 1.1.1.1 -Port 443 -InformationLevel Quiet")
    for p in guards: p.kill()   # the earlier safety switch
    guards.append(subprocess.Popen(["powershell", "-NoProfile", "-Command", "Start-Sleep 230; Get-NetAdapter -Physical | Enable-NetAdapter -Confirm:$false"])); return ps("Get-NetAdapter -Physical | Disable-NetAdapter -Confirm:$false; Get-NetAdapter | select Name,Status | ft")
OFF = [ASK[i] for i in (0, 1, 2, 3, 9, 10, 11, 12, 8)] + [("run_check", {"id": i}) for i in ("gateway", "speedtest", "mtu", "dupip")]
def offline():
    """twice under 4 minutes: GitHub gives up a machine it can't reach for longer"""
    A = App(r"C:\amq\offline"); A.start(45)
    try:
        note("adapters off", cable(False)); time.sleep(60); r = A.answers("offline", OFF); [(A.open(p), time.sleep(2), shot("offline-" + n)) for n, p in (("home", ["Home"]), ("traffic", ["My Internet", "(Internet traffic|Traffic)"]), ("break", ["My Internet", "(Where's the break\\?|Break)"]))]
    finally: note("adapters on", cable(True))
    A.quit(); time.sleep(70)
    try:
        note("adapters off again", cable(False)); A.start(60); r2 = A.answers("offline-from-the-start", OFF); A.open(["Home"]); time.sleep(2); shot("offline-started-home")
    finally: note("adapters on again", cable(True))
    A.quit()
    for tag, x in (("offline", r), ("started offline", r2)):
        s = x["snapshot"]; m = json.loads(s.split("] ", 1)[1]).get("measures", {}); check(tag + ": a snapshot's internet numbers", "none, or 100 % lost; never 0 ms or 0 % lost", m, not any(v == 0 for k, v in m.items() if re.search("internet|dns|router", k)))
        check(tag + ": status says there is no connection", "offline / no connection", x["status"][:900], '"offline":true' in x["status"])
        note(tag + ": what's wrong", x["whats_wrong"][:1200])
part(offline); finish()
