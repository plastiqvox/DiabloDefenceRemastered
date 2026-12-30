"""깃 망토를 물리로 푼다: python cape.py [동작,…] → sim/cape_<동작>.npz (장마다 격자 점의 자리, 몸에 붙어 갔을 때와의 차이)

천 풀이는 순례자와 같은 cloth.py(XPBD). 격자는 디자인 그림에서 망토가 놓인 자리에 세운다. 깃대가 있는 망토라 접히지 않고 제 모양으로 돌아가려 한다(hold).
중력·바람·걷는 빠르기만큼의 맞바람·몸통/팔/다리 부딪힘·바닥을 받는다. 여기서 푼 격자는 망토의 제 모양과 깃을 매다는 자리를 정하는 데만 쓴다. 게임에서는 Core/Art/CapeCloth.cs 가 그때그때 푼다."""
import os,sys,time
import numpy as np
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import body as h
from body import V,rig,unit
import cloth
DT=1/60; NV,NU=17,28; DRAG=3.4; PIN=3; LIGHT=.84          # LIGHT = 깃이라 가볍다: 중력에서 덜어 내는 몫
def rest():
    zs=np.concatenate([[68,65,61.5],np.linspace(57.5,9,NV-3)]); g=np.zeros((NV,NU,3))
    for r,z in enumerate(zs):
        xl=np.interp(z,[9,15,25,35,48,56,62,68],[-21,-27,-32,-34,-34,-27,-16,-7]); p=[(h.shell('R',y,z),y) for y in (6,3,0,-3,-6)]
        x=np.array([10.5,7,3,-1,-5,-9,-13]); x=x[x>xl+1]; x=np.concatenate([x,np.linspace(max(-16,xl*.8),xl,7) if xl<-17 else [xl]]); p+=[(a,float(h.yback(np.array(a),np.array(z)))) for a in x]
        p=np.array(p,float); s=np.concatenate([[0],np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]); u=np.linspace(0,s[-1],NU); g[r]=np.stack([np.interp(u,s,p[:,0]),np.interp(u,s,p[:,1]),np.full(NU,z)],1)
    for _ in range(3): g[1:-1]=(g[:-2]+2*g[1:-1]+g[2:])/4
    return h.wide(g)
def rigid(q,g):
    """몸에 붙어 간 자리"""
    o0,R0=h.B0['K']; return q['mid']+((g-o0)@R0)@q['C'].T
def caps(q):
    """망토가 부딪히는 몸: 다리·몸통에 실제 소매 굵기의 팔, 손, 지팡이를 더한다. 마지막 값은 천이 있어야 할 쪽
    (팔은 바깥·뒤, 지팡이는 뒤)이다. 안쪽에 걸린 천도 그쪽으로 밀려나 팔과 지팡이가 망토를 들어 올린다."""
    a,b,ra,rb=rig.capsules(q); a,b=a[:8],b[:8]; k=np.array([1.2]*4+[1.18,1.2,1.15,1.0]); ra,rb=ra[:8]*k,rb[:8]*k; C=q['C']
    A,B,R0,R1,O=list(a),list(b),list(ra),list(rb),[V(0,0,0)]*8
    for t,s in (('R',1),('L',-1)):
        S,E,W=q['S'+t],q['E'+t],q['W'+t]; up=C@unit(V(.8*s,-.2,.55)); o=C@unit(V(.75*s,-.5,.4)); f=unit(W-E)
        A+=[S+(E-S)*.12,E]; B+=[E,W+f*4.5]; R0+=[4.8,5.2]; R1+=[5.4,3.6]; O+=[up,o]
    A.append(q['butt']+q['axis']*4); B.append(q['butt']+q['axis']*84); R0.append(1.5); R1.append(1.5); O.append(C@unit(V(-.25,-1,0)))
    return np.array(A),np.array(B),np.array(R0),np.array(R1),np.array(O)
class Cape(cloth.Cloth):
    def step(self,dt,pins0,pins1,c0,c1,wind):
        """cloth.py 의 풀이에서 부딪힘만 바꾼 것. 게임 쪽 CapeCloth.cs 와 같다"""
        h=dt/cloth.SUB; x,v,w=self.x,self.v,self.w; pin=self.idx[:self.pinned].ravel(); f=self.free
        for s in range(cloth.SUB):
            u=(s+1)/cloth.SUB; v+=np.array([0,0,-cloth.G])*h; v+=(wind-v)*min(1.0,self.drag*h); v[pin]=0; old=x.copy(); x+=v*h; x[pin]=(pins0*(1-u)+pins1*u).reshape(-1,3)
            for a,b,L,al,wa,wb in self.batch:
                d=x[a]-x[b]; n=np.sqrt((d*d).sum(1))+1e-9; d*=((n-L)/(n*(wa+wb+al/(h*h))))[:,None]; x[a]-=d*wa[:,None]; x[b]+=d*wb[:,None]
            d=x-x[self.root]; n=np.sqrt((d*d).sum(1))+1e-9; far=(n>self.reach)&(w>0); x[far]-=d[far]*(1-self.reach[far]/n[far])[:,None]
            y=x[f]; touch=np.zeros(len(x),bool)
            for A0,B0,A1,B1,ra,rb,O in zip(c0[0],c0[1],c1[0],c1[1],c1[2],c1[3],c1[4]):
                A,B=A0+(A1-A0)*u,B0+(B1-B0)*u; ab=B-A; t=np.clip((y-A)@ab/max(1e-6,ab@ab),0,1); m=A+t[:,None]*ab; d=y-m; r=ra+(rb-ra)*t+self.thick; hit=(d*d).sum(1)<r*r
                if not hit.any(): continue
                e=d[hit]; r=r[hit]
                if O.any(): k=e@O; e=e+O*(np.maximum(0,.12*r-k)*(k<.12*r))[:,None]      # 안쪽에 걸린 천은 바깥으로 넘긴다
                n=np.sqrt((e*e).sum(1))+1e-9; y[hit]=m[hit]+e*(r/n)[:,None]; touch[f[hit]]=True
            low=y[:,2]<.35; y[low,2]=.35; y[low,:2]-=.7*(y[low,:2]-old[f][low,:2]); x[f]=y; v[:]=(x-old)/h; v[f[low]]*=(.55,.55,0); v[touch]*=.985
        sp=np.linalg.norm(v,axis=1); q=sp>300; v[q]*=(300/sp[q])[:,None]
def wind(name,t,T):
    """바람(px/초). 걸을 때는 몸이 나아가는 만큼 맞바람을 받는다. 동작 한 바퀴와 주기를 맞춰 되풀이가 이어진다"""
    w=2*np.pi*t/T; gust=.6*np.sin(w)+.4*np.sin(2*w+1.1)
    if h.MOTION[name]['trail']>0: return V(-6+8*np.sin(w+.6),-rig.SPEED/h.SIZE*.72*h.MOTION[name].get('pace',1)+7*np.sin(2*w),4*np.sin(2*w+.8))
    return V(-7-26*gust,-5-9*np.sin(w+.7),7*np.sin(w-.6))
def run(name):
    g=rest(); c=Cape(g,False,PIN,stretch=2e-6,bend=4e-5,thick=.7,drag=DRAG); T=rig.STEP[name]*rig.FRAMES[name]; n=rig.FRAMES[name]; loop=name in rig.LOOP
    z=g[...,2]; hold=(6.0+9*h.ss(20,58,z))[...,None].reshape(-1,1); R=g.reshape(-1,3); q=lambda t:h.solve(name,t%T if loop else min(max(t,0),T-1e-6))
    q0=q(0); c.start(rigid(q0,R)); pin=lambda q:rigid(q,g[:PIN]); sub=max(1,round(rig.STEP[name]/DT)); dt=rig.STEP[name]/sub; frames=[]; before=(4 if T<1 else 2)*n if loop else 6
    if not loop:                                      # 되풀이하지 않는 동작은 첫 자세에서 자리를 잡고 시작한다
        for i in range(40): c.step(DT,pin(q0),pin(q0),caps(q0),caps(q0),wind(name,0,T)+V(0,0,cloth.G*LIGHT/DRAG)+hold*(rigid(q0,R)-c.x))
        before=0
    for f in range(before+n+1):
        if f>=before: frames.append(c.x-rigid(q0,R))
        if f==before+n: break
        for j in range(sub):
            t=(f-before)*rig.STEP[name]+(j+1)*dt; q1=q(t); goal=rigid(q1,R)
            ride=(goal-rigid(q0,R))/dt*(.25+.6*h.ss(30,62,z)).reshape(-1,1)          # 위쪽은 어깨를 거의 따라가고 끝단은 늦게 온다
            c.step(dt,pin(q0),pin(q1),caps(q0),caps(q1),wind(name,t,T)+ride+V(0,0,cloth.G*LIGHT/DRAG)+hold*(goal-c.x)); q0=q1
    F=np.array(frames); gap=F[n]-F[0]; F=np.array([F[i]-(gap*(i/n) if loop else 0) for i in range(n)],np.float32)
    os.makedirs(h.HERE+'/sim',exist_ok=True); np.savez(h.HERE+f'/sim/cape_{name}.npz',rest=R.astype(np.float32),move=F); return F,gap
if __name__=='__main__':
    for name in (sys.argv[1].split(',') if len(sys.argv)>1 else ('idle','walk')):
        s=time.time(); F,gap=run(name); d=np.linalg.norm(F,axis=2); st=np.linalg.norm(np.diff(np.concatenate([F,F[:1]]),axis=0),axis=2)
        print(name,f'{time.time()-s:.1f}s','가장 많이 움직임',d.max().round(1),'끝단 평균',np.linalg.norm(F[:,-NU*4:].mean((0,1))).round(1),F[:,-NU*4:].mean((0,1)).round(1),'장마다',st.max().round(2),'이음매 어긋남',np.linalg.norm(gap,axis=1).max().round(2),flush=True)
