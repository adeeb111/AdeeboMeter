#!/usr/bin/env python3
"""Problem pages (1.1.8): one short page per everyday problem, in all 6 languages. Each opens the matching check in the phone
app (it runs in the browser, nothing to install) and says in three lines what the Windows app sees on top. Run again after
editing: the pages are rewritten.
   python3 tools/fix_pages.py"""
import html, os, re
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'docs')
LANGS = ['en', 'fr', 'es', 'ar', 'bn', 'zh']
HTML_LANG = {'en': 'en', 'fr': 'fr-CA', 'es': 'es', 'ar': 'ar', 'bn': 'bn', 'zh': 'zh-Hans'}
DL = 'https://github.com/adeeb111/AdeeboMeter/releases/latest'

# shared words: en, fr, es, ar, bn, zh
W = {
 'check': ['Check it now', 'Vérifier maintenant', 'Comprobar ahora', 'افحص الآن', 'এখনই যাচাই করুন', '立即检查'],
 'free': ['In your browser · free · nothing to install', 'Dans votre navigateur · gratuit · rien à installer', 'En tu navegador · gratis · nada que instalar', 'في متصفحك · مجاني · لا شيء للتثبيت', 'আপনার ব্রাউজারে · বিনামূল্যে · কিছু ইনস্টল করতে হবে না', '在浏览器中 · 免费 · 无需安装'],
 'tells': ['What the check tells you', 'Ce que la vérification vous dit', 'Lo que te dice la comprobación', 'ماذا يخبرك الفحص', 'যাচাই আপনাকে কী বলে', '检查会告诉你什么'],
 'try': ['If it finds it', 'Si elle le trouve', 'Si lo encuentra', 'إذا وجده', 'যদি খুঁজে পায়', '如果发现问题'],
 'pc': ['What the Windows app sees on top', 'Ce que l’app Windows voit en plus', 'Lo que la app de Windows ve además', 'ما يراه تطبيق Windows إضافةً', 'Windows অ্যাপ আরও যা দেখে', 'Windows 应用还能看到'],
 'dl': ['Download for Windows - free', 'Télécharger pour Windows - gratuit', 'Descargar para Windows - gratis', 'تنزيل لنظام Windows - مجاناً', 'Windows-এর জন্য ডাউনলোড - বিনামূল্যে', '下载 Windows 版 - 免费'],
 'note': ['Windows 10 and 11 · no admin rights · nothing about you leaves your PC', 'Windows 10 et 11 · sans droits d’administrateur · rien sur vous ne quitte votre PC', 'Windows 10 y 11 · sin permisos de administrador · nada sobre ti sale de tu PC', 'Windows 10 و11 · دون صلاحيات المسؤول · لا شيء عنك يغادر حاسوبك', 'Windows 10 ও 11 · অ্যাডমিন অধিকার লাগে না · আপনার কিছুই পিসি থেকে বের হয় না', 'Windows 10 和 11 · 无需管理员权限 · 你的信息不会离开电脑'],
 'other': ['Other problems', 'Autres problèmes', 'Otros problemas', 'مشكلات أخرى', 'অন্য সমস্যা', '其他问题'],
 'min': ['About a minute', 'Environ une minute', 'Un minuto más o menos', 'نحو دقيقة', 'প্রায় এক মিনিট', '大约一分钟'],
}
# slug, tool, icon, then per language: title, description, dek, [3 tells], [3 tries], [3 pc]
P = [
 ('packet-loss', 'watch', 'M3 12h4l3-8 4 16 3-8h4', {
  'en': ['Packet loss: is my connection dropping?', 'Catch dropouts as they happen: a few minutes of checks from your browser show lost replies, spikes and gaps - and where to look next.', 'Calls cut out, games warp, pages stall for a second. A few minutes of checks catch the drops as they happen.',
         ['How many replies went missing, minute by minute', 'Spikes - a sudden jump in delay, then back', 'Whether it comes in bursts or all the time'],
         ['Move closer to the router or try a cable - most loss is Wi-Fi', 'Restart the router, then check again (the "Before and after" check)', 'Still dropping on a cable: your provider, with the times written down'],
         ['Which stop loses it: your PC, the Wi-Fi, the router or the provider', 'Each hop of the path, all day, without you watching', 'A report for your provider with the times and the numbers']],
  'fr': ['Perte de paquets : ma connexion coupe-t-elle?', 'Repérez les coupures sur le moment : quelques minutes de vérifications dans votre navigateur montrent les réponses perdues, les pics et les trous.', 'Les appels coupent, les jeux sautent, les pages bloquent une seconde. Quelques minutes de vérifications attrapent les coupures sur le moment.',
         ['Combien de réponses se sont perdues, minute par minute', 'Les pics - le délai qui bondit, puis revient', 'Si ça arrive par rafales ou tout le temps'],
         ['Rapprochez-vous du routeur ou essayez un câble - la plupart des pertes viennent du Wi-Fi', 'Redémarrez le routeur, puis vérifiez à nouveau (la vérification « Avant et après »)', 'Toujours des coupures sur câble : votre fournisseur, avec les heures notées'],
         ['Quel arrêt perd les paquets : votre PC, le Wi-Fi, le routeur ou le fournisseur', 'Chaque saut du chemin, toute la journée, sans que vous regardiez', 'Un rapport pour votre fournisseur avec les heures et les chiffres']],
  'es': ['Pérdida de paquetes: ¿se corta mi conexión?', 'Detecta los cortes en el momento: unos minutos de comprobaciones en tu navegador muestran respuestas perdidas, picos y huecos.', 'Las llamadas se cortan, los juegos saltan, las páginas se quedan un segundo. Unos minutos de comprobaciones atrapan los cortes en el momento.',
         ['Cuántas respuestas se perdieron, minuto a minuto', 'Picos: el retraso sube de golpe y luego vuelve', 'Si llega a ráfagas o todo el tiempo'],
         ['Acércate al router o prueba un cable: casi toda la pérdida es del Wi-Fi', 'Reinicia el router y vuelve a comprobar (la prueba «Antes y después»)', 'Si sigue cortándose por cable: tu proveedor, con las horas anotadas'],
         ['Qué parada pierde los paquetes: tu PC, el Wi-Fi, el router o el proveedor', 'Cada salto del camino, todo el día, sin que tengas que mirar', 'Un informe para tu proveedor con las horas y los números']],
  'ar': ['فقدان الحزم: هل ينقطع اتصالي؟', 'اكتشف الانقطاعات لحظة حدوثها: دقائق من الفحص في متصفحك تُظهر الردود المفقودة والقفزات والفجوات.', 'المكالمات تنقطع، والألعاب تقفز، والصفحات تتوقف لثانية. دقائق من الفحص تلتقط الانقطاعات لحظة حدوثها.',
         ['كم ردًا ضاع، دقيقة بدقيقة', 'القفزات - تأخير يرتفع فجأة ثم يعود', 'هل يأتي على دفعات أم طوال الوقت'],
         ['اقترب من الراوتر أو جرّب كابلًا - معظم الفقدان من Wi-Fi', 'أعد تشغيل الراوتر ثم افحص مجددًا (فحص «قبل وبعد»)', 'ما زال ينقطع عبر الكابل: مزوّد الخدمة، مع تسجيل الأوقات'],
         ['أي محطة تفقد الحزم: حاسوبك أم Wi-Fi أم الراوتر أم المزوّد', 'كل قفزة في المسار، طوال اليوم، دون أن تراقب', 'تقرير لمزوّدك بالأوقات والأرقام']],
  'bn': ['প্যাকেট লস: আমার সংযোগ কি কেটে যাচ্ছে?', 'বিচ্ছিন্নতা ঘটার সময়ই ধরুন: ব্রাউজারে কয়েক মিনিটের যাচাই হারানো উত্তর, হঠাৎ বৃদ্ধি আর ফাঁক দেখায়।', 'কল কেটে যায়, গেম লাফায়, পেজ এক সেকেন্ড আটকে থাকে। কয়েক মিনিটের যাচাই সেই মুহূর্তেই বিচ্ছিন্নতা ধরে।',
         ['মিনিটে মিনিটে কতগুলো উত্তর হারিয়েছে', 'হঠাৎ বৃদ্ধি - দেরি লাফিয়ে বাড়ে, তারপর ফিরে আসে', 'এটা কি ঝাঁকে ঝাঁকে আসে, নাকি সবসময়'],
         ['রাউটারের কাছে যান বা কেবল ব্যবহার করুন - বেশিরভাগ লস Wi-Fi-এর', 'রাউটার রিস্টার্ট করে আবার যাচাই করুন ("আগে ও পরে" যাচাই)', 'কেবলেও কেটে গেলে: সময় লিখে রেখে আপনার প্রোভাইডারকে জানান'],
         ['কোন জায়গায় হারায়: আপনার পিসি, Wi-Fi, রাউটার নাকি প্রোভাইডার', 'পথের প্রতিটি হপ, সারাদিন, আপনাকে দেখতে না হয়েই', 'সময় আর সংখ্যাসহ আপনার প্রোভাইডারের জন্য রিপোর্ট']],
  'zh': ['丢包：我的网络在断吗？', '在发生时抓住断线：在浏览器里检查几分钟，就能看到丢失的回复、延迟突增和中断。', '通话断断续续，游戏瞬移，网页卡住一秒。检查几分钟，就能在发生时抓住断线。',
         ['每分钟丢了多少回复', '突增 - 延迟突然变高，然后恢复', '是一阵一阵，还是一直都有'],
         ['靠近路由器或换用网线 - 大多数丢包来自 Wi-Fi', '重启路由器后再检查一次（“前后对比”检查）', '用网线仍然断：联系运营商，并记下时间'],
         ['在哪一站丢的：你的电脑、Wi-Fi、路由器还是运营商', '路径上的每一跳，全天记录，无需你盯着', '给运营商的报告，附上时间和数字']]}),
 ('dns-not-working', 'dns', 'M4 6h16M4 12h10M4 18h6', {
  'en': ['DNS not working? Check name lookups', 'Sites won\'t open but the internet seems up? Look a name up through two DNS services and see which one answers, and how fast.', 'Sites won\'t open, yet apps still work. Often it\'s the name lookup, not the internet. Ask two DNS services and compare.',
         ['Whether a name gets an address at all', 'Two DNS services side by side - does only one fail?', 'How long each takes to answer'],
         ['Only one fails: switch your PC or router to the other DNS service', 'Both fail for one site: the problem is that site\'s own setup', 'Both fail for every site: restart the router, then look at the provider'],
         ['Which DNS your PC really uses, and whether it\'s your router or the provider', 'Lookups timed all day, so a slow evening shows on the graph', 'A one-click flush of the PC\'s DNS cache']],
  'fr': ['Le DNS ne fonctionne pas? Vérifiez les recherches de noms', 'Les sites ne s’ouvrent pas mais Internet semble fonctionner? Cherchez un nom via deux services DNS et voyez lequel répond, et à quelle vitesse.', 'Les sites ne s’ouvrent pas, mais les applis marchent. Souvent c’est la recherche de nom, pas Internet. Demandez à deux services DNS et comparez.',
         ['Si un nom obtient bien une adresse', 'Deux services DNS côte à côte - un seul échoue-t-il?', 'Le temps de réponse de chacun'],
         ['Un seul échoue : passez votre PC ou votre routeur à l’autre service DNS', 'Les deux échouent pour un site : le problème est chez ce site', 'Les deux échouent pour tous les sites : redémarrez le routeur, puis voyez le fournisseur'],
         ['Quel DNS votre PC utilise vraiment, et s’il s’agit du routeur ou du fournisseur', 'Les recherches chronométrées toute la journée : une soirée lente se voit sur le graphique', 'Vider le cache DNS du PC en un clic']],
  'es': ['¿El DNS no funciona? Comprueba la búsqueda de nombres', '¿Las webs no abren pero internet parece funcionar? Busca un nombre en dos servicios DNS y mira cuál responde, y cuánto tarda.', 'Las webs no abren, pero las apps sí. Muchas veces es la búsqueda del nombre, no internet. Pregunta a dos servicios DNS y compara.',
         ['Si un nombre recibe una dirección', 'Dos servicios DNS lado a lado: ¿falla solo uno?', 'Cuánto tarda cada uno en responder'],
         ['Falla solo uno: cambia tu PC o router al otro servicio DNS', 'Fallan los dos con una web: el problema es de esa web', 'Fallan los dos con todas: reinicia el router y luego mira al proveedor'],
         ['Qué DNS usa de verdad tu PC, y si es el router o el proveedor', 'Búsquedas cronometradas todo el día: una tarde lenta se ve en el gráfico', 'Vaciar la caché DNS del PC con un clic']],
  'ar': ['DNS لا يعمل؟ افحص البحث عن الأسماء', 'المواقع لا تفتح لكن الإنترنت يبدو يعمل؟ ابحث عن اسم عبر خدمتي DNS وشاهد أيهما يجيب، وبأي سرعة.', 'المواقع لا تفتح، لكن التطبيقات تعمل. غالبًا المشكلة في البحث عن الاسم لا في الإنترنت. اسأل خدمتي DNS وقارن.',
         ['هل يحصل الاسم على عنوان أصلًا', 'خدمتا DNS جنبًا إلى جنب - هل تفشل واحدة فقط؟', 'كم تستغرق كل منهما للإجابة'],
         ['تفشل واحدة فقط: حوّل حاسوبك أو الراوتر إلى الخدمة الأخرى', 'تفشل الاثنتان لموقع واحد: المشكلة في إعداد ذلك الموقع', 'تفشل الاثنتان لكل المواقع: أعد تشغيل الراوتر، ثم راجع المزوّد'],
         ['أي DNS يستخدمه حاسوبك فعلًا، وهل هو الراوتر أم المزوّد', 'قياس البحث طوال اليوم، فتظهر الأمسية البطيئة على الرسم', 'مسح ذاكرة DNS في الحاسوب بنقرة']],
  'bn': ['DNS কাজ করছে না? নাম খোঁজা যাচাই করুন', 'সাইট খুলছে না অথচ ইন্টারনেট চলছে বলে মনে হয়? দুটি DNS সেবায় একটি নাম খুঁজে দেখুন কোনটি উত্তর দেয়, কত দ্রুত।', 'সাইট খোলে না, অথচ অ্যাপ চলে। প্রায়ই সমস্যা নাম খোঁজায়, ইন্টারনেটে নয়। দুটি DNS সেবাকে জিজ্ঞেস করে তুলনা করুন।',
         ['একটি নাম আদৌ ঠিকানা পায় কি না', 'দুটি DNS সেবা পাশাপাশি - শুধু একটি কি ব্যর্থ হয়?', 'প্রতিটি উত্তর দিতে কত সময় নেয়'],
         ['শুধু একটি ব্যর্থ: পিসি বা রাউটারকে অন্য DNS সেবায় বদলান', 'একটি সাইটে দুটোই ব্যর্থ: সমস্যা সেই সাইটের নিজস্ব সেটআপে', 'সব সাইটে দুটোই ব্যর্থ: রাউটার রিস্টার্ট করুন, তারপর প্রোভাইডার দেখুন'],
         ['আপনার পিসি আসলে কোন DNS ব্যবহার করে, সেটা রাউটার নাকি প্রোভাইডার', 'সারাদিন নাম খোঁজার সময় মাপা, তাই ধীর সন্ধ্যা গ্রাফে দেখা যায়', 'এক ক্লিকে পিসির DNS ক্যাশ পরিষ্কার']],
  'zh': ['DNS 不工作？检查域名解析', '网站打不开，但网络似乎正常？通过两个 DNS 服务查询同一个名称，看哪个有回应、速度多快。', '网站打不开，但应用还能用。问题常常出在域名解析，而不是网络本身。问两个 DNS 服务并比较。',
         ['名称能否得到地址', '两个 DNS 服务并排比较 - 是否只有一个失败？', '每个服务的回应时间'],
         ['只有一个失败：把电脑或路由器改用另一个 DNS 服务', '某个网站两个都失败：问题在那个网站自己的设置', '所有网站两个都失败：重启路由器，然后联系运营商'],
         ['你的电脑实际用的是哪个 DNS，是路由器还是运营商的', '全天记录解析耗时，晚上变慢会显示在图上', '一键清除电脑的 DNS 缓存']]}),
 ('bufferbloat', 'speed', 'M5 18a8 8 0 1 1 14 0M12 14l4-5', {
  'en': ['Lag when someone downloads? Check bufferbloat', 'Games and calls lag the moment someone streams or downloads? A speed test that times the delay under load shows whether your router is queueing too much.', 'The connection is fine until someone starts a download - then every call and game lags. That\'s bufferbloat: the router queues too much.',
         ['Your speed down and up', 'The delay when idle and while the line is full', 'How much the delay grows under load - the real test'],
         ['Turn on your router\'s SQM, Smart Queue or QoS - it\'s made for this', 'No such setting: cap downloads a little below your speed', 'Still bad: ask your provider about a router that handles queues'],
         ['Which app is filling the line right now', 'Lag spikes on the graph, with what was downloading at the time', 'Game ping to the real servers, and whose lag it is']],
  'fr': ['Du lag quand quelqu’un télécharge? Vérifiez le bufferbloat', 'Les jeux et les appels ralentissent dès que quelqu’un regarde une vidéo ou télécharge? Un test de vitesse qui mesure le délai sous charge montre si votre routeur met trop en file d’attente.', 'La connexion va bien jusqu’à ce que quelqu’un lance un téléchargement - puis chaque appel et chaque jeu traîne. C’est le bufferbloat : le routeur met trop en file d’attente.',
         ['Votre vitesse en réception et en envoi', 'Le délai au repos et quand la ligne est pleine', 'De combien le délai grimpe sous charge - le vrai test'],
         ['Activez le SQM, Smart Queue ou la QoS de votre routeur - c’est fait pour ça', 'Pas de tel réglage : limitez les téléchargements un peu sous votre vitesse', 'Toujours mauvais : demandez à votre fournisseur un routeur qui gère les files'],
         ['Quelle appli remplit la ligne en ce moment', 'Les pics de lag sur le graphique, avec ce qui se téléchargeait', 'Le ping de jeu vers les vrais serveurs, et à qui revient le lag']],
  'es': ['¿Lag cuando alguien descarga? Comprueba el bufferbloat', '¿Los juegos y las llamadas van con retraso en cuanto alguien ve vídeos o descarga? Una prueba de velocidad que mide el retraso con carga muestra si tu router acumula demasiado.', 'La conexión va bien hasta que alguien empieza una descarga: entonces cada llamada y cada juego va con lag. Es el bufferbloat: el router acumula demasiado.',
         ['Tu velocidad de bajada y subida', 'El retraso en reposo y con la línea llena', 'Cuánto crece el retraso con carga: la prueba de verdad'],
         ['Activa SQM, Smart Queue o QoS en tu router: sirve justo para esto', 'Sin ese ajuste: limita las descargas un poco por debajo de tu velocidad', 'Sigue mal: pide a tu proveedor un router que gestione las colas'],
         ['Qué app está llenando la línea ahora', 'Picos de lag en el gráfico, con lo que se descargaba en ese momento', 'El ping de juego a los servidores reales, y de quién es el lag']],
  'ar': ['تأخير عندما يُنزّل أحدهم؟ افحص الانتفاخ المؤقت', 'الألعاب والمكالمات تتأخر لحظة أن يشاهد أحدهم فيديو أو يُنزّل؟ اختبار سرعة يقيس التأخير تحت الحمل يُظهر إن كان الراوتر يُكدّس أكثر من اللازم.', 'الاتصال جيد حتى يبدأ أحدهم تنزيلًا - ثم تتأخر كل مكالمة ولعبة. هذا هو الانتفاخ المؤقت: الراوتر يُكدّس أكثر من اللازم.',
         ['سرعة التنزيل والرفع', 'التأخير في الهدوء وأثناء امتلاء الخط', 'كم يزيد التأخير تحت الحمل - الاختبار الحقيقي'],
         ['فعّل SQM أو Smart Queue أو QoS في الراوتر - صُمم لهذا', 'لا يوجد هذا الإعداد: حدّ التنزيل قليلًا تحت سرعتك', 'ما زال سيئًا: اطلب من المزوّد راوترًا يدير الطوابير'],
         ['أي تطبيق يملأ الخط الآن', 'قفزات التأخير على الرسم، مع ما كان يُنزّل وقتها', 'زمن الاستجابة في الألعاب إلى الخوادم الحقيقية، ومن المسؤول عن التأخير']],
  'bn': ['কেউ ডাউনলোড করলে ল্যাগ? বাফারব্লোট যাচাই করুন', 'কেউ ভিডিও দেখলে বা ডাউনলোড করলেই গেম আর কল ল্যাগ করে? চাপের মধ্যে দেরি মাপা স্পিড টেস্ট দেখায় রাউটার বেশি জমিয়ে রাখছে কি না।', 'কেউ ডাউনলোড শুরু না করা পর্যন্ত সংযোগ ঠিক থাকে - তারপর প্রতিটি কল আর গেম ল্যাগ করে। এটাই বাফারব্লোট: রাউটার বেশি জমিয়ে রাখে।',
         ['আপনার ডাউনলোড ও আপলোড গতি', 'অলস অবস্থায় আর লাইন ভরা অবস্থায় দেরি', 'চাপে দেরি কতটা বাড়ে - আসল পরীক্ষা'],
         ['রাউটারের SQM, Smart Queue বা QoS চালু করুন - এটার জন্যই তৈরি', 'এমন সেটিং নেই: ডাউনলোড আপনার গতির একটু নিচে সীমিত করুন', 'তবুও খারাপ: প্রোভাইডারের কাছে এমন রাউটার চান যা কিউ সামলায়'],
         ['এই মুহূর্তে কোন অ্যাপ লাইন ভরিয়ে রাখছে', 'গ্রাফে ল্যাগের হঠাৎ বৃদ্ধি, তখন কী ডাউনলোড হচ্ছিল সহ', 'আসল সার্ভারে গেম পিং, আর ল্যাগ কার দিকে']],
  'zh': ['有人下载时就卡？检查缓冲膨胀', '有人看视频或下载时游戏和通话就卡？测量负载下延迟的测速能看出路由器是否排队过多。', '平时网络正常，一有人开始下载 - 每个通话和游戏都卡。这就是缓冲膨胀：路由器排队太多。',
         ['你的下载和上传速度', '空闲时和线路占满时的延迟', '负载下延迟增加多少 - 这才是真正的测试'],
         ['打开路由器的 SQM、Smart Queue 或 QoS - 就是为此设计的', '没有这类设置：把下载限制在略低于你的速度', '仍然很差：请运营商提供能管理队列的路由器'],
         ['此刻是哪个应用占满了线路', '图上的延迟突增，以及当时在下载什么', '到真实游戏服务器的延迟，以及卡顿出在哪一方']]}),
 ('vpn-leak', 'vpnleak', 'M12 3l7 3v5c0 4.5-3 8-7 10-4-2-7-5.5-7-10V6z', {
  'en': ['VPN leak check: does your real address slip out?', 'Turn your VPN on and check what websites see: your address, your provider, and whether your real address leaks through.', 'A VPN should hide where you are. Turn it on, then see what websites actually see.',
         ['The address websites see, and whose network it belongs to', 'Whether your real provider still shows', 'Whether IPv6 goes around the VPN'],
         ['Your real provider shows: the VPN isn\'t covering this browser', 'IPv6 leaks: turn on the VPN\'s IPv6 protection, or turn IPv6 off', 'Still leaking: switch the VPN to a full tunnel'],
         ['Whether the VPN is a full tunnel or only some apps', 'Which DNS your PC really asks while the VPN is on', 'Your path on a world map, starting from the VPN\'s exit']],
  'fr': ['Test de fuite VPN : votre vraie adresse s’échappe-t-elle?', 'Activez votre VPN et vérifiez ce que voient les sites : votre adresse, votre fournisseur, et si votre vraie adresse fuit.', 'Un VPN doit cacher où vous êtes. Activez-le, puis voyez ce que les sites voient vraiment.',
         ['L’adresse que voient les sites, et à quel réseau elle appartient', 'Si votre vrai fournisseur apparaît encore', 'Si l’IPv6 contourne le VPN'],
         ['Votre vrai fournisseur apparaît : le VPN ne couvre pas ce navigateur', 'L’IPv6 fuit : activez la protection IPv6 du VPN, ou désactivez l’IPv6', 'Toujours des fuites : passez le VPN en tunnel complet'],
         ['Si le VPN est un tunnel complet ou seulement pour certaines applis', 'Quel DNS votre PC interroge vraiment quand le VPN est actif', 'Votre chemin sur une carte du monde, à partir de la sortie du VPN']],
  'es': ['Prueba de fugas de VPN: ¿se escapa tu dirección real?', 'Activa tu VPN y mira lo que ven las webs: tu dirección, tu proveedor y si tu dirección real se filtra.', 'Una VPN debe ocultar dónde estás. Actívala y mira lo que ven de verdad las webs.',
         ['La dirección que ven las webs, y de qué red es', 'Si todavía aparece tu proveedor real', 'Si el IPv6 rodea la VPN'],
         ['Aparece tu proveedor real: la VPN no cubre este navegador', 'Se filtra el IPv6: activa la protección IPv6 de la VPN o apaga el IPv6', 'Sigue filtrándose: pon la VPN en túnel completo'],
         ['Si la VPN es un túnel completo o solo para algunas apps', 'Qué DNS consulta de verdad tu PC con la VPN activa', 'Tu camino en un mapa del mundo, desde la salida de la VPN']],
  'ar': ['فحص تسرّب VPN: هل يتسرّب عنوانك الحقيقي؟', 'شغّل VPN وافحص ما تراه المواقع: عنوانك ومزوّدك وهل يتسرّب عنوانك الحقيقي.', 'يُفترض أن يُخفي VPN مكانك. شغّله، ثم شاهد ما تراه المواقع فعلًا.',
         ['العنوان الذي تراه المواقع، ولأي شبكة ينتمي', 'هل ما زال مزوّدك الحقيقي يظهر', 'هل يلتف IPv6 حول VPN'],
         ['يظهر مزوّدك الحقيقي: VPN لا يغطي هذا المتصفح', 'تسرّب IPv6: فعّل حماية IPv6 في VPN أو أوقف IPv6', 'ما زال يتسرّب: حوّل VPN إلى نفق كامل'],
         ['هل VPN نفق كامل أم لبعض التطبيقات فقط', 'أي DNS يسأله حاسوبك فعلًا أثناء تشغيل VPN', 'مسارك على خريطة العالم، بدءًا من مخرج VPN']],
  'bn': ['VPN লিক যাচাই: আপনার আসল ঠিকানা কি বেরিয়ে যায়?', 'VPN চালু করে দেখুন ওয়েবসাইটগুলো কী দেখে: আপনার ঠিকানা, প্রোভাইডার, আর আসল ঠিকানা ফাঁস হয় কি না।', 'VPN আপনার অবস্থান লুকানোর কথা। চালু করুন, তারপর দেখুন ওয়েবসাইটগুলো আসলে কী দেখে।',
         ['ওয়েবসাইট যে ঠিকানা দেখে, আর সেটা কোন নেটওয়ার্কের', 'আপনার আসল প্রোভাইডার এখনও দেখা যায় কি না', 'IPv6 কি VPN এড়িয়ে যায়'],
         ['আসল প্রোভাইডার দেখা যায়: VPN এই ব্রাউজার ঢাকছে না', 'IPv6 ফাঁস: VPN-এর IPv6 সুরক্ষা চালু করুন, বা IPv6 বন্ধ করুন', 'তবুও ফাঁস: VPN-কে পূর্ণ টানেলে দিন'],
         ['VPN পূর্ণ টানেল নাকি শুধু কিছু অ্যাপের জন্য', 'VPN চালু থাকা অবস্থায় পিসি আসলে কোন DNS-কে জিজ্ঞেস করে', 'বিশ্ব মানচিত্রে আপনার পথ, VPN-এর বের হওয়ার জায়গা থেকে']],
  'zh': ['VPN 泄漏检测：你的真实地址会泄露吗？', '打开 VPN，检查网站看到了什么：你的地址、你的运营商，以及真实地址是否泄漏。', 'VPN 应该隐藏你的位置。打开它，然后看看网站实际看到了什么。',
         ['网站看到的地址，以及它属于哪个网络', '是否仍显示你真实的运营商', 'IPv6 是否绕过了 VPN'],
         ['显示了真实运营商：VPN 没有覆盖这个浏览器', 'IPv6 泄漏：打开 VPN 的 IPv6 保护，或关闭 IPv6', '仍在泄漏：把 VPN 改为全隧道'],
         ['VPN 是全隧道还是只对部分应用', 'VPN 开启时你的电脑实际询问哪个 DNS', '你的路径在世界地图上，从 VPN 出口开始']]}),
]
ICON = {'tells': 'M9 12l2 2 4-4M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18z', 'try': 'M5 12h14M13 6l6 6-6 6', 'pc': 'M3 4h18v12H3zM8 20h8M12 16v4'}

def svg(d, cls=''): return '<svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"%s><path d="%s"/></svg>' % (cls, d)
def pre(l): return '' if l == 'en' else '/' + l
def w(k, l): return W[k][LANGS.index(l)]
def e(s): return html.escape(s, quote=True)

def head_from(l, slug, title, desc):
    """the guide page's head (theme, styles, language scripts, sitebar) with this page's title, description and alternates"""
    src = open(os.path.join(D, ('' if l == 'en' else l + '/') + 'wifi-or-isp.html'), encoding='utf-8').read()
    h = src[:src.index('<main>')]
    url = 'https://adeebometer.com%s/%s.html' % (pre(l), slug)
    h = re.sub(r'data-language-route="[^"]*"', 'data-language-route="/%s.html"' % slug, h)
    h = re.sub(r'<title>[^<]*</title>', '<title>%s | AdeeboMeter</title>' % e(title), h)
    h = re.sub(r'<meta name="description" content="[^"]*">', '<meta name="description" content="%s">' % e(desc), h)
    h = re.sub(r'<link rel="canonical" href="[^"]*">', '<link rel="canonical" href="%s">' % url, h)
    h = re.sub(r'<meta property="og:title" content="[^"]*">', '<meta property="og:title" content="%s | AdeeboMeter">' % e(title), h)
    h = re.sub(r'<meta property="og:description" content="[^"]*">', '<meta property="og:description" content="%s">' % e(desc), h)
    h = re.sub(r'<meta property="og:url" content="[^"]*">', '<meta property="og:url" content="%s">' % url, h)
    h = re.sub(r'<script type="application/ld\+json"[^>]*>.*?</script>\n?', '', h, flags=re.S)
    h = re.sub(r'(<link rel="alternate" hreflang="[^"]*" href="https://adeebometer.com(?:/[a-z]{2})?/)wifi-or-isp\.html">', r'\g<1>%s.html">' % slug, h)
    assert 'wifi-or-isp' not in h, (l, slug)
    return h

def page(l, slug, tool, icon, t):
    title, desc, dek, tells, tries, pcs = t
    app = '%s/app.html?t=%s' % (pre(l), tool)
    b = ['<main class="fixp">', '<h1>%s</h1>' % e(title), '<p class="dek">%s</p>' % e(dek),
         '<p><a class="btn" href="%s">%s%s</a></p>' % (app, svg(icon), e(w('check', l))),
         '<ul class="meta"><li>%s</li><li>%s</li></ul>' % (e(w('free', l)), e(w('min', l)))]
    for k, items in (('tells', tells), ('try', tries), ('pc', pcs)):
        b.append('<h2>%s</h2>' % e(w(k, l)))
        b.append('<ul class="fix-list">' + ''.join('<li>%s<span>%s</span></li>' % (svg(ICON[k], ' class="fx-go"' if k == 'try' else ''), e(x)) for x in items) + '</ul>')
    b.append('<p><a class="btn" data-download href="%s">%s</a></p><p class="sc-note">%s</p>' % (DL, e(w('dl', l)), e(w('note', l))))
    others = [(s, ts[l][0]) for s, _, _, ts in P if s != slug]
    b.append('<h2>%s</h2><ul>' % e(w('other', l)) + ''.join('<li><a href="%s/%s.html">%s</a></li>' % (pre(l), s, e(n)) for s, n in others) + '</ul>')
    b.append('</main>\n</body>\n</html>\n')
    return '\n'.join(b)

def main():
    sm = open(os.path.join(D, 'sitemap.xml'), encoding='utf-8').read()
    for slug, tool, icon, T in P:
        for l in LANGS:
            p = os.path.join(D, ('' if l == 'en' else l + '/') + slug + '.html')
            out = head_from(l, slug, T[l][0], T[l][1]) + page(l, slug, tool, icon, T[l])
            open(p, 'w', encoding='utf-8', newline='').write(out)
            loc = 'https://adeebometer.com%s/%s.html' % (pre(l), slug)
            if loc + '<' not in sm: sm = sm.replace('</urlset>', '  <url><loc>%s</loc><lastmod>2026-12-02</lastmod></url>\n</urlset>' % loc)
    open(os.path.join(D, 'sitemap.xml'), 'w', encoding='utf-8', newline='').write(sm)
    print('pages:', len(P) * len(LANGS))

if __name__ == '__main__': main()
