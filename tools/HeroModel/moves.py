"""새 주인공의 나머지 동작: 달리기·구르기·시전·채널·죽음, 그리고 게임이 하나씩 골라 쓰는 자세 모음(action·response).

장 수와 차례는 스프라이트와 똑같다(Core/Art/HeroAction.cs·HeroResponse.cs, docs/hero-staff-sprite-spec.md). 값의 뜻은 rig.py 와 같다.
자세는 예전 2D 시트를 보고 다시 잡았다. 발은 땅에 붙이고, 지팡이는 손이 닿는 데 둔다(python moves.py 로 확인)."""
import math
import numpy as np
import body as h
from body import V,rig,rad,rot,unit,ss,HIP
C,S,PI=math.cos,math.sin,math.pi
BEAT=.065          # 달리기 한 장의 시간(Data/sprites/hero.json 의 run frame_time). 게임은 여기에 '속도 ÷ 95'를 곱해 빨리 돌리므로 한 바퀴에 95×BEAT×장 수만큼 나아간다
STEP=dict(run=BEAT*h.rig.SPEED/148,dash=.3/8,cast=.05,channel=.05,die=.05,action=1/30,response=1/30,blade=1/30,forge=1/30); FRAMES=dict(run=16,dash=8,cast=16,channel=12,die=40,action=16,response=37,blade=1,forge=15)
MOTION=dict(run=dict(m=2,wave=1.0,flap=.9,trail=0,sweep=0),dash=dict(m=1,wave=.8,flap=.8,trail=0,sweep=0),cast=dict(m=1,wave=.5,flap=.5,trail=0,sweep=0),channel=dict(m=1,wave=.8,flap=.8,trail=0,sweep=0),
            die=dict(m=1,wave=.25,flap=.25,trail=0,sweep=0),action=dict(m=1,wave=.6,flap=.6,trail=0,sweep=0,steps=False),response=dict(m=1,wave=.6,flap=.6,trail=0,sweep=0,steps=False),
            blade=dict(m=1,wave=.6,flap=.6,trail=0,sweep=0,steps=False),forge=dict(m=1,wave=.6,flap=.6,trail=0,sweep=0))
# 날 선 깃을 함께 켜고 끌 장들(mesh.py)
GROUPS=dict(die=[range(0,12),range(12,24),range(24,40)],action=[range(0,1),range(1,2),range(2,3),range(3,4),range(4,8),range(8,12),range(12,16)],
            response=[range(0,4),range(4,8),range(8,9),range(9,13),range(13,17),range(17,21)]+[range(21+4*i,25+4*i) for i in range(4)])
REST=dict(h.STAND,pelvis=(0,0,37.9),butt=(19.7,2.4,.7),lh=(-15.3,4.2,43.0),fr=(9.5,-6.0,0,0,52),fl=(-12,5.5,0,0,-30),hip=4,chest=-8,roll=2,lean=2)
import swings          # 프리징 스트라이크의 휘두르기(swings.py). 마지막 자세로 REST 를 쓴다
for _n,_f in swings.FRAMES.items(): STEP[_n],FRAMES[_n],MOTION[_n]=1/swings.FPS,_f,dict(m=1,wave=.6,flap=.7,trail=0,sweep=0)
def key(t,**k): return rig.key(t,REST,**k)
def held(t,hand,axis,gr,**k):
    """지팡이를 쥔 손의 자리로 적는 자세"""
    a=unit(V(*axis)); return rig.key(t,REST,butt=tuple(V(*hand)-a*gr),axis=tuple(a),gr=gr,**k)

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
# ---------- 채널: 지팡이를 앞으로 겨눈 채 버틴다
def channel(u):
    w=2*PI*u; k=S(2*w)
    return held(0,(13.4+.2*S(w),20.6-.6*C(w)-.25*k,57.0+.5*S(w)),(.24,.62+.012*k,.74),50,pelvis=(0,1.6-.5*C(w),36.2-.25*C(w)),lh=(-10.6+.5*C(w),18.6+.4*k,57.4+.7*S(w)),lean=9+1.1*C(w),tip=4,chest=-13+1.2*S(w),hip=-3,head=-3+.7*S(w),look=5,curl=.08+.05*k,fr=(9.5,-3.5,0,0,48),fl=(-11,4,0,0,-24))
# ---------- 게임이 하나씩 골라 쓰는 자세
GUARD=dict(fr=(9,-9,0,0,44),fl=(-10,8,0,0,-18))
ACTION=[
    key(0),                                                                                                                                                                                      # 서기
    held(1,(15.6,18,50),(-.02,.06,1),46,pelvis=(0,1,31.5),tip=16,lean=31,chest=-8,head=-3,look=2,lh=(-5,20,50),curl=1,fl=(-6,13,0,0,-8),fr=(7,-25,0,48,14)),                                        # 밀어내기
    held(2,(16.2,16,47),(-.02,.04,1),44,pelvis=(0,-3,26.5),tip=18,lean=34,chest=6,head=-2,look=-4,lh=(0,21,46),curl=1,fl=(-6,15,5.5,-10,-8),fr=(8,-12,0,16,30)),                                    # 돌아서기
    held(3,(17.0,15,52),(-.03,-.07,1),52,pelvis=(0,-3.5,33.0),tip=3,lean=10,chest=5,head=-2,lh=(-19,5,43),curl=.4,fl=(-9.5,13,0,-4,-16),fr=(9.5,-13,0,8,42)),                                      # 멈추기
    held(4,(17.4,6.5,57.5),(-.03,.08,1),54,pelvis=(0,-1.5,36.0),tip=1,lean=1,chest=5,head=-4,lh=(-16,5,43),**GUARD),                                                                               # 화염: 준비
    held(5,(18.2,7.5,54.0),(-.06,.68,1),46,pelvis=(0,-4.0,35.4),tip=-2,lean=-4,chest=17,hip=5,head=-2,look=-6,lh=(-21,-1,50),curl=.3,**GUARD),                                                      # 모으기
    held(6,(9.0,39.5,58.5),(-.05,1,.05),44,pelvis=(0,7,30.0),tip=13,lean=24,chest=-27,hip=-10,head=-4,look=9,lh=(-21,2,47),curl=.3,fl=(-8,25,0,0,-8),fr=(9,-21,0,30,40)),                             # 발사
    held(7,(15.0,17.5,56.5),(-.06,.95,1),47,pelvis=(0,1,34.6),tip=4,lean=9,chest=-8,hip=-3,head=-3,look=3,lh=(-17,7,46),fl=(-9,16,0,0,-14),fr=(9,-14,0,12,42)),                                      # 거두기
    held(8,(17.0,8.0,60.0),(-.03,.05,1),52,pelvis=(0,-1.0,36.8),lean=0,chest=1,head=-4,lh=(-15,12,46),curl=.4,**GUARD),                                                                            # 냉기
    held(9,(16.6,10.0,65.0),(-.03,.05,1),50,pelvis=(0,-1.8,36.2),tip=-1,lean=-4,chest=2,head=-6,lh=(-14.5,14,55),curl=.2,**GUARD),
    held(10,(12.0,8.5,81.0),(-.03,.12,1),45,pelvis=(0,-.6,38.0),tip=-3,lean=-7,chest=0,head=-15,look=0,lh=(-11.0,9.5,80.5),curl=.05,fr=(9,-8,0,6,44),fl=(-10,6,0,4,-18)),
    held(11,(16.8,12.0,60.0),(-.03,.09,1),52,pelvis=(0,.4,35.6),tip=3,lean=6,chest=-4,head=0,lh=(-18.5,11,50),curl=.3,**GUARD),
    held(12,(13.6,14.0,57.0),(.16,.30,1),51,pelvis=(0,-.8,36.6),lean=1,chest=-2,head=-4,lh=(-14,12,46),**GUARD),                                                                                    # 번개
    held(13,(16.0,10.6,72.4),(-.22,.76,.80),46,pelvis=(0,-3.4,36.0),tip=-3,lean=-9,chest=13,hip=4,head=-5,look=-5,lh=(-12,17,55),curl=.2,**GUARD),
    held(14,(9.5,22.0,46.0),(-.56,.84,-.16),49,pelvis=(0,4,32.4),tip=9,lean=22,chest=-22,hip=-7,head=0,look=6,lh=(-18,9,45),curl=.3,fr=(9,-12,0,14,42),fl=(-9.5,14,0,0,-14)),
    held(15,(15.4,15.0,58.0),(.02,.70,1),50,pelvis=(0,.6,35.4),tip=2,lean=6,chest=-7,head=-3,lh=(-15,11,48),**GUARD),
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
TABLES=dict(dash=table(DASH),cast=table(CAST),action=table(ACTION),die=table(DIE))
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
def pose(name,t):
    i=t/STEP[name]
    if name=='run': return run(i/FRAMES[name])
    if name=='channel': p=channel(i/FRAMES[name])
    elif name=='response': p=response(int(round(i)))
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
