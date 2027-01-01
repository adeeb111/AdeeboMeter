# pick-learn.py <folder>: the pictures of the lessons, taken as they are from the Windows app's window code (src/Ui) - one drawing, both systems
import sys
ui = '../src/Ui/'
def lines(f): return open(ui + f, encoding='utf-8-sig').read().replace('\r\n', '\n').split('\n')
def block(L, key):
    n = [i for i, l in enumerate(L) if key in l]
    if not n: sys.exit('pick-learn.py: not found any more: ' + key)
    i = n[0]; r = [L[i]]
    if L[i + 1].strip() == '{':
        j = i + 1
        while L[j] != '        }': r.append(L[j]); j += 1
        r.append(L[j])
    return r
T = lines('FullView.Travel.cs'); M = lines('FullView.Money.cs')
V = lines('FullView.Visuals.cs'); K = lines('FullView.CalcVisuals.cs'); C3 = open('../src/Checks/Calc3.cs', encoding='utf-8-sig').read().replace('\r\n', '\n').split('\n')
body = [l for l in V if 'static readonly Color VPurple' in l] + block(V, 'static void VArrow(') + block(K, 'static void VText(Graphics') + block(K, 'static void VTextC(Graphics') + block(T, 'static float DrawLadder(') + block(T, 'static float DrawKnowledgeLadder(') + block(M, 'static float MoneyPic(')
s = '\n'.join(body).replace('static float ', 'internal static float ').replace(', Control host,', ', object host,')
open(sys.argv[1] + '/LessonArt.cs', 'w', encoding='utf-8').write('using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Globalization; using System.Linq;\nnamespace AdeeboMeter\n{\n    static class LessonArt\n    {\n        static float S { get { return Draw.S; } }\n        static readonly AdjustableArrowCap Cap45 = new AdjustableArrowCap(4, 5);\n' + s + '\n    }\n    static class Calc\n    {\n' + '\n'.join(block(C3, 'static double[] Compound(')) + '\n    }\n}\n')

# ---------- "The whole journey" of Check a destination: its steps, its bits and its picture are the Windows app's own. What reads the PC stays out: the tools program does that
def text(f): return open('../src/' + f, encoding='utf-8-sig').read().replace('\r\n', '\n')
def once(s, a, b):
    if s.count(a) != 1: sys.exit('pick-learn.py: changed in src: ' + a)
    return s.replace(a, b)
def without(s, *keys):
    L = s.split('\n')
    for k in keys:
        b = block(L, k); i = next(i for i in range(len(L)) if L[i:i + len(b)] == b); del L[i:i + len(b)]
    return '\n'.join(L)
def rows(s, key):   # a table of more than one line, or a line
    L = s.split('\n'); i = next((i for i, l in enumerate(L) if key in l), -1)
    if i < 0: sys.exit('pick-learn.py: not found any more: ' + key)
    return L[i:i + 1] if L[i + 1].strip() != '{' else L[i:next(j for j in range(i, len(L)) if L[j] == '        };') + 1]
def some(f, *keys): L = text(f).split('\n'); return [x for k in keys for x in block(L, k)]
P = once(without(text('Checks/PacketWalk.cs'), 'public static Facts Read(', 'public static void Place(DestResult d)'), 'var s = Build(d); return', 'var s = Whole.Words(Build(d)); return')
P = once(P, '#if LINUX\n            64;\n#else\n            128;\n#endif', '            64;')   # this program is built without LINUX
P = once(P, '(Cfg.WeatherPlace ?? "")', '""')   # the window knows no place of yours: the map begins at the first city a router names
open(sys.argv[1] + '/PacketWalk.cs', 'w', encoding='utf-8').write(P)
open(sys.argv[1] + '/WalkView.cs', 'w', encoding='utf-8').write(once(text('Ui/FullView.Walk.cs'), 'me == null ? L.T("Pick your place in Weather to see yourself here.") : ', ''))
D = text('Checks/DestCheck.cs'); W = text('Labs/WorldPath.cs'); D0 = D.split('\n'); i = next(i for i, l in enumerate(D0) if l == '    sealed class DestResult'); result = D0[i:D0.index('    }', i) + 1]
def cls(name, body): return ['    static partial class ' + name, '    {'] + body + ['    }']
all = result + cls('DestCheck', rows(D, 'static readonly string[][] Carriers =') + rows(D, 'static readonly string[] TwoLevel =') + some('Checks/DestCheck.cs', 'public static string OwnerOf(', 'public static string Kind(') + ['        internal static bool Tls13Client() { return true; }   /* OpenSSL has it */'])
all += cls('WorldPath', rows(W, 'public sealed class City {') + rows(W, 'static Dictionary<string, City> codes, names;') + rows(W, 'NotPlaces =') + rows(W, 'public sealed class H {') + some('Labs/WorldPath.cs', 'static void Cities()', 'public static City FromHostName(', 'public static double Km(', 'public static bool Possible('))
all += cls('Online', some('Checks/Online.cs', 'public static bool Shareable(')) + cls('Watch', some('Brain/Watch.cs', 'public static bool IsPublic(')) + cls('IspReport', some('Checks/IspReport.cs', 'public static bool Private(IPAddress a)')) + cls('Routes', rows(text('Checks/Tools.cs'), 'public sealed class R {') + rows(text('Checks/Tools.cs'), 'public static string Ip(uint v)')) + cls('Program', some('Program.cs', 'public static string Plain(string t)'))
open(sys.argv[1] + '/Walked.cs', 'w', encoding='utf-8').write('using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Net; using System.Net.Sockets; using System.Text.RegularExpressions;\nnamespace AdeeboMeter\n{\n' + '\n'.join(all) + '\n}\n')
