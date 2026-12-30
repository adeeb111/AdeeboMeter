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
