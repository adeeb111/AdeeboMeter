# the .NET numbers Windows itself publishes for a process (performance object ".NET CLR Memory"); nothing is attached to the program
import win32pdh
NAMES = {'heap_mb': '# Bytes in all Heaps', 'committed_mb': '# Total committed Bytes', 'large_mb': 'Large Object Heap size', 'gen2_mb': 'Gen 2 heap size', 'gen2_count': '# Gen 2 Collections'}
def clr(instance):
    win32pdh.EnumObjects(None, None, win32pdh.PERF_DETAIL_WIZARD, True); q = win32pdh.OpenQuery()
    try:
        c = {k: win32pdh.AddEnglishCounter(q, f'\\.NET CLR Memory({instance})\\{n}') for k, n in NAMES.items()}; win32pdh.CollectQueryData(q); v = {}
        for k, h in c.items(): x = win32pdh.GetFormattedCounterValue(h, win32pdh.PDH_FMT_LARGE)[1]; v[k] = round(x / 1048576, 2) if k.endswith('_mb') else x
        return v
    except Exception as e: return {'clr_error': repr(e)[:200]}
    finally: win32pdh.CloseQuery(q)
