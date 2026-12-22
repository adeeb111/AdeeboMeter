# the setup window in every language: pictures to look at; the language comes from the settings of an installed 1.1.8
from data import *
def go():
    install(OLD, 'old', '1.1.8'); time.sleep(8); killall()
    for l in ('en', 'fr', 'es', 'ar', 'bn', 'zh'):
        seed(mine={**MINE, 'lang': l}); p, w = start_setup(NEW); time.sleep(1.5)
        if w: from_, to = w['rect'][:2], w['rect'][2:]; ImageGrab.grab((*from_, *to), include_layered_windows=True).save(OUT / f'setup-{l}.png'); dump(w['h'], 'setup-' + l)
        check(f'setup window with {l}', 'opens; the picture is looked at by a person', w and w['rect'], w); p.kill(); time.sleep(2)
about(); wipe(); part(go); finish()
