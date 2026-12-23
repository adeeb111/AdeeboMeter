/* The one site bar and the download window, for every page except the home page's own header (24 Nov, Adeeb: "synchronize
   everything" - before this the blog, the guides, the feature pages, Learn / Games / Live, privacy and the Hall of Fame each had
   their own header, and some had no way back but the logo).
   - The bar: the page has <nav class="sitebar" id="sitebar"> right after <body>, then this script (not deferred), so the bar is
     filled before the page paints - no jump. Same brand, same links, same Download on every page, in the page's language.
     Inside the phone app (the page in a frame) the bar hides: the app has its own.
   - Download: every Download button opens one small window - Microsoft Store (updates itself) or the direct download -
     instead of sending people to GitHub. Ctrl-click / middle-click still follow the link. */
(function () {
  var html = document.documentElement;
  if (self !== top) html.classList.add('inapp');
  var m = /^\/(fr|es|ar|bn|zh)\//.exec(location.pathname), lang = m ? m[1] : (/^(fr|es|ar|bn|zh)$/.test(html.getAttribute('data-lang') || '') ? html.getAttribute('data-lang') : 'en'), pre = m ? '/' + m[1] : '';   /* data-lang: /get picks the visitor's language itself */
  var T = {
    zh: {"wifi":"Wi-Fi 扫描","agents":"面向 AI 智能体","shellpg":"终端练习场","labpg":"实验室练习场","theme":"深色或浅色","home":"主页","site":"网站","learn":"学习","blog":"博客","games":"游戏","live":"实时信息","more":"更多","files":"文件","phone":"手机应用","gaming":"游戏","streaming":"流媒体","trading":"交易","isp":"运营商报告","hof":"名人堂","privacy":"隐私","donate":"捐赠","download":"下载","dlTitle":"下载 AdeeboMeter","dlSub":"免费支持 Windows 10 和 11，无需管理员权限，不收集个人信息。","store":"Microsoft Store","storeSub":"已签名，由 Windows 保持更新。","direct":"直接下载","directSub":"下载 ZIP，解压运行，即可选择自行安装。","directVer":"版本 {v}","all":"全部版本与更新说明","phoneLink":"使用手机？打开手机应用","close":"关闭"},
    en: { wifi: 'Wi-Fi scanner', agents: 'For AI agents', shellpg: 'Terminal Playground', labpg: 'Lab Playground', theme: 'Dark or light', home: 'Home', site: 'Site', learn: 'Learn', blog: 'Blog', games: 'Games', live: 'Live', more: 'More', files: 'Files', phone: 'Mobile app', gaming: 'Gaming', streaming: 'Streaming', trading: 'Trading', isp: 'ISP report', hof: 'Hall of Fame', privacy: 'Privacy', donate: 'Donate', download: 'Download',
      dlTitle: 'Download AdeeboMeter', dlSub: 'Free for Windows 10 and 11. No admin rights needed, nothing about you collected.', store: 'Microsoft Store', storeSub: 'Signed and kept up to date by Windows.', direct: 'Direct download', directSub: 'A zip with the app - unzip and run, it offers to install itself.', directVer: 'Version {v}', all: 'Every version and its notes', phoneLink: 'On a phone? Open the phone app', close: 'Close' },
    fr: { wifi: 'Scanner Wi-Fi', agents: 'Pour les agents IA', shellpg: 'Terminal d’essai', labpg: 'Labo d’essai', theme: 'Sombre ou clair', home: 'Accueil', site: 'Site', learn: 'Apprendre', blog: 'Blogue', games: 'Jeux', live: 'En direct', more: 'Plus', files: 'Fichiers', phone: 'App mobile', gaming: 'Jeux vidéo', streaming: 'Streaming', trading: 'Trading', isp: 'Rapport pour le FAI', hof: 'Temple de la renommée', privacy: 'Confidentialité', donate: 'Faire un don', download: 'Télécharger',
      dlTitle: 'Télécharger AdeeboMeter', dlSub: 'Gratuit pour Windows 10 et 11. Aucun droit d’administrateur, rien sur vous n’est collecté.', store: 'Microsoft Store', storeSub: 'Signé et tenu à jour par Windows.', direct: 'Téléchargement direct', directSub: 'Un zip avec l’app : décompressez et lancez, elle propose de s’installer.', directVer: 'Version {v}', all: 'Toutes les versions et leurs notes', phoneLink: 'Sur un téléphone ? Ouvrir l’app mobile', close: 'Fermer' },
    es: { wifi: 'Escáner Wi-Fi', agents: 'Para agentes de IA', shellpg: 'Terminal de práctica', labpg: 'Laboratorio de práctica', theme: 'Oscuro o claro', home: 'Inicio', site: 'Sitio', learn: 'Aprender', blog: 'Blog', games: 'Juegos', live: 'En vivo', more: 'Más', files: 'Archivos', phone: 'App móvil', gaming: 'Videojuegos', streaming: 'Streaming', trading: 'Trading', isp: 'Informe al proveedor', hof: 'Salón de la fama', privacy: 'Privacidad', donate: 'Donar', download: 'Descargar',
      dlTitle: 'Descargar AdeeboMeter', dlSub: 'Gratis para Windows 10 y 11. Sin permisos de administrador y sin recopilar nada sobre ti.', store: 'Microsoft Store', storeSub: 'Firmada y actualizada por Windows.', direct: 'Descarga directa', directSub: 'Un zip con la app: descomprímelo y ábrela, te ofrece instalarse.', directVer: 'Versión {v}', all: 'Todas las versiones y sus notas', phoneLink: '¿En un teléfono? Abre la app móvil', close: 'Cerrar' },
    ar: { wifi: 'ماسح Wi-Fi', agents: 'لوكلاء الذكاء الاصطناعي', shellpg: 'ساحة تجربة الطرفية', labpg: 'ساحة تجربة المختبر', theme: 'داكن أو فاتح', home: 'الرئيسية', site: 'الموقع', learn: 'تعلّم', blog: 'المدونة', games: 'الألعاب', live: 'مباشر', more: 'المزيد', files: 'الملفات', phone: 'تطبيق الهاتف', gaming: 'الألعاب الإلكترونية', streaming: 'البث', trading: 'التداول', isp: 'تقرير لمزوّد الخدمة', hof: 'قاعة المشاهير', privacy: 'الخصوصية', donate: 'تبرّع', download: 'تنزيل',
      dlTitle: 'تنزيل AdeeboMeter', dlSub: 'مجاني لنظامي Windows 10 و11. لا يحتاج صلاحيات المسؤول، ولا يجمع أي شيء عنك.', store: 'Microsoft Store', storeSub: 'موقّع ويحدّثه Windows تلقائيًا.', direct: 'تنزيل مباشر', directSub: 'ملف zip فيه التطبيق: فكّ الضغط وشغّله، وسيعرض تثبيت نفسه.', directVer: 'الإصدار {v}', all: 'كل الإصدارات وملاحظاتها', phoneLink: 'على الهاتف؟ افتح تطبيق الهاتف', close: 'إغلاق' },
    bn: { wifi: 'Wi-Fi স্ক্যানার', agents: 'AI এজেন্টের জন্য', shellpg: 'টার্মিনাল প্লেগ্রাউন্ড', labpg: 'ল্যাব প্লেগ্রাউন্ড', theme: 'ডার্ক বা লাইট', home: 'হোম', site: 'সাইট', learn: 'শিখুন', blog: 'ব্লগ', games: 'গেম', live: 'লাইভ', more: 'আরও', files: 'ফাইল', phone: 'ফোন অ্যাপ', gaming: 'গেমিং', streaming: 'স্ট্রিমিং', trading: 'ট্রেডিং', isp: 'ISP রিপোর্ট', hof: 'হল অব ফেম', privacy: 'গোপনীয়তা', donate: 'দান করুন', download: 'ডাউনলোড',
      dlTitle: 'AdeeboMeter ডাউনলোড', dlSub: 'Windows 10 ও 11-এর জন্য বিনামূল্যে। অ্যাডমিন অনুমতি লাগে না, আপনার কিছুই সংগ্রহ করা হয় না।', store: 'Microsoft Store', storeSub: 'সাইন করা, আর Windows নিজেই হালনাগাদ রাখে।', direct: 'সরাসরি ডাউনলোড', directSub: 'অ্যাপসহ একটি zip: আনজিপ করে চালান, নিজেই ইনস্টল করার প্রস্তাব দেবে।', directVer: 'সংস্করণ {v}', all: 'সব সংস্করণ ও সেগুলোর নোট', phoneLink: 'ফোনে আছেন? ফোন অ্যাপ খুলুন', close: 'বন্ধ করুন' }
  }[lang];
  var STORE = 'https://apps.microsoft.com/detail/9PFGXJPL9CLJ?mode=direct', RELEASES = 'https://github.com/adeeb111/AdeeboMeter/releases/latest';
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]; }); }
  var path = location.pathname.replace(/index\.html$/, '');
  function cur(href) { var h = href.replace(/index\.html$/, ''); return h === path || (h.length > pre.length + 1 && h.slice(-1) === '/' && path.indexOf(h) === 0) ? ' aria-current="page"' : ''; }
  function a(href, label, cls) { return '<a' + (cls ? ' class="' + cls + '"' : '') + ' href="' + href + '"' + cur(href) + '>' + esc(label) + '</a>'; }
  var gaming = pre + '/gaming.html', main = [[pre + '/', T.home], [pre + '/learn/', T.learn], [pre + '/blog/', T.blog], [pre + '/games.html', T.games], [pre + '/live.html', T.live]];
  var more = [[pre + '/app.html', T.phone], ['/agents.html', T.agents], ['/shell.html', T.shellpg || 'Terminal Playground'], ['/lab.html', T.labpg || 'Lab Playground'], [pre + '/wifi-scanner.html', T.wifi], [pre + '/files.html', T.files], [pre + '/privacy.html', T.privacy]];
  var bar = document.getElementById('sitebar');
  if (bar && !bar.getAttribute('data-filled')) {
    bar.setAttribute('data-filled', '1'); bar.setAttribute('aria-label', T.site);
    var moreHere = more.some(function (x) { return cur(x[0]); });
    bar.innerHTML = '<a class="sb-brand" aria-label="AdeeboMeter" href="' + pre + '/"><img src="/img/logo.svg" width="24" height="24" alt=""><span>Adeebo<b>Meter</b></span></a>' +
      '<div class="sb-links">' + main.map(function (x) { return a(x[0], x[1], 'sb-main'); }).join('') +
      '<details class="sb-more"><summary' + (moreHere ? ' aria-current="true"' : '') + '><span>' + esc(T.more) + '</span><svg viewBox="0 0 24 24" width="16" height="16" aria-hidden="true"><path d="M6 9l6 6 6-6" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/></svg></summary><div class="sb-pop">' +
      a(more[0][0], more[0][1]) + main.map(function (x) { return a(x[0], x[1], 'sb-narrow'); }).join('') + more.slice(1).map(function (x) { return a(x[0], x[1]); }).join('') + '</div></details>' +
      '<a class="sb-heart" href="' + pre + '/feedback.html#donate" title="' + esc(T.donate) + '" aria-label="' + esc(T.donate) + '"><svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M12 20s-7-4.4-7-10a4 4 0 0 1 7-2.6A4 4 0 0 1 19 10c0 5.6-7 10-7 10z" fill="currentColor"/></svg></a>' +
      '<button class="sb-theme" type="button" aria-label="' + esc(T.theme) + '" title="' + esc(T.theme) + '"><svg class="sb-sun" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="12" cy="12" r="4"/><path d="M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.3 5.3l1.4 1.4M17.3 17.3l1.4 1.4M5.3 18.7l1.4-1.4M17.3 6.7l1.4-1.4"/></svg><svg class="sb-moon" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true" fill="currentColor"><path d="M20.5 14.2A8.5 8.5 0 0 1 9.8 3.5a8.5 8.5 0 1 0 10.7 10.7z"/></svg></button>' +
      '<a class="sb-dl" data-download href="' + RELEASES + '">' + esc(T.download) + '</a></div>';
    // day / night, the same switch as the home page's: the choice is kept (am-theme) and every page reads it
    var html = document.documentElement, tb = bar.querySelector('.sb-theme');
    function isDark() { var t = html.getAttribute('data-theme'); return t ? t === 'dark' : matchMedia('(prefers-color-scheme: dark)').matches; }
    tb.setAttribute('aria-pressed', isDark() ? 'true' : 'false');
    tb.addEventListener('click', function () { var d = isDark() ? 'light' : 'dark'; html.setAttribute('data-theme', d); try { localStorage.setItem('am-theme', d); } catch (e) {} tb.setAttribute('aria-pressed', d === 'dark' ? 'true' : 'false'); });
    // a menu closes on Esc, on a click outside, and when another opens - like the home page's More
    document.addEventListener('click', function (e) { var d = bar.querySelector('details[open]'); if (d && !d.contains(e.target)) d.removeAttribute('open'); });
    document.addEventListener('keydown', function (e) { var d = bar.querySelector('details[open]'); if (e.key === 'Escape' && d) { d.removeAttribute('open'); d.querySelector('summary').focus(); } });
  }

  // ---- the last line of every page: the slogan, Download, and the page for AI agents (22 Dec). Not on the home page (it has its own),
  // the legal page, the download page, the full-window playgrounds, or inside the phone app
  var SAY = {"en": "Your PC. Your network. Human-readable. Agent-ready.", "fr": "Votre PC. Votre réseau. Clair pour vous. Prêt pour les agents.", "es": "Tu PC. Tu red. Claro para ti. Listo para agentes.", "ar": "حاسوبك. شبكتك. واضح لك. جاهز للوكلاء.", "bn": "আপনার পিসি। আপনার নেটওয়ার্ক। মানুষের পাঠযোগ্য। এজেন্টের জন্য প্রস্তুত।", "zh": "您的电脑，您的网络。人能读懂，智能体可用。"}, CON = {"en": "Connect your assistant", "fr": "Connectez votre assistant", "es": "Conecta tu asistente", "ar": "وصّل مساعدك", "bn": "আপনার সহকারীকে যুক্ত করুন", "zh": "连接您的助手"};
  function lastLine() {
    if (self !== top || !bar || path === pre + '/' || /\/(privacy|get|lab|shell|app|remote|r|404)(\.html)?$/.test(path) || document.querySelector('.sb-close')) return;
    var d = document.createElement('section'); d.className = 'sb-close';
    d.innerHTML = '<p>' + esc(SAY[lang]) + '</p><div><a class="sb-dl" data-download href="' + RELEASES + '">' + esc(T.download) + '</a>' + (path === '/agents.html' ? '' : '<a class="sb-ai" href="/agents.html">' + esc(CON[lang]) + '</a>') + '</div>';
    var f = document.querySelector('body > footer, body > main > footer, body > .wrap > footer'); if (f) f.parentNode.insertBefore(d, f); else document.body.appendChild(d);
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', lastLine); else lastLine();

  // ---- the download window
  var ver = '1.1.9', zip = 'https://github.com/adeeb111/AdeeboMeter/releases/download/v1.1.9/AdeeboMeter-1.1.9-win64.zip';   /* 24 Nov: always a direct file, even before GitHub answers (it used to fall back to the release page); the newest release replaces it when it answers */
  // hunters14 SITE-L3: 10 s at most, and a failed look is tried again on the next open (it used to give up for good)
  function latest() {
    if (latest.asked) return; latest.asked = true;
    try {
      var ctl = typeof AbortController === 'function' ? new AbortController() : null; if (ctl) setTimeout(function () { ctl.abort(); }, 10000);
      fetch('https://api.github.com/repos/adeeb111/AdeeboMeter/releases/latest', { headers: { Accept: 'application/vnd.github+json' }, signal: ctl ? ctl.signal : undefined })
        .then(function (r) { return r.ok ? r.json() : null; })
        .then(function (rel) {
          if (!rel || !rel.assets) return;
          var z = rel.assets.filter(function (x) { return /-win64\.zip$/.test(x.name); })[0]; if (!z) return;
          zip = z.browser_download_url; ver = (rel.tag_name || '').replace(/^v/, '');
          var d = document.getElementById('am-dl'); if (d) fill(d);
        }).catch(function () { latest.asked = false; });
    } catch (e) { latest.asked = false; }
  }
  function fill(d) {
    var link = d.querySelector('.dl-direct'); link.href = zip || RELEASES;
    var v = d.querySelector('.dl-ver'); v.textContent = ver ? T.directVer.replace('{v}', ver) : ''; v.hidden = !ver;
  }
  function dialog() {
    var d = document.getElementById('am-dl'); if (d) return d;
    d = document.createElement('dialog'); d.id = 'am-dl'; d.className = 'am-dl'; d.setAttribute('aria-labelledby', 'am-dl-t');
    if (lang === 'ar') d.dir = 'rtl';
    d.innerHTML = '<div class="dl-card"><button class="dl-x" type="button" aria-label="' + esc(T.close) + '"><svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg></button>' +
      '<img src="/img/logo.svg" width="40" height="40" alt=""><h2 id="am-dl-t">' + esc(T.dlTitle) + '</h2><p class="dl-sub">' + esc(T.dlSub) + '</p>' +
      '<a class="dl-opt dl-store" href="' + STORE + '" rel="noopener"><svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="M4 8h16l-1.2 11.2a1 1 0 0 1-1 .8H6.2a1 1 0 0 1-1-.8z" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/><path d="M9 8V6.5a3 3 0 0 1 6 0V8" fill="none" stroke="currentColor" stroke-width="1.8"/></svg><span><b>' + esc(T.store) + '</b><small>' + esc(T.storeSub) + '</small></span></a>' +
      '<a class="dl-opt dl-direct" href="' + RELEASES + '"><svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="M12 4v11M7 10.5l5 5 5-5M5 20h14" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg><span><b>' + esc(T.direct) + '</b><small>' + esc(T.directSub) + '</small><small class="dl-ver" hidden></small></span></a>' +
      '<p class="dl-foot"><a href="' + pre + '/app.html">' + esc(T.phoneLink) + '</a><a href="#new" class="dl-new">' + esc(NEW.t) + '</a></p></div>';
    document.body.appendChild(d);
    d.querySelector('.dl-x').addEventListener('click', function () { close(d); });
    d.querySelector('.dl-new').addEventListener('click', function (e) { e.preventDefault(); d.close(); openNew(); });
    d.addEventListener('click', function (e) { if (e.target === d) close(d); });   /* the backdrop */
    d.addEventListener('cancel', function (e) { e.preventDefault(); close(d); });  /* Esc: the same short exit */
    fill(d); return d;
  }
  var closing = 0;
  function close(d) { if (!d.open || d.classList.contains('closing')) return; d.classList.add('closing'); closing = setTimeout(function () { closing = 0; d.classList.remove('closing'); d.close(); }, matchMedia('(prefers-reduced-motion: reduce)').matches ? 0 : 140); }
  function open(from, anyway) {
    if (PHONE && SEND && !anyway && openSend()) return;   /* D9: a phone gets "Send it to my PC" first */
    latest(); var d = dialog();
    if (typeof d.showModal !== 'function') { location.href = (from && from.href) || RELEASES; return; }   /* a very old browser: the link itself */
    if (closing) { clearTimeout(closing); closing = 0; d.classList.remove('closing'); }   /* hunters14 SITE-L2: reopened mid-close - it simply stays open */
    if (!d.open) { d.showModal(); held(d); } d.querySelector('.dl-store').focus();
  }
  // the phone's Back closes an open window before it leaves the page, and Forward opens it again: an open window is one step
  var OPENERS = { 'am-dl': function () { open(null, true); }, 'am-send': function () { openSend(); }, 'am-new': function () { openNew(); }, 'am-lic': function () { openLicense(); }, 'am-poster': function () { openPoster(); } };
  function heldNow() { var s = history.state; return s && typeof s === 'object' && s.amWin || ''; }
  function held(d) {
    try { var s = {}, was = history.state, k; if (was && typeof was === 'object') for (k in was) s[k] = was[k]; var again = heldNow(); s.amWin = d.id; if (again) history.replaceState(s, ''); else history.pushState(s, ''); } catch (e) { return; }
    if (d.amHeld) return; d.amHeld = true;
    d.addEventListener('close', function () { if (!document.querySelector('dialog.am-dl[open]') && heldNow()) history.back(); });   /* closed with the cross: its step goes too */
  }
  window.addEventListener('popstate', function () {
    var w = heldNow(), there = false;
    [].forEach.call(document.querySelectorAll('dialog.am-dl[open]'), function (d) { if (d.id === w) { there = true; return; } if (closing) { clearTimeout(closing); closing = 0; } d.classList.remove('closing'); d.close(); });
    if (w && !there && OPENERS[w]) OPENERS[w]();
  });
  document.addEventListener('DOMContentLoaded', function () { var w = heldNow(); if (w && OPENERS[w]) OPENERS[w](); });   /* back from a link inside the window */
  window.AdeeboMeterDownload = open;
  // ---- 1.1.7 (D9): "Send it to my PC" - a phone can't install a Windows app, so on phones and tablets every Download offers
  // ways to get the link to the PC instead: the phone's share sheet, their own mail app, a calendar reminder (.ics), or the short
  // link to type. No server, nothing collected; ?via= on the link lets the page counts show which way people came back.
  var PHONE = !html.classList.contains('inapp') && ((matchMedia('(pointer: coarse)').matches && Math.min(screen.width, screen.height) < 900) || /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent));
  var INAPPUA = /FBAN|FBAV|FB_IAB|Instagram|Line\//.test(navigator.userAgent);   /* Facebook's and Instagram's browsers: no share sheet */
  var SEND = ({
    en: { send: 'Send it to my PC', anyway: 'Download anyway', title: 'Get AdeeboMeter on your PC', sub: 'It’s a Windows app - take the link to your computer one of these ways.', share: 'Share', shareSub: 'WhatsApp, Messenger, email - send it to yourself', mail: 'Email it to me', mailSub: 'Opens your own mail app - nothing passes through us', remind: 'Remind me later', remindSub: 'A calendar reminder for tomorrow evening', copy: 'Copy the short link', copySub: 'Type it on your PC:', copied: 'Copied', meanwhile: 'Meanwhile, on this phone:', learn: 'Learn how your internet works', lab: 'Try the network lab', subj: 'AdeeboMeter for my PC', body: 'Install AdeeboMeter on my PC: ', ics: 'Install AdeeboMeter on your PC' },
    fr: { send: 'L’envoyer sur mon PC', anyway: 'Télécharger quand même', title: 'AdeeboMeter sur votre PC', sub: 'C’est une application Windows - envoyez le lien à votre ordinateur d’une de ces façons.', share: 'Partager', shareSub: 'WhatsApp, Messenger, courriel - envoyez-le-vous', mail: 'Me l’envoyer par courriel', mailSub: 'Ouvre votre propre messagerie - rien ne passe par nous', remind: 'Me le rappeler plus tard', remindSub: 'Un rappel dans votre agenda demain soir', copy: 'Copier le lien court', copySub: 'Tapez-le sur votre PC :', copied: 'Copié', meanwhile: 'En attendant, sur ce téléphone :', learn: 'Comprendre votre connexion', lab: 'Essayer le labo réseau', subj: 'AdeeboMeter pour mon PC', body: 'Installer AdeeboMeter sur mon PC : ', ics: 'Installer AdeeboMeter sur votre PC' },
    es: { send: 'Enviarlo a mi PC', anyway: 'Descargar de todos modos', title: 'AdeeboMeter en tu PC', sub: 'Es una app de Windows: lleva el enlace a tu ordenador de una de estas formas.', share: 'Compartir', shareSub: 'WhatsApp, Messenger, correo: envíatelo', mail: 'Enviármelo por correo', mailSub: 'Abre tu propia app de correo: nada pasa por nosotros', remind: 'Recordármelo más tarde', remindSub: 'Un recordatorio en tu calendario mañana por la tarde', copy: 'Copiar el enlace corto', copySub: 'Escríbelo en tu PC:', copied: 'Copiado', meanwhile: 'Mientras tanto, en este móvil:', learn: 'Aprende cómo funciona tu internet', lab: 'Prueba el laboratorio de redes', subj: 'AdeeboMeter para mi PC', body: 'Instalar AdeeboMeter en mi PC: ', ics: 'Instala AdeeboMeter en tu PC' },
    ar: { send: 'أرسله إلى حاسوبي', anyway: 'نزّله على أي حال', title: 'AdeeboMeter على حاسوبك', sub: 'إنه تطبيق Windows - انقل الرابط إلى حاسوبك بإحدى هذه الطرق.', share: 'مشاركة', shareSub: 'واتساب أو ماسنجر أو البريد - أرسله لنفسك', mail: 'أرسله إلى بريدي', mailSub: 'يفتح تطبيق بريدك - لا شيء يمر عبرنا', remind: 'ذكّرني لاحقًا', remindSub: 'تذكير في التقويم مساء الغد', copy: 'انسخ الرابط القصير', copySub: 'اكتبه على حاسوبك:', copied: 'تم النسخ', meanwhile: 'وفي الأثناء، على هذا الهاتف:', learn: 'تعلّم كيف يعمل اتصالك', lab: 'جرّب مختبر الشبكات', subj: 'AdeeboMeter لحاسوبي', body: 'ثبّت AdeeboMeter على حاسوبي: ', ics: 'ثبّت AdeeboMeter على حاسوبك' },
    bn: { send: 'আমার পিসিতে পাঠান', anyway: 'তবুও ডাউনলোড করুন', title: 'আপনার পিসিতে AdeeboMeter', sub: 'এটি একটি Windows অ্যাপ - এর যেকোনো একটি উপায়ে লিংকটা কম্পিউটারে নিন।', share: 'শেয়ার', shareSub: 'হোয়াটসঅ্যাপ, মেসেঞ্জার, ইমেইল - নিজেকে পাঠান', mail: 'আমাকে ইমেইল করুন', mailSub: 'আপনার নিজের মেইল অ্যাপ খোলে - আমাদের কাছে কিছু আসে না', remind: 'পরে মনে করিয়ে দিন', remindSub: 'কাল সন্ধ্যার জন্য ক্যালেন্ডার রিমাইন্ডার', copy: 'ছোট লিংক কপি করুন', copySub: 'পিসিতে টাইপ করুন:', copied: 'কপি হয়েছে', meanwhile: 'ততক্ষণ, এই ফোনে:', learn: 'আপনার ইন্টারনেট কীভাবে চলে শিখুন', lab: 'নেটওয়ার্ক ল্যাব চালিয়ে দেখুন', subj: 'আমার পিসির জন্য AdeeboMeter', body: 'আমার পিসিতে AdeeboMeter ইনস্টল করব: ', ics: 'আপনার পিসিতে AdeeboMeter ইনস্টল করুন' },
    zh: { send: '发送到我的电脑', anyway: '仍然下载', title: '在电脑上使用 AdeeboMeter', sub: '这是一个 Windows 应用——用下面任一方法把链接带到你的电脑上。', share: '分享', shareSub: '微信、WhatsApp、邮件——发给自己', mail: '用邮件发给我', mailSub: '打开你自己的邮件应用——不经过我们', remind: '稍后提醒我', remindSub: '明天晚上的日历提醒', copy: '复制短链接', copySub: '在电脑上输入：', copied: '已复制', meanwhile: '同时，在这部手机上：', learn: '了解你的网络如何工作', lab: '试试网络实验室', subj: '电脑版 AdeeboMeter', body: '在我的电脑上安装 AdeeboMeter：', ics: '在你的电脑上安装 AdeeboMeter' }
  })[lang] || null;
  var GET = 'https://adeebometer.com/get';
  function ico(d) { return '<svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="' + d + '" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg>'; }
  function opt(cls, svgd, b, s) { return '<button class="dl-opt ' + cls + '" type="button">' + ico(svgd) + '<span><b>' + esc(b) + '</b><small>' + esc(s) + '</small></span></button>'; }
  function ics() {
    var t = new Date(); t.setDate(t.getDate() + 1); t.setHours(19, 0, 0, 0); var p = function (n) { return (n < 10 ? '0' : '') + n; };
    var at = t.getFullYear() + p(t.getMonth() + 1) + p(t.getDate()) + 'T190000', now = new Date().toISOString().replace(/[-:]/g, '').replace(/\.\d+/, '');
    return ['BEGIN:VCALENDAR', 'VERSION:2.0', 'PRODID:-//AdeeboMeter//Send it to my PC//EN', 'BEGIN:VEVENT', 'UID:' + now + '-adeebometer', 'DTSTAMP:' + now, 'DTSTART:' + at, 'DURATION:PT15M',
      'SUMMARY:' + SEND.ics, 'DESCRIPTION:' + GET + '?via=ics', 'URL:' + GET + '?via=ics', 'BEGIN:VALARM', 'TRIGGER:PT0M', 'ACTION:DISPLAY', 'DESCRIPTION:' + SEND.ics, 'END:VALARM', 'END:VEVENT', 'END:VCALENDAR'].join('\r\n');
  }
  function sendDialog() {
    var d = document.getElementById('am-send'); if (d) return d;
    d = document.createElement('dialog'); d.id = 'am-send'; d.className = 'am-dl am-send'; d.setAttribute('aria-labelledby', 'am-send-t'); if (lang === 'ar') d.dir = 'rtl';
    var canShare = typeof navigator.share === 'function' && !INAPPUA;
    d.innerHTML = '<div class="dl-card"><button class="dl-x" type="button" aria-label="' + esc(T.close) + '">' + ico('M6 6l12 12M18 6L6 18') + '</button>' +
      '<img src="/img/logo.svg" width="40" height="40" alt=""><h2 id="am-send-t">' + esc(SEND.title) + '</h2><p class="dl-sub">' + esc(SEND.sub) + '</p>' +
      (canShare ? opt('dl-store sd-share', 'M8.6 13.5l6.8 4M15.4 6.5l-6.8 4M18 5a3 3 0 1 1-6 0 3 3 0 0 1 6 0zM9 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0zM21 19a3 3 0 1 1-6 0 3 3 0 0 1 6 0z', SEND.share, SEND.shareSub) : '') +
      opt((canShare ? '' : 'dl-store ') + 'sd-mail', 'M3 6h18v12H3zM3 7l9 6 9-6', SEND.mail, SEND.mailSub) +
      opt('sd-ics', 'M4 6h16v14H4zM4 10h16M8 3v4M16 3v4M12 13v4M10 15h4', SEND.remind, SEND.remindSub) +
      '<button class="dl-opt sd-copy" type="button">' + ico('M9 9h11v11H9zM5 15H4V4h11v1') + '<span><b>' + esc(SEND.copy) + '</b><small>' + esc(SEND.copySub) + '</small><strong class="sd-link" dir="ltr">adeebometer.com/get</strong></span></button>' +
      '<p class="sd-mean">' + esc(SEND.meanwhile) + ' <a href="' + pre + '/learn/">' + esc(SEND.learn) + '</a> · <a href="/lab.html">' + esc(SEND.lab) + '</a></p>' +
      '<p class="dl-foot"><a href="' + RELEASES + '" data-anyway>' + esc(SEND.anyway) + '</a></p></div>';
    document.body.appendChild(d);
    d.querySelector('.dl-x').addEventListener('click', function () { close(d); });
    d.addEventListener('click', function (e) { if (e.target === d) close(d); });
    d.addEventListener('cancel', function (e) { e.preventDefault(); close(d); });
    var sh = d.querySelector('.sd-share'); if (sh) sh.addEventListener('click', function () { navigator.share({ title: 'AdeeboMeter', text: SEND.body, url: GET + '?via=share' }).catch(function () {}); });
    d.querySelector('.sd-mail').addEventListener('click', function () { location.href = 'mailto:?subject=' + encodeURIComponent(SEND.subj) + '&body=' + encodeURIComponent(SEND.body + GET + '?via=mail'); });
    d.querySelector('.sd-ics').addEventListener('click', function () { var a2 = document.createElement('a'); a2.href = 'data:text/calendar;charset=utf-8,' + encodeURIComponent(ics()); a2.download = 'AdeeboMeter-reminder.ics'; document.body.appendChild(a2); a2.click(); a2.remove(); });
    d.querySelector('.sd-copy').addEventListener('click', function () {
      var b = this, done = function () { var s = b.querySelector('small'); s.textContent = SEND.copied; setTimeout(function () { s.textContent = SEND.copySub; }, 2000); };
      if (navigator.clipboard && navigator.clipboard.writeText) navigator.clipboard.writeText(GET + '?via=copy').then(done, function () {}); else done();
    });
    d.querySelector('[data-anyway]').addEventListener('click', function (e) { if (e.button !== 0 || e.ctrlKey || e.metaKey) return; e.preventDefault(); d.close(); open(null, true); });
    return d;
  }
  function openSend() {
    var d = sendDialog(); if (typeof d.showModal !== 'function') return false;
    if (closing) { clearTimeout(closing); closing = 0; d.classList.remove('closing'); }
    if (!d.open) { d.showModal(); held(d); } (d.querySelector('.dl-store') || d.querySelector('.dl-opt')).focus(); return true;
  }
  window.AdeeboMeterSend = openSend;
  // the buttons themselves say it on phones; the hero keeps a small "Download anyway" under it
  if (PHONE && SEND) {
    var relabel = function () {
      [].forEach.call(document.querySelectorAll('a.dl, a.sb-dl, a[data-download]'), function (el) {
        if (el.closest('dialog') || el.hasAttribute('data-sent')) return; el.setAttribute('data-sent', '1');
        var sp = el.querySelector('[data-i18n]') || el.querySelector('span');
        if (sp) { sp.removeAttribute('data-i18n'); sp.textContent = SEND.send; } else el.textContent = SEND.send;
      });
      var hero = document.querySelector('.v4ctas a.dl'); if (hero && !document.querySelector('.dl-anyway')) { var any = document.createElement('a'); any.className = 'dl-anyway'; any.href = RELEASES; any.setAttribute('data-anyway', ''); any.textContent = SEND.anyway; hero.parentNode.insertBefore(any, hero.nextSibling); }
    };
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', relabel); else relabel();
    if (bar) relabel();
  }


  // ---- what's new, in plain words (24 Nov: "Everything that changed" went to GitHub's CHANGELOG - that list is for the nerds)
  var NEWS = {"en": {"t": "What's new in 1.1.9", "s": "In plain words.", "i": [["Your apps, one page each", "My Apps lists every installed app: its size, its last use, and what it takes in memory, disk and internet."], ["Security has its own section", "Connections, camera and microphone use, start-up changes and a checkup, together in My Security."], ["Where your space went", "My storage shows what fills a drive, and when it will be full. It never deletes anything."], ["See what happened", "History keeps drops, slow spells and crashes, with a recording from 5 minutes before to 5 minutes after."], ["One judgement everywhere", "Home, your phone and the checks take their verdict from the same place, and say so when they can't tell."], ["Ask (pilot)", "Ask about this PC in plain English. It runs on your PC and sends nothing. Off until you turn it on."], ["Ready for AI assistants", "An assistant can read what was measured, and how sure it is. Off unless you turn it on."]], "f": "Still free. No account, nothing about you collected."}, "fr": {"t": "Nouveautés de la version 1.1.9", "s": "En mots simples.", "i": [["Vos applis, une page chacune", "Mes applis montre chaque application installée : sa taille, sa dernière utilisation, et ce qu'elle prend en mémoire, disque et Internet."], ["La sécurité a sa propre section", "Connexions, caméra et micro, changements au démarrage et bilan, réunis dans Ma sécurité."], ["Où est passé l'espace", "Mon stockage montre ce qui remplit un disque, et quand il sera plein. Rien n'est jamais supprimé."], ["Voir ce qui s'est passé", "L'historique garde les coupures, les lenteurs et les plantages, avec un enregistrement de 5 minutes avant à 5 minutes après."], ["Un seul verdict partout", "L'accueil, votre téléphone et les vérifications s'appuient sur le même verdict, et disent quand ils ne peuvent pas savoir."], ["Ask (pilote)", "Posez une question sur ce PC, en anglais simple. Tout se passe sur votre PC, rien n'est envoyé. Désactivé tant que vous ne l'activez pas."], ["Prêt pour les assistants IA", "Un assistant peut lire ce qui a été mesuré, et avec quelle certitude. Désactivé tant que vous ne l'activez pas."]], "f": "Toujours gratuit. Pas de compte, rien sur vous n'est collecté."}, "es": {"t": "Novedades de la versión 1.1.9", "s": "En palabras sencillas.", "i": [["Tus aplicaciones, una página cada una", "Mis apps muestra cada aplicación instalada: su tamaño, su último uso y lo que ocupa en memoria, disco e internet."], ["La seguridad tiene su propia sección", "Conexiones, cámara y micrófono, cambios en el arranque y una revisión, juntos en Mi seguridad."], ["Adónde fue el espacio", "Mi almacenamiento muestra qué llena una unidad y cuándo se llenará. Nunca borra nada."], ["Mira qué pasó", "El historial guarda cortes, lentitud y cierres inesperados, con una grabación desde 5 minutos antes hasta 5 minutos después."], ["Un mismo veredicto en todas partes", "Inicio, tu teléfono y las comprobaciones usan el mismo veredicto, y lo dicen cuando no pueden saberlo."], ["Ask (piloto)", "Pregunta sobre este PC en inglés sencillo. Funciona en tu PC y no envía nada. Desactivado hasta que lo actives."], ["Listo para asistentes de IA", "Un asistente puede leer lo que se midió y con qué seguridad. Desactivado hasta que tú lo actives."]], "f": "Sigue siendo gratis. Sin cuenta, sin recopilar nada sobre ti."}, "ar": {"t": "الجديد في الإصدار 1.1.9", "s": "بكلمات بسيطة.", "i": [["صفحة لكل تطبيق", "تعرض «تطبيقاتي» كل تطبيق مثبّت: حجمه وآخر استخدام له وما يستهلكه من الذاكرة والقرص والإنترنت."], ["قسم خاص بالأمان", "الاتصالات واستخدام الكاميرا والميكروفون وتغييرات بدء التشغيل والفحص، كلها في «أمني»."], ["أين ذهبت المساحة", "يعرض «مساحة التخزين» ما يملأ القرص ومتى سيمتلئ. لا يحذف أي شيء أبدًا."], ["اعرف ماذا حدث", "يحفظ السجل الانقطاعات وفترات البطء والأعطال، مع تسجيل من 5 دقائق قبلها إلى 5 دقائق بعدها."], ["حكم واحد في كل مكان", "تعتمد الصفحة الرئيسية وهاتفك والفحوص على الحكم نفسه، وتقول بوضوح عندما لا يمكنها أن تعرف."], ["Ask (تجريبي)", "اسأل عن هذا الحاسوب بالإنجليزية البسيطة. يعمل على حاسوبك ولا يرسل شيئًا. متوقف حتى تشغّله."], ["جاهز لمساعدي الذكاء الاصطناعي", "يمكن للمساعد قراءة ما تم قياسه ومدى التأكد منه. متوقف إلى أن تشغّله أنت."]], "f": "ما زال مجانيًا. بلا حساب، ولا يجمع أي شيء عنك."}, "bn": {"t": "1.1.9 সংস্করণে নতুন কী", "s": "সহজ ভাষায়।", "i": [["প্রতিটি অ্যাপের নিজের পাতা", "আমার অ্যাপ প্রতিটি ইনস্টল করা অ্যাপ দেখায়: তার আকার, শেষ ব্যবহার, আর মেমরি, ডিস্ক ও ইন্টারনেটে কতটা নেয়।"], ["নিরাপত্তার নিজের বিভাগ", "সংযোগ, ক্যামেরা ও মাইক্রোফোনের ব্যবহার, স্টার্ট-আপের পরিবর্তন ও পরীক্ষা, সব আমার নিরাপত্তায়।"], ["জায়গা কোথায় গেল", "আমার স্টোরেজ দেখায় ড্রাইভ কী দিয়ে ভরছে আর কবে ভরে যাবে। এটি কখনও কিছু মোছে না।"], ["কী ঘটেছিল দেখুন", "ইতিহাস সংযোগ কাটা, ধীরগতি ও ক্র্যাশ মনে রাখে, 5 মিনিট আগে থেকে 5 মিনিট পর পর্যন্ত রেকর্ডিংসহ।"], ["সব জায়গায় একই রায়", "হোম, আপনার ফোন ও পরীক্ষাগুলো একই রায় দেয়, আর জানা না গেলে সেটাও বলে।"], ["Ask (পাইলট)", "সহজ ইংরেজিতে এই পিসি নিয়ে প্রশ্ন করুন। এটি আপনার পিসিতেই চলে, কিছু পাঠায় না। আপনি চালু না করা পর্যন্ত বন্ধ থাকে।"], ["এআই সহকারীর জন্য প্রস্তুত", "সহকারী পড়তে পারে কী মাপা হয়েছে আর তা কতটা নিশ্চিত। আপনি চালু না করা পর্যন্ত বন্ধ থাকে।"]], "f": "এখনও বিনামূল্যে। অ্যাকাউন্ট নেই, আপনার কিছুই সংগ্রহ করা হয় না।"}, "zh": {"t": "1.1.9 版新功能", "s": "用简单的话说。", "i": [["每个应用一页", "“我的应用”列出每个已安装的应用：大小、上次使用时间，以及占用的内存、磁盘和网络。"], ["安全有了自己的版块", "连接、摄像头和麦克风的使用、启动项变化和检查，都在“我的安全”里。"], ["空间去哪了", "“我的存储”显示是什么占满了磁盘，以及什么时候会满。它从不删除任何东西。"], ["看看发生了什么", "历史记录会保存断网、变慢和崩溃，并附上从前 5 分钟到后 5 分钟的记录。"], ["处处同一个判断", "主页、手机和各项检查都用同一个判断，无法确定时会直接说明。"], ["Ask（试用）", "用简单的英语询问这台电脑的情况。它在你的电脑上运行，不发送任何内容。默认关闭，由你开启。"], ["为 AI 助手做好准备", "助手可以读取测量结果以及可信程度。默认关闭，由你来开启。"]], "f": "依然免费。无需账户，不收集任何关于你的信息。"}}, NEW = NEWS[lang] || NEWS.en;   /* QA site H-1: zh had no entry, so the Download button and What's new link were dead on every zh page */
  function newDialog() {
    var d = document.getElementById('am-new'); if (d) return d;
    d = document.createElement('dialog'); d.id = 'am-new'; d.className = 'am-dl am-new'; d.setAttribute('aria-labelledby', 'am-new-t');
    if (lang === 'ar') d.dir = 'rtl';
    d.innerHTML = '<div class="dl-card"><button class="dl-x" type="button" aria-label="' + esc(T.close) + '"><svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg></button>' +
      '<img src="/img/logo.svg" width="40" height="40" alt=""><h2 id="am-new-t">' + esc(NEW.t) + '</h2><p class="dl-sub">' + esc(NEW.s) + '</p><ul class="nw-list">' +
      NEW.i.map(function (x) { return '<li><svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M5 12.5l4.2 4.2L19 7" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"/></svg><span><b>' + esc(x[0]) + '</b><small>' + esc(x[1]) + '</small></span></li>'; }).join('') +
      '</ul><p class="nw-foot">' + esc(NEW.f) + '</p><button class="dl-opt dl-store nw-get" type="button"><svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="M12 4v11M7 10.5l5 5 5-5M5 20h14" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg><span><b>' + esc(T.download) + '</b></span></button></div>';
    document.body.appendChild(d);
    d.querySelector('.dl-x').addEventListener('click', function () { close(d); });
    d.querySelector('.nw-get').addEventListener('click', function () { d.close(); open(null); });
    d.addEventListener('click', function (e) { if (e.target === d) close(d); });
    d.addEventListener('cancel', function (e) { e.preventDefault(); close(d); });
    return d;
  }
  // ---- the license (GNU GPL v3 from 1.1.7), in plain words (24 Nov: the footer link went to GitHub)
  var LIC = (function (o) { return o[lang] || o.en; })({"en": {"t": "GNU GPL v3 License", "s": "AdeeboMeter is free and open source. In plain words:", "i": [["Free to use", "At home, at work, anywhere - for as long as you like."], ["Free to share", "Give copies to anyone."], ["Free to change", "The code is open. Change it as you like."], ["Copies stay open", "If you share a changed copy, share its whole source under this same license, with the copyright line."], ["Its own name", "A changed copy uses its own name and logo - AdeeboMeter™ and its logo are Adeeb Khan's."], ["No warranty", "It comes as it is. Adeeb Khan isn't liable for problems that come from using it."]], "full": "The license notice (in English)"}, "fr": {"t": "Licence GNU GPL v3", "s": "AdeeboMeter est gratuit et open source. En mots simples :", "i": [["Libre d'utilisation", "À la maison, au travail, partout, aussi longtemps que vous voulez."], ["Libre de partage", "Donnez-en des copies à qui vous voulez."], ["Libre de modification", "Le code est ouvert. Modifiez-le à votre guise."], ["Les copies restent ouvertes", "Si vous partagez une copie modifiée, partagez tout son code source sous cette même licence, avec la mention de droit d'auteur."], ["Son propre nom", "Une copie modifiée porte son propre nom et son propre logo - AdeeboMeter™ et son logo appartiennent à Adeeb Khan."], ["Sans garantie", "Il est fourni tel quel. Adeeb Khan n'est pas responsable des problèmes liés à son utilisation."]], "full": "L'avis de licence (en anglais)"}, "es": {"t": "Licencia GNU GPL v3", "s": "AdeeboMeter es gratis y de código abierto. En palabras sencillas:", "i": [["Libre para usar", "En casa, en el trabajo, donde sea, todo el tiempo que quieras."], ["Libre para compartir", "Dale copias a quien quieras."], ["Libre para cambiar", "El código es abierto. Cámbialo como quieras."], ["Las copias siguen abiertas", "Si compartes una copia modificada, comparte todo su código fuente con esta misma licencia y la línea de derechos de autor."], ["Su propio nombre", "Una copia modificada usa su propio nombre y logotipo: AdeeboMeter™ y su logotipo son de Adeeb Khan."], ["Sin garantía", "Se ofrece tal cual. Adeeb Khan no se hace responsable de los problemas que surjan por usarlo."]], "full": "El aviso de licencia (en inglés)"}, "ar": {"t": "رخصة GNU GPL v3", "s": "AdeeboMeter مجاني ومفتوح المصدر. بكلمات بسيطة:", "i": [["حر في الاستخدام", "في البيت، في العمل، في أي مكان، ولأي مدة تريدها."], ["حر في المشاركة", "أعطِ نسخًا لمن تشاء."], ["حر في التعديل", "الشيفرة مفتوحة. عدّلها كما تشاء."], ["النسخ تبقى مفتوحة", "إذا شاركت نسخة معدّلة، فشارك شيفرتها المصدرية كاملة بهذه الرخصة نفسها، مع سطر حقوق النشر."], ["اسمها الخاص", "النسخة المعدّلة تحمل اسمها وشعارها الخاصين - AdeeboMeter™ وشعاره ملك لـ Adeeb Khan."], ["بلا ضمان", "يُقدَّم كما هو. لا يتحمل Adeeb Khan مسؤولية المشكلات الناتجة عن استخدامه."]], "full": "إشعار الرخصة (بالإنجليزية)"}, "bn": {"t": "GNU GPL v3 লাইসেন্স", "s": "AdeeboMeter বিনামূল্যে ও ওপেন সোর্স। সহজ ভাষায়:", "i": [["ব্যবহারে স্বাধীন", "বাড়িতে, অফিসে, যেকোনো জায়গায় - যতদিন খুশি।"], ["শেয়ারে স্বাধীন", "যাকে খুশি কপি দিন।"], ["বদলাতে স্বাধীন", "কোড খোলা। ইচ্ছেমতো বদলান।"], ["কপিও খোলা থাকে", "বদলানো কপি শেয়ার করলে তার পুরো সোর্স কোডও এই একই লাইসেন্সে, কপিরাইট লাইনসহ শেয়ার করুন।"], ["নিজের নাম", "বদলানো কপি নিজের নাম ও লোগো ব্যবহার করে - AdeeboMeter™ ও এর লোগো Adeeb Khan-এর।"], ["কোনো ওয়ারেন্টি নেই", "যেমন আছে তেমনই দেওয়া। ব্যবহার থেকে কোনো সমস্যা হলে Adeeb Khan দায়ী নন।"]], "full": "লাইসেন্সের নোটিশ (ইংরেজিতে)"}, "zh": {"t": "GNU GPL v3 许可证", "s": "AdeeboMeter 免费且开源。简单来说：", "i": [["免费使用", "在家、在公司、在任何地方，想用多久就用多久。"], ["免费分享", "可以把副本送给任何人。"], ["免费修改", "代码是开放的，可随意修改。"], ["副本保持开源", "如果分享修改后的副本，须以同一许可证公开其全部源代码，并保留版权声明。"], ["使用自己的名称", "修改后的副本须使用自己的名称和标志 - AdeeboMeter™ 及其标志归 Adeeb Khan 所有。"], ["不提供担保", "按原样提供。Adeeb Khan 不对使用中产生的问题承担责任。"]], "full": "许可证声明（英文）"}}), LICTXT = "AdeeboMeter - Copyright (C) 2026 Adeeb Khan\n\nThis program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License version 3 as published by the Free Software Foundation.\n\nThis program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details: https://www.gnu.org/licenses/gpl-3.0.html\n\nAdeeboMeter and its logo are trademarks of Adeeb Khan and are not covered by this license.\n\nVersions up to 1.1.6 were released under the MIT License.";
  function openLicense() {
    var d = document.getElementById('am-lic');
    if (!d) {
      d = document.createElement('dialog'); d.id = 'am-lic'; d.className = 'am-dl am-new'; d.setAttribute('aria-labelledby', 'am-lic-t');
      if (lang === 'ar') d.dir = 'rtl';
      d.innerHTML = '<div class="dl-card"><button class="dl-x" type="button" aria-label="' + esc(T.close) + '"><svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg></button>' +
        '<img src="/img/logo.svg" width="40" height="40" alt=""><h2 id="am-lic-t">' + esc(LIC.t) + '</h2><p class="dl-sub">' + esc(LIC.s) + '</p><ul class="nw-list">' +
        LIC.i.map(function (x) { return '<li><svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M5 12.5l4.2 4.2L19 7" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"/></svg><span><b>' + esc(x[0]) + '</b><small>' + esc(x[1]) + '</small></span></li>'; }).join('') +
        '</ul><details class="lic-full"><summary>' + esc(LIC.full) + '</summary><pre dir="ltr" lang="en">' + esc(LICTXT) + '</pre></details><p class="nw-foot">© 2026 Adeeb Khan</p></div>';
      document.body.appendChild(d);
      d.querySelector('.dl-x').addEventListener('click', function () { close(d); });
      d.addEventListener('click', function (e) { if (e.target === d) close(d); });
      d.addEventListener('cancel', function (e) { e.preventDefault(); close(d); });
    }
    if (typeof d.showModal !== 'function') return;
    if (!d.open) { d.showModal(); held(d); } d.querySelector('.dl-x').focus();
  }
  // ---- the poster: once, for a first visit - a small corner card, never over the page (24 Nov)
  var PO = {"en":{"poster":"Poster","line":"Everything AdeeboMeter does, on one page.","see":"See the poster","get":"Download the poster","alt":"The AdeeboMeter poster: what it does - the corner widget, What's wrong?, the ISP report, 254 tools, Terminal, Network Lab and more"},"fr":{"poster":"Affiche","line":"Tout ce que fait AdeeboMeter, sur une page.","see":"Voir l’affiche","get":"Télécharger l’affiche","alt":"L’affiche d’AdeeboMeter : ce qu’il fait - le widget, Qu’est-ce qui ne va pas ?, le rapport pour le fournisseur, 254 outils, Terminal, Labo réseau et plus"},"es":{"poster":"Póster","line":"Todo lo que hace AdeeboMeter, en una página.","see":"Ver el póster","get":"Descargar el póster","alt":"El póster de AdeeboMeter: lo que hace - el widget, ¿Qué pasa?, el informe para el proveedor, 254 herramientas, Terminal, Laboratorio de red y más"},"ar":{"poster":"الملصق","line":"كل ما يفعله AdeeboMeter في صفحة واحدة.","see":"شاهد الملصق","get":"نزّل الملصق","alt":"ملصق AdeeboMeter: ما يفعله - أداة الزاوية، ما الخلل؟، تقرير مزوّد الخدمة، 254 أداة، الطرفية، مختبر الشبكة والمزيد"},"bn":{"poster":"পোস্টার","line":"AdeeboMeter যা যা করে, এক পাতায়।","see":"পোস্টার দেখুন","get":"পোস্টার ডাউনলোড করুন","alt":"AdeeboMeter-এর পোস্টার: এটি কী করে - কোণের উইজেট, What's wrong?, ISP রিপোর্ট, ২৫৪টি টুল, টার্মিনাল, নেটওয়ার্ক ল্যাব ও আরও"},"zh":{"poster":"海报","line":"一张图了解 AdeeboMeter 的全部功能。","see":"查看海报","get":"下载海报","alt":"AdeeboMeter 功能海报：角落小组件、问题诊断、运营商报告、254 个工具、终端、网络实验室 等"}}[lang];
  function openPoster() {
    var d = document.getElementById('am-poster');
    if (!d) {
      d = document.createElement('dialog'); d.id = 'am-poster'; d.className = 'am-dl am-pv'; d.setAttribute('aria-label', PO.poster);
      if (lang === 'ar') d.dir = 'rtl';
      d.innerHTML = '<div class="dl-card"><button class="dl-x" type="button" aria-label="' + esc(T.close) + '"><svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg></button>' +
        '<img class="pv-img" src="/img/poster.png" width="1080" height="1350" alt="' + esc(PO.alt) + '"><p class="dl-foot"><a href="/img/poster.png" download="AdeeboMeter-poster.png">' + esc(PO.get) + '</a></p></div>';
      document.body.appendChild(d);
      d.querySelector('.dl-x').addEventListener('click', function () { close(d); });
      d.addEventListener('click', function (e) { if (e.target === d) close(d); });
      d.addEventListener('cancel', function (e) { e.preventDefault(); close(d); });
    }
    if (typeof d.showModal !== 'function') { location.href = '/img/poster.png'; return; }
    if (!d.open) { d.showModal(); held(d); } d.querySelector('.dl-x').focus();
  }
  document.addEventListener('click', function (e) {
    if (e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    var el = e.target.closest && e.target.closest('a[href="/img/poster.png"]'); if (!el || el.hasAttribute('download')) return;
    e.preventDefault(); [].forEach.call(document.querySelectorAll('details.sb-more[open], details.navmore[open]'), function (dd) { dd.removeAttribute('open'); }); openPoster();
  });
  // 6 Dec (Adeeb): the first-visit poster card is gone - it sat over the page; the poster still opens from its links
  function openNew() {
    var d = newDialog();
    if (typeof d.showModal !== 'function') { location.hash = 'new'; return; }
    if (!d.open) { d.showModal(); held(d); } d.querySelector('.dl-x').focus();
  }
  document.addEventListener('click', function (e) {
    if (e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    var el = e.target.closest && e.target.closest('a[data-whatsnew], a[href$="/LICENSE"]'); if (!el) return;
    e.preventDefault(); if (el.hasAttribute('data-whatsnew')) openNew(); else openLicense();
  });
  document.addEventListener('click', function (e) {
    if (e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    var el = e.target.closest && e.target.closest('a[data-download], a.dl, a.sb-dl, a[href="' + RELEASES + '"]');
    if (!el || el.closest('#am-dl') || el.closest('#am-send')) return;
    e.preventDefault(); open(el, el.hasAttribute('data-anyway'));
  });
})();
