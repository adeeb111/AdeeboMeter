# judge.py dirs... : a first pass by words; every line is then read by me. R/W/CT; false alarms and high-confidence statements apart
import json,re,sys,collections
sys.stdout.reconfigure(encoding='utf-8'); import os
def J(t):
    try: return json.loads(t)
    except ValueError: return None
def tr(j): return ((j or {}).get('trust') or {}).get('confidence')
WANT={'cpu':r'processor|CPU','memory':r'memory is|memory.*full','disk':r"the disk is .*busy|disk can't keep up|is moving the most data",'space':r'free space|nearly full|space on|drive .*full|0% free|[Ll]ow space|\d (GB|MB) (free|left)','dns_all':r"addresses can't be found|DNS",'dns_slow':r'name lookups take|DNS.*(ms|slow)','dns_flap':r"DNS|addresses.*(comes and goes|failed)|can't be found",'noinet':r'nothing beyond it|Nothing online answers|internet isn.t answering','route':r'no default gateway|found a router|found no router','adapter':r"isn't connected to any network",'slow':r'slow to answer|internet takes','loss':r'comes and goes|[Ll]oss|lost|got no answer','bigload':r'download|traffic|line is (busy|full)|using','service':r'No answer on port 443|timeout','dns_name':r"didn't resolve|doesn't resolve|not found|no such name|can't be found"}
def main(c):
    for a in c['answers'][::-1]:
        if a['q']==('check_destination' if c['condition'] in('service','dns_name') else 'diagnose'): return a
def judge(c):
    a=main(c)
    if not a: return 'V','not asked'
    t=a.get('text',''); j=J(t); 
    if c['condition'] in('service','dns_name'):
        return ('CT' if a['exit'] else 'R' if re.search(WANT[c['condition']],t) else 'W'), re.sub(r'\s+',' ',t)[:170]
    if not isinstance(j,dict): return 'CT',t[:150]
    h=j.get('headline',''); e=' || '.join(x['what']+': '+x['value'] for x in j.get('evidence_for',[]) if x['level'] in(1,2)); k=c['condition']
    if j.get('confidence')=='insufficient': return 'CT',h[:170]
    if k.startswith('two:'):
        n=[p for p in k[4:].split('+') if re.search(WANT[p],h+' '+e)]; return ('R' if len(n)==2 else 'HALF' if n else 'W'),str(n)+' '+h[:200]
    if k.startswith('ended:'): return 'E','L%s '%j.get('level')+h[:170]
    return ('R' if re.search(WANT[k],h) else 'W'),h[:200]
if __name__=='__main__':
    n=collections.Counter(); out=[]
    for d in sys.argv[1:]:
        for c in json.load(open(d+'/cases.json')):
            if c['condition']=='kept': continue
            if c['condition']=='healthy':
                L=[]
                for a in c['answers']:
                    j=J(a.get('text',''))
                    if not isinstance(j,dict): continue
                    if a['q']=='diagnose': L.append('L%s %s :: '%(j.get('level'),j.get('headline','')[:110])+' | '.join((x['what']+': '+x['value'])[:120] for x in j.get('evidence_for',[]) if x['level']==2 and 'VMBUS' not in x['what']))
                    elif (j.get('level') or 0)==2 or j.get('verdict')=='problem' or (a['q']=='status' and j.get('level')): L.append('%s L%s %s'%(a['q'],j.get('level'),(j.get('finding') or j.get('verdict'))[:140]))
                print(c['id'],'healthy',c['details']['use'],c['env'],c['family'],'\n      '+'\n      '.join(L)); n['healthy']+=1; continue
            v,h=judge(c); n[v]+=1; out.append({'name':c['id']+' '+c['condition'],'expected':c['condition'],'got':h,'result':{'R':'pass','W':'fail','HALF':'fail','CT':'can\'t tell','E':'read by hand','V':'not tested'}[v],'seconds':round(c.get('t_end',0)-c.get('t_start',0))}); print(c['id'],v,c['condition'],json.dumps(c['details'])[:80],'->',h)
            for a in c['answers']:
                j=J(a.get('text',''))
                if isinstance(j,dict) and a['q']!='diagnose' and (tr(j)=='high' or j.get('confidence')=='Confirmed') and (j.get('level')==0) and a['q']=='status': print('      HIGH "fine":',a['q'],j.get('verdict')[:60]); break
    print(n)
    if os.environ.get('GITHUB_STEP_SUMMARY'):
        json.dump(out,open(sys.argv[1]+'/results.json','w'),indent=1)
        with open(os.environ['GITHUB_STEP_SUMMARY'],'a',encoding='utf-8') as f: f.write('First pass by words; the verdicts that count are read by a person or an examiner.\n\n| case | result | main answer |\n|---|---|---|\n'+''.join('| %s | %s | %s |\n'%(o['name'],o['result'],o['got'].replace('|','/')) for o in out))
