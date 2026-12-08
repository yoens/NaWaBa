# 3D gravity room rules (to be ported 1:1 to C# GravityCube).
import itertools
from collections import deque
N=5
DIRS=[(1,0,0),(-1,0,0),(0,1,0),(0,-1,0),(0,0,1),(0,0,-1)]
DI={d:i for i,d in enumerate(DIRS)}
def matmul(A,B): return tuple(tuple(sum(A[i][k]*B[k][j] for k in range(3)) for j in range(3)) for i in range(3))
def mv(A,v): return tuple(sum(A[i][k]*v[k] for k in range(3)) for i in range(3))
def T(A): return tuple(tuple(A[j][i] for j in range(3)) for i in range(3))
I=((1,0,0),(0,1,0),(0,0,1))
# all 24 rotations
ROTS=[]
for perm in itertools.permutations(range(3)):
    for signs in itertools.product((1,-1),repeat=3):
        M=tuple(tuple(signs[i] if perm[i]==j else 0 for j in range(3)) for i in range(3))
        # det
        d=(M[0][0]*(M[1][1]*M[2][2]-M[1][2]*M[2][1])-M[0][1]*(M[1][0]*M[2][2]-M[1][2]*M[2][0])+M[0][2]*(M[1][0]*M[2][1]-M[1][1]*M[2][0]))
        if d==1: ROTS.append(M)
RI={M:i for i,M in enumerate(ROTS)}
HOME=RI[I]
DOWN=(0,-1,0)
def cross(a,b): return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def rot90(axis):
    # rotation by +90 about unit axis (right hand): v -> axis x v (for v perpendicular) ; matrix columns
    cols=[]
    for e in [(1,0,0),(0,1,0),(0,0,1)]:
        dot=sum(a*b for a,b in zip(axis,e))
        c=cross(axis,e)
        cols.append(tuple(dot*axis[i]+c[i] for i in range(3)))
    return tuple(tuple(cols[j][i] for j in range(3)) for i in range(3))
GRAV=[mv(T(M),DOWN) for M in ROTS]   # gravity in room-local
def tip(ri,a):
    """room orientation index after the pad arrow a (local) becomes down."""
    R=ROTS[ri]; A=mv(R,a)
    axis=cross(A,DOWN)  # rotate A towards down
    Q=rot90(axis)
    assert mv(Q,A)==DOWN, (A,Q)
    return RI[matmul(Q,R)]
TIP={(ri,a):tip(ri,a) for ri in range(24) for a in DIRS if mv(ROTS[ri],a)[1]==0}
def add(a,b,m=1): return (a[0]+b[0]*m,a[1]+b[1]*m,a[2]+b[2]*m)
def neg(a): return (-a[0],-a[1],-a[2])
def inside(p): return all(0<=c<N for c in p)

class Cube:
    def __init__(s,solid,crates,buttons,pads,entry=(2,0,0),exit=(2,0,4),maxjump=2):
        s.solid=set(solid); s.crates=tuple(sorted(crates)); s.buttons=set(buttons); s.pads=list(pads)
        s.entry=entry; s.exit=exit; s.mj=maxjump
    def S(s,p): return (not inside(p)) or p in s.solid
    def settle(s,ri,p,cr):
        g=GRAV[ri]; cr=list(cr); taken=set(cr); taken.add(p); moved=True
        while moved:
            moved=False
            q=add(p,g)
            if not s.S(q) and q not in taken: taken.discard(p); p=q; taken.add(q); moved=True
            for i in range(len(cr)):
                q=add(cr[i],g)
                if s.S(q) or q in taken: continue
                taken.discard(cr[i]); cr[i]=q; taken.add(q); moved=True
        return p,tuple(sorted(cr))
    def start(s,crates=None):
        p,c=s.settle(HOME,s.entry,s.crates if crates is None else crates)
        return (HOME,p,c)
    def horiz(s,g): return [d for d in DIRS if d!=g and d!=neg(g)]
    def moves(s,st,allow_push=True):
        ri,p,cr=st; g=GRAV[ri]; u=neg(g); cs=set(cr)
        B=lambda q: s.S(q) or q in cs
        out=[]
        for h in s.horiz(g):
            q=add(p,h)
            if not B(q): out.append(('w',q,cr))
            else:
                if not B(add(p,u)) and not B(add(q,u)): out.append(('c',add(q,u),cr))
                if allow_push and q in cs:
                    q2=add(q,h)
                    if inside(q2) and not B(q2):
                        nc=tuple(sorted([q2 if c==q else c for c in cr])); out.append(('p',p,nc))
            if B(add(p,u)): continue
            for d in range(1,s.mj+1):
                if B(add(add(p,u),h,d)): break
                land=add(p,h,d)
                if not B(land): out.append(('j',land,cr))
                else: out.append(('j',add(land,u),cr)); break
        res=[]
        for k,q,c in out:
            np,nc=s.settle(ri,q,c); res.append((k,(ri,np,nc)))
        for (pc,n,a) in s.pads:
            if n==u and add(pc,n)==p:
                nri=TIP[(ri,a)]; np,nc=s.settle(nri,p,cr); res.append(('t',(nri,np,nc)))
        return res
    def goal(s,st):
        ri,p,cr=st
        return s.buttons<=set(cr)
    def solve(s,limit=150000,allow_push=True,crates=None):
        """0-1 BFS on turns then steps; returns (turns, pushes, path) or None; also reachable count & dead info"""
        st0=s.start(crates)
        dist={st0:(0,0)}; prev={st0:None}
        dq=deque([st0])
        # Dijkstra-lite: layered by turns
        import heapq
        h=[(0,0,0,st0)]; cnt=0
        best=None
        while h:
            t,pu,_,st=heapq.heappop(h)
            if dist.get(st,(99,99))<(t,pu): continue
            if s.goal(st): best=st; break
            if len(dist)>limit: return None
            for k,ns in s.moves(st,allow_push):
                nt=t+(1 if k=='t' else 0); npu=pu+(1 if k=='p' else 0)
                if (nt,npu)<dist.get(ns,(99,99)):
                    dist[ns]=(nt,npu); prev[ns]=(st,k); cnt+=1; heapq.heappush(h,(nt,npu,cnt,ns))
        if best is None: return ('unsolvable',len(dist))
        path=[]; x=best
        while prev[x]: x0,k=prev[x]; path.append((k,x)); x=x0
        path.reverse()
        return dist[best],path,len(dist)
    def reach(s,limit=150000):
        st0=s.start(); seen={st0}; dq=deque([st0]); edges={}
        while dq:
            st=dq.popleft(); outs=[ns for k,ns in s.moves(st)]; edges[st]=outs
            for ns in outs:
                if ns not in seen:
                    seen.add(ns); dq.append(ns)
                    if len(seen)>limit: return None
        return seen,edges
    def dead_fraction(s,limit=150000):
        r=s.reach(limit)
        if r is None: return None
        seen,edges=r
        rev={x:[] for x in seen}
        for a,o in edges.items():
            for b in o: rev[b].append(a)
        good=set(x for x in seen if s.goal(x)); dq=deque(good)
        while dq:
            x=dq.popleft()
            for a in rev[x]:
                if a not in good: good.add(a); dq.append(a)
        return 1-len(good)/len(seen), len(seen)
