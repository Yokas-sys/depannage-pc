import sys, os, json, re
def parse(path):
    raw=open(path,'rb').read()
    txt=raw.decode('utf-16') if raw[:2] in (b'\xff\xfe',b'\xfe\xff') else raw.decode('utf-8-sig')
    ops=[]; key=None; pending=''
    for line in txt.splitlines():
        line=line.strip()
        if pending: line=pending+line; pending=''
        if line.endswith('\\'): pending=line[:-1]; continue
        if not line or line.startswith(';') or line.startswith('Windows Registry'): continue
        if line.startswith('['):
            k=line[1:-1]
            if k.startswith('-'): ops.append({'op':'deletekey','key':k[1:]}); key=None
            else: key=k
            continue
        m=re.match(r'^(@|"(?:[^"\\]|\\.)*")=(.*)$',line)
        if not m or key is None: ops.append({'op':'unknown','line':line}); continue
        name=m.group(1); name='' if name=='@' else name[1:-1].replace('\\\\','\\').replace('\\"','"')
        v=m.group(2)
        if v=='-': ops.append({'op':'deletevalue','key':key,'name':name}); continue
        if v.startswith('dword:'): ops.append({'op':'set','key':key,'name':name,'type':'DWord','value':int(v[6:],16)})
        elif v.startswith('"'): ops.append({'op':'set','key':key,'name':name,'type':'String','value':v[1:-1].replace('\\\\','\\').replace('\\"','"')})
        elif v.startswith('hex(b):'): ops.append({'op':'set','key':key,'name':name,'type':'QWord','value':int(''.join(reversed(v[7:].split(','))),16)})
        elif v.startswith('hex:'): ops.append({'op':'set','key':key,'name':name,'type':'Binary','value':v[4:].replace(',','')})
        else: ops.append({'op':'unknown','line':line})
    return ops
d=sys.argv[1]; out={}
for f in sorted(os.listdir(d)):
    if f.endswith('.reg'): out[f[:-4]]=parse(os.path.join(d,f))
json.dump(out,open(sys.argv[2],'w'),indent=1)
for k,v in out.items():
    kinds={o['op'] for o in v}
    if kinds-{'set','deletevalue'}: print(k,kinds)
