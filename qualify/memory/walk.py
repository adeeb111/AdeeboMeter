# Reads every element of one program's windows through UI Automation, again and again, until the program ends (used by probe.cs)
import sys, time, psutil
from pywinauto import Desktop
pid = int(sys.argv[1])
while psutil.pid_exists(pid):
    try:
        for w in Desktop(backend='uia').windows(process=pid):
            for c in w.descendants(): c.element_info.name; c.element_info.control_type; c.element_info.rectangle
    except Exception: pass
    time.sleep(.5)
