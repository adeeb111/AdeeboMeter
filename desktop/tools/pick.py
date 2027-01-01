# pick.py <folder>: the list of tools and a few small helpers, taken as they are from the Windows app's window code (src/Ui) - one list, one text, both systems
import re, sys
out, ui = sys.argv[1], '../../src/Ui/'
use = 'using System; using System.Collections.Generic; using System.Drawing; using System.Globalization; using System.IO; using System.Linq; using System.Net; using System.Text; using System.Text.RegularExpressions; using System.Threading.Tasks;\n'
def lines(f): return open(ui + f, encoding='utf-8-sig').read().replace('\r\n', '\n').split('\n')
def block(L, key):
    n = [i for i, l in enumerate(L) if key in l]
    if not n: sys.exit('pick.py: not found any more: ' + key)
    i = n[0]; r = [L[i]]
    if L[i + 1].strip() == '{':
        j = i + 1
        while L[j] != '        }': r.append(L[j]); j += 1
        r.append(L[j])
    return r
T = lines('FullView.Toolbox.cs'); a = [i for i, l in enumerate(T) if l.strip() == 'List<Tool> tools;'][0]; b = [i for i, l in enumerate(T) if 'readonly HashSet<string> LabExempt' in l][0]
body = [l for l in T[a:b + 1]] + [l for l in T if 'sealed class Tool {' in l or 'const string SnmpIn' in l]
for k in ('static List<string[]> OnlineOff()', 'static List<string[]> Bad(string msg)', 'static string Host(string s)', 'static string[] Row5(', 'static string IperfOpts(', 'static bool SecretInput('): body += block(T, k)
for f, ks in (('FullView.Export.cs', ('internal static void WriteSafe(string path, string text, bool bom)', 'internal static string ShareCell(', 'internal static string Cv(', 'UrlTail =', 'CsvSpecial =', 'char CsvSep ')), ('FullView.Search.cs', ('internal static int EditDist(',)), ('FullView.Apps.cs', ('internal static string AppKey(',)), ('FullView.MyApps.cs', ('internal static string StartupShown(',)), ('FullView.Walk.cs', ('internal static DestResult WalkSample()',))):
    for k in ks: body += block(lines(f), k)
W = lines('SpeedWidget.cs'); draw = []
for k in ('public static string Rate(double mbps, bool unit)', 'public static string Pair(double down', 'static string Unit(double mbps)', 'static double Num('): draw += block(W, k)
open(out + '/Picked.cs', 'w', encoding='utf-8').write(use + 'namespace AdeeboMeter\n{\n    sealed partial class FullView\n    {\n' + '\n'.join(body) + '\n    }\n    static partial class Draw\n    {\n' + '\n'.join(draw) + '\n    }\n}\n')
# what the window reads of this PC (../Here.cs, ../Deep.cs), for "every check at once": src has a Here of its own, so this one gets another name
for f in ('Here', 'Deep'): open(sys.argv[1] + '/' + f + 'Pc.cs', 'w', encoding='utf-8').write(re.sub(r'\bHere\b', 'HerePc', open('../' + f + '.cs', encoding='utf-8-sig').read()))
