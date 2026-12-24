import pandas as pd, numpy as np
c=pd.read_parquet('conn.parquet'); a=pd.read_csv('ann.tsv',sep='\t',low_memory=False)
col='Excitatory x Connectivity'
def ids(t): m=a[(a.cell_type==t)|(a.hemibrain_type==t)]; return {r.root_id:(t,r.side) for r in m.itertuples()}
IN={}; OUT={}
for t in ['LC4','LPLC2','LC6','LPLC1']: IN.update(ids(t))
for t in ['DNp01','DNp02','DNp11','DNa01','DNa02','DNp09','MDN']: OUT.update(ids(t))
fi=c[c.Presynaptic_ID.isin(IN)].groupby('Postsynaptic_ID')[col].apply(lambda x:x.abs().sum())
to=c[c.Postsynaptic_ID.isin(OUT)].groupby('Presynaptic_ID')[col].apply(lambda x:x.abs().sum())
mid=pd.concat([fi,to],axis=1,keys=['i','o']).dropna()
mid=mid[~mid.index.isin(set(IN)|set(OUT))]
mid['s']=np.sqrt(mid.i*mid.o); mid=mid.sort_values('s',ascending=False).head(150)
N=list(IN)+list(OUT)+list(mid.index); ix={n:i for i,n in enumerate(N)}
e=c[c.Presynaptic_ID.isin(ix)&c.Postsynaptic_ID.isin(ix)&(c.Connectivity>=3)]
e=e[~(e.Presynaptic_ID.isin(IN)&e.Postsynaptic_ID.isin(IN))]
role=[]
for n in N:
    t,s=IN.get(n) or OUT.get(n) or ('mid','-'); role.append((t,str(s)[0]))
pre=e.Presynaptic_ID.map(ix).to_numpy(); post=e.Postsynaptic_ID.map(ix).to_numpy(); w=e[col].to_numpy()
with open('fly.txt','w') as f:
    f.write(f"{len(N)} {len(pre)}\n")
    for t,s in role: f.write(f"{t} {s}\n")
    for p,q,v in zip(pre,post,w): f.write(f"{p} {q} {int(v)}\n")
print(len(N),len(pre))
# LIF test
n=len(N); order=np.argsort(pre); pre,post,w=pre[order],post[order],w[order]
def run(stim,rate,ms=400,seed=1):
    r=np.random.default_rng(seed); v=np.zeros(n); g=np.zeros(n); ref=np.zeros(n); D=np.zeros((2,n)); cnt=np.zeros(n)
    q=[np.zeros(n) for _ in range(3)]
    idx=np.array([i for i,x in enumerate(role) if stim(x)])
    for t in range(ms*2):
        h=0.5
        g+=q.pop(0); q.append(np.zeros(n))
        v=np.where(ref>0,0,v+h*(g-v)/20); g-=h*g/5; ref-=h
        sp=v>7
        if len(idx): sp[idx]|=r.random(len(idx))<rate*h/1000
        v[sp]=0; ref[sp]=2.2; cnt+=sp
        if sp.any():
            m=sp[pre]; np.add.at(q[-1],post[m],0.275*w[m])
    out={}
    for i,(t,s) in enumerate(role):
        if t.startswith('DN') or t=='MDN': out[t+s]=out.get(t+s,0)+cnt[i]*1000/ms
    return {k:int(v) for k,v in sorted(out.items()) if v}
for rate in (2,5,8,12,18,30,60):
    for side in 'lr':
        o=run(lambda x:x[0] in('LC4','LPLC2') and x[1]==side,rate,600)
        print(rate,side,'p01',(o.get('DNp01l',0)+o.get('DNp01r',0))//2,'p0211 L',o.get('DNp02l',0)+o.get('DNp11l',0),'R',o.get('DNp02r',0)+o.get('DNp11r',0),'p09',(o.get('DNp09l',0)+o.get('DNp09r',0))//2,'a L',o.get('DNa01l',0)+o.get('DNa02l',0),'R',o.get('DNa01r',0)+o.get('DNa02r',0))
