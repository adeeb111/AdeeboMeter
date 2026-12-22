"""The same deep test a second time on its own machine: does a small GDI growth come back?"""
import runpy
runpy.run_path("deeptest.py", run_name="__main__")
