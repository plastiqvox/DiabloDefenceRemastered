"""새 주인공의 나머지 동작: 달리기·구르기·시전·채널·죽음, 그리고 게임이 하나씩 골라 쓰는 자세 모음(response).

장 수와 차례는 스프라이트와 똑같다(Core/Art/HeroResponse.cs, docs/hero-staff-sprite-spec.md). 값의 뜻은 rig.py 와 같다.
자세는 예전 2D 시트를 보고 다시 잡았다. 발은 땅에 붙이고, 지팡이는 손이 닿는 데 둔다(python moves.py 로 확인)."""
import math
import numpy as np
import body as h
from body import V,rig,rad,rot,unit,ss,HIP
C,S,PI=math.cos,math.sin,math.pi
BEAT=.065          # 달리기 한 장의 시간(Data/sprites/hero.json 의 run frame_time). 게임은 여기에 '속도 ÷ 95'를 곱해 빨리 돌리므로 한 바퀴에 95×BEAT×장 수만큼 나아간다
STEP=dict(run=BEAT*h.rig.SPEED/148,dash=.3/8,cast=.05,channel=.05,die=.05,response=1/30,blade=1/30,forge=1/30); FRAMES=dict(run=16,dash=8,cast=16,channel=12,die=40,response=37,blade=1,forge=15)
MOTION=dict(run=dict(m=2,wave=1.0,flap=.9,trail=0,sweep=0),dash=dict(m=1,wave=.8,flap=.8,trail=0,sweep=0),cast=dict(m=1,wave=.5,flap=.5,trail=0,sweep=0),channel=dict(m=1,wave=.8,flap=.8,trail=0,sweep=0),
            die=dict(m=1,wave=.25,flap=.25,trail=0,sweep=0),response=dict(m=1,wave=.6,flap=.6,trail=0,sweep=0,steps=False),
            blade=dict(m=1,wave=.6,flap=.6,trail=0,sweep=0,steps=False),forge=dict(m=1,wave=.6,flap=.6,trail=0,sweep=0))
# 날 선 깃을 함께 켜고 끌 장들(mesh.py)
GROUPS=dict(die=[range(0,12),range(12,24),range(24,40)],response=[range(0,4),range(4,8),range(8,9),range(9,13),range(13,17),range(17,21)]+[range(21+4*i,25+4*i) for i in range(4)])
# 나서기와 멈추기(HeroGait.cs). 나서는 장은 걸음의 시계 1번 장부터 차례로 갈아 끼우고, 멈추는 장은 걷던 장(열여섯)마다 따로 있다
ON=dict(walk_on=4,run_on=6); OFF=dict(walk_off=5,run_off=7)
for _n,_f,_s in (('walk_on',ON['walk_on'],h.rig.STEP['walk']),('run_on',ON['run_on'],STEP['run']),('walk_off',16*OFF['walk_off'],.075),('run_off',16*OFF['run_off'],.06),('jog',16,STEP['run'])):
    STEP[_n],FRAMES[_n],MOTION[_n]=_s,_f,dict(m=1,wave=.8,flap=.8,trail=0,sweep=0)
GROUPS.update({n:[range(i*c,(i+1)*c) for i in range(16)] for n,c in OFF.items()})
# 시전 앞뒤와 돌아서기(HeroCast.cs·HeroSteps.cs). 시전은 원소마다 열두 장, 돌아서기는 도는 쪽(오른쪽, 왼쪽)마다 걷던 장 여덟과 선 자세에서 45도씩 세 장이다
AGAIN=(3,4,5,10,11)          # 잇따라 쏠 때 발마다 달라지는 장: 휘두르기, 발사, 반동, 당기기, 되감기
CAST_FRAMES=12; TURNS=[(s,n,k) for s in (1,-1) for n in (2,3,4) for k in range(1,n+1)]
for _n,_f,_s in (('fire',CAST_FRAMES,1/30),('cold',CAST_FRAMES,1/30),('bolt',CAST_FRAMES,1/30),('fire_back',CAST_FRAMES,1/30),('bolt_back',CAST_FRAMES,1/30),*((n,len(AGAIN),1/30) for n in ('fire_2','fire_3','fire_back_2','fire_back_3')),('channel_on',2,1/30),('channel_off',3,.06),('rein',1,1/30),('pivot',len(TURNS),1/30),('turn_walk',54,.042),('turn_run',54,.042),('push_walk',16,h.rig.STEP['walk']),('push_run',16,STEP['run'])):
    STEP[_n],FRAMES[_n],MOTION[_n]=_s,_f,dict(m=1,wave=.7,flap=.7,trail=0,sweep=0)
GROUPS.update({n:[range(i*3,i*3+3) for i in range(18)] for n in ('turn_walk','turn_run')}); GROUPS['pivot']=[range(a,b) for a,b in ((0,2),(2,5),(5,9),(9,11),(11,14),(14,18))]
REST=dict(h.STAND,pelvis=(0,0,37.9),butt=(19.7,2.4,.7),lh=(-15.3,4.2,43.0),fr=(9.5,-6.0,0,0,52),fl=(-12,5.5,0,0,-30),hip=4,chest=-8,roll=2,lean=2)
import swings          # 프리징 스트라이크의 휘두르기(swings.py). 마지막 자세로 REST 를 쓴다
for _n,_f in swings.FRAMES.items(): STEP[_n],FRAMES[_n],MOTION[_n]=1/swings.FPS,_f,dict(m=1,wave=.6,flap=.7,trail=0,sweep=0)
def key(t,**k): return rig.key(t,REST,**k)
def held(t,hand,axis,gr,elbow=None,**k):
    """지팡이를 쥔 손의 자리로 적는 자세. elbow 는 가슴에서 본, 오른팔꿈치가 나갈 쪽이다"""
    a=unit(V(*axis)); p=rig.key(t,REST,butt=tuple(V(*hand)-a*gr),axis=tuple(a),gr=gr,**k)
    if elbow: p['elbow']=elbow
    return p

# ---------- 달리기. 걷기와 같은 위상(왼발이 0 에서 닿는다). 디딘 동안 발은 땅과 같은 빠르기로 물러나고 앞뒤로 뜨는 때가 있다
STRIDE=h.rig.SPEED*BEAT*FRAMES['run']/h.SIZE; HOLD=.33; FRONT=13.5; PUSH=64
def planted(u): return FRONT-STRIDE*u,-7*(1-float(ss(0,.05,u)))+PUSH*max(0,(u-.12)/(HOLD-.12))**1.5
_y=lambda u:h.roll_foot(*planted(u))[0]; _z=lambda u:h.roll_foot(*planted(u))[1]; _p=lambda u:planted(u)[1]
_t=[HOLD,.42,.54,.68,.82,.92,1.0]; (y0,yv),(z0,zv),(p0,pv)=(h.ends(f,HOLD) for f in (_y,_z,_p)); y1,z1=_y(0),_z(0)
SWING=(h.spline(_t,[y0,-26.5,-15.5,3.2,16.9,18.0,y1],yv*.8,-STRIDE*.8),h.spline(_t,[z0,16.0,19.0,14.5,8.6,5.6,z1],zv*.6,-12),h.spline(_t,[p0,88,78,38,2,-9,-7],pv*.3,6))
def foot(x,u,yaw):
    u%=1.0
    if u<HOLD: y,p=planted(u); ay,az=h.roll_foot(y,p); toe=max(0,p)
    else: ay,az,p=(f(u) for f in SWING); toe=max(0,p)*(1-float(ss(HOLD,.40,u)))
    a,b=h.roll_foot(0,p); return (x,ay-a,az-b,p,yaw),toe
def run(u):
    w=2*PI*u; fl,tl=foot(-4.6,u,-4); fr,tr=foot(4.8,u+.5,5); beat=C(2*w-1.45); chest=-16*C(w-.5); hand=V(15.5-.6*C(w),18.5+1.6*C(w-.3),49.6-1.1*C(2*w-1.5)); ax=unit(V(-.02,.10+.03*C(w),1))
    p=held(0,hand,ax,45,pelvis=(-.9*S(w-.35),1.0,36.35-1.15*beat),lh=(-12.6-1.6*C(w-.1),8.5-13.5*C(w-.15),47.6-4.6*C(w-.15)),fl=fl,fr=fr,hip=13*C(w-.1),chest=chest,tip=13+1.8*C(2*w-.4),lean=23+2.6*C(2*w-1.5),roll=-3.0*S(w-.45),head=-3+1.4*C(2*w-2.0),look=-.3*chest,curl=.95)
    p['toe']=(tl,tr); p['list']=4.2*S(w-.25); return p

# ---------- 구르기: 웅크려 밀어내고, 몸을 눕혀 낮게 뛰었다가, 앞발로 받아 일어선다. 나아가는 것은 게임이 한다
# 앞 동작에서 이어 오는 데 한 장이 넘게 걸리므로(HeroBlend.Time) 무릎을 접은 자세를 둘째 장까지 끌고 가야 웅크린 것이 보인다
DASH=[
    held(0,(16,19,44),(-.01,.03,1),42,pelvis=(0,-4,21.5),tip=28,lean=42,chest=4,head=-4,look=0,lh=(-16,9,21),fl=(-8,8,0,0,-10),fr=(8,-11,0,24,18)),
    held(1,(15.4,24,42.5),(-.015,.10,1),42,pelvis=(0,2,21.8),tip=33,lean=49,chest=-1,head=-6,look=0,lh=(-18,3,27),fl=(-7,16,2.5,-2,-8),fr=(7.6,-17,0,42,16)),
    held(2,(14.6,38,47),(-.04,.37,1),46,pelvis=(0,8,28.5),tip=43,lean=56,chest=-8,head=-10,look=0,lh=(-21,9,39),fl=(-6,32,9,-16,-6),fr=(7,-32,3.5,72,12)),
    held(3,(14.0,43,44),(-.05,.60,1),47,pelvis=(0,8,25.5),tip=52,lean=64,chest=-10,head=-12,look=0,lh=(-22,14,40),fl=(-6,37,6.5,-20,-6),fr=(7,-34,9.5,82,12)),
    held(4,(14.6,38,45),(-.04,.42,1),46,pelvis=(0,9,25.5),tip=42,lean=55,chest=-8,head=-9,look=0,lh=(-21,10,39),fl=(-6.5,25,0,0,-6),fr=(7,-29,7,80,12)),
    held(5,(15.6,28,45),(-.02,.18,1),44,pelvis=(0,6,24),tip=28,lean=44,chest=-4,head=-5,look=0,lh=(-19,5,33),fl=(-7,15,0,0,-8),fr=(7.5,-22,0,56,14)),
    held(6,(15.7,26.5,45.6),(-.02,.15,1),44.6,pelvis=(0,5.4,24.3),tip=26,lean=42,chest=-3.4,head=-5,look=0,lh=(-18.7,4.8,33.8),fl=(-7.1,14,0,0,-8.6),fr=(7.6,-21,0,53,15)),
    held(7,(15.8,25.2,46.8),(-.02,.145,1),45.4,pelvis=(0,5.0,26.1),tip=23,lean=38.8,chest=-2.6,head=-4.7,look=0,lh=(-18.3,4.6,34.8),fl=(-7.3,13,0,0,-9.4),fr=(7.7,-19.2,0,48,16.8)),          # 여기서 일어서지 않는다. 다음은 착지(response 9번)이고 일어서는 것은 그 뒤의 동작이 맡는다
]
# ---------- 시전: 왼손을 들어 모으고(다섯~여덟째 장은 되풀이된다) 지팡이를 앞으로 기울여 떨친 뒤 거둔다
CAST=[
    key(0),
    held(1,(17.3,3.6,61.8),(-.036,.01,1),60.5,pelvis=(.2,-.3,38.3),lh=(-14.6,9.5,46.5),lean=1,chest=-5),
    held(2.4,(16.9,6.4,60.6),(-.034,.03,1),57,pelvis=(.4,-.8,37.8),lh=(-11.2,15.2,54.2),lean=-1,chest=-3,head=-3,curl=.2,palm=.2),
    held(4,(16.8,8.0,59.6),(-.03,.05,1),54.5,pelvis=(.5,-1.2,37.2),lh=(-9.6,16.6,57.0),lean=-2,chest=-1,head=-2,curl=.12),
    held(5,(16.8,8.3,60.2),(-.03,.05,1),54.5,pelvis=(.55,-1.4,37.3),lh=(-9.0,16.2,58.0),lean=-2.6,chest=0,head=-2.4,curl=.10),
    held(6,(16.8,8.5,60.4),(-.03,.05,1),54.5,pelvis=(.5,-1.5,37.1),lh=(-9.6,15.7,58.6),lean=-3.0,chest=1,head=-2.0,curl=.12),
    held(7,(16.8,8.2,59.9),(-.03,.05,1),54.5,pelvis=(.45,-1.3,37.0),lh=(-10.2,16.2,57.8),lean=-2.5,chest=0,head=-1.6,curl=.14),
    held(8,(16.2,13.0,58.6),(.05,.27,1),52,pelvis=(.3,.2,36.8),lh=(-11.0,15.6,56.0),lean=4,tip=2,chest=-8,head=-3),
    held(9,(13.6,21.0,57.4),(.22,.62,.74),50,pelvis=(0,2.0,36.2),lh=(-13.4,16.6,54.0),lean=12,tip=5,chest=-17,hip=-4,head=-3,look=6,curl=.1),
    held(10,(13.4,21.4,56.0),(.23,.67,.70),50,pelvis=(0,2.2,36.0),lh=(-14.0,16.0,53.0),lean=13,tip=5,chest=-18,hip=-4,head=-2,look=6,curl=.15),
    held(11,(15.4,14.8,57.8),(.05,.24,1),52.5,pelvis=(0,1.0,37.0),lh=(-14.2,13.0,50.4),lean=6,tip=2,chest=-10,head=-3,look=4,curl=.3),
    held(13,(17.0,5.6,61.0),(-.036,.03,1),59.5,pelvis=(0,.2,38.2),lh=(-15.0,7.4,45.4),lean=2,chest=-7),
    key(15),
]
# ---------- 죽음: 휘청이고, 배를 움켜쥔 채 지팡이를 짚고 무너져 무릎을 꿇은 뒤, 지팡이를 쥔 채 앞으로 엎어진다
FLAT=dict(curl=.75,hip=0)
DIE=[
    key(0,pelvis=(0,-1.6,38.0),lean=-7,tip=-2,head=9,chest=4,lh=(-20,8,48),curl=.2),
    held(.12,(17.2,5,58),(-.03,.05,1),57,pelvis=(-.6,-2.4,37.0),lean=-3,head=14,chest=8,lh=(-12,13,50),curl=.4),
    held(.34,(16.6,12,53),(-.05,.14,1),53,pelvis=(0,-2.0,34.0),lean=20,tip=8,head=24,chest=4,roll=-2,lh=(-3,13.5,43),curl=.9,fr=(9,-4,0,0,42),fl=(-10,3,0,0,-24)),
    held(.62,(16.0,19,46),(-.05,.24,1),47,pelvis=(.4,-3.0,28.4),lean=31,tip=14,head=32,chest=2,roll=-3,lh=(-2,15,37),curl=.9,fr=(8.5,-8,0,14,32),fl=(-9.5,2,0,0,-20)),
    held(.90,(15.4,21,36),(-.05,.42,1),39,pelvis=(.4,-4.0,20.0),lean=36,tip=18,head=36,chest=0,roll=-3,lh=(-2,13.5,29),curl=.9,fr=(8,-20,1.0,56,14),fl=(-8.5,-10,0,30,-14)),
    held(1.06,(15.2,21,32),(-.04,.56,1),36,pelvis=(.2,-3.6,18.0),lean=40,tip=20,head=38,chest=-2,roll=-3,lh=(-3,15,26),curl=.9,fr=(7.8,-21,1.4,62,10),fl=(-7.8,-19,1.4,62,-10)),
    held(1.24,(15,29,10),(.03,.977,.21),44,**FLAT,pelvis=(0,.4,15.4),lean=61,tip=42,head=30,look=8,chest=-6,roll=0,lh=(-12.5,28.4,10),fr=(7.5,-23,1.6,72,10),fl=(-7.5,-22,1.6,72,-10)),
    held(1.40,(17,36,3.0),(.05,1,.046),46,**FLAT,pelvis=(0,6.0,9.2),lean=80,tip=72,head=6,look=16,chest=-8,roll=2,lh=(-15,38,3.2),fr=(7.0,-37,2.8,124,14),fl=(-7.0,-36,2.8,124,-14)),
    held(1.50,(18,37,2.4),(.06,1,.032),47,**FLAT,pelvis=(0,7.6,7.4),lean=87,tip=83,head=-10,look=24,chest=-9,roll=3,lh=(-15.5,40,2.4),fr=(7.4,-40.8,4.2,158,18),fl=(-7.0,-40.2,4.2,158,-20)),
    held(1.58,(18,37.2,2.2),(.06,1,.028),47,**FLAT,pelvis=(0,7.8,7.1),lean=89,tip=85,head=-8,look=26,chest=-9,roll=3,lh=(-15.5,40.2,2.2),fr=(7.6,-41,4.2,161,22),fl=(-7.2,-40.4,4.2,161,-24)),
    held(1.95,(18,37.2,2.2),(.06,1,.028),47,**FLAT,pelvis=(0,7.8,7.1),lean=89,tip=85,head=-8,look=26,chest=-9,roll=3,lh=(-15.5,40.2,2.2),fr=(7.6,-41,4.2,161,22),fl=(-7.2,-40.4,4.2,161,-24)),
]
def table(K): return np.array([k['t'] for k in K]),{c:np.array([k[c] for k in K]) for c in rig.VECTORS+('s',)}
# ---------- 프리징 스트라이크: 지팡이가 얼음 검이 된다. 검은 손의 자리와 향(az = 정면에서 오른쪽으로 돈 각, el = 위로 든 각)으로 적는다. 베는 동작은 swings.py 에 있다
def blade(t,hand,az,el,gr=20,gl=12,**k):
    p=dict(REST,holdl=1,curl=1,lh=(-6,16,42)); p.update(k); p.update(gr=gr,gl=gl); r=[t,*hand,az,el]
    for n in ('pelvis','lh','fr','fl'): r+=p[n]
    return r+[p[n] for n in rig.SCALARS]
def swung(K,t):
    a=np.array(K,float); v=rig.pchip(a[:,0],a[:,1:],t); hand=v[:3]; az,el=rad(v[3]),rad(v[4]); s=v[21:].copy(); axis=V(S(az)*C(el),C(az)*C(el),S(el))
    return dict(pelvis=v[5:8],lh=v[8:11],fr=v[11:16],fl=v[16:21],rh=V(*REST['rh']),axis=axis,butt=hand-axis*s[rig.SCALARS.index('gr')],s=s,t=t)
GUARD0=((14.6,2.9,41.5),116.5,-3)                         # 검을 오른쪽 뒤로 끄는 손과 날. 앞의 두 번은 여기서 나와 여기로 돌아온다
STRIKE=dict(
blade=[     # 검을 들고 서거나 걸을 때의 상체: 오른쪽 뒤로 끈다. 게임이 다리 위에 얹는다(HeroMesh.Follow). 몇 번을 벴든 이 자세 하나이고, 앞의 두 번은 여기서 끝난다
    # 몸은 45도씩 끊어 보이므로 검을 그 사이(112.5도)로 뻗어야 어느 쪽을 보고 서도 시선과 나란해지지 않는다. 나란하면 날이 토막처럼 짧아 보인다
    blade(0,*GUARD0,pelvis=(.6,0,37.2),hip=11,chest=29,lean=9,tip=3,roll=2,head=-3,look=-10),
    blade(1/30,*GUARD0,pelvis=(.6,0,37.2),hip=11,chest=29,lean=9,tip=3,roll=2,head=-3,look=-10),
],
forge=[     # 지팡이를 앞에 세워 들고 왼손으로 밑에서 위로 훑는다. 손이 지나간 자리부터 얼음이 엉겨 검이 된다. 다 맺히면 검을 오른쪽으로 눕혀 뒤로 끄는 자세(blade)로 내린다. 베는 것은 다시 눌러야 한다
    blade(0,(9,10.5,42),-6,82,gr=24,gl=34,pelvis=(.2,-.8,35.6),hip=4,chest=8,lean=7,tip=3,head=2,look=-4,fr=(9.5,-6,0,0,50),fl=(-11.5,5,0,0,-26)),
    blade(.10,(5,12,39.5),-10,80,gr=20,gl=31,pelvis=(.2,-1.2,34.0),hip=5,chest=14,lean=10,tip=4,head=2,look=-8,fr=(9.5,-7,0,0,50),fl=(-11.5,5,0,0,-26)),
    blade(.20,(4,11.8,40.5),-12,79,gr=20,gl=38,pelvis=(.2,-1.4,34.2),hip=5,chest=15,lean=8,tip=3,head=-2,look=-9,fr=(9.5,-7,0,0,50),fl=(-11.5,5,0,0,-26)),
    blade(.30,(4,11.5,42.5),-12,79,gr=20,gl=46,pelvis=(.2,-1.6,35.4),hip=5,chest=16,lean=4,tip=2,head=-8,look=-9,fr=(9.5,-7,0,0,50),fl=(-11.5,5,0,0,-26)),
    blade(.36,(7.5,10,45.5),22,73,gr=20,gl=28,pelvis=(.3,-1.4,35.8),hip=6,chest=17,lean=5,tip=2,head=-5,look=-9,fr=(9.5,-7,0,0,50),fl=(-11.5,5,0,0,-25)),
    blade(.42,(11.6,7.6,45),84,42,gr=20,gl=13,pelvis=(.4,-.8,36.1),hip=9,chest=27,lean=7,tip=2.5,head=-3.5,look=-9.5,fr=(9.5,-7,0,0,50),fl=(-11.5,5,0,0,-24)),
    blade(.4667,(14.2,4,42),111,5,pelvis=(.6,-.3,36.4),hip=10.7,chest=30,lean=8.8,tip=3,head=-3,look=-10,fr=(9.5,-7,0,0,50),fl=(-11.5,5,0,0,-24)),
])
TABLES=dict(dash=table(DASH),cast=table(CAST),die=table(DIE))
def at(name,t):
    ts,tr=TABLES[name]; p={c:rig.pchip(ts,a,t) for c,a in tr.items()}; p['axis']=unit(p['axis']); return p
def mix(a,b,k):
    """두 자세 사이. 지팡이는 손의 자리와 기운 쪽을 섞고 밑동은 거기서 정한다"""
    i=rig.SCALARS.index('gr'); p={c:a[c]*(1-k)+b[c]*k for c in rig.VECTORS+('s',)}; ha,hb=(x['butt']+x['axis']*x['s'][i] for x in (a,b)); p['axis']=unit(p['axis']); p['butt']=ha*(1-k)+hb*k-p['axis']*p['s'][i]
    p['toe']=tuple(x*(1-k)+y*k for x,y in zip(toes(a),toes(b))); p['list']=a.get('list',0)*(1-k)+b.get('list',0)*k; return p
def toes(p):
    """발끝이 땅에 붙은 채 뒤꿈치를 들면 발가락이 되굽는다"""
    if 'toe' in p: return p['toe']
    return tuple(float(min(max(0,f[3]),60)*(1-ss(1.5,5,f[2]))*(1-ss(70,95,f[3]))) for f in (p['fl'],p['fr']))
def flinch(side,k):
    """맞은 순간. 몸이 밀리는 쪽(0 앞, 1 자기 오른쪽, 2 뒤, 3 왼쪽)"""
    base=held(0,(17.4,5.0,59.0),(-.03,.03,1),57,pelvis=(0,-.6,37.4),lean=3,chest=-3,head=-2,lh=(-15.5,6,44),fr=(9,-4,0,0,48),fl=(-11,4,0,0,-28))
    hit=[held(0,(17.0,11.0,57.0),(-.03,.06,1),55,pelvis=(0,3.4,35.6),lean=19,tip=7,chest=-8,head=-13,lh=(-20,-1,46),curl=.2,fr=(9,-7,0,10,46),fl=(-10,9,0,0,-20)),
         held(0,(20.5,4.0,57.0),(.10,.02,1),55,pelvis=(3.6,-.8,35.8),lean=4,tip=1,roll=13,chest=-10,head=2,look=-8,lh=(-18,9,50),curl=.2,fr=(12,-3,0,0,52),fl=(-10,3,0,8,-24)),
         held(0,(17.6,3.0,58.0),(-.03,-.10,1),56,pelvis=(0,-5.0,35.4),lean=-13,tip=-4,chest=11,head=15,look=-6,lh=(-19,10,50),curl=.15,fr=(9.5,-10,0,0,50),fl=(-10.5,5,0,-8,-20)),
         held(0,(14.6,6.0,58.0),(-.14,.04,1),56,pelvis=(-3.6,-.8,35.8),lean=4,tip=1,roll=-13,chest=8,head=2,look=8,lh=(-20,4,46),curl=.2,fr=(8.5,-3,0,8,46),fl=(-13.5,3,0,0,-36))][side]
    return mix(base,hit,k)
def response(i):
    """이어 주는 자세 37장. 차례는 HeroResponse 와 같다"""
    down=at('dash',7); rest=key(0); back=at('cast',11)
    if i<4: return mix(back,h.walk(.02+.042*i),(.18,.45,.72,.92)[i])
    if i<8: return mix(back,run(.02+.042*(i-4)),(.20,.48,.75,.93)[i-4])
    if i==8: return down
    if i<13: return mix(down,rest,(.28,.60,.86,.97)[i-9])
    if i<17: return mix(down,h.walk(.52+.042*(i-13)),(.30,.60,.84,.96)[i-13])
    if i<21: return mix(down,run(.52+.042*(i-17)),(.30,.60,.84,.96)[i-17])
    return flinch((i-21)//4,(.75,1.0,.62,.26)[(i-21)%4])
# ---------- 나서기·멈추기·걸음 바꾸기. 게임은 이 장들 사이를 섞지 않고 그대로 끊어 보인다. 그래서 몸을 싣고, 버티고, 가라앉는 순서가 장마다 들어 있어야 한다
def stand(): return h.pose('idle',0)
def shift(p,staff=None,fl=None,fr=None,lh=(0,0,0),pelvis=(0,0,0),**k):
    """자세에 더한다. 발은 새 자리로 바꾸고, 지팡이는 (손, 향, 쥔 데)로 다시 쥔다"""
    q=dict(p,s=p['s'].copy(),pelvis=p['pelvis']+V(*pelvis),lh=p['lh']+V(*lh)); q.pop('toe',None)
    for n,v in k.items(): q['s'][rig.SCALARS.index(n)]+=v
    for n,v in (('fl',fl),('fr',fr)):
        if v is not None: q[n]=np.array(v,float)
    if staff: a=unit(V(*staff[1])); q['axis'],q['butt'],q['s'][rig.SCALARS.index('gr')]=a,V(*staff[0])-a*staff[2],staff[2]
    return q
def limbs(a,b,k,arm):
    """몸통과 지팡이는 k 만큼, 왼팔은 arm 만큼 옮겨 간 자세"""
    p=mix(a,b,k); p['lh']=a['lh']*(1-arm)+b['lh']*arm; return p
def walk_on(i):
    """선 자세에서 첫 걸음. 앞에 둔 왼발에 몸을 싣고 앞으로 기운 뒤 뒤에 남은 오른발을 민다. 왼발은 걸음의 시계 그대로 물러난다"""
    c=i+1; g=h.walk(c/16); back=[(9.3,-3.3,0,10,48),(8.6,-10,0,40,38),(7.2,-9.5,5.6,46,22),(5.4,1.0,7.4,16,12)][i]
    return shift(limbs(stand(),g,(.28,.62,.90,1)[i],(.05,.40,.80,1)[i]),fl=g['fl'],fr=back,pelvis=((0,1.6,-1.6),(0,3.0,-2.4),(0,2.0,-1.0),(0,.7,-.2))[i],lean=(5,8,5.5,2)[i],tip=(1,2.5,1.5,.5)[i],head=(-3,-4,-2.5,-1)[i],lh=((0,-1,0),(0,-2,.5),(0,-1.5,.5),(0,0,0))[i])
def run_on(i):
    """웅크렸다 튀어 나간다. 오른발로 땅을 밀고 몸이 먼저 앞으로 쏟아진다"""
    c=i+1; g=run(c/16); back=[(9.2,-5.6,0,18,46),(8.4,-13.0,0,50,34),(7.4,-18.5,3.6,66,22),(6.4,-9.0,11.5,60,14),(5.4,4.5,13.5,26,8),(4.9,14.0,10.0,2,6)][i]
    return shift(limbs(stand(),g,(.45,.85,1,1,1,1)[i],(.25,.75,1,1,1,1)[i]),fl=g['fl'],fr=back,pelvis=((0,1.5,-3.6),(0,3.2,-4.2),(0,3.6,-2.6),(0,2.6,-1.0),(0,1.4,-.2),(0,.5,0))[i],lean=(5,8,9,7,4,1.5)[i],tip=(2,4,4,3,1.5,.5)[i],head=(-4,-7,-7,-5,-3,-1)[i],lh=((0,1,-2),(0,1.5,-4.5),(0,2,-5),(0,1.5,-3.5),(0,.5,-1.5),(0,0,0))[i])
def reach(a,b,k,lift,pitch):
    """한 발을 옮기는 도중"""
    a,b=np.array(a,float),np.array(b,float); q=a*(1-k)+b*k; q[2]=lift; q[3]=pitch; return q
def flat(f,pitch=0.): return np.array([f[0],f[1],0,pitch,f[4]],float)
def walk_off(i):
    """걷다 멈추기: 몸이 앞으로 쏠리고(0), 뜬 발을 디디며 가라앉고(1), 되돌아오며 남은 발을 거두고(2·3), 선다(4)"""
    k,s=divmod(i,OFF['walk_off']); u=k/16; g=h.walk(u); r=stand(); left=k<=6 or k==15; on,off=('fl','fr') if left else ('fr','fl')      # 디딘 발, 뜬 발
    base=h.walk(u+(.035,.06,.06,.06,.06)[s]); p=limbs(base,r,(.10,.45,.78,.96,1)[s],(.0,.35,.75,1.0,1)[s])
    stay=flat(g[on]); most=9. if left else 5.                                                                          # 막 앞으로 내딛던 걸음은 짧게 끊어 디딘다
    if stay[1]>most: stay[1]=most
    far=abs(r[on][1]-stay[1])>3; heel=max(0.,float(g[on][3]))
    foot={on:[flat(stay,heel),flat(stay,heel*.85),reach(stay,r[on],.5,1.0+.13*abs(r[on][1]-stay[1]),18. if r[on][1]>stay[1] else 8.) if far else flat(stay),flat(r[on],4.),r[on]][s],
          off:[reach(g[off],r[off],.55,min(3.2,1.2+float(g[off][2])*.5),12. if g[off][1]<r[off][1] else -6.),flat(r[off],5.),r[off],r[off],r[off]][s]}
    tilt=(.10,.075,.035,.0)[s-1] if s else 0; grip=(56.5,59,61.8,61.8)[s-1] if s else 0; a=unit(V(-.0368,tilt,1)); staff=(V(19.7,2.4,.7)+a*grip,a,grip) if s else None      # 지팡이는 둘째 장에 땅을 짚는다. 그 뒤로 밑동은 움직이지 않는다
    return shift(p,staff=staff,**foot,pelvis=((0,2.4,-1.0),(0,2.8,-2.6),(0,.4,-1.2),(0,-.8,-.1),(0,-.2,0))[s],lean=(5.5,4.0,-2.0,-2.6,-.8)[s],tip=(1.5,1.5,0,-.5,0)[s],head=(-3,3,1,-.5,0)[s],lh=((0,1.5,.5),(0,2.5,.5),(0,1.0,0),(0,-.8,0),(0,0,0))[s])
def run_off(i):
    """뛰다 멈추기: 뒷발이 땅을 잡고(0), 앞발을 내질러 버티며 엉덩이를 낮춰 뒤로 젖히고(1·2), 반동으로 일어서며 뒷발을 거두어 딛고(3·4) 그다음 앞발을 거둔다(5·6). 발은 한 장에 하나씩만 옮긴다. 멈춘 순간 땅에 있던 발은 그 자리에 두고 뜬 발만 내린다. 둘 다 떠 있었으면 뒷발이 먼저 닿는다"""
    k,s=divmod(i,OFF['run_off']); g=run(k/16); r=stand(); left=k>=10 or k<=1; on,off=('fl','fr') if left else ('fr','fl'); front=(-9.5,17.,0,0,-14) if left else (9.5,10.,0,0,26); rear=(9.0,-16.,0,0,34) if left else (-9.0,-14.,0,0,-20)
    down={n:(k/16+p)%1<HOLD-.01 for n,p in (('fl',0),('fr',.5))}
    if down[on]: front=tuple(flat(g[on]))
    if down[off]: rear=(g[off][0],max(-20.,g[off][1]),0,0,g[off][4])
    foot={on:[g[on].copy() if down[on] else reach(g[on],front,.6,max(2.4,.45*g[on][2]),-14.),flat(front),flat(front),flat(front),flat(front),reach(front,r[on],.5,2.8,8.),r[on]][s],
          off:[g[off].copy() if down[off] else reach(g[off],rear,.5,.5*g[off][2],58.) if down[on] else flat(rear,44.),flat(rear,36.),flat(rear,30.),reach(rear,r[off],.55,3.4,22.),flat(r[off],3.),r[off],r[off]][s]}
    brace=held(0,(17.0,16.4,51.0),(-.03,-.10,1),51,pelvis=(0,-4.6,31.4),tip=0,lean=3.5,chest=6,hip=6 if left else -6,head=-1,lh=(-20.5,10.5,49.5),curl=.3); brace['list']=0.
    if s==0: return shift(mix(g,brace,.45 if down[off] else .38),pelvis=(0,.8 if down[off] else 2.4,0),lean=2,head=-3,lh=(0,2,.6),**foot)
    if s==1: return shift(brace,**foot)
    if s==2: return shift(brace,pelvis=(0,.6,.9),lean=1.5,tip=.5,head=3,lh=(-.5,-4.0,-3.5),**foot)
    tilt,grip=((0,0),(.05,59),(.03,60.8),(0,0))[s-3]; a=unit(V(-.0368,tilt,1))
    return shift(limbs(brace,r,(.40,.72,.93,1)[s-3],(.50,.85,1,1)[s-3]),staff=(V(19.7,2.4,.7)+a*grip,a,grip) if grip else None,pelvis=((0,1.8,-.6),(0,2.6,-.9),(0,.4,.1),(0,-.3,-.1))[s-3],lean=(6.0,3.6,1.4,-.8)[s-3],tip=(2,1.2,.5,0)[s-3],head=(2,1,0,0)[s-3],lh=((0,-3,-1),(0,-2.2,-.5),(0,-1,0),(0,0,0))[s-3],**foot)
def jog(i): return mix(h.walk(i/16),run(i/16),.5)          # 걷기와 달리기를 바꿀 때 거치는 걸음
# ---------- 시전 앞뒤. 차례: 들기, 물러 딛기, 모으기, 휘두르기, 발사, 반동, 버티기, 거두기, 내리기, 짚기. 잇따라 쏠 때는 물러 딛기와 모으기 대신 당기기, 되감기.
# 디딘 발은 장이 바뀌어도 그 자리에 두고 한 번에 한 발만 옮긴다. 내지른 지팡이는 반동부터 거두기까지 뒤로만 온다. 도로 뻗으면 한 번 더 찌르는 것처럼 보인다
FR,FL=REST['fr'],REST['fl']
def home(front,rear):
    """쏜 뒤의 발: 앞발을 거두고(0), 딛고 나서 뒷발을 뗀다(1), 뒷발을 거둔다(2)"""
    return [dict(fl=reach(front,FL,.5,3.2,-6.),fr=flat(rear,.5*rear[3])),dict(fl=FL,fr=flat(rear,18.)),dict(fl=FL,fr=reach(rear,FR,.6,2.4,10.))]
def planting(**k):
    """지팡이를 다시 짚는다"""
    return held(9,(17.6,5.4,59.3),(-.036,.05,1),58.6,**dict(dict(pelvis=(1.3,.2,36.5),lean=4.4,tip=1,chest=-9,hip=6,head=-2,roll=2.4,lh=(-15.8,5.8,42.0)),**k))
F1,F2=(-8,25,0,0,-8),(9,-21,0,30,40); H=home(F1,F2)
FIRE=[
    held(0,(17.7,3.4,59.6),(-.035,.03,1),57.4,pelvis=(1.0,-1.2,35.6),lean=2,tip=1,chest=-4,hip=6,head=-1,lh=(-17,3.2,45)),
    held(1,(17.8,3.6,57.0),(-.04,.20,1),52,pelvis=(.4,-4.0,34.8),tip=0,lean=-1,chest=7,hip=5,head=-3,look=-3,lh=(-18.5,3,46),fr=(9.2,-14,3.4,20,46)),
    held(2,(18.6,1.6,53.2),(-.07,.74,1),46,pelvis=(.8,-8.2,33.4),tip=-3,lean=-7,chest=21,hip=9,head=-1,look=-9,roll=2,lh=(-21.5,-2,46.5),curl=.25,elbow=(.80,-.45,-.40),fl=(-11.6,6.5,0,-6,-26),fr=(9,-21,0,0,44)),
    held(3,(15.4,20.5,57.4),(-.06,.92,.62),45,pelvis=(.2,1.2,31.4),tip=9,lean=12,chest=0,hip=-8,head=-3,look=0,lh=(-20.5,-4,40.5),curl=.5,elbow=(.66,-.45,-.60),fl=(-9.4,19,4.2,-14,-14),fr=(9,-21,0,16,42)),
    held(4,(9.0,39.5,58.5),(-.05,1,.05),44,pelvis=(0,7,30.0),tip=13,lean=24,chest=-27,hip=-10,head=-4,look=9,lh=(-18.3,-3.6,38),curl=.6,fl=F1,fr=F2),
    held(5,(10.6,35.6,60.0),(-.045,.98,.15),44,pelvis=(0,5.0,30.6),tip=11,lean=17.5,chest=-20,hip=-8,head=0,look=7,lh=(-19.2,-5,38),curl=.55,fl=F1,fr=(9,-21,0,26,40)),
    held(6,(11.6,32.6,58.4),(-.05,.97,.24),44.5,pelvis=(0,4.2,29.8),tip=11.5,lean=19,chest=-18.5,hip=-7.6,head=-2,look=6.6,lh=(-19.2,-3.6,38.6),curl=.5,fl=F1,fr=(9,-21,0,24,40)),
    held(7,(14.6,23.0,55.4),(-.06,.80,.92),47,pelvis=(.2,.6,30.4),tip=8.5,lean=16,chest=-11,hip=-4,head=-4,look=4,lh=(-19,2,41),curl=.45,elbow=(.62,-.45,-.62),**H[0]),
    held(8,(17.0,9.0,59.0),(-.04,.18,1),54,pelvis=(.4,-1.4,33.0),tip=4,lean=11,chest=-7,hip=2,head=-4,lh=(-17.6,6.0,41),**H[1]),
    planting(**H[2]),
    held(10,(14.8,20.0,54.6),(-.06,.95,.42),45,pelvis=(.1,1.0,29.4),tip=8,lean=14,chest=-6,hip=-4,head=-3,look=3,lh=(-20,-2,40),curl=.45,elbow=(.72,-.45,-.50),fl=F1,fr=(9,-21,0,18,41)),
    held(11,(18.2,5.0,51.6),(-.07,.90,.62),45.5,pelvis=(.4,-.8,28.0),tip=2,lean=0,chest=17,hip=3,head=-3,look=-7,lh=(-21,1,42),curl=.35,elbow=(.80,-.45,-.40),fl=F1,fr=(9,-21,0,6,43)),
]
# 지팡이는 하늘로 곧게 서고 왼손은 땅을 내리누른다. 깊이 웅크렸다가 가슴을 펴며 솟는다
COLD=[
    held(0,(17.7,3.8,58.8),(-.034,.03,1),56.6,pelvis=(.8,-.9,34.4),lean=4,tip=1,chest=-5,hip=6,head=1,lh=(-15.6,8,43)),
    held(1,(17.1,8.6,54.8),(-.03,.05,1),49.5,pelvis=(.4,-1.9,30.4),lean=11,tip=4,chest=1,hip=5,head=2,lh=(-15.0,13.6,41.0),curl=.4),
    held(2,(16.6,12.0,53.4),(-.03,.07,1),46.5,pelvis=(.2,-2.8,27.4),tip=5,lean=15,chest=5,hip=5,head=5,look=-2,lh=(-13.4,18.0,40.6),curl=.3),
    held(3,(14.6,9.6,73.0),(-.03,.09,1),47,pelvis=(.1,-.8,36.2),tip=-1,lean=-6,chest=0,hip=4,head=-7,roll=-3,lh=(-20.0,10.5,44.0),curl=.12,palm=.5,fr=(*FR[:3],8,FR[4]),fl=(*FL[:3],5,FL[4])),
    held(4,(12.4,8.5,81.0),(-.03,.12,1),45,pelvis=(0,.2,38.6),tip=-4,lean=-12,chest=-3,hip=3,head=-13,look=0,roll=-5,lh=(-22.0,3.0,43.4),curl=.0,palm=.9,fr=(*FR[:3],14,FR[4]),fl=(*FL[:3],10,FL[4])),
    held(5,(13.0,9.2,78.0),(-.03,.13,1),45.5,pelvis=(0,-.4,36.6),tip=-3,lean=-9,chest=-3,hip=3,head=-11,look=0,roll=-4.4,lh=(-22.0,4.0,41.6),curl=0,palm=.9),
    held(6,(13.6,10.2,75.0),(-.03,.12,1),46.5,pelvis=(0,-.6,35.4),tip=-1.4,lean=-5,chest=-3,hip=3,head=-8,look=0,roll=-3.4,lh=(-21.6,5.0,41.0),curl=.05,palm=.8),
    held(7,(16.4,11.6,61.0),(-.03,.09,1),51.0,pelvis=(.2,-.4,32.4),tip=4,lean=9,chest=-4,hip=4,head=-1,lh=(-20.0,7.6,39.0),curl=.3,palm=.3),
    held(8,(17.2,7.4,59.0),(-.034,.05,1),55,pelvis=(.7,.2,34.6),tip=3,lean=8,chest=-7,hip=5,head=-1,lh=(-17.4,6.8,41.4)),
    planting(),
    held(10,(16.0,11.4,62.0),(-.03,.09,1),50.0,pelvis=(.2,-1.0,31.6),tip=3,lean=8,chest=-1,hip=4,head=1,lh=(-18.0,11.0,40.0),curl=.3,palm=.2),
    held(11,(16.6,11.8,54.4),(-.03,.07,1),47,pelvis=(.2,-2.6,28.2),tip=5,lean=14,chest=4,hip=5,head=5,look=-2,lh=(-14.0,17.4,41.0),curl=.3),
]
# 번개는 던지지 않고 내리찍는다. 지팡이 밑동 가까이를 쥔 손을 머리 옆으로 치켜들었다가 짧게 떨어뜨리고, 왼팔은 뒤로 벌린다. 몸은 불을 쏠 때보다 곧고 보폭이 좁다
B1,B2=(-9,13,0,0,-14),(9,-11,0,18,44); H=home(B1,B2)
BOLT=[
    held(0,(17.4,4.6,61.0),(-.01,.05,1),53,pelvis=(.8,-.8,36.4),lean=1,tip=1,chest=-3,hip=6,head=-1,lh=(-16.0,7,46)),
    held(1,(18.0,4.6,69.0),(.02,.02,1),43,pelvis=(.4,-2.4,36.0),lean=-3,chest=6,hip=5,head=-4,look=-2,lh=(-14.6,12.0,50.0),curl=.4,elbow=(.86,-.35,-.35),fr=(9.2,-8,2.8,16,48)),
    held(2,(19.0,1.0,76.0),(.05,-.26,1),31,pelvis=(.4,-4.0,35.6),tip=-3,lean=-10,chest=17,hip=7,head=-5,look=-8,lh=(-12.6,17.0,56.0),curl=.15,elbow=(.95,-.10,-.10),fr=(9,-11,0,0,46),fl=(-11.6,6,0,-4,-28)),
    held(3,(16.4,19.6,74.4),(.02,.80,.56),25,pelvis=(.1,.4,35.2),tip=3,lean=4,chest=-4,hip=-3,head=-3,look=1,lh=(-18.5,7,52),curl=.3,elbow=(.95,-.10,-.20),fl=(-10,10,4.2,-12,-18),fr=(9,-11,0,6,45)),
    held(4,(13.7,31.8,54.4),(-.10,.90,-.42),19,pelvis=(0,3.6,33.4),tip=7,lean=15,chest=-28,hip=-8,head=-3,look=10,lh=(-22.0,-9,50),curl=.45,elbow=(.70,.20,.68),fl=B1,fr=B2),
    held(5,(15.4,28.4,57.0),(-.09,.95,-.28),21.5,pelvis=(0,2.6,34.2),tip=5,lean=10,chest=-23,hip=-7,head=0,look=8,lh=(-22.4,-7.4,51),curl=.35,elbow=(.80,.10,.55),fl=B1,fr=(9,-11,0,14,44)),
    held(6,(16.8,25.0,56.4),(-.08,1,-.06),25,pelvis=(0,2.2,33.6),tip=6,lean=12.5,chest=-21,hip=-6.6,head=-2,look=7.4,lh=(-22.0,-5.8,49.4),curl=.4,elbow=(.92,-.18,-.32),fl=B1,fr=(9,-11,0,12,44)),
    held(7,(17.4,18.4,57.0),(-.05,.88,.47),36,pelvis=(.2,.4,33.6),tip=5,lean=12,chest=-11,hip=-2,head=-3,look=3,lh=(-19.4,1,45),curl=.4,elbow=(.78,-.36,-.48),**H[0]),
    held(8,(17.4,9.8,59.0),(-.035,.42,1),50,pelvis=(.5,-.6,34.4),tip=3,lean=8,chest=-6,hip=3,head=-3,lh=(-17.2,6.0,42.6),**H[1]),
    planting(**H[2]),
    held(10,(18.2,19.0,68.0),(.0,.80,.52),26,pelvis=(.1,.6,33.8),tip=4,lean=7,chest=-8,hip=-3,head=-2,look=3,lh=(-20.0,1,49),curl=.35,elbow=(.95,-.12,-.22),fl=B1,fr=(9,-11,0,8,45)),
    held(11,(19.0,4.0,75.4),(.05,-.12,1),31,pelvis=(.3,-3.0,34.0),tip=-1,lean=-5,chest=13,hip=4,head=-5,look=-6,lh=(-14.6,14.0,54.0),curl=.2,elbow=(.95,-.10,-.10),fl=B1,fr=(9,-11,0,0,46)),
]
# 채널: 창을 겨누듯 왼 어깨를 조금 앞세우고, 오른손은 옆구리에, 왼손은 앞에 두고 두 손으로 지팡이를 밀어 뿜는 힘을 버틴다. 앞무릎을 깊이 접는다. 거둘 때는 어깨부터 뒤로 밀리고 그다음 가슴을 일으킨다
C1,C2=(-9,22,0,0,-12),(9.4,-19,0,20,44); H=home(C1,C2)
PRESS=(.55,1,.82,.5,.25,.1)          # 뿜는 힘에 눌렸다가 돌아오는 몫. 빨리 눌리고 천천히 일어난다
BRACE=(0,0,0,0,0,.5,1,1,1,1,1,.5)          # 0.3초마다 버티는 자세를 바꾼다: 앞무릎에 실어 밀다가, 엉덩이를 뒤로 빼고 오른 어깨를 낮춰 뒷다리로 받는다. 한 자세로 굳어 있으면 뿜는 힘이 보이지 않는다
def channel(u):
    w=2*PI*u; k=S(2*w); a=unit(V(-.27,.93,.25)); b=.45*k+.25*C(w); i=int(round(u*12))%12; push=PRESS[i-1] if 1<=i<7 else .65*PRESS[(i-8)%12] if (i-8)%12<5 else 0; s=BRACE[i]          # 한 바퀴(0.6초)에 크게 한 번, 작게 한 번. 두 손과 지팡이는 그대로다
    return held(0,tuple(V(10.5,13.4,46.6)-a*b+V(.12*S(w),0,.35*S(w))),(-.27,.93+.010*k,.25+.012*S(w)),34,holdl=1,gl=50,pelvis=(1.8*s,5.4-1.5*push-4.2*s,29.2-2.7*push-1.8*s),lean=15.6+4.6*push+3.4*s,tip=11,chest=13+3.4*push-5*s,hip=6-3*s,roll=4.4*s,head=-4-3.0*push-2.4*s,look=-7+7*s,curl=1,elbow=(.72+.14*s,-.60+.2*s,-.35-.1*s),fr=C2,fl=C1)
CHANNEL_ON=[
    held(0,(12.6,3.0,49.0),(-.26,.76,.58),40,holdl=1,gl=53,pelvis=(.3,-4.6,32.0),lean=3,tip=3,chest=16,hip=6,head=-3,look=-8,curl=1,elbow=(.76,-.55,-.35),fl=(-10.2,14,3.4,-12,-18),fr=(9.4,-19,0,4,46)),
    held(1,(10.2,16.0,46.0),(-.28,.95,.18),34,holdl=1,gl=50,pelvis=(0,6.8,28.2),lean=21,tip=13,chest=12,hip=5,head=-6,look=-6,curl=1,elbow=(.72,-.60,-.35),fr=C2,fl=C1),
]
CHANNEL_OFF=[
    held(0,(16.0,12.0,54.0),(-.08,.62,.92),46,pelvis=(.3,-1.2,30.8),lean=5,tip=3,chest=-2,hip=0,head=3,look=0,lh=(-14.0,17.0,49),curl=.35,**H[0]),
    held(1,(17.0,8.6,58.8),(-.034,.14,1),54.5,pelvis=(.5,-1.0,33.2),lean=8,tip=3,chest=-6,hip=4,head=-2,lh=(-17.0,8.0,43),**H[1]),
    planting(**H[2]),
]
# 뛰다가 멈춰 쏠 때 지팡이를 드는 장(들기) 대신 보인다. 앞으로 쏠려 있던 상체가 곧장 서면 뒤로 튀어 보인다
REIN=[held(0,(16.8,11.6,54.2),(-.03,.08,1),49,pelvis=(.4,.4,35.6),lean=15,tip=8,chest=-6,hip=4,head=-5,lh=(-16.4,5.6,44.6),curl=.6)]
def again(K,deep):
    """잇따라 쏘는 둘째 발과 셋째 발. 발마다 같은 자세를 되풀이하면 기계처럼 보인다. 둘째 발은 앞발을 박은 채 팔꿈치를 덜 당겨 짧게 찌르고, 셋째 발(deep)은 왼손을 앞에 모았다가 왼 어깨를 뒤로 열며 깊이 찌른다. 내지른 지팡이의 자리는 셋이 같다"""
    out=list(K)
    def to(i,hand=None,axis=None,lh=None,fl=None,**k):
        p=K[i]; gr=p['s'][rig.SCALARS.index('gr')]; at=p['butt']+p['axis']*gr if hand is None else hand
        out[i]=shift(p,staff=(at,p['axis'] if axis is None else axis,gr) if hand or axis else None,fl=fl,lh=(0,0,0) if lh is None else V(*lh)-p['lh'],**k)
        if 'elbow' in p: out[i]['elbow']=p['elbow']
    if deep:
        to(10,lh=(-20.6,6,43),pelvis=(0,-.4,-.6),chest=6)
        to(11,hand=(18.4,3.4,51.2),lh=(-16.6,12,45.5),pelvis=(0,-.8,-1.0),chest=6,lean=-2)
        to(3,lh=(-21.6,-1,44),chest=3,pelvis=(0,-.4,-.4))
        to(4,lh=(-18.0,-10.0,42),pelvis=(0,.2,-1.1),chest=-6,hip=-2,lean=2.4)
        to(5,lh=(-18.6,-9.8,41.6),pelvis=(0,.2,-.7),chest=-6,hip=-2,lean=1.4)
    else:
        to(10,hand=(13.6,25.4,56.0),axis=(-.055,.97,.32),lh=(-20.6,3,40.5),pelvis=(0,1.0,.5),chest=-5)
        to(11,hand=(16.4,14.6,53.6),axis=(-.06,.94,.48),lh=(-19.6,6.5,40.5),pelvis=(0,1.8,.8),chest=-10,lean=6)
        to(3,hand=(14.2,24.2,57.4),axis=(-.055,.95,.42),lh=(-20.6,4,40),fl=K[4]['fl'],pelvis=(0,1.6,-1.0),chest=-7,lean=3)
        to(4,lh=(-20.4,2.4,40),pelvis=(0,-.5,.8),chest=5,hip=3,lean=-3)
        to(5,lh=(-20.4,3.0,39.6),pelvis=(0,-.4,.6),chest=4,hip=2,lean=-2)
    return out
def backed(K,least,choke):
    """등을 보이고 쏠 때. 지팡이는 화면 위로 서므로 앞에서 보던 자세 그대로면 치켜든 준비 자세와 닮는다. 더 깊이 숙여 두건을 낮추고, 몸을 왼쪽으로 조금 빼서 두건 오른쪽에 자리를 낸 뒤, 어깨부터 손을 거쳐 지팡이까지 한 줄로 뻗는다. 왼팔과 보폭도 벌린다.
    지팡이가 옆으로 누우면 팔과 함께 갈고리처럼, 두건 위에 서면 뿔처럼 보인다. least 는 지팡이 끝이 적어도 들리는 몫, choke 는 손을 밑동 쪽으로 옮겨 쥐는 길이다"""
    out=[]; g=rig.SCALARS.index('gr')
    for i,p in enumerate(K):
        k=(0,0,.4,.8,1,1,1,.6,0,0,.7,.4)[i]; a=p['axis']; hand=p['butt']+a*p['s'][g]; to=hand+V((17.0-hand[0])*k,-4.0*k,(55.5-hand[2])*k*(i in (4,5,6))); gr=p['s'][g]-choke*k; n=80.5-gr
        # 거두는 장(7)은 곧게 세운다. 돌아서면서 거두면 머리 위로 눕는다
        ax=V(a[0]+((14.0-to[0])/n-a[0])*k,a[1]*(.6 if i==7 else 1),a[2]+max(0,least-a[2])*k); rear,front=(0,.5,1,1,1,1,1,1,1,.5,1,1)[i],(0,0,0,.7,1,1,1,.5,0,0,1,1)[i]
        if k==1: p=dict(p); p.pop('elbow',None)          # 앞에서 볼 때 맞춘 팔꿈치다
        out.append(shift(p,staff=(to,ax,gr),pelvis=(-4.0*k,-.8*k,-2.6*k),lean=11*k,chest=-3*k,lh=(-3.4*k,3.0*k,1.5*k),fl=p['fl']+V(-3*front,0,0,0,0),fr=p['fr']+V(3*rear,0,0,0,0)))
    return out
FIRE_BACK,BOLT_BACK=backed(FIRE,.12,4),backed(BOLT,.06,0)
_far=again(FIRE,True); _far[4]=shift(_far[4],chest=5,pelvis=(1.0,.6,0))          # 등을 보일 때는 손이 더 오른쪽에 있어 어깨를 덜 돌려야 닿는다
VOLLEY={f'fire{b}_{n}':[K[i] for i in AGAIN] for n in (2,3) for b,K in (('',again(FIRE,n==3)),('_back',backed(_far if n==3 else again(FIRE,False),.12,4)))}
# ---------- 돌아서기. 몸이 오른쪽으로 돌면 땅에 박힌 발은 몸에서 볼 때 왼쪽으로 돈다
def spun(f,by,yaw=None):
    """왼쪽으로 by 도 돌아간 발. yaw 를 주면 발끝은 그 각을 본다"""
    a=rad(by); return np.array([f[0]*C(a)-f[1]*S(a),f[0]*S(a)+f[1]*C(a),f[2],f[3],np.clip(f[4]-by if yaw is None else yaw,-72,78)],float)
def pivot(i):
    """제자리에서 돌아 딛기. 도는 쪽 발을 먼저 열어 딛고 나머지 발이 돌아와 모인다. 머리, 가슴, 골반 차례로 앞선다"""
    s,n,k=TURNS[i]; r=stand(); j=k-1; turned=45*k; inner,outer=('fr','fl') if s>0 else ('fl','fr')
    go={2:((74,90),(0,72)),3:((82,104,135),(0,62,135)),4:((92,124,132,180),(0,0,112,180))}[n]; up={2:((2.4,0),(0,1.8)),3:((3.4,0,0),(0,3.6,0)),4:((3.8,0,0,0),(0,0,4.2,0))}[n]; heel={2:((6,0),(16,10)),3:((8,0,10),(14,14,6)),4:((8,0,14,0),(12,30,16,8))}[n]; feet={}
    for f,g,u,p in zip((inner,outer),go,up,heel):
        b=r[f].copy(); lag=g[j]-turned; own=b[4]*(1-.55*S(PI*min(1,k/n*.9))); free=.5 if u[j]==0 and lag<0 else 1          # 디딘 채 남은 발은 앞꿈치로 반쯤 따라 돈다
        b[2],b[3]=u[j],p[j]; feet[f]=spun(b,-s*lag,own+s*lag*free)
    hold=feet[outer if up[0][j]>0 or up[1][j]==0 and k<n else inner]; w=k/n; low=(1.6,2.6)[n>2]*S(PI*min(1,.25+.6*w)); lead=1-w
    return shift(r,staff=((17.0,4.6,59.6),(-.036-s*.07*S(PI*w),.05,1),57.6),**feet,pelvis=(.22*hold[0]-1.0,.18*hold[1],-low),chest=s*(16*lead+3),hip=s*(6*lead)-2,look=s*(30*lead+2),head=-1,lean=3.4,tip=1.5,roll=s*3.4*S(PI*w)-1.2,lh=(-2.2,(2.5 if s>0 else -3.5),1.8))
def turning(kind,i):
    """걷거나 뛰다 돌아서기: 디딘 발로 버티며 낮추고(45도), 가장 낮게 돌아(90도), 새 쪽으로 민다(135도). 디딘 발의 앞꿈치는 땅에서 떨어지지 않는다"""
    s=1 if i<27 else -1; ph,j=divmod(i%27,3); by=45*(j+1); fast=kind=='run'; u=ph/8; g=stand() if ph==8 else (run if fast else h.walk)(u); hold=(HOLD if fast else h.HOLD)-.03
    left=ph==8 or u<hold or u>=.5+hold; on,off=('fl','fr') if left else ('fr','fl'); a=flat(g[on]); a[1]=min(max(a[1],-13.),13.); front=a[1]<-3; side=-1 if left else 1
    keep=spun(a,s*by); keep[3]=(0,12,14 if front else 38)[j] if not fast else (0,18,30 if front else 48)[j]; keep[4]=np.clip(a[4]*.5-s*by*.5,-70,70)
    to=np.array([-side*(5.4 if not front else 6.4),-12. if front else 11.,0,0,-side*9.]); was,will=spun(g[off],s*by),spun(to,s*(by-180)); m=(.28,.62,.90)[j]; q=was*(1-m)+will*m; far=np.hypot(q[0],q[1]); q[:2]*=min(1,17/max(far,1e-3)); q[2]=((4.8,6.6,2.6),(4.8,6.4,3.2))[fast][j]; q[3]=(28,36,26 if front else -6)[j]; q[4]=np.clip(q[4],-60,60)
    if fast: q[:2]=keep[:2]+(q[:2]-keep[:2])*(.80,.52,.86)[j]; q[2],q[3]=((6.4,10.5,4.0)[j],(44,58,30 if front else -4)[j])          # 뛰던 다리는 무릎을 접어 디딘 다리 곁으로 모았다가 내뻗는다
    apart=q[:2]-keep[:2]; far=max(np.hypot(*apart),1e-3); near=9.5 if not fast else 8.
    if far<near: q[:2]=keep[:2]+(apart/far if far>.5 else V(side,0,0)[:2])*near          # 두 발이 겹치지 않게
    pel=(.42*keep[0],.22*keep[1]+(0,.6,2.0)[j],(32.0,29.4,32.4)[j]) if not fast else ((.30,.52,.34)[j]*keep[0],(.20,.42,.22)[j]*keep[1]+(-.6,.4,2.4)[j],(29.4,26.8,30.0)[j]); lean=((3,9,13),(3,15,25))[fast][j]; hand,ax,gr=((16.4,8.2,52.4),(-.03-s*(.10,.15,.07)[j],.10,1),47) if not fast else ((16.0,13.5,48.4),(-.03-s*(.14,.20,.10)[j],.12,1),43.6)
    p=held(0,hand,ax,gr,pelvis=pel,lean=lean,tip=(2,4,6)[j]*(1.6 if fast else 1),roll=s*((4,6,3),(8,11,5))[fast][j],chest=s*(18,14,7)[j]-2,hip=s*(6,7,3)[j],look=s*(30,22,8)[j],head=(-2,-4,-4)[j],curl=.8,lh=((-17.5,2.5,43.5),(-18.5,6.5,43.0),(-15,10,44))[j] if s>0 else ((-15,8,43),(-18,0,42.5),(-16,-6,45))[j],**{on:keep,off:q}); p['list']=0.; return p
def push(kind,i):
    """돌아선 뒤 첫 장: 새 쪽으로 몸을 싣고 민다"""
    fast=kind=='run'; g=(run if fast else h.walk)(i/16); return dict(shift(g,pelvis=(0,1.0,-4.0) if fast else (0,1.6,-2.4),lean=6 if fast else 5.5,tip=2.5,head=-5,lh=(0,2,.6)),toe=g['toe'],list=g['list'])
KEYED=dict(fire=FIRE,cold=COLD,bolt=BOLT,fire_back=FIRE_BACK,bolt_back=BOLT_BACK,channel_on=CHANNEL_ON,channel_off=CHANNEL_OFF,rein=REIN,**VOLLEY)
GAIT=dict(walk_on=walk_on,run_on=run_on,walk_off=walk_off,run_off=run_off,jog=jog,pivot=pivot,**{n+'_'+k:(lambda i,f=f,k=k:f(k,i)) for n,f in (('turn',turning),('push',push)) for k in ('walk','run')},**{n:(lambda i,K=K:dict(K[i])) for n,K in KEYED.items()})
def pose(name,t):
    i=t/STEP[name]
    if name=='run': return run(i/FRAMES[name])
    if name=='channel': p=channel(i/FRAMES[name])
    elif name=='response': p=response(int(round(i)))
    elif name in GAIT: p=GAIT[name](min(int(round(i)),FRAMES[name]-1))
    elif name=='die': p=at(name,t)
    elif name in STRIKE: p=swung(STRIKE[name],t)
    elif name in swings.SCORE: p=swings.pose(name,t)
    else: p=at(name,i)
    p['toe']=toes(p); return p
def check():
    """손과 발이 적어 둔 자리에 닿는지, 땅을 파고들지 않는지"""
    for name in FRAMES:
        for f in range(FRAMES[name]):
            t=f*STEP[name]; p=pose(name,t); q=h.solve(name,t); s=dict(zip(rig.SCALARS,p['s'])); bad=[]
            if s['holdr']>.5:
                d=np.linalg.norm(q['butt']+q['axis']*s['gr']-q['WR'])
                if d>.4: bad.append(f'오른손 {d:.1f}')
            if s['holdl'] in (0,1): d=np.linalg.norm((q['butt']+q['axis']*s['gl'] if s['holdl'] else p['lh'])-q['WL'])
            else: d=0
            if d>.6: bad.append(f'왼손 {d:.1f}')
            for k,g in (('R',p['fr']),('L',p['fl'])):
                T=rot(g[4],g[3]); piv=V(0,7.0,0) if g[3]>0 else V(0,-2.5,0); A=g[:3]+rot(g[4])@piv+T@(V(0,0,3.4)-piv); d=np.linalg.norm(A-q['A'+k])
                if d>.5: bad.append(f'{k}발 {d:.1f}')
                low=min((q['foot'+k][1]+T@V(0,y,0))[2] for y in (-3.4,7.0)); toe=(q['foot'+k][1]+T@V(0,8.2,0))[2]
                if low<-.8: bad.append(f'{k}발이 땅속 {low:.1f}')
                if q['K'+k][2]<3.2: bad.append(f'{k}무릎 {q["K"+k][2]:.1f}')
            if q['butt'][2]<-.6: bad.append(f'지팡이 밑동 {q["butt"][2]:.1f}')
            if bad: print(f'{name:8} {f+1:2}',' · '.join(bad))
if __name__=='__main__': check()
