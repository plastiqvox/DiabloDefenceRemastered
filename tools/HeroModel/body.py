"""새 주인공의 몸. 단위 = 화면 1배 px. x = 자기 오른쪽(정면에서 볼 때 그림의 왼쪽), y = 앞, z = 위.

디자인 그림이 곧 기준 자세다. 부위마다 그림에서 잰 윤곽으로 둥근 입체를 세우고 그 자리의 그림을 그대로 입힌다(paint.py). 그래서 기준 자세를 정면에서 보면 디자인 그림과 같다.
팔다리와 지팡이는 어느 쪽에서 보든 그림의 폭을 화면의 폭에 맞춰 입힌다(uvat). 그려 넣은 빛과 윤곽이 늘 제자리에 온다.
"""
import math, os, sys
import numpy as np
TOOLS=os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),'PilgrimSprites')
sys.path.insert(0,TOOLS)
import rig, sim, figure
from rig import V, rad, rot, unit
import trace as T, trace_b as TB, trace_s as TS
HERE=os.getcwd().replace(os.sep,'/')     # 작업 폴더(strip, sim)에서 부른다
G=dict(np.load(HERE+'/strip/geo.npz')); G.update(np.load(HERE+'/strip/geo_b.npz')); G.update(np.load(HERE+'/strip/geo_r.npz')); G.update(np.load(HERE+'/strip/geo_l.npz'))      # b… = 뒷모습 그림(back.png)에서 뜬 것
K=17.8
GX=lambda X:(465-np.asarray(X,float))/K
GZ=lambda Y:(1455-np.asarray(Y,float))/K
GB=lambda X:(np.asarray(X,float)-TB.CX)/K      # 뒷모습 그림은 좌우가 반대다
nm=lambda x:x/(np.linalg.norm(x,axis=-1,keepdims=True)+1e-9)
ss=lambda a,b,x:(lambda t:t*t*(3-2*t))(np.clip((np.asarray(x,float)-a)/(b-a),0,1))

# ---------- 뼈대와 동작
rig.UPPER,rig.FORE,rig.THIGH,rig.SHIN=11.2,11.0,15.8,19.6          # 무릎은 원화의 바지 주름이 모이는 자리(높이 23)다. 장화 접단은 그 밑이다
rig.SPEED=95.0
rig.STEP=dict(idle=0.1,walk=0.058); rig.FRAMES=dict(idle=16,walk=16); rig.LOOP=('idle','walk'); rig.BEFORE={}; rig.STANCE=0.48
STAND=dict(pelvis=(0,0,38.6),butt=(17.9,2.4,0.7),axis=(-0.0368,0.0,1),gr=61.8,gl=33,holdr=1,holdl=0,rh=(14,10,40),lh=(-12.3,4.2,43.0),
           fr=(8.9,-1.5,0,0,52),fl=(-11.4,0.5,0,0,-38),hip=0,chest=-6,tip=0,lean=1,roll=0,head=-4,look=2,curl=0.55,palm=0)
def key(**k): return rig.key(0,dict(STAND,**k))
# 체격: 디자인 그림을 그대로 세우면 게임 각도에서 외소해 보인다. 그림은 그대로 입히되 뼈마다 둘레를 키우고 어깨를 넓힌다. 머리는 조금 줄인다
SHOULDER=10.5; HIP=5.0; GIRTH=dict(H=(1.20,1.26),M=(1.18,1.24),C=(1.22,1.26),UR=1.34,UL=1.34,VR=1.26,VL=1.26,TR=(1.42,1.80),TL=(1.66,2.06),SR=(1.40,1.72),SL=(1.48,1.86),OR=(1.30,1.24),OL=(1.30,1.24),WL=1.16,WR=1.16,grip=1.14); HEAD=.95; BUILD=0.0
TALL=1.12          # 내려다보는 카메라가 키를 줄인 만큼 세로로 늘려 그림의 비율로 돌린다(굽을 때 곱한다)
SIZE=.82           # 화면에서의 크기. 두건 끝이 예전 게임 그림(발에서 63px)과 같은 높이에 온다. 여기서 재는 몸은 그대로이고 게임이 그릴 때 줄인다
def pose(name,t):
    if name not in ('idle','walk'): return moves.pose(name,t)
    w=2*math.pi*t/(rig.STEP[name]*rig.FRAMES[name])
    if name=='idle':
        b=math.sin(w); c=1-math.cos(w)
        late=math.sin(w-.7)          # 숨이 골반에서 가슴으로 늦게 올라온다
        p=key(pelvis=(0.25*b+(1.5+.25*b)*BUILD,-.6*BUILD,38.6-.8*BUILD-0.22*c),hip=7*BUILD,tip=(2.5-1.2*b)*BUILD,roll=(3.6+1.0*late)*BUILD,lean=1+0.8*b+(1.2+1.0*late)*BUILD,head=-4+1.0*b,look=2+2*BUILD,lh=(-12.3-3.0*BUILD,4.2+0.3*b,43.0+0.45*b),chest=-6+0.7*b-(4-.8*late)*BUILD,butt=(17.9+1.8*BUILD,2.4,.7),fr=(8.9+.6*BUILD,-1.5-4.5*BUILD,0,0,52),fl=(-11.4-.6*BUILD,.5+5.0*BUILD,0,0,-38+8*BUILD)); p['list']=-4.2*BUILD; return p          # 여기까지의 BUILD 몫은 그림의 차렷 자세에 없던 것이다. 뒷발에 무게를 싣고 골반과 어깨를 엇갈려 뻣뻣하지 않게 선다.
        # 그림에서는 두 발이 나란하지만, 게임에서는 옆에서 봐도 다리가 겹치지 않게 왼발을 조금 내딛는다
    return walk(t/(rig.STEP[name]*rig.FRAMES[name]))

# ---------- 걸음. u = 한 바퀴 0~1, 왼발이 0 에서 닿고 오른발이 .5 에서 닿는다.
# 디딘 발은 땅과 똑같은 빠르기로 물러나므로 미끄러지지 않는다: 뒤꿈치로 닿아 발바닥을 붙이고, 뒤꿈치를 들어 발끝으로 민다.
# 나가는 발 쪽 골반이 앞서고 어깨와 팔은 그 반대로 돈다. 몸무게는 디딘 발 위로 실린다.
HOLD=.39; FRONT=15.0; PUSH=52; HEEL=.205; STRIDE=rig.SPEED/SIZE*rig.STEP['walk']*rig.FRAMES['walk']; BALL=7.0; ANKLE=3.4
def spline(x,y,a,b):
    """양 끝의 기울기까지 맞춘 3차 곡선"""
    x,y=np.array(x,float),np.array(y,float); h=np.diff(x); n=len(x); M=np.zeros((n,n)); r=np.zeros(n); M[0,0]=M[-1,-1]=1; r[0],r[-1]=a,b
    for i in range(1,n-1): M[i,i-1],M[i,i],M[i,i+1]=1/h[i-1],2/h[i-1]+2/h[i],1/h[i]; r[i]=3*((y[i]-y[i-1])/h[i-1]**2+(y[i+1]-y[i])/h[i]**2)
    m=np.linalg.solve(M,r)
    def f(t):
        i=min(max(int(np.searchsorted(x,t,'right'))-1,0),n-2); u=(t-x[i])/h[i]; return (2*u**3-3*u**2+1)*y[i]+(u**3-2*u**2+u)*h[i]*m[i]+(3*u**2-2*u**3)*y[i+1]+(u**3-u**2)*h[i]*m[i+1]
    return f
def roll_foot(y,p):
    """땅에 붙은 발 자리와 발의 각(+ = 뒤꿈치 들림) → 발목의 앞뒤·높이"""
    a=rad(p); k=BALL if p>0 else -2.5; return y+k-k*math.cos(a)+ANKLE*math.sin(a),k*math.sin(a)+ANKLE*math.cos(a)
def planted(u): return FRONT-STRIDE*u,-15*(1-float(ss(0,.085,u)))+PUSH*max(0,(u-HEEL)/(HOLD-HEEL))**1.7
def ends(f,u,e=1e-4): return f(u),(f(u+e)-f(u-e))/(2*e)
_y=lambda u:roll_foot(*planted(u))[0]; _z=lambda u:roll_foot(*planted(u))[1]; _p=lambda u:planted(u)[1]
_t=[HOLD,.50,.63,.76,.885,1.0]; (y0,yv),(z0,zv),(p0,pv)=(ends(f,HOLD) for f in (_y,_z,_p)); y1=_y(0); z1=_z(0)
SWING=(spline(_t,[y0,-13.2,-3.2,6.6,12.4,y1],yv,-STRIDE*.9),spline(_t,[z0,9.8,9.0,7.4,6.2,z1],zv,-9),spline(_t,[p0,50,25,0,-16,-15],pv*.35,8))          # 앞으로 나온 발은 닿기 직전까지 들려 있어야 한다. 낮게 끌고 가면 디딘 채 미끄러지는 것처럼 보인다
def foot(u):
    """(발목 앞뒤, 발목 높이, 발의 각, 발가락 굽힘)"""
    u%=1.0
    if u<HOLD: y,p=planted(u); return *roll_foot(y,p),p,max(0,p)
    y,z,p=(f(u) for f in SWING); return y,z,p,max(0,p)*(1-float(ss(HOLD,.68,u)))
def put(x,u,yaw):
    y,z,p,toe=foot(u); a,b=roll_foot(0,p); s=math.sin(math.pi*max(0,(u%1.0)-HOLD)/(1-HOLD)); return (x*(1-.10*s),y-a,z-b,p,yaw),toe
# 지팡이는 땅에서 조금 띄워 세워 들고 간다. 한쪽 발에만 맞춰 짚으면 손이 한 바퀴에 한 번 꺼져 목발을 짚고 저는 것처럼 보인다
GRIP=49.0
def carry(u):
    """(손의 앞뒤·높이, 지팡이가 앞으로 기운 각). 높이는 걸음마다 똑같이 흔들린다"""
    w=2*math.pi*u; return 7.6+2.6*math.cos(w-.35),52.6+.55*math.cos(2*w-2.2),rad(4.5+2.6*math.cos(w-.8))
# 한 걸음(여덟 장) 동안의 골반 높이. 발이 닿은 뒤 한 장까지 가라앉아 몸무게를 받고, 그 다리를 펴며 올라섰다가 다음 발로 떨어진다. 발을 뗄 무렵(4~6번)을 더 높이면 뒤에 남은 다리가 모자라 발이 뜬다
SINK=(36.15,35.95,36.60,37.35,37.35,36.90,36.35,36.20)
SETTLE=.4          # 상체가 발이 닿은 무렵에 머무는 몫. 디딜 때 천천히, 다리가 지나갈 때 빨리 움직인다
def bob(u):
    """SINK 를 이음매까지 매끈하게 이은 곡선"""
    k=np.fft.rfft(SINK)/8; t=4*math.pi*u; return float(k[0].real+2*sum((k[i]*np.exp(1j*i*t)).real for i in range(1,4)))
def walk(u):
    w=2*math.pi*u; w-=SETTLE*.5*math.sin(2*w-.5); c=math.cos; s=math.sin; x=HIP-.45*BUILD; high=bob(u); up=high-(36.95-.75*c(2*w+.75))+.7; fl,tl=put(-x,u,-8); fr,tr=put(x,u+.5,10); hy,hz,a=carry(w/(2*math.pi)); chest=-7.5*c(w-.45)
    ax=unit(V(-.02+.02*s(w),s(a),c(a))); hand=V(16.6+.6*BUILD,hy,hz+up)
    p=key(pelvis=(-1.2*s(w-.35),.4+.5*c(2*w-.6),high),butt=hand-ax*GRIP,axis=ax,gr=GRIP,
          lh=(-11.6-3.0*BUILD+1.6*c(w),1.8-8.4*c(w-.2),42.6-1.7*c(w-.2)+1.0*c(2*w-.4)+up),fl=fl,fr=fr,
          hip=12.5*c(w-.1),chest=chest,tip=4.6+2.64*c(2*w-.3),lean=8.6+3.96*c(2*w-1.4),roll=-1.4*s(w-.45),head=-1.5+2.42*c(2*w-1.8),look=-.3*chest,curl=0.8)
    p['toe']=(tl,tr); p['list']=4.8*s(w-.25); return p
rig.pose=pose
def limb(a,b,hint):
    """a→b 를 아래로 보는 축. y 는 hint 쪽."""
    z=unit(a-b); y=unit(hint-z*float(hint@z)); return np.stack([np.cross(y,z),y,z],1)
def shank(J,K,A,side):
    """허벅지와 종아리의 축. 둘이 같은 무릎 축(경첩)을 쓴다. 앞쪽을 기준으로 삼으면 허벅지가 앞으로 누울 때 축이 뒤집혀 무릎에서 틀어진다"""
    t,s=unit(J-K),unit(K-A); n=np.cross(s,t); k=float(np.linalg.norm(n)); w=float(ss(.25,.7,k)); x=side if w==0 else unit(side*(1-w)+n/k*math.copysign(w,float(n@side)))
    def on(z): r=unit(x-z*float(x@z)); return np.stack([r,np.cross(z,r),z],1)
    return on(t),on(s)
def sleeve(a,b,C):
    d=C.T@unit(b-a); y=V(0,1,0)-(V(d[0],d[1],d[2]-1))*(d[1]/max(.02,1-d[2])); return limb(a,b,C@unit(y))
def frames(q):
    C=q['C']; f=C[:,1]; B=dict(H=(q['P'],q['H']),M=(q['waist'],q['M']),C=(q['mid'],C),K=(q['mid'],C),N=(q['top'],q['N']),F=(q['skull'],q['F']))
    for t in 'RL':
        S,E,W,J,KN,A=(q[k+t] for k in 'SEWJKA'); thigh,shin=shank(J,KN,A,unit(q['foot'+t][0][:,0]*.6+q['H'][:,0]*.4))
        B['U'+t]=(S,sleeve(S,E,C)); B['V'+t]=(E,sleeve(E,W,C)); B['T'+t]=(J,thigh); B['S'+t]=(KN,shin); B['O'+t]=(q['foot'+t][1],q['foot'+t][0]); B['W'+t]=(W,sleeve(E,W,C))
    a=q['axis']; B['staff']=(q['butt'],limb(q['butt']+a,q['butt'],f)); B['grip']=(q['butt']+a*q['grip'],B['staff'][1])
    return B
Q0=rig.solve(pose('idle',0)); B0=frames(Q0)
rig.SHOULDER,BUILD=SHOULDER,1.0          # 여기까지는 그림의 체격, 여기부터는 키운 체격
def girth(b):
    if b=='F': return np.full(3,HEAD)
    if b=='K': return np.ones(3)
    g=GIRTH.get(b,1.0); return np.array([*(g if isinstance(g,tuple) else (g,g)),1.0])
def skin(c,P,W):
    """W = [(뼈, 점마다의 몫)]"""
    o=0
    for b,w in W:
        o0,R0=B0[b]; o1,R1=c['B'][b]; k=(P-o0)@R0*girth(b)
        if b=='C': k=k*np.stack([1-.34*ss(60,68,P[...,2])]*2+[np.ones(P.shape[:-1])],-1)
        o=o+(o1+k@R1.T)*(w if np.isscalar(w) else np.asarray(w)[...,None])
    return o

# ---------- 망토와 천의 움직임
MOTION=dict(idle=dict(m=1,wave=.45,flap=.45,trail=0.0,sweep=0.0),walk=dict(m=2,wave=.9,flap=.8,trail=4.8,sweep=.15))
class Sway:
    """끝단은 어깨에 매달린 용수철처럼 몸보다 늦게 따라온다. 되풀이 동작은 세 바퀴 돌려 이어지게 한다"""
    def __init__(s,name):
        s.T=T_=rig.STEP[name]*rig.FRAMES[name]; s.p=MOTION[name]; n=48; H=V(0,-9,14)
        X=[]
        for i in range(n): o,R=frames(rig.solve(pose(name,T_*i/n)))['C']; X.append(o+(H-B0['C'][0])@B0['C'][1]@R.T)
        X=np.array(X); m=int(T_*240); t=np.arange(m)/m; f=np.arange(n+1)/n; X=np.stack([np.interp(t,f,np.append(X[:,k],X[0,k])) for k in range(3)],1)
        for _ in range(6): X=(np.roll(X,3,0)+X+np.roll(X,-3,0))/3
        dt=T_/m; v=(np.roll(X,-1,0)-np.roll(X,1,0))/2/dt; a=(np.roll(X,-1,0)-2*X+np.roll(X,1,0))/dt**2; w=5.5; c=2*.45*w; e=V(0,-s.p['trail'],0); d=V(0,0,0); o=np.zeros((m,3))
        for _ in range(6):
            for i in range(m): d=d+(-w*w*(e-V(0,-s.p['trail'],0))-c*(d+v[i]*.8)-a[i]*.55)*dt; e=e+d*dt; o[i]=e
        s.o,s.m=o,m
    def at(s,t):
        k=np.mod(np.asarray(t)/s.T,1)*s.m; i=k.astype(int)%s.m; f=(k-np.floor(k))[...,None]; return s.o[i]*(1-f)+s.o[(i+1)%s.m]*f
SWAY={}
def sway(name):
    if name not in SWAY: SWAY[name]=Sway(name)
    return SWAY[name]
def wide(P):
    """망토는 어깨 너비를 따라 넓히되 목둘레는 그대로 둔다(두건 밑에 틈이 나지 않게)"""
    k=1-ss(58,66,P[...,2])*(1-ss(5.5,12,np.hypot(P[...,0],P[...,1]))); g=GIRTH['C']; return np.stack([P[...,0]*(1+(g[0]-1)*k),P[...,1]*(1+(g[1]-1)*k),P[...,2]],-1)
CAPE={}
def ride(name,P):
    """망토 격자(cape.py)에 점을 매단다: 가까운 격자 점들의 움직임을 고르게 나눠 받는다"""
    if name not in CAPE:
        at=f'{HERE}/sim/cape_{name}.npz'; d=np.load(at if os.path.exists(at) else f'{HERE}/sim/cape_idle.npz'); CAPE[name]=(d['rest'],d['move'] if os.path.exists(at) else np.zeros((rig.FRAMES[name],*d['rest'].shape),np.float32),{})
    R,M,near=CAPE[name]; k=(P.shape,P.tobytes()[:4096],float(P.sum()))
    if k not in near:
        p=P.reshape(-1,3).astype(np.float32); d2=((p[:,None]-R[None])**2*np.array([1,.55,1],np.float32)).sum(-1); i=np.argpartition(d2,12,1)[:,:12]; d=np.take_along_axis(d2,i,1); w=np.exp(-(d-d.min(1,keepdims=True))/14); near[k]=(i,(w/w.sum(1,keepdims=True))[...,None])
    return M,near[k]
def blow(c,P,a=None,seed=0.0,N=None):
    """가슴에 매달린 깃과 바탕. 큰 움직임은 물리로 푼 망토 격자가 정하고, 깃 하나하나의 잔떨림만 여기서 더한다. a = 깃의 뿌리 0 ~ 끝 1, N = 깃이 파닥이는 방향"""
    name=c['motion']; p=MOTION[name]; W=wide(P); M,(i,w)=ride(name,W); f=c['t']/rig.STEP[name]; n=len(M); k=int(np.floor(f+1e-6)); u=f-k; m=M[k%n]*(1-u)+M[(k+1)%n if name in rig.LOOP else min(k+1,n-1)]*u if u>1e-4 else M[k%n]
    e=(m[i]*w).sum(1).reshape(P.shape).astype(float)
    if a is not None:
        o=2*np.pi*p['m']*c['t']/(rig.STEP[name]*rig.FRAMES[name]); z=p['flap']*a**1.7; r=c['B']['C'][1]; e=e+(z*(np.sin(o+seed)+.45*np.sin(2*o+seed*2.3)))[...,None]*(r@N)+(z*.6*np.sin(o+seed*1.7+1))[...,None]*r[:,0]
    q=skin(c,W,[('K',1.0)])+e; q[...,2]=np.maximum(q[...,2],.8); return q
def hang(c,P,W,k=.45):
    """허리에서 늘어진 천"""
    S=sway(c['motion']); p=S.p; w=np.clip((44-P[...,2])/30,0,1); o=2*np.pi*p['m']*c['t']/S.T; e=S.at(c['t']-.06*w)*(k*w**1.5)[...,None]; g=p['wave']*w*np.sin(o-3.5*w+.5*P[...,0]); return skin(c,P,W)+e+np.stack([.5*g,.7*g,0*g],-1)

class Part:
    """place(c) → 점. uv 는 고정된 자리, uvat(c, 점) 은 보는 쪽에 따라 달라지는 자리."""
    def __init__(s,name,tex,faces,place,uv=None,uvat=None,tint=1.0,alpha=False,glow=0.0,ident=None,n=None,show=None,shade=None,thin=0.0):
        s.name,s.tex,s.faces,s.place,s.uv,s.uvat,s.alpha,s.glow,s.ident=name,tex,np.asarray(faces,np.int32),place,uv,uvat,alpha,glow,ident or name; s.show,s.shade,s.thin=show,shade,thin; s.pipe=s.ring=s.foot=s.pole=s.hem=None
        n=n or len(uv); s.n=n; tint=np.asarray(tint,np.float32); s.tint=np.broadcast_to(tint.reshape(-1,1) if tint.ndim<=1 else tint,(n,3)).copy()
PARTS=[]
def azim(c):
    """카메라가 정면에서 몇 도 돌아 있나. + = 자기 오른쪽"""
    S=c.get('S',c['D']); return math.degrees(math.atan2(S[0],S[1]))
rear=lambda c:abs(azim(c))>=120
plain=lambda c:abs(azim(c))<20 and c['motion']=='idle'
def calm(c):
    """지팡이를 든 팔이 몸 곁에 있는 장. 서고 걷고 돌아서는 동안과, 나서고 멈추고 쏘는 장 가운데 손을 앞으로 뻗지 않은 것"""
    m=c['motion']; f=int(round(c['t']/rig.STEP[m])); return m in ('idle','walk','jog','walk_on','walk_off','pivot','turn_walk','turn_run','push_walk') or m=='run_on' and f<4 or m=='run_off' and f%6>=3 or m in ('fire','cold','bolt') and f in (0,8,9) or m=='channel_off' and f>0
fore=lambda c:abs(azim(c))<120
mid=lambda c:60<=abs(azim(c))<120          # 옆 두 방향은 옆모습 그림(right.png·left.png)에서 뜬 것으로 그린다
front=lambda c:abs(azim(c))<60
add=lambda *a,**k: PARTS.append(Part(*a,**k))
quads=figure.quads
def at_y(name,pts):
    """뼈마디를 잇는 선에서 이 높이·자리의 앞뒤"""
    P=np.array(pts); return P

# ---------- 둥근 띠: 그림의 폭이 곧 굵기
def ringed(name,ydepth,W,deep=.92,power=2.0,m=26,static=False,tint=1.0,ident=None,lay=0.0,back=.62,show=None,tex=None,cap=0.0,taper=None,wrap=None,fit=None,shade=None,rows=0):
    """ydepth(x,z) = 가운데의 앞뒤, W(s,x,z) = 뼈의 몫."""
    c,L,w=G[name+'_c'],G[name+'_L'],G[name+'_w']/K
    if rows: i=np.linspace(0,len(c)-1,rows); c,L=[np.stack([np.interp(i,np.arange(len(q)),q[:,k]) for k in (0,1)],1) for q in (c,L)]; w=np.interp(i,np.arange(len(w)),w)
    n=len(c); x,z=GX(c[:,0]),GZ(c[:,1]); s=np.linspace(0,1,n)
    if fit: w=fit(s,w)
    if shade: tint=((tint*shade(s,z))[:,None]*np.ones((1,m+1))).ravel()
    y=ydepth(x,z) if callable(ydepth) else np.interp(s,np.linspace(0,1,len(ydepth)),ydepth)
    L3=np.stack([-L[:,0],0*x,-L[:,1]],1); a=np.linspace(-np.pi,np.pi,m+1)          # 이음매는 등 쪽
    if taper: w=w*np.interp(z,*taper)
    sn=np.sign(np.sin(a))*np.abs(np.sin(a))**(2/power); cs=np.sign(np.cos(a))*np.abs(np.cos(a))**(2/power)
    if cap: w=w*np.sqrt(np.clip(1-(1-np.clip(s/cap,0,1))**2,.02,1)); tint=tint*(np.interp(s,[0,cap,cap*1.8],[.25,.6,1])[:,None]*np.ones((1,m+1))).ravel()      # 어깨 끝은 둥글게 닫고 깃 그늘로 어둡게
    d=(w*deep)[:,None] if np.isscalar(deep) else np.interp(s,np.linspace(0,1,len(deep)),deep)[:,None]
    P=np.stack([x,y,z],1)[:,None]+L3[:,None]*(w[:,None]*sn[None])[...,None]+V(0,1,0)*(d*cs[None])[...,None]
    w_=W(s,x,z); w_=[(b,np.broadcast_to(np.asarray(k,float).reshape(-1,1),(n,m+1)) if not np.isscalar(k) else k) for b,k in w_]
    place=lambda c_:skin(c_,P,w_).reshape(-1,3)
    v=np.broadcast_to(s[:,None],(n,m+1))
    if static:
        u=.5+.5*sn*.985 if wrap is None else wrap(a); sh=np.where(cs<0,back,1.0) if wrap is None else np.interp(np.abs(a),[1.2,3.1],[1,back])          # wrap: 정면 그림을 옆구리까지 고르게 두른다. 옆에서 볼 때 가장자리 한 줄이 늘어나지 않는다
        uv=np.stack([np.broadcast_to(u[None],(n,m+1)),v if wrap is None or name!='belt' else .2+.52*v],-1).reshape(-1,2)
        add(name+('' if wrap is None else 'W'),name,quads(n,m+1,False),place,uv,tint=(sh[None]*np.ones((n,1))*tint).ravel(),ident=ident,show=show); return
    def uvat(c_,p):
        p=p.reshape(n,m+1,3); o=p[:,:-1].mean(1); t=nm(np.gradient(o,axis=0)); l=np.cross(c_['D'],t); k=np.linalg.norm(l,axis=1,keepdims=True); l=l/np.maximum(k,1e-6)
        u=((p-o[:,None])*l[:,None]).sum(-1); r=np.abs(u).max(1,keepdims=True)+1e-6
        return np.stack([.5+.5*u/r*.985,v],-1).reshape(-1,2)
    add(name+(tex or ''),tex or name,quads(n,m+1,False),place,uvat=uvat,n=n*(m+1),tint=tint,ident=ident or name,show=show); PARTS[-1].ring=dict(v=s,m=m)
def pipe(name,tex,path,radii,n=22,m=24,v=(0,1),ident=None,show=None,tint=1.0,rough=0.0,slim=None):
    """뼈를 따라가는 둥근 대롱. 그림은 화면 폭에 맞춘다."""
    a=np.linspace(-np.pi,np.pi,m+1); r=np.interp(np.linspace(0,1,n),np.linspace(0,1,len(radii)),radii); sv=np.linspace(v[0],v[1],n); wob=1+rough*np.sin(np.arange(n)*1.9+1)
    def place(c):
        p=figure.bez(path(c['q'],c),n); t=nm(np.gradient(p,axis=0)); y=carried(t,c['q']['C']); x=np.cross(y,-t); g=r*wob*(slim(c) if slim else 1); return (p[:,None]+(g[:,None]*np.sin(a))[...,None]*x[:,None]+(g[:,None]*np.cos(a))[...,None]*y[:,None]).reshape(-1,3)
    def uvat(c_,p):
        p=p.reshape(n,m+1,3); o=p[:,:-1].mean(1); t=nm(np.gradient(o,axis=0)); l=np.cross(c_['D'],t); l=l/np.maximum(np.linalg.norm(l,axis=1,keepdims=True),1e-6); u=((p-o[:,None])*l[:,None]).sum(-1)
        return np.stack([.5+.49*u/(np.abs(u).max(1,keepdims=True)+1e-6),np.broadcast_to(sv[:,None],(n,m+1))],-1).reshape(-1,2)
    add(name,tex,quads(n,m+1,False),place,uvat=uvat,n=n*(m+1),tint=tint,ident=ident,show=show); PARTS[-1].pipe=dict(path=path,slim=slim,r=r*wob,v=sv,n=n,m=m)
def carried(t,C):
    """길을 따라 비틀리지 않게 이어 가는 축"""
    y=C[:,1] if abs(t[0]@C[:,1])<.8 else C[:,2]; o=[]
    for d in t: y=unit(y-d*(y@d)); o.append(y)
    return np.array(o)
def centered(t):
    """다리의 띠를 뼈 위에 바로 세운다. 원화의 왼다리는 비스듬히 서 있어 그대로 매달면 허벅지는 안으로, 무릎은 밖으로 어긋나 접을 때 꺾인 것처럼 보인다. 접단의 자리와 길이도 두 다리가 같다"""
    P=np.array([Q0[k+t] for k in 'AKJ']); d=P[1:]-P[:-1]; lean=np.arctan(d[:,0]/d[:,2])          # 종아리, 허벅지가 바깥으로 누운 각
    top,low=(np.mean([GZ(G['cuff'+k+'_c'][i,1]) for k in 'RL']) for i in (0,-1)) if t=='R' else CUFF; CUFF[:]=top,low
    for n in ('leg','cuff','shaft'):
        n+=t; c=np.array(G[n+'_c'],float); z=GZ(c[:,1])
        if n[:4]=='cuff': z=np.interp(z,[z.min(),z.max()],[low,top])
        x=np.interp(z,P[:,2],P[:,0]); r=np.interp(z,[P[1,2]-4,P[1,2]+4],lean)
        G[n+'_c']=np.stack([465-x*K,1455-z*K],1); G[n+'_L']=np.stack([np.cos(r),-np.sin(r)],1)
CUFF=[0,0]
def along(*names):
    """뼈마디 선에서 높이로 앞뒤를 찾는다"""
    P=np.array([Q0[k] for k in names]); i=np.argsort(P[:,2]); return lambda x,z:np.interp(z,P[i,2],P[i,1])
two=lambda a,b,p,q:(lambda s,x,z:[(a,1-ss(p,q,s)),(b,ss(p,q,s))])
def seat():
    """바지의 엉덩이. 외투 자락 밑에서 허리와 허벅지를 잇는다"""
    m=30; a=np.linspace(-np.pi,np.pi,m+1); z=np.linspace(32.5,51.5,14); u=lambda *v:np.interp(z,[32.5,34.5,39,45,51.5],v)[:,None]; fo=1+.035*np.sin(z*1.7)[:,None]+.02*np.sin(4*a+z[:,None]*.6)
    k=ss(40,33,z)[:,None]*.35; sd=np.sin(a)[None]*np.ones((14,1))
    uv=np.stack([.5+.42*np.sin(a)[None]*np.ones((14,1)),(.60-.38*(z-32.5)/19)[:,None]*np.ones((1,m+1))],-1).reshape(-1,2)
    for vis,wide_,deep_,y0 in ((lambda c:not mid(c),1.0,1.0,-.5),(mid,.82,.68,1.4)):          # 옆에서는 허리에 맞춰 줄인 옆자락(side 의 lame) 안에 들어가게 작다
     P=np.stack([np.sin(a)[None]*u(2.0,5.6,8.0,7.0,5.6)*fo*wide_,np.cos(a)[None]*u(1.4,3.9,5.3,4.9,4.4)*fo*deep_+y0,z[:,None]+0*a[None]],-1)
     add('seat','lleg',quads(14,m+1,False),lambda c,P=P:skin(c,P,[('H',1-k*np.ones((1,m+1))),('TR',k*(.5+.5*sd)),('TL',k*(.5-.5*sd))]).reshape(-1,3),uv,tint=(np.interp(z,[33,40,51],[.62,.66,.5])[:,None]*np.ones((1,m+1))).ravel(),ident='legR',show=vis)
def body():
    for vis,a,b in ((lambda c:not mid(c),None,None),(mid,'lsleeve','lbracer')):
        for vs,tp,tn in ((lambda c,vis=vis:vis(c) and azim(c)<60,None,1.0),(lambda c,vis=vis:vis(c) and azim(c)>=60,([50,54],[1,.02]),1.0)) if a else ((front,None,1.0),(rear,None,.30)): ringed('sleeveL',along('SL','EL','WL'),two('UL','VL',.62,.95),deep=.95,show=vs,tex=a,cap=.16,taper=tp,tint=tn)          # 뒤에서는 깃 사이로 비쳐도 눈에 띄지 않게 어둡게
        ringed('bracerL',along('SL','EL','WL'),lambda s,x,z:[('VL',1.0)],deep=.95,show=vis,tex=b)
    n,m=9,16; a=np.linspace(-np.pi,np.pi,m+1); k=np.linspace(-.03,.62,n); t=unit(Q0['EL']-Q0['SL']); x=unit(np.cross(V(0,1,0),t)); y=np.cross(t,x); r=np.interp(k,[-.03,.06,.25,.62],[.3,1.7,2.6,3.5])          # 치켜든 왼팔의 어깨 쪽. 그림에서는 망토에 가려 없던 자리다
    P=(Q0['SL']+(Q0['EL']-Q0['SL'])*k[:,None])[:,None]+(r[:,None]*np.sin(a))[...,None]*x+(r[:,None]*np.cos(a))[...,None]*y; uv=np.stack([.5+.45*np.sin(a)[None]*np.ones((n,1)),np.interp(k,[-.03,.62],[.02,.30])[:,None]*np.ones((1,m+1))],-1).reshape(-1,2)
    add('capL','sleeveL',quads(n,m+1,False),lambda c,P=P:skin(c,P,[('UL',1.0)]).reshape(-1,3),uv,tint=(np.interp(k,[-.03,.2,.62],[.10,.22,.62])[:,None]*np.ones((1,m+1))).ravel(),ident='sleeveL',show=lambda c:not calm(c) and not rear(c) and azim(c)<60)
    e=Q0['ER'][1]; w=Q0['WR'][1]
    ringed('sleeveR',[e+2.4,e+.8,e+.6,e+1.6],two('UR','VR',.05,.6),deep=.9,show=plain)
    ringed('bracerR',[e+1.2,e+1.8,(e+w)/2+.6,w-.8],lambda s,x,z:[('VR',1.0)],deep=.85,show=plain)
    lp=lambda a,b,k:a+(b-a)*k; turned=lambda c:fore(c) and not plain(c)
    for sf,sl,br,vis in (('','sleeveL','bracerL',turned),('B','sleeveL','bbracerR',rear)):
     high=lambda c,sf=sf:.5 if sf or abs(azim(c))>60 else .42 if abs(azim(c))<20 else .26          # 뒤나 왼쪽에서 보면 치켜든 어깨가 망토 위로 삐져나오므로 윗팔 아래만 그린다
     pipe('armR'+sf,sl,lambda q,c,high=high:(lambda k:[lp(q['SR'],q['ER'],-.22+k)+q['C'][:,0]*-1.2,lp(q['SR'],q['ER'],max(.12,k)),lp(q['SR'],q['ER'],max(.5,k+.18)),lp(q['SR'],q['ER'],.92)+V(0,0,-.3),lp(q['ER'],q['WR'],.18),lp(q['ER'],q['WR'],.42)])(high(c)),[.6,2.6,3.7,4.3,4.6,4.7,4.6,4.2,3.1],tint=(np.interp(np.linspace(0,1,22),[0,.12,.30],[.12,.42,1])[:,None]*np.ones((1,25))).ravel(),ident='sleeveR',show=lambda c,vis=vis:vis(c) and not(mid(c) and azim(c)<0 and calm(c)),rough=.03,slim=lambda c:.74 if azim(c)>60 else 1.0)          # 뒤와 오른쪽에서는 소매가 망토에 덮인다
     pipe('cuffarmR'+sf,br,lambda q,c:[lp(q['ER'],q['WR'],.30),lp(q['ER'],q['WR'],.6),lp(q['ER'],q['WR'],.96)],[3.45,3.25,2.9,2.55],ident='bracerR',show=vis,v=(.05,.95))
    ringed('handR',[Q0['butt'][1]]*3,lambda s,x,z:[('grip',1.0)],deep=.95,show=fore); ringed('handR',[Q0['butt'][1]]*3,lambda s,x,z:[('grip',1.0)],deep=.95,show=rear,tex='bhandR')
    # 옆에서는 배를 앞판(side 의 front) 쪽으로 조금 옮겨, 걸을 때 앞판과 몸통 사이가 비지 않게 한다. 깊이로 메우면 배가 나와 보이므로 허리는 가슴보다 깊지 않게 둔다
    for vis,y,dt,db,wt,wb in ((lambda c:not mid(c),[.1,.1],[4.6,4.9,4.6,4.9],[5.5,5.6],None,None),(mid,[.1,.2,.9,1.7,2.0],[4.5,4.7,4.8,4.7,4.8],[5.0,5.1],lambda a:.5+a/np.pi*.44,lambda a:.915+.07*np.sin(a*3))):
        ringed('torso',y,lambda s,x,z:[('H',1-ss(45,52,z)),('M',ss(45,52,z)*(1-ss(53,60,z))),('C',ss(53,60,z))],deep=dt,static=True,m=48,show=vis,wrap=wt)
        ringed('belt',y[-1:]*2,lambda s,x,z:[('H',1.0)],deep=db,static=True,m=48,tint=1.0,show=vis,wrap=wb)
    # 접단은 원화처럼 바지보다 벌어진 띠다. 위아래 가장자리는 도톰하게 말려 빛을 받고, 바지는 그 안으로 좁아 들며 그늘진다. 그래야 바지와 장화가 한 덩어리로 보이지 않는다
    band=lambda s,w:w.max()*np.interp(s,[0,.05,.12,.25,.85,.94,1],[.80,1.02,1.09,1.05,1.0,1.03,.86]); lit=lambda s,z:np.interp(s,[0,.05,.10,.17,.28,.80,.88,.95,1],[.22,.6,1.5,1.45,1.14,1.05,1.32,1.1,.3])
    dim=lambda s,z:np.interp(z,[17.5,19,21,24],[.25,.38,.80,1]); under=lambda s,z:np.interp(z,[10.6,13.6],[1.08,.38])
    for t in 'RL': centered(t)
    for t in 'RL':
        for vis,tx in ((lambda c:not mid(c),None),(mid,'lleg')): ringed('leg'+t,along('J'+t,'K'+t,'A'+t),lambda s,x,z,t=t:[('T'+t,1-ss(27.5,19,z)),('S'+t,ss(27.5,19,z))],deep=.95,show=vis,tex=tx,taper=([16,18,20,22.5,26,32,39],[.70,.74,.82,.92,1.0,1.05,1.05]),shade=dim)
        for vis,b in ((front,None),(rear,'b'),(mid,'r')):
            ringed('shaft'+t,along('J'+t,'K'+t,'A'+t),lambda s,x,z,t=t:[('S'+t,1-ss(.6,1,s)*.6),('O'+t,ss(.6,1,s)*.6)],deep=.95,show=vis,tex={None:None,'b':'bshaft'+t,'r':dict(R='rshaft',L='lshaft')[t]}[b],shade=under)
            ringed('cuff'+t,along('J'+t,'K'+t,'A'+t),lambda s,x,z,t=t:[('S'+t,1.0)],deep=.98,show=vis,tex={None:None,'b':'bcuff'+t,'r':dict(R='rcuff',L='lcuff')[t]}[b],fit=band,shade=lit,rows=24)

# ---------- 발: 장화 그림의 발목 아래를 발 방향으로 눕혀 부풀린다. 그림에서는 위에서 살짝 내려다본 발이라 바닥 줄이 기울었다. 그만큼 내려 땅에 붙인다
FOOT=dict(R=dict(toe=(186,1424),heel=(353,1410),yt=5.6,yh=-2.6,cut=1326,half=2.35),L=dict(toe=(758,1466),heel=(640,1424),yt=8.2,yh=-1.8,cut=1352,half=2.5))
def feet():
    for t,k in FOOT.items():
        n='boot'+t; x0,y0,x1,y1=G[n+'_box']; X,Y=np.meshgrid(np.linspace(x0,x1,56),np.linspace(k['cut'],y1,34)); O=np.array(T.POLY[n],float)
        d=edge(O,X,Y,k['cut']-60); r=np.clip(d/34,0,1); h=k['half']*(.25+.75*(1-(1-r)**2.2)**(1/2.2))
        f=(X-k['heel'][0])/(k['toe'][0]-k['heel'][0]); y=k['yh']+(k['yt']-k['yh'])*f; g=GZ(k['heel'][1]+(k['toe'][1]-k['heel'][1])*f)
        up=ss(k['cut']-10,k['cut']+70,Y); z=GZ(Y)-g*(up if FLATFOOT else 0)
        uv=np.stack([(X-x0)/(x1-x0),(Y-y0)/(y1-y0)],-1).reshape(-1,2)
        for s_,tn in ((1,1.0),(-1,.8)):
            P=np.stack([GX(X),y+s_*h,z],-1); add(n+('b' if s_<0 else ''),n,quads(*X.shape,False),lambda c,P=P,t=t:skin(c,P,[('O'+t,1.0)]).reshape(-1,3)+(0 if same(c,t) else V(0,0,-500)),uv,alpha=True,tint=tn,ident='shaft'+t)
def span(name,x0,x1,y0,y1):
    """장화 그림의 세로줄마다 위아래 끝"""
    import OpenImageIO as oiio
    a=oiio.ImageBuf(f'{HERE}/strip/{name}.png').get_pixels(oiio.FLOAT)[...,3]>.6; b=G[name+'_box']; xs=[];t=[];u=[]
    for x in range(x0+2,x1-1,3):
        r=np.flatnonzero(a[max(0,y0-b[1]):y1-b[1],min(a.shape[1]-1,x-b[0])])
        if len(r)>6: xs.append(x); t.append(max(y0,b[1])+r[0]); u.append(max(y0,b[1])+r[-1])
    return x0,x1,y0,y1,xs,t,u
def toes(P,a):
    """뒤꿈치를 들어도 발가락은 땅에 붙어 있다: 볼 앞쪽을 a 도만큼 되굽힌다"""
    if a<.5: return P
    r=np.radians(a)*ss(BALL-1.4,BALL+1.2,P[...,1]); y,z=P[...,1]-BALL,P[...,2]-.5; return np.stack([P[...,0],BALL+y*np.cos(r)-z*np.sin(r),.5+y*np.sin(r)+z*np.cos(r)],-1)
def turned_feet():
    """기준 자세와 다른 쪽을 볼 때 쓰는 발. 발끝이 화면에서 향하는 쪽에 맞는 장화 그림을 골라 비춘다."""
    n,m=18,32; th=np.linspace(-np.pi,np.pi,m+1)[None]; h=np.linspace(0,1,n)[:,None]
    fy=np.cos(th); X=np.sin(th)*(2.25+.35*fy); Y=2.4+5.9*fy; top=np.interp(fy,[-1,-.6,-.2,.15,.5,.8,1],[6.0,6.4,6.2,4.4,3.2,2.6,1.9])
    k=np.sqrt(np.clip(1-h**3,0,1)); X=X*np.where(h<.14,1.06,k*.98+.02); Y=np.where(h<.14,2.4+(Y-2.4)*1.03,-.4*h**2+2.4*(1-h**2)+(Y-2.4)*k-.6*h**2); Z=h*top
    P=np.stack([np.broadcast_to(v,(n,m+1)) for v in (X,Y,Z)],-1); one=np.ones((n,m+1))
    for t in 'RL':
        for im in ('R','L','B','S'):
            fn=dict(R='bootR',L='bootL',B='bbootR',S='rboot')[im]; b=G[fn+'_box']; ar=span(fn,*dict(R=(187,354,1330,1437),L=(638,763,1356,1470),B=(657,781,1384,1484),S=(474,696,1398,1501))[im])
            def pick(c,t=t):
                """(그림, 뒤집나, 기준 자세 그대로인가)"""
                f=c['B']['O'+t][1][:,1]; g=B0['O'+t][1][:,1]; r=c['right']; D=unit(V(c['D'][0],c['D'][1],0)); a=math.atan2(f@r,f@D); a0=math.atan2(-g[0],g[1])
                if abs(a)>rad(118): return 'B',a<0
                if same(c,t): return None,False
                return ('L',a<0) if abs(a)<rad(42) else ('R',a>0) if abs(a)<rad(56) else ('S',a<0)
            def place(c,t=t,im=im,pick=pick):
                o,M=c['B']['O'+t]; p=(o+toes(P*girth('O'+t),c['q']['toe'+t])@M.T).reshape(-1,3); return p if pick(c)[0]==im else p*0+V(0,0,-500)
            def uvat(c,p,t=t,im=im,pick=pick,b=b,ar=ar):
                k_,flip=pick(c)
                if k_!=im: return np.zeros((p.shape[0],2))
                # 세로줄마다 화면의 위아래 끝을 그림의 위아래 끝에 맞춘다
                up=np.cross(c['D'],c['right']); x,y=p@c['right'],-(p@up)
                if im=='S': g=(P*girth('O'+t)).reshape(-1,3); s_=-1 if flip else 1; x,y=s_*g[:,1],.5*s_*g[:,0]-.97*g[:,2]          # 옆모습은 발에 붙은 그림이다. 뒤꿈치를 들어 발이 서도 그림이 함께 돌아 뭉개지지 않는다. 평평히 디딘 발을 이 카메라로 본 자리다
                x= (x-x.min())/np.ptp(x); ix=np.clip((x*23).round().astype(int),0,23); lo=np.array([y[abs(ix-i)<=1].min() for i in range(24)]); hi=np.array([y[abs(ix-i)<=1].max() for i in range(24)]); g=np.linspace(0,1,24); v=np.clip((y-np.interp(x,g,lo))/np.maximum(np.interp(x,g,hi-lo),.3),0,1); x=1-x if flip else x
                X=ar[0]+5+x*(ar[1]-ar[0]-10); t_,b_=[np.interp(X,ar[4],ar[k]) for k in (5,6)]; return np.stack([(X-b[0])/(b[2]-b[0]),(t_+3+v*(b_-t_-7)-b[1])/(b[3]-b[1])],-1)
            add('turn'+t+im,fn,quads(n,m+1,False),place,uvat=uvat,n=n*(m+1),ident='shaft'+t); PARTS[-1].foot=dict(t=t,im=im,P=P*girth('O'+t),ar=ar,box=b,pick=pick)
    return pick
def same(c,t):
    if not front(c) or c['D'][2]>.3: return False          # 그림에서 뜬 납작한 장화는 바로 앞에서 볼 때만 쓴다
    f=c['B']['O'+t][1][:,1]; g=B0['O'+t][1][:,1]; D=unit(V(c['D'][0],c['D'][1],0)); a=math.atan2(f@c['right'],f@D); return abs(a-math.atan2(-g[0],g[1]))<rad(24)
def edge(O,X,Y,top=-1e9):
    """윤곽까지의 거리(밖은 0)"""
    O2=np.roll(O,-1,0); d=np.full(X.shape,1e9); ins=np.zeros(X.shape,bool)
    for a,b in zip(O,O2):
        ab=b-a
        if max(a[1],b[1])>top: k=np.clip(((X-a[0])*ab[0]+(Y-a[1])*ab[1])/(ab@ab+1e-9),0,1); d=np.minimum(d,np.hypot(X-a[0]-ab[0]*k,Y-a[1]-ab[1]*k))
        cr=(a[1]>Y)!=(b[1]>Y)
        with np.errstate(divide='ignore',invalid='ignore'): ins^=cr&(X<ab[0]*(Y-a[1])/ab[1]+a[0])
    return np.where(ins,d,0)
FLATFOOT=os.environ.get('DESIGN')!='1'

# ---------- 얇은 판: 허리 둘레로 휘어 늘어진다
def sheet(name,y,W,nt=13,tint=1.0,ident=None,turn=0.0,relief=0.0):
    c,L,w=G[name+'_c'],G[name+'_L'],G[name+'_w']; n=len(c); t=np.linspace(-1,1,nt); P=c[:,None]+L[:,None]*(w[:,None]*t[None])[...,None]
    x,z=GX(P[...,0]),GZ(P[...,1]); p=np.stack([x,y(x,z),z],-1)
    if turn: p=p@rot(turn).T
    uv=np.stack([np.broadcast_to(.5+.5*t[None],(n,nt)),np.broadcast_to(np.linspace(0,1,n)[:,None],(n,nt))],-1); W_=W(p[...,0],p[...,2])
    add(name+(f'_{turn:.0f}' if turn else ''),name,quads(n,nt,False),lambda c_:(hang(c_,p,W_) if name[:2] in ('sh','ta') and name[:3]!='tas' else skin(c_,p,W_)).reshape(-1,3),uv.reshape(-1,2),alpha=True,tint=tint,ident=ident)
    if name[:2] in ('sh','ta') and name[:3]!='tas': PARTS[-1].hem=p.reshape(-1,3)
def waist(r,lift,rx=9.6):
    def y(x,z):
        d=np.clip((GZ(575)-z)/18,0,1.3); return (r+lift*d)*np.sqrt(np.clip(1-(x/(rx+3*d))**2,.03,1))
    return y
def skirts():
    fol=lambda t,k:(lambda x,z:[('H',1-k*ss(49,33,z)),('T'+t,k*ss(49,33,z))])
    sheet('tassetR',waist(5.9,1.5),fol('R',.6)); sheet('tassetL',waist(5.9,1.5),fol('L',.6))
    for a in (64,118): sheet('tassetR',waist(*((5.3,1.0) if a==64 else (4.3,.2))),lambda x,z:[('H',1-.25*ss(49,33,z)),('TR',.25*ss(49,33,z))],turn=a,tint=.85); PARTS[-1].show=(lambda c:not rear(c)) if a==118 else None          # 뒤에서는 망토에 덮이는 자리다
    for a,n in ((34,'R'),(-34,'L')): sheet('tasset'+n,waist(5.5,1.1),lambda x,z,n=n:[('H',1-.4*ss(49,33,z)),('T'+n,.4*ss(49,33,z))],turn=a,tint=.95); PARTS[-1].show=lambda c:abs(azim(c))>30
    for a in (-64,-118): sheet('tassetL',waist(*((5.3,1.0) if a==-64 else (4.3,.2))),lambda x,z:[('H',1-.25*ss(49,33,z)),('TL',.25*ss(49,33,z))],turn=a,tint=.85); PARTS[-1].show=(lambda c:not rear(c)) if a==-118 else None
    H=lambda x,z:[('H',1.0)]; mid=lambda x,z:[('H',1-.4*ss(40,20,z)),('TR',.2*ss(40,20,z)),('TL',.2*ss(40,20,z))]
    sheet('tail',waist(5.5,.6),H); sheet('tabard',lambda x,z:2.6+0*x+.8*np.cos(x*.9),mid); sheet('shredR',lambda x,z:4.4-.1*x,fol('R',.4)); sheet('shredC',lambda x,z:4.0+0*x,fol('L',.4)); sheet('shredL',lambda x,z:3.0+0*x,fol('L',.4))

# ---------- 도톰한 물건: 윤곽을 앞면으로 부풀린다
def puff(name,y,depth,W,power=2.2,back=True,step=4,tint=1.0,ident=None,bulge=None,rim=.18):
    x0,y0,x1,y1=G[name+'_box']; X,Y=np.meshgrid(np.linspace(x0,x1,int((x1-x0)/step)+2),np.linspace(y0,y1,int((y1-y0)/step)+2))
    # 윤곽까지의 거리로 부푼다
    d=edge(np.array(T.POLY[name],float),X,Y)
    r=np.clip(d/d.max(),0,1); h=depth*(rim+(1-rim)*(1-(1-r)**power)**(1/power))
    x,z=GX(X),GZ(Y); yy=(y(x,z) if callable(y) else y)+(bulge(X,Y) if bulge else 0)
    uv=np.stack([(X-x0)/(x1-x0),(Y-y0)/(y1-y0)],-1).reshape(-1,2)
    for s,tn in ((1,1.0),(-1,.75)) if back else ((1,1.0),):
        P=np.stack([x,yy+s*h,z],-1); add(name+('b' if s<0 else ''),name,quads(*X.shape,False),lambda c_,P=P:skin(c_,P,W).reshape(-1,3),uv,alpha=True,tint=tint*tn,ident=ident or name)
def gear():
    puff('pouch',lambda x,z:5.6-.10*(x-6),2.0,[('H',.75),('TR',.25)],power=3); puff('book',lambda x,z:6.6+.12*(x+6),1.4,[('H',.8),('TL',.2)],power=5,rim=.45)
    puff('loop',5.3,.9,[('H',1.0)],power=2.5,back=False); puff('buckle',5.6,.7,[('H',1.0)],power=5,back=False,rim=.5); puff('button',4.9,1.3,[('H',.5),('M',.5)],power=2,rim=0.0)
    puff('brooch',7.6,1.1,[('C',1.0)],power=2,rim=0.0)
    puff('handL',Q0['WL'][1]+.3,1.5,[('WL',1.0)],power=2.0)
    # 지팡이는 어느 쪽에서 보든 그림을 마주 보인다
    c,w=G['staff_c'],G['staff_w']/K; n=len(c); nt=9; o,a=Q0['butt'],Q0['axis']; d=np.stack([GX(c[:,0]),GZ(c[:,1])],1)-o[[0,2]]; al=d@a[[0,2]]/(a[0]**2+a[2]**2); off=-(d[:,0]-al*a[0]); t=np.linspace(-1,1,nt)
    uv=np.stack([np.broadcast_to(.5+.5*t[None],(n,nt)),np.broadcast_to(np.linspace(0,1,n)[:,None],(n,nt))],-1)
    def place(c_):
        b,x=c_['q']['butt'],c_['q']['axis']; l=np.cross(c_['D'],-x); l=unit(l) if np.linalg.norm(l)>.05 else c_['right']; f=unit(np.cross(l,x)); f=f*(1 if f@c_['D']>0 else -1)
        lat=off[:,None]+w[:,None]*t[None]; return (b+x*al[:,None,None]+l*lat[...,None]+f*(np.sqrt(np.clip(1-t**2,0,1))*.55)[None,:,None]).reshape(-1,3)
    add('staff','staff',quads(n,nt,False),place,uv.reshape(-1,2),alpha=True); PARTS[-1].pole=dict(al=al,off=off,w=w,t=t)

# ---------- 머리
RIM=[(448,283),(420,271),(395,263),(380,256),(368,239),(370,215),(376,190),(374,165),(381,140),(392,115),(400,90),(405,72),(415,55),(428,42),(440,34),(452,30),(461,29),(473,34),(485,46),(492,60),(500,78),(512,92),(520,110),(530,128),(542,145),(554,165),(560,185),(558,203),(545,215),(520,228),(500,240),(485,256),(471,272),(459,284)]
SIL=[(447,285),(418,275),(392,268),(371,254),(358,240),(362,215),(369,192),(367,168),(371,145),(379,122),(387,100),(394,78),(401,58),(414,37),(430,21),(445,14),(457,13),(476,16),(497,24),(519,40),(538,62),(556,90),(572,120),(586,145),(597,165),(603,180),(599,194),(578,208),(551,227),(523,241),(501,255),(483,270),(470,281),(460,286)]
def head():
    sk=Q0['skull']; hb=(340,0,620,300); huv=lambda X,Y:np.stack([(X-hb[0])/(hb[2]-hb[0]),(Y-hb[1])/(hb[3]-hb[1])],-1)
    # 가면
    x0,y0,x1,y1=G['mask_box']; X,Y=np.meshgrid(np.linspace(x0,x1,60),np.linspace(y0,y1,84))
    ry=[45,56,64,76,90,104,120,134,148,160,170,180,190,200,208,218]; hw=np.interp(Y,ry,[14,26,36,44,50,53,55,55,53,50,46,41,34,25,17,10]); cx=np.interp(Y,[50,75,100,125,150,170,187,200,216],[463,464,468,471,473,474,473,470,471])
    k=np.clip((X-cx)/hw,-1,1); rd=np.sqrt(1-k**2*.97)
    nose=np.interp(Y,[84,104,125,150,175,200,216],[0,.5,1.0,1.45,1.45,1.0,.6])*np.exp(-((X-468.5)/(6+4*np.clip((Y-110)/60,0,1)))**2)
    brow=.40*np.exp(-((Y-108)/9)**2)*np.exp(-((np.abs(X-468)-28)/18)**2); sock=-.45*np.exp(-((Y-127)/9)**2)*np.exp(-((np.abs(X-468)-29)/15)**2)
    y=sk[1]-1.5+3.6*rd*np.interp(Y,[45,60,80,120,170,216],[.50,.72,.9,1,.88,.45])+nose+brow+sock
    P=np.stack([GX(X),y,GZ(Y)],-1); uv=np.stack([(X-x0)/(x1-x0),(Y-y0)/(y1-y0)],-1)
    add('mask','mask',quads(*X.shape,False),lambda c:skin(c,P,[('F',1.0)]).reshape(-1,3),uv.reshape(-1,2),alpha=True)
    # 두건
    R,S=np.array(RIM,float),np.array(SIL,float); na=100; u=np.linspace(0,len(R)-1,na); I=lambda A:np.stack([figure.bez(A,na)[:,0],figure.bez(A,na)[:,1]],1); R,S=I(R),I(S); a=np.linspace(0,1,na)
    ty=lambda Yp:np.interp(Yp,[14,40,90,150,200,240,284],[7.0,6.7,5.9,5.1,4.5,4.9,6.6])
    sy=lambda Yp:np.interp(Yp,[14,40,90,150,200,240,284],[2.9,2.4,1.4,.7,.6,1.6,6.0])
    nb=9; b=np.linspace(0,1,nb)[:,None]; F=R[None]*(1-b[...,None])+S[None]*b[...,None]; an=b*np.pi/2
    Yf=sy(S[:,1])[None]+(ty(R[:,1])-sy(S[:,1]))[None]*np.cos(an)**.9
    Fx,Fz=GX(F[...,0]),GZ(F[...,1]); front=np.stack([Fx,Yf,Fz],-1)
    # 윤곽 바로 밖은 바탕이라 그림은 몇 px 안쪽까지만 쓴다. 오른쪽에서 볼 때는 그쪽 천이 거의 안 그려져 있으므로 넓은 쪽을 되비춘다
    ln=np.linalg.norm(S-R,axis=1); Su=S+(R-S)*np.minimum(.35,4.5/np.maximum(ln,1))[:,None]; Fd=R[None]*(1-b[...,None])+Su[None]*b[...,None]; ri=np.where(a<.5,na-1-np.arange(na),np.arange(na)); Fm=R[ri][None]*(1-b[...,None])+Su[ri][None]*b[...,None]
    # 안으로 말린 테두리
    cen=np.array([462.,150.]); inn=R+(cen-R)*.05; lip=np.stack([GX(inn[:,0]),ty(R[:,1])-1.6,GZ(inn[:,1])],-1)[None]
    # 뒤통수: 윤곽에서 뒤로 둥글게 닫힌다. 그림은 넓은 오른쪽 천을 되비춰 쓴다
    nk=20; e=np.linspace(0,1,nk)[1:,None]; zn=GZ(308); sx,sz=GX(S[:,0]),GZ(S[:,1]); rr=np.maximum(0,sz-zn); fi=e*rad(118); sc=1-.60*ss(0,.8,e)
    wide=np.interp(e,[0,.15,.4,.7,1],[1,1.02,.98,.80,.55]); peak=1.3*np.exp(-((e-.42)/.16)**2)*np.exp(-((a[None]-.5)/.09)**2)
    fold=.55*(figure.fbm(a[None]*9+1.5*e,e*3.2,31,3)-.5)*2*ss(0,.2,e)
    q_=e*np.pi/2; cq,sq=np.cos(q_),np.sin(q_); low=np.clip(rr/6,0,1)[None]; bx=GX(468)+(sx-GX(468))[None]*(cq**.62*.96+.04)*(1+.04*fold); by=sy(S[:,1])[None]+(-4.6*low+1.2*(1-low)-sy(S[:,1])[None])*sq**.85-.5*fold*sq; bz=np.minimum(sz,zn)[None]+rr[None]*cq**.62+.3*fold
    right=np.where(a<.5,1-a,a); ir=np.clip((right*(na-1)).astype(int),0,na-1); q=np.linspace(0,1,nk)[1:,None]; q=1-np.abs((q*2.6)%2-1); B_=Su[ir][None]*(1-q[...,None])+(R[ir]*.75+Su[ir]*.25)[None]*q[...,None]
    back=np.stack([bx,by,bz],-1); bu=huv(B_[...,0],B_[...,1])
    H_=np.concatenate([lip,front,back]); U_=[np.concatenate([huv(f[0],f[1])[None] if f.ndim==1 else huv(f[:1,:,0],f[:1,:,1]),huv(f[...,0],f[...,1]),bu]).reshape(-1,2) for f in (Fd,Fm)]; hang=ss(GZ(205),GZ(275),H_[...,2]); tn=np.concatenate([np.full((1,na),.4),np.ones((nb+nk-1,na))])
    hoodat=lambda c:skin(c,H_,[('F',1-hang),('K',hang)]).reshape(-1,3)
    add('hood','hoodin',quads(*H_.shape[:2],False),hoodat,uvat=lambda c,p:U_[int(20<azim(c)<170)],n=H_.shape[0]*na,tint=tn.ravel(),show=lambda c:abs(azim(c))<20)
    # 뒤에서 볼 때는 뒷모습 그림. 바로 뒤에서는 그대로 비추고, 비스듬히 볼 때는 옆으로 돌아간 만큼 그림을 감는다
    ro=np.array([9,20,40,64,95,125,150,168,185,204,215,228,240,253,262,269]); lf=np.array([549,518,503,485,470,455,440,428,423,418,447,462,478,495,512,540]); rt=np.array([574,583,601,616,631,643,650,653,656,662,665,668,667,600,575,552])
    hz=H_[...,2]; bn=np.linspace(hz.min(),hz.max(),40); ix=np.clip(((hz-bn[0])/(bn[-1]-bn[0])*39).round().astype(int),0,39); lo=np.array([H_[...,0][abs(ix-i)<=1].min() for i in range(40)]); hi=np.array([H_[...,0][abs(ix-i)<=1].max() for i in range(40)])
    xn=np.clip((H_[...,0]-np.interp(hz,bn,(lo+hi)/2))/np.maximum(np.interp(hz,bn,(hi-lo)/2),.4),-1,1); yn=-(H_[...,1]-1.0)/5.6; ph=np.arctan2(xn,np.where(yn>0,np.sqrt(np.clip(1-xn**2,0,1)),-np.sqrt(np.clip(1-xn**2,0,1)))); py=np.clip(1455-hz*K,24,258)
    def hoodb(c,p):
        w=float(np.clip((abs(azim(c))-135)/40,0,1)); g=np.where(np.abs(ph)>np.pi/2,np.sign(ph),np.sin(ph))*w+np.clip(ph/rad(135),-1,1)*(1-w); a_,b_=np.interp(py,ro,lf)+9,np.interp(py,ro,rt)-9
        # 꼭대기 앞쪽은 좌우가 뒤집히는 자리라 위에서 내려다본 대로 이어 붙인다
        x0,y0,x1,y1=G['bhood_box']; px=(a_+b_)/2+g*(b_-a_)/2; fr=np.clip(H_[...,1]-2.6,0,6); tp=ss(95,45,py)*ss(-.5,2.2,H_[...,1]); qy=py+tp*(6+fr*K*.9); a2,b2=np.interp(qy,ro,lf)+7,np.interp(qy,ro,rt)-7; px=px*(1-tp)+np.clip(TB.CX+H_[...,0]*K*.8,a2,b2)*tp
        return np.stack([(px-x0)/(x1-x0),(qy-y0)/(y1-y0)],-1).reshape(-1,2)
    add('hoodB','bhood',quads(*H_.shape[:2],False),hoodat,uvat=hoodb,n=H_.shape[0]*na,tint=tn.ravel()*1.12,ident='hood',show=lambda c:abs(azim(c))>=60)
    # 앞옆에서 볼 때는 얼굴 둘레는 디자인 그림, 뒤통수는 뒷모습 그림
    nf=(nb+1)*na; side=lambda c:20<=abs(azim(c))<60
    add('hoodS','hoodin',quads(nb+1,na,False),lambda c:hoodat(c)[:nf],uvat=lambda c,p:U_[int(azim(c)>0)][:nf],n=nf,tint=tn.ravel()[:nf],ident='hood',show=side)
    add('hoodT','bhood',quads(nk,na,False),lambda c:hoodat(c)[nf-na:],uvat=lambda c,p:hoodb(c,p)[nf-na:],n=nk*na,tint=1.12,ident='hood',show=side)
    # 두건 속
    r=np.linspace(0,1,12)[:,None]; Q=cen+(R-cen)[None]*r[...,None]*.985; yi=ty(R[:,1])[None]-.2-(ty(R[:,1])[None]-(sk[1]-1.6))*np.sqrt(np.clip(1-r**2.2,0,1)); Pi=np.stack([GX(Q[...,0]),yi,GZ(Q[...,1])],-1); hi=ss(GZ(195),GZ(270),Pi[...,2])
    add('hoodin','hoodin',quads(12,na,False),lambda c:skin(c,Pi,[('F',1-hi),('C',hi)]).reshape(-1,3),huv(Q[...,0],Q[...,1]).reshape(-1,2),ident='hood')
    # 풀린 실
    X,Y=np.meshgrid(np.linspace(338,412,8),np.linspace(45,225,14)); Pt=np.stack([GX(X),np.full(X.shape,sk[1]+3.2)-.012*(400-X),GZ(Y)],-1)
    add('threads','threads',quads(14,8,False),lambda c:skin(c,Pt,[('F',1.0)]).reshape(-1,3),np.stack([(X-338)/74,(Y-45)/180],-1).reshape(-1,2),alpha=True,ident='hood',show=lambda c:abs(azim(c))<20)
    puff('scarf',lambda x,z:np.interp(z,[GZ(286),GZ(240),GZ(180)],[6.4,5.6,3.6]),1.2,[('C',.6),('N',.4)],power=2,back=False)

def cowl():
    """두건과 망토 사이를 메우는 목두름. 옆·뒤에서 목이 비어 머리가 떠 보이지 않게 한다"""
    m=32; a=np.linspace(-np.pi,np.pi,m+1); z=np.linspace(59,72.5,12); u=lambda *v:np.interp(z,[59,63,67,72.5],v)[:,None]; fo=1+.05*np.sin(z*1.9)[:,None]+.03*np.sin(3*a+z[:,None]*.7)
    P=np.stack([np.sin(a)[None]*u(7.6,6.2,5.2,4.6)*fo+GX(468)*.5,np.cos(a)[None]*u(6.6,5.8,5.3,4.9)*fo+u(-.4,.3,.9,1.3),z[:,None]+0*a[None]+.8*np.cos(a)[None]],-1); h=ss(63,71,z)[:,None]*np.ones((1,m+1))
    uv=np.stack([.5+.30*np.sin(a*1.0)[None]*np.ones((12,1)),.93-.42*((z-59)/13.5)[:,None]*np.ones((1,m+1))],-1).reshape(-1,2)
    add('cowl','bhood',quads(12,m+1,False),lambda c:skin(c,P,[('K',1-h),('F',h)]).reshape(-1,3),uv,tint=(np.interp(z,[59,64,69,72],[.35,.7,.8,.35])[:,None]*np.ones((1,m+1))).ravel(),ident='hood',show=lambda c:abs(azim(c))>=60)

# ---------- 깃 망토
def yfeather(name,x,z):
    ax=np.abs(x)
    if name[0] in 'mn':        # 어깨 깃: 어깨를 덮는 둥근 지붕
        neck=ss(GZ(255),GZ(200),z); y=6.6*np.sqrt(np.clip(1-(ax/15)**2,0,1))-.42*np.maximum(0,ax-12); return y-3.4*neck
    return np.interp(ax,[0,7,11,14],[-5.5,-4.2,-1.6,-2.2])-.45*np.maximum(0,ax-13)
def feathers():
    t=np.array([-1,-.5,0,.5,1.])
    for k,f in T.F.items():
        n_='f_'+k; c,L,wa,wb=G[n_+'_c'],G[n_+'_L'],G[n_+'_wa'],G[n_+'_wb']; n=len(c); off=np.where(t[None]<0,wb[:,None]*t[None],wa[:,None]*t[None]); P=c[:,None]+L[:,None]*off[...,None]
        x,z=GX(P[...,0]),GZ(P[...,1]); xc,zc=GX(c[:,0]),GZ(c[:,1]); y=figure.bez(np.stack([yfeather(k,xc,zc)]*3,1)[::3],n)[:,0] if n>8 else yfeather(k,xc,zc); y=np.convolve(np.pad(y,4,'edge'),np.ones(9)/9,'valid')
        y=(y+(f['order']-7)*.55)[:,None]-.10*np.abs(off)/K*1.5; p=np.stack([x,y,z],-1)
        uv=np.stack([np.broadcast_to(.5+.5*t[None],(n,5)),np.broadcast_to(np.linspace(0,1,n)[:,None],(n,5))],-1)
        add(n_,n_,quads(n,5,False),lambda c_,p=p,N=facing(p),q=len(PARTS)*2.4:blow(c_,p,np.linspace(0,1,p.shape[0])[:,None]*np.ones((1,5)),q,N).reshape(-1,3),uv.reshape(-1,2),alpha=True,ident=n_,show=lambda c,xm=float(np.median(xc)),m=k[0]=='m':front(c) and not(azim(c)>20 and (xm<-11 or m)),thin=.17)          # 오른쪽 앞에서 보면 왼 자락과 왼 어깨깃은 날이 서서 머리 뒤에 부스러기로 흩어진다
    X,Y=np.meshgrid(np.linspace(0,1024,70),np.linspace(200,1360,80)); x,z=GX(X),GZ(Y); y=np.interp(np.abs(x),[0,7,14],[-7.5,-7.0,-5.5])-.45*np.maximum(0,np.abs(x)-13)
    neck=ss(60,68,z); y=y+3.2*neck; z=z-.62*np.maximum(0,z-61)-.85*ss(44,58,z)*np.clip(np.abs(x)-6,0,14)          # 판판한 바탕의 윗모서리. 가슴을 틀거나 숙이면 두건 옆으로 네모나게 솟으므로 목 쪽으로 눕히고 어깨선을 따라 바깥으로 갈수록 처지게 한다
    P=np.stack([x,y,z],-1); F_=quads(80,70,False); far=x.reshape(-1)[np.asarray(F_)].mean(1)<-12.5
    # 왼쪽으로 길게 나부끼는 자락은 따로: 걷는 동안 오른쪽 앞에서 보면 날이 서서 부스러기로 보인다
    for fs,sh in ((F_[~far],lambda c:abs(azim(c))<100),(F_[far],lambda c:-100<azim(c)<20)):
        add('under','under',fs,lambda c_:blow(c_,P).reshape(-1,3),np.stack([X/1024,Y/1536],-1).reshape(-1,2),alpha=True,tint=.8,show=sh)

def drape():
    """오른 윗팔에 얹힌 어깨깃. 팔을 앞으로 뻗으면 어깨깃이 가슴에 남아 소매 윗부분이 둥근 판으로 드러난다"""
    t=np.array([-1,-.5,0,.5,1.]); N=unit(V(.50,.80,.30))
    for k,a,b,s in (('n11',(4.6,6.6,65.6),(10.2,2.6,53.6),1.35),('n9',(7.0,6.2,65.8),(14.6,.4,53.8),1.15),('n10',(9.4,5.0,65.6),(17.2,-1.2,56.6),1.35),('n6',(5.6,7.2,66.6),(15.6,2.4,59.0),1.1)):
        n_='f_'+k; wa,wb=G[n_+'_wa'],G[n_+'_wb']; n=len(wa); r=np.linspace(0,1,n); a,b=V(*a),V(*b); d=unit(b-a); l=unit(np.cross(N,d)); m=np.cross(d,l)
        off=np.where(t[None]<0,wb[:,None]*t[None],wa[:,None]*t[None])/K*s; p=(a+(b-a)*r[:,None]+m*(1.3*np.sin(np.pi*r**.8)+.25*len(PARTS)%.7)[:,None])[:,None]+l*off[...,None]-m*(np.abs(off)*.22)[...,None]
        uv=np.stack([np.broadcast_to(.5+.5*t[None],(n,5)),np.broadcast_to(r[:,None],(n,5))],-1); w=ss(.05,.5,r)[:,None]*np.ones((1,5))
        add('d_'+k,n_,quads(n,5,False),lambda c_,p=p,w=w:skin(c_,p,[('C',1-.85*w),('UR',.85*w)]).reshape(-1,3),uv.reshape(-1,2),alpha=True,ident=n_,show=lambda c:front(c) and azim(c)<60)

def facing(p):
    """깃 면의 바깥 방향(가운데 절반의 평균)"""
    n=p.shape[0]; q=p[n//4:3*n//4]; return unit(np.cross(q[-1].mean(0)-q[0].mean(0),(q[:,-1]-q[:,0]).mean(0)))
# ---------- 등: 뒷모습 그림에서 뜬 깃. 바탕은 그림 그대로 한 장을 등에 두르고, 그 위에 깃을 낱낱이 띄운다
def yback(x,z):
    ax=np.abs(x); top=ss(GZ(330),GZ(215),z); d=np.interp(z,[GZ(1360),GZ(700),GZ(420),GZ(300)],[10.4,8.8,7.6,6.6]); return -d*np.sqrt(np.clip(1-(ax/16)**2,.30,1))*(1-.42*top)-.42*np.maximum(0,ax-13)-4.2*np.exp(-((x-11.5)/3.6)**2)*ss(50,56,z)*ss(69,63,z)
def feathers_b():
    t=np.array([-1,-.5,0,.5,1.])
    for k,f in TB.F.items():
        n_='f_'+k; c,L,wa,wb=G[n_+'_c'],G[n_+'_L'],G[n_+'_wa'],G[n_+'_wb']; n=len(c); off=np.where(t[None]<0,wb[:,None]*t[None],wa[:,None]*t[None]); P=c[:,None]+L[:,None]*off[...,None]
        x,z=GB(P[...,0]),GZ(P[...,1]); s=np.linspace(0,1,n); y=yback(x,z)-((f['order']-6)*.42+1.1*s**1.5)[:,None]+.12*np.abs(off)/K*1.5; p=np.stack([x,y,z],-1)
        uv=np.stack([np.broadcast_to(.5+.5*t[None],(n,5)),np.broadcast_to(s[:,None],(n,5))],-1)
        add(n_,n_,quads(n,5,False),lambda c_,p=p,N=facing(p),q=len(PARTS)*2.4:blow(c_,p,np.linspace(0,1,p.shape[0])[:,None]*np.ones((1,5)),q,N).reshape(-1,3),uv.reshape(-1,2),alpha=True,tint=1.1,ident=n_,show=lambda c,xl=float(x.min()),zl=float(z.min()):rear(c) and not(-165<azim(c)<0 and xl<-22 and zl<26),thin=.16)      # 왼쪽 뒤에서 보면 왼 자락 끝이 이쪽으로 뻗어 발밑에 실처럼 걸린다
    for nm_,(x0,y0,x1,y1),nx,ny,o,tn in (('bunder',(0,0,1024,1536),90,110,.5,.85),('bcollar',G['bcollar_box'],50,24,-1.7,1.1)):
        X,Y=np.meshgrid(np.linspace(x0,x1,nx),np.linspace(max(y0,190),min(y1,1400),ny)); x,z=GB(X),GZ(Y); P=np.stack([x,yback(x,z)+o,z],-1)
        F_=np.asarray(quads(ny,nx,False)); far=(x.reshape(-1)[F_].mean(1)<-21)&(z.reshape(-1)[F_].mean(1)<32)
        for fs,sh in ((F_[~far],rear),(F_[far],lambda c:rear(c) and not -165<azim(c)<0)):
            if len(fs): add('f_'+nm_,nm_,fs,lambda c_,P=P:blow(c_,P).reshape(-1,3),np.stack([(X-x0)/(x1-x0),(Y-y0)/(y1-y0)],-1).reshape(-1,2),alpha=True,tint=tn,show=sh)
# ---------- 옆모습
YS=dict(R=lambda X:TS.S*(np.asarray(X,float)-TS.CX)/K,L=lambda X:TS.S*(TS.CX-np.asarray(X,float))/K); ZS=lambda Y:TS.S*(TS.FOOT-np.asarray(Y,float))/K+.2
def shell(s,y,z):
    """망토가 몸 옆에서 얼마나 떨어져 있나"""
    return np.interp(z,[10,44,54,58,62,66,70],[13,13.4,14.6,14.4,13,9.5,6.5] if s=='R' else [9.6,10.4,12.4,14.6,14.6,9.9,6.5])*np.interp(y,[-24,-12,-5,3,9],[.45,.8,1,1,.78])
def side(s):
    sg=1 if s=='R' else -1; p=s.lower(); vis=lambda c:mid(c) and azim(c)*sg>0; near=lambda c:20<azim(c)*sg<160 or sg>0 and abs(azim(c))>175          # 깃은 비스듬한 방향에서도 가까운 쪽 옆구리를 덮는다
    ys=YS[s]; t=np.array([-1,-.5,0,.5,1.])
    def plate(name,x,W,power=2.2,depth=0.0,poly=None,step=5,move=None,pull=None):
        x0,y0,x1,y1=G[name+'_box']; X,Y=np.meshgrid(np.linspace(x0,x1,int((x1-x0)/step)+2),np.linspace(y0,y1,int((y1-y0)/step)+2)); y,z=ys(X),ZS(Y); o=x(y,z) if callable(x) else x+0*y; y=pull(y,z) if pull else y
        if depth: d=edge(np.array(TS.POLY[s][name],float),X,Y); r=np.clip(d/max(d.max(),1),0,1); o=o+depth*(1-(1-r)**power)**(1/power)
        P=np.stack([sg*o,y,z],-1); w_=W(y,z) if callable(W) else W; add(name,name,quads(*X.shape,False),(lambda c:move(c,P)) if move else (lambda c:skin(c,P,w_)),np.stack([(X-x0)/(x1-x0),(Y-y0)/(y1-y0)],-1).reshape(-1,2),alpha=True,show=vis)
        PARTS[-1].place=(lambda f:lambda c:f(c).reshape(-1,3))(PARTS[-1].place)
    plate(p+'bust',0.5,lambda y,z:[('F',1-ss(ZS(200),ZS(275),z)),('C',ss(ZS(200),ZS(275),z)*0+ss(-ZS(200),-ZS(275),-z)*0+(1-(1-ss(ZS(200),ZS(275),z))))],depth=5.2)
    hem=lambda z:.62*ss(-43,-26,-z)          # 자락 밑단은 허벅지를 따라 흔들린다. 골반에만 매달면 허리 아래가 상자처럼 굳어 보인다
    tuck=(2.3,5.3,.78) if s=='L' else (3.0,5.1,.84)          # 그림의 앞판은 가방과 건너편 자락까지 담아 몸보다 앞으로 나와 있다. 가슴 앞줄에 맞춰 당겨야 배가 나와 보이지 않는다
    plate(p+'front',lambda y,z:8.0-.02*(y-6)**2,lambda y,z:[('C',ss(53,60,z)),('M',ss(45,52,z)*(1-ss(53,60,z))),('H',(1-ss(45,52,z))*(1-hem(z))),('T'+s,(1-ss(45,52,z))*hem(z))],pull=lambda y,z:y+(tuck[0]+(y-tuck[1])*tuck[2]-y)*(1-.6*ss(54,60,z)))
    # 옆자락: 가죽 겹판을 앞에서 등까지 이어 둘러 앞판 뒤의 빈자리를 메운다
    n_=13; z=np.linspace(50.5,31.5,n_); k=(50.5-z)/19; under=np.interp(k,[0,.12,.4,1],[.55,.7,1,.92])[:,None]          # 망토 밑 허리와 등 쪽으로 어두워져야 넓은 한 판으로 보이지 않는다
    for i,(a0,a1) in enumerate(((2,38),(34,72),(68,108),(104,142),(138,178))):
        a=np.radians(np.linspace(a0,a1,9)); lift=np.linspace(0,.35,9); P=np.stack([sg*np.sin(a)[None]*((7.3+1.9*k**.7+1.1*np.sin(np.pi*k))[:,None]+lift),2.0+np.cos(a)[None]*((4.1+1.3*k)[:,None]+lift),z[:,None]+0*a[None]],-1)
        w_=[('H',1-hem(P[...,2])),('T'+s,hem(P[...,2]))]; u=np.linspace(.36,.97,9)[::sg]
        add(f'{p}lame{i}','tassetR',quads(n_,9,False),lambda c,P=P,w_=w_:skin(c,P,w_).reshape(-1,3),np.stack([np.broadcast_to(u[None],(n_,9)),np.broadcast_to(np.linspace(.01,.99,n_)[:,None],(n_,9))],-1).reshape(-1,2),alpha=True,tint=(under*np.interp(np.degrees(a),[0,55,95,135,180],[.95,.95,.78,.52,.4])[None]).ravel(),show=vis)
    if s=='L':
        plate('lhand',-Q0['WL'][0],[('WL',1.0)],depth=1.4); plate('lbrooch',5.5,[('C',1.0)],depth=.8)
    for k,f in TS.F[s].items():
        n_='f_'+k; c,L,wa,wb=G[n_+'_c'],G[n_+'_L'],G[n_+'_wa'],G[n_+'_wb']; n=len(c); off=np.where(t[None]<0,wb[:,None]*t[None],wa[:,None]*t[None]); P=c[:,None]+L[:,None]*off[...,None]
        y,z=ys(P[...,0]),ZS(P[...,1]); a=np.linspace(0,1,n); x=shell(s,y,z)+((f['order']-6)*.42+1.0*a**1.5)[:,None]-.12*np.abs(off)/K*1.5; q=np.stack([sg*x,y,z],-1); uv=np.stack([np.broadcast_to(.5+.5*t[None],(n,5)),np.broadcast_to(a[:,None],(n,5))],-1)
        add(n_,n_,quads(n,5,False),lambda c_,q=q,N=facing(q),h=len(PARTS)*2.4:blow(c_,q,np.linspace(0,1,q.shape[0])[:,None]*np.ones((1,5)),h,N).reshape(-1,3),uv.reshape(-1,2),alpha=True,tint=1.1,ident=n_,show=lambda c,y0=float(np.median(y)),zl=float(z.min()):near(c) and not(front(c) and y0>(1 if s=='R' else -3)) and (mid(c) or zl>9),thin=.36)
    for nm_,(x0,y0,x1,y1),nx,ny,o,tn in ((p+'under',(0,0,1024,1536),90,110,-.6,.85),(p+'collar',G[p+'collar_box'],50,24,1.6,1.1)):
        X,Y=np.meshgrid(np.linspace(x0,x1,nx),np.linspace(max(y0,190),min(y1,1430),ny)); y,z=ys(X),ZS(Y); P=np.stack([sg*(shell(s,y,z)+o),y,z],-1)
        F_=np.asarray(quads(ny,nx,False)); cy=y.reshape(-1)[F_].mean(1); far=((cy<-13)|(z.reshape(-1)[F_].mean(1)<17)) if nm_[1:]=='under' else np.zeros(len(F_),bool); aft=~far&(cy<-1.5)&(nm_[1:]=='under')
        for fs,sh in ((F_[~far&~aft],vis if nm_[1:]=='collar' else lambda c:near(c) and not front(c)),(F_[aft],near),(F_[far],vis)):          # 비스듬히 앞에서 볼 때도 옆구리 뒤쪽은 바탕을 깔아 깃 사이가 비지 않게 한다
            if len(fs): add('f_'+nm_,nm_,fs,lambda c_,P=P:blow(c_,P).reshape(-1,3),np.stack([(X-x0)/(x1-x0),(Y-y0)/(y1-y0)],-1).reshape(-1,2),alpha=True,tint=tn,show=sh)
body(); seat(); feet(); turned_feet(); skirts(); gear(); head(); cowl(); feathers(); drape(); feathers_b()
for p in PARTS:
    if p.name[:3] in ('tas','tai','tab','shr','pou','boo','loo','buc','but','bro','han','hoo','mas','sca','thr','und') and p.name[:5]!='handR' or p.name[:2]=='f_': p.show=(lambda f:lambda c:not mid(c) and (f is None or f(c)))(p.show)
side('R'); side('L')
for p in PARTS:
    if p.name[:5]=='handL': p.show=lambda c:not mid(c) or azim(c)>0          # 왼쪽 옆모습에만 따로 그린 손(lhand)이 있다

def solve(name,t):
    """기준 자세에서는 팔꿈치가 옆으로 나온다(디자인 그림). 움직일 때는 몸에 붙인다"""
    p=pose(name,t); q=rig.solve(p); v=dict(zip(rig.SCALARS,p['s'])); q['toeL'],q['toeR']=p.get('toe',(0,0))
    # 골반은 넓히고, 걸을 때는 들린 발 쪽으로 조금 처진다. 다리는 그 자리에서 다시 푼다
    H=q['H']=rot(v['hip'],v['tip'],v['roll']*.35+p.get('list',0))
    # 허리는 골반과 가슴의 가운데로 휜다. 골반이 처지면 허리뼈의 밑동도 함께 기울고, 가슴은 그 위에서 반대로 선다
    M=q['M']=rot((v['hip']+v['chest'])/2,v['tip']*.45+v['lean']*.42,(v['roll']*1.35+p.get('list',0))*.5); old=q['mid']; q['waist']=q['P']+H@V(0,.2,5); q['mid']=q['waist']+M@V(0,0,9.5)
    for k in ('top','skull','SR','SL','ER','EL'): q[k]=q[k]+q['mid']-old
    for k,s,f in (('R',1,p['fr']),('L',-1,p['fl'])):
        R,o=q['foot'+k]; J=q['P']+H@V(HIP*s,0,-.5); A=o-(q['A'+k]-(q['A'+k]))+R@V(0,0,ANKLE)
        T_=rot(f[4],f[3]); piv=V(0,BALL,0) if f[3]>0 else V(0,-2.5,0); flat=f[:3]+rot(f[4])@piv; A=flat+T_@(V(0,0,ANKLE)-piv); o=flat-T_@piv
        q['K'+k],A2=rig.bone2(J,A,rig.THIGH,rig.SHIN,rot(v['hip']*.25+f[4]*.8)@V(0,1,.05)); q['J'+k],q['A'+k]=J,A2; q['foot'+k]=(T_,o+A2-A)
    if name!='idle': q['ER'],q['WR']=rig.bone2(q['SR'],q['WR'],rig.UPPER,rig.FORE,q['C']@V(*p.get('elbow',(.46,-.45,-.75)))); q['EL'],q['WL']=rig.bone2(q['SL'],q['WL'],rig.UPPER,rig.FORE,q['C']@V(-.42,-.62,-.66))
    return q
import moves          # 달리기·구르기·시전·죽음(moves.py)
rig.STEP.update(moves.STEP); rig.FRAMES.update(moves.FRAMES); rig.LOOP=rig.LOOP+('run','channel'); MOTION.update(moves.MOTION); GROUPS=moves.GROUPS
def context(name,f,D=V(0,1,0),right=V(-1,0,0)):
    c=dict(motion=name,t=f*rig.STEP[name]); c['q']=solve(name,c['t']); c['B']=frames(c['q']); c['D'],c['right']=np.asarray(D,float),np.asarray(right,float); return c
if __name__=='__main__':
    for k in ('SR','ER','WR','SL','EL','WL','JR','KR','AR','JL','KL','AL','skull','top','mid','waist'): v=Q0[k]; print(k,v.round(1),'px',round(465-v[0]*K),round(1455-v[2]*K))
    print(len(PARTS),'부품',sum(p.n for p in PARTS),'점',sum(len(p.faces) for p in PARTS)*2,'삼각형')
