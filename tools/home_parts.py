#!/usr/bin/env python3
"""Builds the home page's parts tile (the gauge, one button per part of the app), the corner-widget section, the part
sections and the "watches the world" card into the 6 language home pages, and adds their texts to locale-messages.js.
Run again after editing: it replaces the blocks between the markers. Texts: NEW here, then the site's own translations,
then the app's (knowledge/lang-*.txt), so a name reads the same on the site and in the app."""
import json, os, re, html, sys
R = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
D = os.path.join(R, 'docs')
LANGS = ['en', 'fr', 'es', 'ar', 'bn', 'zh']

# English -> fr, es, ar, bn, zh
NEW = {
 "The corner": ["Le coin", "La esquina", "الزاوية", "কোণের উইজেট", "角落"],
 "Is it you, your Wi-Fi or your provider?": ["Vous, votre Wi-Fi ou votre fournisseur ?", "¿Eres tú, tu Wi-Fi o tu proveedor?", "أنت أم شبكة Wi-Fi أم مزوّدك؟", "আপনি, আপনার Wi-Fi, নাকি প্রোভাইডার?", "是你、你的 Wi-Fi，还是运营商？"],
 "Is this PC safe?": ["Ce PC est-il sûr ?", "¿Este PC es seguro?", "هل هذا الحاسوب آمن؟", "এই পিসি কি নিরাপদ?", "这台电脑安全吗？"],
 "What's on this PC?": ["Qu’y a-t-il sur ce PC ?", "¿Qué hay en este PC?", "ما الموجود على هذا الحاسوب؟", "এই পিসিতে কী আছে?", "这台电脑上有什么？"],
 "Lives in the corner. Speaks up when it matters.": ["Il vit dans le coin. Il parle quand ça compte.", "Vive en la esquina. Habla cuando importa.", "يعيش في الزاوية. ويتكلم حين يهم الأمر.", "কোণে থাকে। দরকার হলে জানায়।", "待在角落，关键时刻才开口。"],
 "Wi-Fi signal": ["Signal Wi-Fi", "Señal Wi-Fi", "إشارة Wi-Fi", "Wi-Fi সিগন্যাল", "Wi-Fi 信号"],
 "Router · 3 ms": ["Routeur · 3 ms", "Router · 3 ms", "الراوتر · 3 مللي ثانية", "রাউটার · 3 ms", "路由器 · 3 毫秒"],
 "Provider · 4% loss tonight": ["Fournisseur · 4 % de perte ce soir", "Proveedor · 4 % de pérdida esta noche", "المزوّد · فقد 4% الليلة", "প্রোভাইডার · আজ রাতে 4% লস", "运营商 · 今晚丢包 4%"],
 "Browser · 62% CPU": ["Navigateur · 62 % du processeur", "Navegador · 62 % de CPU", "المتصفح · 62% من المعالج", "ব্রাউজার · 62% CPU", "浏览器 · 占用 62% CPU"],
 "Drive C: · 91% full": ["Disque C: · plein à 91 %", "Unidad C: · 91 % llena", "القرص C: · ممتلئ 91%", "ড্রাইভ C: · 91% ভরা", "C 盘 · 已用 91%"],
 "Heat · fine": ["Chaleur · normale", "Temperatura · bien", "الحرارة · طبيعية", "তাপ · ঠিক আছে", "温度 · 正常"],
 "Firewall · on": ["Pare-feu · activé", "Firewall · activado", "جدار الحماية · يعمل", "ফায়ারওয়াল · চালু", "防火墙 · 已开启"],
 "Disk encryption · on": ["Chiffrement du disque · activé", "Cifrado del disco · activado", "تشفير القرص · يعمل", "ডিস্ক এনক্রিপশন · চালু", "磁盘加密 · 已开启"],
 "Windows Update · 23 days behind": ["Windows Update · 23 jours de retard", "Windows Update · 23 días de retraso", "تحديث Windows · متأخر 23 يومًا", "Windows Update · 23 দিন পিছিয়ে", "Windows 更新 · 落后 23 天"],
 "Start with Windows · 12 apps": ["Démarrent avec Windows · 12 apps", "Inician con Windows · 12 apps", "تبدأ مع Windows · 12 تطبيقًا", "Windows-এর সাথে চালু · 12টি অ্যাপ", "随 Windows 启动 · 12 个应用"],
 "Talking out now · 3 apps": ["Parlent vers l’extérieur · 3 apps", "Conectadas ahora · 3 apps", "تتصل بالخارج الآن · 3 تطبيقات", "এখন বাইরে কথা বলছে · 3টি অ্যাপ", "正在对外连接 · 3 个应用"],
 "Not used in 90 days · 2 apps": ["Pas utilisées depuis 90 jours · 2 apps", "Sin usar en 90 días · 2 apps", "لم تُستخدم منذ 90 يومًا · تطبيقان", "90 দিন ব্যবহার হয়নি · 2টি অ্যাপ", "90 天未用 · 2 个应用"],
 "Down · 48 Mb/s": ["Réception · 48 Mb/s", "Bajada · 48 Mb/s", "التنزيل · 48 ميغابت/ث", "ডাউন · 48 Mb/s", "下载 · 48 Mb/s"],
 "Ping · 18 ms": ["Ping · 18 ms", "Ping · 18 ms", "البينغ · 18 مللي ثانية", "পিং · 18 ms", "延迟 · 18 毫秒"],
 "The internet drops": ["Internet coupe", "Se cae internet", "ينقطع الإنترنت", "ইন্টারনেট চলে যায়", "网络断了"],
 "Back to normal": ["Tout revient", "Todo vuelve", "عاد كل شيء", "আবার স্বাভাবিক", "恢复正常"],
 "A window covers it - it moves to a quiet corner": ["Une fenêtre le couvre - il passe dans un coin libre", "Una ventana lo tapa: se va a una esquina libre", "نافذة تغطيه - فينتقل إلى زاوية هادئة", "জানালা ঢেকে দিলে - ফাঁকা কোণে সরে যায়", "窗口挡住了它 - 它就挪到空着的角落"],
 "Provider report": ["Rapport pour le fournisseur", "Informe para el proveedor", "تقرير للمزوّد", "প্রোভাইডারের জন্য রিপোর্ট", "给运营商的报告"],
 "Opens up when you need more.": ["S’ouvre quand il vous en faut plus.", "Se abre cuando necesitas más.", "ينفتح حين تحتاج المزيد.", "আরও লাগলে খুলে যায়।", "需要更多时，它就展开。"],
 "Live internet map": ["Carte d’internet en direct", "Mapa de internet en vivo", "خريطة الإنترنت المباشرة", "ইন্টারনেটের লাইভ মানচিত্র", "实时互联网地图"],
 "Calm and small": ["Calme et petit", "Tranquilo y pequeño", "هادئ وصغير", "শান্ত আর ছোট", "安静又小巧"],
 "A call starts - it opens up": ["Un appel commence : il s’ouvre", "Empieza una llamada: se abre", "تبدأ مكالمة: يتّسع", "কল শুরু হলো: বড় হয়ে যায়", "通话开始：它展开"],
 "Back to normal - it folds away": ["Tout revient : il se replie", "Todo vuelve: se pliega", "عاد كل شيء: ينطوي", "সব ঠিক: আবার ছোট হয়ে যায়", "恢复正常：它收起"],
 "Drag it to any corner": ["Faites-le glisser dans n’importe quel coin", "Arrástralo a cualquier esquina", "اسحبه إلى أي زاوية", "যেকোনো কোণে টেনে নিন", "把它拖到任意角落"],
 "Opacity": ["Opacité", "Opacidad", "الشفافية", "স্বচ্ছতা", "不透明度"],
 "Internet outages": ["Pannes d’internet", "Caídas de internet", "انقطاعات الإنترنت", "ইন্টারনেট বিভ্রাট", "网络中断"],
 "Tap a country to send a packet": ["Touchez un pays pour y envoyer un paquet", "Toca un país para enviar un paquete", "اضغط على دولة لإرسال حزمة إليها", "প্যাকেট পাঠাতে একটি দেশে চাপুন", "点一个国家，发一个数据包过去"],
 "estimate": ["estimation", "estimación", "تقدير", "আনুমানিক", "估计"],
 "This week": ["Cette semaine", "Esta semana", "هذا الأسبوع", "এই সপ্তাহে", "本周"],
 "Cyber attacks": ["Cyberattaques", "Ciberataques", "الهجمات الإلكترونية", "সাইবার হামলা", "网络攻击"],
 "Play it again": ["Rejouer", "Verlo otra vez", "شغّله مجددًا", "আবার দেখুন", "再看一遍"],
}

G, A, RD = '#5EF2B0', '#FCD34D', '#FF7A6B'
# the parts on the tile: key, name, icon, question, needle angle, rows (icon, text, bar %, colour)
PARTS = [
 ('net', 'My Internet', 'web', 'Is it you, your Wi-Fi or your provider?', 10, [('wifi', 'Wi-Fi signal', 82, G), ('router', 'Router · 3 ms', 95, G), ('web', 'Provider · 4% loss tonight', 40, A)]),
 ('pc', 'My PC', 'pc', 'Why is it slow?', 52, [('cpu', 'Browser · 62% CPU', 62, RD), ('disk', 'Drive C: · 91% full', 91, A), ('heat', 'Heat · fine', 30, G)]),
 ('sec', 'My Security', 'shield', 'Is this PC safe?', -8, [('wall', 'Firewall · on', 100, G), ('lock', 'Disk encryption · on', 100, G), ('upd', 'Windows Update · 23 days behind', 70, A)]),
 ('apps', 'My Apps', 'apps', "What's on this PC?", -22, [('rocket', 'Start with Windows · 12 apps', 60, A), ('swap', 'Talking out now · 3 apps', 30, G), ('sleep', 'Not used in 90 days · 2 apps', 20, G)]),
]
ICON = {
 'web': '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c3.4 3.2 3.4 14.8 0 18M12 3c-3.4 3.2-3.4 14.8 0 18"/>',
 'pc': '<rect x="3" y="4" width="18" height="12" rx="2"/><path d="M8 20h8M12 16v4"/>',
 'shield': '<path d="M12 3l7 3v5c0 4.5-3 8-7 10-4-2-7-5.5-7-10V6z"/><path d="M9 12l2 2 4-4"/>',
 'apps': '<rect x="4" y="4" width="6" height="6" rx="1.5"/><rect x="14" y="4" width="6" height="6" rx="1.5"/><rect x="4" y="14" width="6" height="6" rx="1.5"/><rect x="14" y="14" width="6" height="6" rx="1.5"/>',
 'corner': '<rect x="3" y="4" width="18" height="16" rx="2"/><rect x="12" y="13" width="7" height="5" rx="1"/>',
 'wifi': '<path d="M2 9a15 15 0 0 1 20 0M5 13a10 10 0 0 1 14 0M8.5 16.5a5 5 0 0 1 7 0"/><circle cx="12" cy="20" r="1"/>',
 'router': '<rect x="3" y="13" width="18" height="7" rx="2"/><path d="M7 13V9M17 13V9M7 17h.01M11 17h.01"/>',
 'cpu': '<rect x="6" y="6" width="12" height="12" rx="2"/><path d="M9 3v3M15 3v3M9 18v3M15 18v3M3 9h3M3 15h3M18 9h3M18 15h3"/>',
 'disk': '<rect x="3" y="6" width="18" height="12" rx="3"/><path d="M7 14h6M17 14h.01"/>',
 'heat': '<path d="M10 14V5a2 2 0 0 1 4 0v9a4 4 0 1 1-4 0z"/>',
 'wall': '<rect x="3" y="5" width="18" height="14" rx="1.5"/><path d="M3 10h18M3 15h18M9 5v5M15 10v5M9 15v4"/>',
 'lock': '<rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/>',
 'upd': '<path d="M20 12a8 8 0 1 1-2.3-5.6M20 4v5h-5"/>',
 'rocket': '<path d="M12 3c4 2 6 6 6 10l-3 3H9l-3-3c0-4 2-8 6-10z"/><circle cx="12" cy="10" r="2"/><path d="M9 16l-2 4M15 16l2 4"/>',
 'swap': '<path d="M4 8h14l-3-3M20 16H6l3 3"/>',
 'sleep': '<path d="M20 14A8 8 0 1 1 10 4a6 6 0 0 0 10 10z"/>',
 'down': '<path d="M12 4v14M6 12l6 6 6-6"/>',
 'ping': '<path d="M3 12h4l3-8 4 16 3-8h4"/>',
 'ok': '<path d="M5 12.5l4.5 4.5L19 7.5"/>',
 'speed': '<path d="M5 18a8 8 0 1 1 14 0"/><path d="M12 14l4-5"/>',
 'break': '<path d="M3 12h6M15 12h6M9 8l3 4-3 4M15 8l-3 4 3 4"/>',
 'report': '<path d="M6 3h9l4 4v14H6z"/><path d="M9 12h7M9 16h5"/>',
 'list': '<path d="M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01"/>',
 'health': '<path d="M3 12h4l2-5 4 10 2-5h6"/>',
 'chip': '<rect x="6" y="6" width="12" height="12" rx="2"/><path d="M10 10h4v4h-4z"/>',
 'check': '<path d="M12 3l7 3v5c0 4.5-3 8-7 10-4-2-7-5.5-7-10V6z"/>',
 'conn': '<circle cx="6" cy="12" r="2.5"/><circle cx="18" cy="6" r="2.5"/><circle cx="18" cy="18" r="2.5"/><path d="M8.3 11l7.4-4M8.3 13l7.4 4"/>',
 'eye': '<path d="M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12z"/><circle cx="12" cy="12" r="3"/>',
 'globe': '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3v18"/>',
 'tool': '<path d="M14 6a4 4 0 0 0 5 5L11 19l-3-3 8-8z"/><path d="M5 19l2-2"/>',
 'term': '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M7 9l3 3-3 3M12 15h5"/>',
 'lab': '<circle cx="6" cy="17" r="2.5"/><circle cx="18" cy="17" r="2.5"/><circle cx="12" cy="6" r="2.5"/><path d="M7.5 15l3.5-7M16.5 15L13 8M8.5 17h7"/>',
 'outage': '<circle cx="12" cy="12" r="9"/><path d="M12 7v6M12 16h.01"/>',
 'attack': '<path d="M12 3l7 3v5c0 4.5-3 8-7 10-4-2-7-5.5-7-10V6z"/><path d="M12 8v5M12 16h.01"/>',
 'oil': '<path d="M12 3c3 4 6 7 6 11a6 6 0 0 1-12 0c0-4 3-7 6-11z"/>',
 'ball': '<circle cx="12" cy="12" r="9"/><path d="M12 7l4 3-1.5 4.5h-5L8 10z"/>',
 'sun': '<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.5 1.5M17.5 17.5L19 19M5 19l1.5-1.5M17.5 6.5L19 5"/>',
 'play': '<path d="M7 5l12 7-12 7z"/>',
}
def ico(k, cls='i'): return '<svg class="%s" viewBox="0 0 24 24" aria-hidden="true">%s</svg>' % (cls, ICON[k])

# the corner: looks (key, name, picture); Everyday plays one run of what the corner turns into
LOOKS = [('every', 'Everyday', 'dark-everyday-ok'), ('calls', 'Calls', 'dark-calls-ok'), ('speed', 'Speed', 'dark-speed-ok'),
         ('markets', 'Markets', 'dark-markets-ok'), ('sports', 'Sports', 'dark-sports-ok'), ('engineer', 'Engineer', 'dark-engineer-busy'), ('data', 'Data use', 'dark-data-ok')]
# the run: picture, the window behind it, what happens (None = no line), widget's corner (br bottom right, bl bottom left)
RUN = [('chip-dark-everyday-ok', 'web', 'Calm and small', 'br'), ('dark-calls-ok', 'call', 'A call starts - it opens up', 'br'),
       ('dark-gamer-problem', 'down', 'The internet drops', 'br'), ('chip-dark-everyday-ok', 'web', 'Back to normal - it folds away', 'br'),
       ('chip-dark-everyday-ok', 'wide', 'A window covers it - it moves to a quiet corner', 'bl')]
WIN = {'every': 'web', 'calls': 'call', 'speed': 'dl', 'markets': 'chart', 'sports': 'video', 'engineer': 'term', 'data': 'web'}

# the parts: question, and the demo pages its buttons open (the picture name is unused since the demo took its place)
SECTIONS = [   # each chip opens that page in the demo (/demo.html#<page>)
 ('net', 'My Internet', 'Is it you, your Wi-Fi or your provider?', 'break', [('speed', 'Internet traffic', 'mynet'), ('wifi', 'Your Wi-Fi', 'link'), ('break', "Where's the break?", 'break'), ('globe', 'Check a destination', 'dest')]),
 ('pc', 'My PC', 'Why is it slow?', 'care', [('list', "What's running", 'procs'), ('disk', 'My storage', 'storage'), ('health', 'Health', 'health'), ('chip', 'Hardware', 'hw')]),
 ('sec', 'My Security', 'Is this PC safe?', 'security', [('check', 'Checkup', 'security'), ('conn', 'Connections', 'conn'), ('eye', 'Privacy', 'privacy'), ('globe', 'World', 'world')]),
 ('apps', 'My Apps', "What's on this PC?", 'apps', [('apps', 'All apps', 'apps'), ('rocket', 'Start-up', 'startup')]),
 ('eng', 'Toolbox', 'Opens up when you need more.', 'toolbox', [('tool', 'Toolbox', 'toolbox'), ('term', 'Terminal', 'shell'), ('lab', 'Network Lab', 'lab')]),
]
COMMOD = [('ENER', 'Oil, gas and coal'), ('MTLS', 'Metals and minerals'), ('AGRI', 'Farm goods')]

def messages():
    src = open(os.path.join(D, 'locale-messages.js'), encoding='utf-8').read()
    out = {}
    for l in LANGS[1:]:
        i = src.index('  "%s": {\n' % l); j = src.index('\n  }', i)
        out[l] = {json.loads(k): json.loads(v) for k, v in re.findall(r'^    ("(?:[^"\\]|\\.)*"): ("(?:[^"\\]|\\.)*"),?$', src[i:j], re.M)}
    return src, out

def app_texts(l):
    d = {}
    p = os.path.join(R, 'knowledge', 'lang-%s.txt' % l)
    if not os.path.exists(p): p = '/tmp/hp/lang-%s.txt' % l   # the site branch may not carry the app's files
    for line in open(p, encoding='utf-8-sig'):
        line = line.rstrip('\r\n')
        if '\t' in line: k, v = line.split('\t', 1); d[k] = v
    return d

USED = {}
def maker(l, M, A):
    def T(e):
        if l == 'en': v = e
        elif e in NEW: v = NEW[e][LANGS.index(l) - 1]
        elif e in M: v = M[e]
        elif e in A: v = A[e]
        else: raise SystemExit('missing %s: %s' % (l, e))
        if l != 'en': USED.setdefault(l, {})[e] = v
        return v
    def t(e): return '<span data-i18n="%s">%s</span>' % (html.escape(e), html.escape(T(e)).replace('Wi-Fi', 'Wi\u2011Fi'))   # never broken at the hyphen
    return T, t

def tile(l, t):
    panes = ''
    for k, name, ic, q, ang, rows in PARTS:
        rs = ''.join('<li>%s%s<i class="pb"><i style="width:%d%%;background:%s"></i></i></li>' % (ico(ri), t(rt), pct, col) for ri, rt, pct, col in rows)
        panes += '<div class="pp" data-k="%s" data-a="%d"%s><h2>%s</h2><ul>%s</ul></div>' % (k, ang, '' if k == 'net' else ' hidden', t(q), rs)
    tabs = ''.join('<button type="button" data-p="%s" aria-pressed="%s">%s%s</button>' % (k, 'true' if k == 'net' else 'false', ico(ic), t(name)) for k, name, ic, q, a, r in PARTS)
    return ('<!-- hp-tile: the parts on the gauge (24 Dec); built by tools/home_parts.py -->\n'
     '   <div class="idle parts">\n'
     '    <div class="bud"><svg class="dial" viewBox="0 0 400 210" aria-hidden="true" fill="none" stroke-linecap="round"><g stroke-width="16"><path d="M56 172A146 146 0 0 1 108 77" stroke="#5EF2B0"/><path d="M142 56A146 146 0 0 1 258 56" stroke="#FCD34D"/><path d="M292 77A146 146 0 0 1 344 172" stroke="#FF7A6B"/></g><path class="ndl" d="M200 186V88" style="transform:rotate(10deg)" stroke="#fff" stroke-width="9"/><circle cx="200" cy="190" r="14" fill="#fff"/></svg></div>\n'
     '    <div class="panes" aria-live="polite">%s</div>\n'
     '    <div class="ptabs" role="group">%s</div>\n'
     '    <button type="button" class="pgame" data-m="0">%s%s</button>\n'
     '   </div>\n<!-- /hp-tile -->\n') % (panes, tabs, t("Something is wrong with this PC. Can you find it?"), '<svg class="i go" aria-hidden="true"><use href="#go"/></svg>')

def corner(l, T, t):
    looks = ''.join('<button type="button" data-l="%s" data-img="%s" data-win="%s" aria-pressed="%s">%s</button>' % (k, img, WIN[k], 'true' if k == 'every' else 'false', t(n)) for k, n, img in LOOKS)
    run = json.dumps([[img, win, T(say), at] for img, win, say, at in RUN], ensure_ascii=False).replace("'", '&#39;')
    return ('<!-- hp-corner: the corner widget on a desktop (24 Dec); built by tools/home_parts.py -->\n'
     '<section class="corner" id="corner"><div class="wrap">\n'
     ' <h2>%s</h2>\n'
     ' <div class="desk" data-run=\'%s\'><div class="dwin" data-w="web"><i></i><i></i><i></i><b></b></div><div class="dbar"><i></i><i></i><i></i><i></i><i></i><span>9:41</span></div>'
     '<img class="dwid chip" src="/img/widgets/chip-dark-everyday-ok.webp" alt="" loading="lazy"><p class="dsay" aria-live="polite"></p><span class="dhint" hidden>%s</span></div>\n'
     ' <div class="looks" role="group">%s<button type="button" class="again" data-l="again">%s%s</button>'
     '<label class="dop">%s<input type="range" min="40" max="100" step="5" value="70"><b>70%%</b></label></div>\n'
     '</div></section>\n<!-- /hp-corner -->\n') % (t("Lives in the corner. Speaks up when it matters."), run, t("Drag it to any corner"), looks, ico('play'), t("Play it again"), t("Opacity"))

OWN = {"drop": "<path d=\"M12 3.5c3.4 4 5.6 6.8 5.6 10a5.6 5.6 0 0 1-11.2 0c0-3.2 2.2-6 5.6-10z\"/>", "gauge": "<path d=\"M4 17a8.5 8.5 0 1 1 16 0\"/><path d=\"M12 14l4-4.5\"/>", "board": "<rect x=\"3\" y=\"5\" width=\"18\" height=\"14\" rx=\"2.5\"/><path d=\"M6.5 8.2h7\"/><rect x=\"8\" y=\"11\" width=\"5\" height=\"5\" rx=\"1\"/><path d=\"M17 9.5h4M17 14.5h4\"/>", "hist": "<circle cx=\"12\" cy=\"12\" r=\"8.5\"/><path d=\"M12 7v5l3.2 2\"/>", "mon": "<rect x=\"3\" y=\"4.5\" width=\"18\" height=\"12\" rx=\"2.5\"/><path d=\"M9 20h6M12 16.5V20\"/>", "mark": "\n    <rect x=\"4\" y=\"4\" width=\"56\" height=\"56\" rx=\"14\" fill=\"#1155E0\"/><g fill=\"none\" stroke-width=\"5\" stroke-linecap=\"round\"><path d=\"M16.04 32.48A16 16 0 0 1 21.29 21.71\" stroke=\"#5EF2B0\"/><path d=\"M26.01 18.77A16 16 0 0 1 37.99 18.77\" stroke=\"#FCD34D\"/><path d=\"M42.71 21.71A16 16 0 0 1 47.96 32.48\" stroke=\"#FF7A6B\"/></g><line x1=\"32\" y1=\"33.6\" x2=\"40.52\" y2=\"21.87\" stroke=\"#fff\" stroke-width=\"1.6\" stroke-linecap=\"round\"/><circle cx=\"32\" cy=\"33.6\" r=\"2.6\" fill=\"#fff\"/><line x1=\"18.8\" y1=\"42.6\" x2=\"45.2\" y2=\"42.6\" stroke=\"#fff\" stroke-width=\"0.9\"/><g fill=\"#A8F5D4\"><circle cx=\"18.8\" cy=\"42.6\" r=\"2.3\"/><circle cx=\"32\" cy=\"42.6\" r=\"2.3\"/><circle cx=\"45.2\" cy=\"42.6\" r=\"2.3\"/></g>\n  "}
ROOM = ''' <div class="room">
  <div class="sbar"><svg viewBox="0 0 64 64" aria-hidden="true">
    <rect x="4" y="4" width="56" height="56" rx="14" fill="#1155E0"/><g fill="none" stroke-width="5" stroke-linecap="round"><path d="M16.04 32.48A16 16 0 0 1 21.29 21.71" stroke="#5EF2B0"/><path d="M26.01 18.77A16 16 0 0 1 37.99 18.77" stroke="#FCD34D"/><path d="M42.71 21.71A16 16 0 0 1 47.96 32.48" stroke="#FF7A6B"/></g><line x1="32" y1="33.6" x2="40.52" y2="21.87" stroke="#fff" stroke-width="1.6" stroke-linecap="round"/><circle cx="32" cy="33.6" r="2.6" fill="#fff"/><line x1="18.8" y1="42.6" x2="45.2" y2="42.6" stroke="#fff" stroke-width="0.9"/><g fill="#A8F5D4"><circle cx="18.8" cy="42.6" r="2.3"/><circle cx="32" cy="42.6" r="2.3"/><circle cx="45.2" cy="42.6" r="2.3"/></g>
  </svg><b>Raspberry Pi</b><span>{{Example}}</span></div>
  <p class="now-is"><b dir="ltr">21.4 °C</b>{{Living room, last 24 hours}}</p>
  <svg class="curve" viewBox="0 0 440 100" fill="none" aria-hidden="true"><path d="M0 92H440" stroke="#fff" stroke-opacity=".25"/><polyline points="0,81.9 9,81.8 18,81.5 26,81.2 35,81.0 44,80.9 53,80.9 62,80.9 70,80.7 79,80.3 88,79.3 97,77.8 106,75.6 114,72.7 123,69.4 132,65.6 141,61.7 150,57.8 158,54.2 167,51.0 176,48.4 185,46.5 194,45.2 202,44.4 211,44.0 220,43.7 229,43.6 238,43.3 246,43.0 255,42.5 264,42.0 273,41.6 282,41.4 290,41.6 299,42.5 308,43.9 317,46.1 326,49.0 334,52.4 343,56.2 352,60.1 361,63.9 370,67.4 378,70.4 387,72.9 396,74.8 405,76.2 414,77.2 422,77.9 431,78.5 440,79.1" stroke="#5EF2B0" stroke-width="3" stroke-linejoin="round" stroke-linecap="round"/></svg>
  <div class="rows"><div><svg class="i" viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3.5c3.4 4 5.6 6.8 5.6 10a5.6 5.6 0 0 1-11.2 0c0-3.2 2.2-6 5.6-10z"/></svg>{{Humidity · 45%}}<i><u style="width:45%"></u></i></div><div><svg class="i" viewBox="0 0 24 24" aria-hidden="true"><path d="M4 17a8.5 8.5 0 1 1 16 0"/><path d="M12 14l4-4.5"/></svg>{{Air pressure · falling}}<i><u style="width:38%"></u></i></div><div><svg class="i" viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="5" width="18" height="14" rx="2.5"/><path d="M6.5 8.2h7"/><rect x="8" y="11" width="5" height="5" rx="1"/><path d="M17 9.5h4M17 14.5h4"/></svg>{{Processor · 51 °C}}<i><u style="width:55%"></u></i></div></div>
 </div>
'''
def parts(l, T, t):
    # what the Linux and Raspberry Pi versions do that is their own (1 Jan 2027: it took the place of the section with one button per
    # part of the app, which said again what the top of the page says). The card is the one on /linux.html
    room = re.sub(r'\{\{(.*?)\}\}', lambda m: t(m.group(1)), ROOM)
    own = [('drop', "Finds your sensors"), ('hist', "Remembers for a year"), ('mon', "Needs no screen"), ('board', "Your Linux machines in one place")]
    return ('<!-- hp-parts: Linux and Raspberry Pi; built by tools/home_parts.py -->\n'
            '<section class="pi home-os" id="linux"><div class="wrap">\n%s <div>\n  <h2>%s</h2>\n  <ul class="three">%s</ul>\n  <a class="btn big" href="%s/linux.html">%s</a>\n </div>\n'
            '</div></section>\n<!-- /hp-parts -->\n') % (room, t("Now on Linux and Raspberry Pi."), ''.join('<li><svg class="i" viewBox="0 0 24 24" aria-hidden="true">%s</svg><b>%s</b></li>' % (OWN[k], t(x)) for k, x in own), '' if l == 'en' else '/' + l, t("Get the beta"))

def world(l, t):
    # a live world map, the way the Live page draws outages: countries shaded from the Live service - internet outages
    # (IODA) or cyber attacks (Cloudflare Radar) - and commodities this week (Bank of Canada) under it. Asked once when
    # the card comes into view (home-parts.js). Names of countries stay English, like tool output.
    cm = ''.join('<li data-c="%s"><span class="wl">%s</span><b class="wv">\u2026</b></li>' % (c, t(n)) for c, n in COMMOD)
    return ('<!-- hp-world: the world on a live map (24 Dec); built by tools/home_parts.py -->\n'
     '<section class="worldc"><div class="wrap"><div class="wcard" data-v="con" data-api="https://adeebometer-live.orkoadeeb.workers.dev">'
     '<div class="whead"><div><h2><i class="wdot" aria-hidden="true"></i>%s</h2></div><div class="wtabs" role="group">'
     '<button type="button" data-k="con" aria-pressed="true">%s%s</button>'
     '<button type="button" data-k="out" aria-pressed="false">%s%s <b class="wc">\u2026</b></button>'
     '<button type="button" data-k="atk" aria-pressed="false">%s%s</button></div></div>'
     '<p class="whint">%s<span class="west" hidden>%s</span></p><div class="wmap"></div><ol class="wtop" data-i18n-skip></ol>'
     '<div class="wcom"><p class="wh">%s%s <span>%s</span></p><ol>%s</ol></div>'
     '<p class="wsrc">IODA · Cloudflare Radar · Bank of Canada</p></div></div></section>\n<!-- /hp-world -->\n') % (
     t("Live internet map"), ico('wifi'), t("Your connection"), ico('outage'), t("Internet outages"), ico('attack'), t("Cyber attacks"), t("Tap a country to send a packet"), t("estimate"),
     ico('oil'), t("Commodities"), t("This week"), cm)

def put(s, marker, block, anchor_re, p):
    if '<!-- %s:' % marker in s: return re.sub(r'<!-- %s:.*?<!-- /%s -->\n' % (marker, marker), lambda m: block, s, flags=re.S)
    m = re.search(anchor_re, s, flags=re.S); assert m, (p, marker)
    return s[:m.start()] + block + s[m.end():]

def main():
    src, M = messages()
    for l in LANGS:
        p = os.path.join(D, 'index.html' if l == 'en' else l + '/index.html')
        s = open(p, encoding='utf-8').read()
        T, t = maker(l, M.get(l, {}), app_texts(l) if l != 'en' else {})
        s = put(s, 'hp-tile', tile(l, t), r'   <div class="idle">.*?\n   </div>\n', p)
        s = re.sub(r'\s*<p class="note"><span data-i18n="Simulated PC\. Nothing on your device is scanned\.">.*?</p>', '', s, count=1)
        s = put(s, 'hp-corner', corner(l, T, t), r'<section class="day">.*?</section>\n', p)
        if '<!-- hp-parts:' in s: s = put(s, 'hp-parts', parts(l, T, t), None, p)
        else: s = s.replace('<!-- /hp-corner -->\n', '<!-- /hp-corner -->\n' + parts(l, T, t), 1)
        if '<!-- hp-world:' in s: s = put(s, 'hp-world', world(l, t), None, p)
        else:
            k = '<section class="get" id="get">'; assert s.count(k) == 1, p
            s = s.replace(k, world(l, t) + k)
        # the agents film goes after the parts: what it is first, then who else can use it
        m = re.search(r'<section class="film" id="watch">.*?</section>\n\n?', s, flags=re.S)
        if m and s.index(m.group(0)) < s.index('<!-- hp-corner:'):
            f = m.group(0); s = s.replace(f, '', 1); s = s.replace('<!-- /hp-parts -->\n', '<!-- /hp-parts -->\n' + f, 1)
        # "Check it now" goes after the live map: see the internet first, then check your own
        m = re.search(r'<section class="now" id="use">.*?</section>\n\n?', s, flags=re.S)
        if m and s.index(m.group(0)) < s.index('<!-- hp-world:'):
            f = m.group(0); s = s.replace(f, '', 1); s = s.replace('<!-- /hp-world -->\n', '<!-- /hp-world -->\n' + f, 1)
        if 'home-parts.css' not in s: s = s.replace('</head>', '<link rel="stylesheet" href="/home-parts.css">\n</head>', 1)
        if '/linux.css' not in s: s = s.replace('<link rel="stylesheet" href="/home-parts.css">', '<link rel="stylesheet" href="/home-parts.css">\n<link rel="stylesheet" href="/linux.css">', 1)   # the Raspberry Pi card
        if 'home-parts.js' not in s: s = s.replace('<script src="/home.js"></script>', '<script src="/home.js"></script>\n<script src="/home-parts.js"></script>', 1)
        if 'buddy.js' not in s: s = s.replace('<script src="/home-parts.js"></script>', '<script src="/home-parts.js"></script>\n<script src="/buddy.js"></script>', 1)   # the buddy in the gauge (25 Dec)
        open(p, 'w', encoding='utf-8', newline='').write(s)
    for l in LANGS[1:]:
        add = [(e, v) for e, v in USED.get(l, {}).items() if e not in M[l]]
        if add:
            h = '  "%s": {\n' % l
            src = src.replace(h, h + ''.join('    %s: %s,\n' % (json.dumps(e, ensure_ascii=False), json.dumps(v, ensure_ascii=False)) for e, v in add), 1)
        print(l, len(add), 'added')
    open(os.path.join(D, 'locale-messages.js'), 'w', encoding='utf-8', newline='').write(src)

main()
