#!/usr/bin/env python3
"""Builds the home page's "Check something now" block into the 6 language home pages and adds its texts to
locale-messages.js. Run again after editing: it replaces the block between the markers."""
import json, os, re, html, sys
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'docs')
LANGS = ['en', 'fr', 'es', 'ar', 'bn', 'zh']

# new texts: English -> fr, es, ar, bn, zh
NEW = {
 "USE IT HERE · NOTHING TO INSTALL": ["ICI MÊME · RIEN À INSTALLER", "AQUÍ MISMO · NADA QUE INSTALAR", "هنا مباشرة · لا شيء للتثبيت", "এখানেই · কিছু ইনস্টল করতে হবে না", "就在这里 · 无需安装"],
 "Check something now.": ["Vérifiez quelque chose maintenant.", "Comprueba algo ahora.", "افحص شيئًا الآن.", "এখনই কিছু যাচাই করুন।", "现在就查一查。"],
 "delay · steadiness": ["délai · stabilité", "retardo · estabilidad", "التأخير · الثبات", "দেরি · স্থিরতা", "延迟 · 稳定性"],
 "download · upload": ["réception · envoi", "descarga · subida", "التنزيل · الرفع", "ডাউনলোড · আপলোড", "下载 · 上传"],
 "for me or everyone": ["pour moi ou pour tous", "para mí o para todos", "عندي أم عند الجميع", "শুধু আমার, নাকি সবার", "只是我，还是所有人"],
 "cafés · hotels": ["cafés · hôtels", "cafeterías · hoteles", "المقاهي · الفنادق", "ক্যাফে · হোটেল", "咖啡馆 · 酒店"],
 "what sites see": ["ce que voient les sites", "lo que ven los sitios", "ما تراه المواقع", "সাইটগুলো কী দেখে", "网站能看到什么"],
 "IP · provider": ["IP · fournisseur", "IP · proveedor", "IP · المزوّد", "IP · প্রোভাইডার", "IP · 运营商"],
 "status · redirects": ["état · redirections", "estado · redirecciones", "الحالة · التحويلات", "স্ট্যাটাস · রিডাইরেক্ট", "状态 · 重定向"],
 "Scores, weather, markets": ["Scores, météo, marchés", "Resultados, tiempo, mercados", "النتائج والطقس والأسواق", "স্কোর, আবহাওয়া, বাজার", "比分、天气、市场"],
 "kept on this device": ["gardé sur cet appareil", "guardado en este dispositivo", "محفوظ على هذا الجهاز", "এই ডিভাইসেই রাখা", "仅保存在此设备"],
 "Each check you run here adds to it.": ["Chaque vérification faite ici s’y ajoute.", "Cada comprobación que hagas aquí se suma.", "كل فحص تجريه هنا يُضاف إليه.", "এখানে চালানো প্রতিটি চেক এতে যোগ হয়।", "你在这里做的每次检查都会记入。"],
 "Learn & play": ["Apprendre et jouer", "Aprende y juega", "تعلّم والعب", "শিখুন ও খেলুন", "学习与游戏"],
 "Today's lesson": ["Leçon du jour", "Lección del día", "درس اليوم", "আজকের পাঠ", "今日一课"],
 "All lessons": ["Toutes les leçons", "Todas las lecciones", "كل الدروس", "সব পাঠ", "全部课程"],
 "Common problems": ["Problèmes courants", "Problemas comunes", "مشكلات شائعة", "সাধারণ সমস্যা", "常见问题"],
 "A browser sees only so much.": ["Un navigateur ne voit pas tout.", "Un navegador no lo ve todo.", "المتصفح لا يرى كل شيء.", "ব্রাউজার সব দেখতে পায় না।", "浏览器能看到的有限。"],
 "Wi-Fi signal, each hop, what slows your PC - that's the PC app.": ["Signal Wi-Fi, chaque saut, ce qui ralentit votre PC - c’est l’app PC.", "Señal Wi-Fi, cada salto, lo que frena tu PC: eso es la app para PC.", "إشارة Wi-Fi وكل قفزة وما يبطئ حاسوبك - هذا عمل تطبيق الحاسوب.", "Wi-Fi সিগন্যাল, প্রতিটি হপ, পিসি কেন ধীর - সেটা পিসি অ্যাপের কাজ।", "Wi-Fi 信号、每一跳、是什么拖慢了电脑 - 这些交给电脑版。"],
}
# the Arabic tool name was a word-for-word miss ("is it below"); fixed here for the app too
FIX = {"ar": {"Is it down or just me?": "هل الموقع متوقف أم المشكلة عندي؟"}}

SVG = {
 'conn': '<path d="M3 12h4l3-8 4 16 3-8h4"/>',
 'speed': '<path d="M5 18a8 8 0 1 1 14 0"/><path d="M12 14l4-5"/>',
 'down': '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18"/>',
 'wifi': '<path d="M2 9a15 15 0 0 1 20 0M5 13a10 10 0 0 1 14 0M8.5 16.5a5 5 0 0 1 7 0"/><circle cx="12" cy="20" r="1"/>',
 'vpn': '<path d="M12 3l7 3v5c0 4.5-3 8-7 10-4-2-7-5.5-7-10V6z"/>',
 'dns': '<path d="M4 6h16M4 12h10M4 18h6"/>',
 'who': '<circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/>',
 'site': '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18M8 4v5"/>',
 'oil': '<path d="M12 3c3 4 6 7 6 11a6 6 0 0 1-12 0c0-4 3-7 6-11z"/>',
 'all': '<path d="M3 17l6-6 4 4 8-8"/>',
 'ball': '<circle cx="12" cy="12" r="9"/><path d="M12 7l4 3-1.5 4.5h-5L8 10z"/>',
 'book': '<path d="M4 5h7a3 3 0 0 1 3 3v12a2 2 0 0 0-2-2H4zM20 5h-4a3 3 0 0 0-3 3v12"/>',
 'shelf': '<path d="M4 4v16M9 4v16M14 5l5 15"/>',
 'game': '<rect x="3" y="8" width="18" height="10" rx="5"/><path d="M8 13h3M9.5 11.5v3M15 12h.01M17 14h.01"/>',
 'pc': '<rect x="3" y="4" width="18" height="12" rx="2"/><path d="M8 20h8M12 16v4"/>',
}
def svg(k): return '<svg viewBox="0 0 24 24" aria-hidden="true">' + SVG[k] + '</svg>'

# the first 4 are the ones a phone shows
TILES = [('phone', 'conn', 'My connection', 'delay · steadiness'), ('speed', 'speed', 'Speed test', 'download · upload'),
         ('isdown', 'down', 'Is it down or just me?', 'for me or everyone'), ('wifisafe', 'wifi', 'Is this Wi-Fi safe?', 'cafés · hotels'),
         ('vpnleak', 'vpn', 'VPN leak check', 'what sites see'), ('fastdns', 'dns', 'Fastest DNS', None),
         ('who', 'who', 'Who carries my connection?', 'IP · provider'), ('site', 'site', 'A website from outside', 'status · redirects')]

def messages():
    src = open(os.path.join(D, 'locale-messages.js'), encoding='utf-8').read()
    out = {}
    for l in LANGS[1:]:
        i = src.index('  "%s": {\n' % l); j = src.index('\n  }', i)
        out[l] = dict(re.findall(r'^    ("(?:[^"\\]|\\.)*"): ("(?:[^"\\]|\\.)*"),?$', src[i:j], re.M))
        out[l] = {json.loads(k): json.loads(v) for k, v in out[l].items()}
    return src, out

def lessons(l):
    pre = '' if l == 'en' else l + '/'
    L = []
    for f in sorted(os.listdir(os.path.join(D, pre + 'learn'))):
        if not f.endswith('.html') or f == 'index.html' or f.startswith('inv-'): continue
        t = re.search(r'<title>([^<]*)', open(os.path.join(D, pre + 'learn', f), encoding='utf-8').read())
        if t: L.append(['/' + pre + 'learn/' + f, html.unescape(t.group(1)).split(' | ')[0].strip()])
    return L

def block(l, M):
    def T(e):
        if l == 'en': return e
        if e in NEW: return NEW[e][LANGS.index(l) - 1]
        if e in FIX.get(l, {}): return FIX[l][e]
        if e not in M: raise SystemExit('missing %s: %s' % (l, e))
        return M[e]
    def t(e): return '<span data-i18n="%s">%s</span>' % (html.escape(e), html.escape(T(e)))
    app = '/app.html' if l == 'en' else '/%s/app.html' % l
    pre = '' if l == 'en' else '/' + l
    tiles = ''.join('<a class="hu-t" href="%s?t=%s">%s<b>%s</b><small>%s</small></a>' % (app, i, svg(k), t(n), t(s) if s else 'Cloudflare · Google · Quad9') for i, k, n, s in TILES)
    les = json.dumps(lessons(l), ensure_ascii=False, separators=(',', ':'))
    return ('<!-- hu: the tools you can use right here (1.1.8); built by tools/home_use.py -->\n'
     '<section class="hu" id="use"><div class="wrap">\n'
     ' <div class="hu-head"><div><span class="hu-tag">%s</span><h2>%s</h2></div><a class="arr" href="%s?t=tools">%s</a></div>\n'
     ' <div class="hu-grid">%s</div>\n'
     ' <div class="hu-row">\n'
     '  <div class="hu-c" id="hu-today"><div class="hu-ch"><b>%s</b><span>%s</span></div>'
     '<a class="hu-l hu-m" hidden data-k="ENER" href="%s?w=%s/live.html">%s<span>%s</span><b></b><i class="hu-bar"><i></i></i></a>'
     '<a class="hu-l hu-m" hidden data-k="BCPI" href="%s?w=%s/live.html">%s<span>%s</span><b></b><i class="hu-bar"><i></i></i></a>'
     '<a class="hu-l" href="%s?w=%s/live.html">%s<span>%s</span></a><a class="arr" href="%s?w=%s/live.html">%s</a></div>\n'
     '  <a class="hu-c" id="hu-week" href="%s?t=week" data-typ="%s" data-none="%s"><div class="hu-ch"><b>%s</b><span>%s</span></div>'
     '<div class="hu-wk"></div><div class="hu-wkd"></div><p class="hu-wks">%s</p></a>\n'
     '  <div class="hu-c" id="hu-learn" data-lessons=\'%s\'><div class="hu-ch"><b>%s</b></div>'
     '<a class="hu-l" id="hu-lesson" href="%s?w=%s/learn/">%s<span>%s</span><b></b></a>'
     '<a class="hu-l" href="%s?w=%s/learn/">%s<span>%s</span></a><a class="hu-l" href="%s?w=%s/games.html">%s<span>%s</span></a></div>\n'
     ' </div>\n'
     ' <p class="hu-fix">%s</p>\n'
     ' <p class="hu-pc">%s%s <b>%s</b> <a href="https://github.com/adeeb111/AdeeboMeter/releases/latest">%s</a></p>\n'
     '</div></section>\n<!-- /hu -->\n') % (
        t("USE IT HERE · NOTHING TO INSTALL"), t("Check something now."), app, t("All tools"), tiles,
        t("Today"), t("this week"),
        app, pre, svg('oil'), t("Oil, gas and coal"), app, pre, svg('all'), t("All commodities"),
        app, pre, svg('ball'), t("Scores, weather, markets"), app, pre, t("Live"),
        app, html.escape(T("Typical delay {ms} ms")), html.escape(T("Nothing yet this week") + ' ' + T("Each check you run here adds to it.")), t("My week"), t("kept on this device"),
        t("Nothing yet this week"),
        les.replace("'", '&#39;'), t("Learn & play"),
        app, pre, svg('book'), t("Today's lesson"),
        app, pre, svg('shelf'), t("All lessons"), app, pre, svg('game'), t("Games"),
        fixes(l, T),
        svg('pc'), t("A browser sees only so much."), t("Wi-Fi signal, each hop, what slows your PC - that's the PC app."), t("Download for Windows"))

def fixes(l, T):
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import fix_pages
    pre = '' if l == 'en' else '/' + l
    return '<span data-i18n="Common problems">%s</span>: ' % html.escape(T("Common problems")) + ' · '.join('<a href="%s/%s.html">%s</a>' % (pre, s, html.escape(ts[l][0].split(':')[0].split('?')[0].split('：')[0].split('？')[0].strip())) for s, _, _, ts in fix_pages.P)

def main():
    src, M = messages()
    for l in LANGS:
        p = os.path.join(D, 'index.html' if l == 'en' else l + '/index.html')
        s = open(p, encoding='utf-8').read()
        b = block(l, M.get(l, {}))
        if '<!-- hu:' in s: s = re.sub(r'<!-- hu:.*?<!-- /hu -->\n', lambda m: b, s, flags=re.S)
        else:
            k = '<section class="v5new" id="new">'; assert s.count(k) == 1, p
            s = s.replace(k, b + k)
        open(p, 'w', encoding='utf-8', newline='').write(s)
    # the texts, at the top of each language's block
    for l in LANGS[1:]:
        k = LANGS.index(l) - 1
        add = [(e, v[k]) for e, v in NEW.items() if e not in M[l]]
        for e, v in FIX.get(l, {}).items():
            src = src.replace('    %s: %s' % (json.dumps(e, ensure_ascii=False), json.dumps(M[l][e], ensure_ascii=False)), '    %s: %s' % (json.dumps(e, ensure_ascii=False), json.dumps(v, ensure_ascii=False)))
        if add:
            h = '  "%s": {\n' % l
            src = src.replace(h, h + ''.join('    %s: %s,\n' % (json.dumps(e, ensure_ascii=False), json.dumps(v, ensure_ascii=False)) for e, v in add), 1)
        print(l, len(add), 'added')
    open(os.path.join(D, 'locale-messages.js'), 'w', encoding='utf-8', newline='').write(src)

main()
