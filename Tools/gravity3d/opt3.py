import random, sys, time, json
from cube import *
tier=int(sys.argv[1]); seed=int(sys.argv[2]); budget=float(sys.argv[3])
TT={0:dict(tmin=2,tmax=3,pads=(2,3),crates=1,blk=(3,8),distinct=2),
    1:dict(tmin=3,tmax=4,pads=(3,4),crates=1,blk=(4,10),distinct=3),
    2:dict(tmin=4,tmax=6,pads=(3,5),crates=2,blk=(4,12),distinct=3),
    3:dict(tmin=3,tmax=4,pads=(3,5),crates=2,blk=(4,10),distinct=2),
    4:dict(tmin=3,tmax=4,pads=(3,5),crates=1,blk=(4,10),distinct=2)}[tier]
rnd=random.Random(seed)
ENTRY=(2,0,0); EXIT=(2,0,4)
KEEP={ENTRY,EXIT,(2,1,0),(2,1,4)}
def rc(): return (rnd.randrange(N),rnd.randrange(N),rnd.randrange(N))
class G:
    def __init__(s,sol,cr,bt,pads): s.sol=set(sol); s.cr=list(cr); s.bt=list(bt); s.pads=list(pads)
    def copy(s): return G(s.sol,s.cr,s.bt,s.pads)
    def valid(s):
        if s.sol & KEEP: return False
        if not (TT['blk'][0]<=len(s.sol)<=TT['blk'][1]): return False
        if len(s.cr)!=TT['crates'] or len(s.bt)!=TT['crates']: return False
        if len(set(s.cr))!=len(s.cr) or len(set(s.bt))!=len(s.bt): return False
        for c in s.cr:
            if c in s.sol or c in KEEP or not inside(c): return False
        for b in s.bt:
            if b in s.sol or b in KEEP or not inside(b): return False
            below=add(b,(0,-1,0))
            if inside(below) and below not in s.sol: return False
        if set(s.cr)&set(s.bt): return False
        if not (TT['pads'][0]<=len(s.pads)<=TT['pads'][1]): return False
        faces=set()
        for pc,n,a in s.pads:
            c=add(pc,n)
            if not inside(c) or c in s.sol: return False
            if inside(pc) and pc not in s.sol: return False
            if (pc,n) in faces: return False
            if c in KEEP and n==(0,1,0): return False
            if c in s.bt and n==(0,1,0): return False
            faces.add((pc,n))
        return True
    def cube(s): return Cube(s.sol,s.cr,s.bt,s.pads)
def rpad(g):
    for _ in range(60):
        c=rc(); n=rnd.choice(DIRS); pc=add(c,neg(n))
        if c in g.sol: continue
        if inside(pc) and pc not in g.sol: continue
        a=rnd.choice([d for d in DIRS if d!=n and d!=neg(n)])
        return (pc,n,a)
def rbutton(g):
    for _ in range(60):
        b=rc()
        below=add(b,(0,-1,0))
        if b in g.sol: continue
        if inside(below) and below not in g.sol: continue
        return b
    return (1,0,1)
def rand():
    g=G(set(),[],[],[])
    nb=rnd.randint(*TT['blk'])
    while len(g.sol)<nb:
        c=rc()
        if rnd.random()<0.5:  # a pillar or a ledge
            d=rnd.choice(DIRS)
            for i in range(rnd.randint(2,3)):
                q=add(c,d,i)
                if inside(q): g.sol.add(q)
        else: g.sol.add(c)
    g.sol-=KEEP
    while len(g.sol)>TT['blk'][1]: g.sol.pop()
    for _ in range(TT['crates']):
        g.cr.append(rc()); g.bt.append(rbutton(g))
    for _ in range(rnd.randint(*TT['pads'])):
        p=rpad(g)
        if p: g.pads.append(p)
    return g
def mutate(g):
    h=g.copy(); k=rnd.randrange(8)
    if k<=1:
        h.sol^={rc()}
        h.pads=[p for p in h.pads if (not inside(p[0])) or p[0] in h.sol]
    elif k==2: i=rnd.randrange(len(h.cr)); h.cr[i]=rc()
    elif k==3: i=rnd.randrange(len(h.bt)); h.bt[i]=rbutton(h)
    elif k==4:
        p=rpad(h)
        if p:
            if h.pads and rnd.random()<0.6: h.pads[rnd.randrange(len(h.pads))]=p
            else: h.pads.append(p)
    elif k==5 and h.pads:
        i=rnd.randrange(len(h.pads)); pc,n,a=h.pads[i]
        h.pads[i]=(pc,n,rnd.choice([d for d in DIRS if d!=n and d!=neg(n)]))
    elif k==6 and h.pads: h.pads.pop(rnd.randrange(len(h.pads)))
    elif k==7:
        # move a block
        if h.sol:
            c=rnd.choice(sorted(h.sol)); h.sol.discard(c); h.sol.add(add(c,rnd.choice(DIRS)))
    return h
def score(g):
    if not g.valid(): return -999,None
    c=g.cube()
    r=c.solve(limit=40000)
    if r is None: return -60,None
    if r[0]=='unsolvable': return -50,None
    (t,pu),path,states=r
    seq=[]
    for k,st in path:
        pass
    # pads used in the solution: find which pad gave each turn
    used=[]; prevst=c.start()
    for k,st in path:
        if k=='t':
            ri,p,cr=prevst
            for pc,n,a in c.pads:
                if add(pc,n)==p and n==neg(GRAV[ri]) and TIP[(ri,a)]==st[0]: used.append((pc,n,a)); break
        prevst=st
    distinct=len(set(used))
    s=3*min(t,TT['tmax'])-5*max(0,t-TT['tmax'])+1.5*min(pu,4)+3*distinct-0.3*len(g.pads)-0.08*len(g.sol)
    need=False
    if t>=TT['tmin']:
        r2=c.solve(limit=40000,allow_push=False)
        need= r2 is not None and r2[0]=='unsolvable'
        if need: s+=5
    if distinct<TT['distinct']: s-=6
    if t<TT['tmin']: s-=8
    return s,dict(turns=t,pushes=pu,distinct=distinct,need_push=need,states=states,used=[list(map(list,u)) for u in used])
best=(-1e9,None,None); t0=time.time(); evals=0
while time.time()-t0<budget:
    g=rand(); sc,m=score(g); evals+=1
    for it in range(150):
        if time.time()-t0>budget: break
        h=mutate(g); s2,m2=score(h); evals+=1
        if s2>=sc: g,sc,m=h,s2,m2
    if m and sc>best[0]: best=(sc,g,m)
sc,g,m=best
print(json.dumps(dict(score=sc,evals=evals,solid=sorted(g.sol),crates=g.cr,buttons=g.bt,pads=[(list(a),list(b),list(c)) for a,b,c in g.pads],m=m)))
