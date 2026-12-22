"""The short Agent Check for a last build: access off, level Look, the approval card, a snapshot after a restart, the program closed.
What it leaves out is in mcp_main.py and counts as not tested on that build."""
import os, runpy
os.environ["AMQ_SHORT"] = "access off|level Look|checks run|approval card|command line|snapshot after a restart|program closed"
runpy.run_path("mcp_main.py", run_name="__main__")
