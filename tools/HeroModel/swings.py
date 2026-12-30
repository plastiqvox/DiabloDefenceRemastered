"""프리징 스트라이크로 얼음 검을 휘두르는 동작. 문지기 기사의 악보(tools/GateKnight/score.py)처럼 수마다 때를 따로 적는다.

골반이 먼저 돌고 가슴과 손이 따라가고 검이 끌려온다. 발은 땅에 박고, 몸이 그 위로 넘어간다: 앞으로 나아가는 것은 게임이 하므로(HeroStrike 의 Lunge)
디딘 발은 여기서 그만큼 뒤로 흐른다. 적이 가까워 덜 내디딜 때는 게임이 발을 그만큼 되돌린다(HeroBlade.Tread). 때와 거리를 고치면 StrikePattern.cs·HeroBlade.cs 의 표도 함께 고친다.

  px,py,pz 골반 자리 · hip,chest 골반과 가슴이 오른쪽으로 돈 각 · tip,lean 골반과 등을 숙인 각 · roll 오른쪽으로 기운 각 · head,look 고개
  ha,he,hl 가슴 한가운데에서 본 오른손의 방위(오른쪽 +)·높이·거리 · az,el 검의 방위와 높이 · gr,gl 밑동에서 오른손·왼손까지"""
import math
import numpy as np
from body import V,rig,rad,rot,unit,ss
S,C=math.sin,math.cos
SIZE=.82
FPS=30
# 나아가는 거리(몸 단위)와 때(초): HeroStrike 의 Lunge ÷ SIZE, LungeFrom, LungeTo
LUNGE=dict(strike1=(50/SIZE,.06,.38),strike2=(50/SIZE,.05,.35),strike3=(66/SIZE,.08,.58))
LENGTH=dict(strike1=1.1,strike2=31/30,strike3=1.2)
CHAIN=dict(strike1=.58,strike2=.54)          # 이어 베는 타는 앞 타의 이때 자세에서 시작한다(HeroStrike 의 Chain)
CARRY=8/30                                   # 늦게 이을 때 오른쪽의 검을 왼쪽으로 넘기는 시간(HeroStrike.Carry)
JOIN=6/30                                    # 늦게 이은 2타가 넘기던 검을 멈추지 않고 이 초까지 끌고 간다. 그 뒤는 strike2 와 같다(HeroBlade.Join)
SPIN=[(0,0),(.26,0),(.33,30),(.40,112),(.47,214),(.53,296),(.58,338),(.63,355),(.68,360)]          # 3타의 한 바퀴(HeroBlade 의 Spin)
BODY=('px','py','pz','hip','chest','tip','lean','roll','head','look','ha','he','hl','az','el','gr','gl','holdl','curl','lx','ly','lz')          # 끝의 다섯은 3타 끝에 왼손을 놓을 때만 쓴다
BOTH=dict(holdl=1,curl=1,lx=-6,ly=16,lz=42)
def smooth(a,b,x): return float(ss(a,b,x))
def base(name): return name.rstrip('b')
def lunge(name): return LUNGE.get('strike2' if base(name)=='carry' else base(name),(0,0,1))
def travel(name,t):
    d,a,b=lunge(name); return d*smooth(a,b,t-CARRY if base(name)=='carry' else t)
def turn(name,t):
    """3타에서 몸이 오른쪽으로 돈 각. 되돌아 돌지 않게 양옆 기울기의 조화 평균을 쓴다(HeroBlade.Turn 과 같은 식)"""
    if base(name)!='strike3' or t<=0: return 0.0
    if t>=SPIN[-1][0]: return 360.0
    i=1
    while i<len(SPIN)-1 and t>=SPIN[i][0]: i+=1
    def pace(k):
        if k in (0,len(SPIN)-1): return 0.0
        b=(SPIN[k][1]-SPIN[k-1][1])/(SPIN[k][0]-SPIN[k-1][0]); a=(SPIN[k+1][1]-SPIN[k][1])/(SPIN[k+1][0]-SPIN[k][0]); return 0.0 if b<=0 or a<=0 else 2*b*a/(b+a)
    a,b=SPIN[i-1],SPIN[i]; s=b[0]-a[0]; x=(t-a[0])/s
    return (2*x**3-3*x*x+1)*a[1]+(x**3-2*x*x+x)*s*pace(i-1)+(3*x*x-2*x**3)*b[1]+(x**3-x*x)*s*pace(i)
def heart(v):
    """손의 방위와 거리를 재는 가슴 한가운데"""
    H,M,K=rot(v['hip'],v['tip'],v['roll']*.35),rot((v['hip']+v['chest'])/2,v['tip']*.45+v['lean']*.42,v['roll']*.7),rot(v['chest'],v['lean'],v['roll'])
    return V(v['px'],v['py'],v['pz'])+H@V(0,.2,5)+M@V(0,0,9.5)+K@V(0,0,8)
def way(az,el): return V(S(rad(az))*C(rad(el)),C(rad(az))*C(rad(el)),S(rad(el)))
def line(row,t):
    ks=sorted(row); return row[ks[0]] if len(ks)==1 else float(rig.pchip(np.array(ks),np.array([[row[k]] for k in ks],float),t)[0])
class Foot:
    """발 하나. 앞꿈치의 자리로 적는다. 앞꿈치는 땅에 박혀 있고 뒤꿈치는 몸이 넘어가는 만큼 저절로 들린다"""
    def __init__(s,x,y,yaw,share=0.0): s.at=[(-9.0,-9.0,x+7*S(rad(yaw)),y+7*C(rad(yaw)),share,yaw,0,0)]; s.pivot={-9.0:yaw}; s.lift=[]
    def step(s,off,on,x,y,yaw,share=1.0,high=6.0,toe=26):
        """off 에 떼어 on 에 디딘다. y = 다 나아간 자리에서 본 발의 앞뒤, share = 그때까지 나아간 몫, high = 드는 높이, toe = 떼며 발끝을 늘어뜨린 각"""
        s.pivot[off]=line(s.pivot,off); s.at.append((off,on,x+7*S(rad(yaw)),y+7*C(rad(yaw)),share,yaw,high,toe)); s.pivot[on]=yaw; return s
    def face(s,t,yaw): s.pivot[t]=yaw; return s          # 앞꿈치로 돌아선다
    def heel(s,*rows): s.lift+=rows; return s            # (때, 뒤꿈치를 든 각)
    def share(s,t):
        k=s.at[0][4]
        for off,on,*_,p,_,_,_ in s.at[1:]:
            if t>=off: k+=(p-k)*smooth(off,on,t)
        return k
    def pose(s,name,t,hips):
        d=lunge(name)[0]; go=travel(name,t); a=rad(turn(name,t)); yaw=line(s.pivot,t); k=[p for p in s.at if t>=p[0]][-1]; prev=s.at[max(0,s.at.index(k)-1)]
        def spot(p): return V(p[2],p[3]+p[4]*d)
        def local(w,go): x,y=w[0],w[1]-go; return V(x*C(a)-y*S(a),x*S(a)+y*C(a))
        def rest(w,go,at):
            """딛고 있을 때 뒤꿈치가 들린 각"""
            b=local(w,go); y=b[1]-7*C(rad(yaw)); x=b[0]-7*S(rad(yaw)); far=math.hypot(x-hips[0],y-hips[1]); up=54*smooth(13,33,far-max(0,hips[2]-30)*-.3)*smooth(-2,10,hips[1]-y)
            return max(up,line(dict(s.lift),at) if s.lift else 0)
        off,on=k[0],k[1]
        if t>=on: w=spot(k); p=rest(w,go,t); p=p if p>.5 else -12*(1-smooth(0,.05,t-on))*(k[6]>0); z=0
        else:
            u=(t-off)/(on-off); w=spot(prev)+(spot(k)-spot(prev))*smooth(0,1,u); p0=rest(spot(prev),travel(name,off),off); z=k[6]*S(math.pi*u**.85)
            p=float(rig.pchip(np.array([0,.34,.78,1.0]),np.array([[p0],[max(p0*.8,k[7])],[2.0],[-12.0]]),u)[0])
        b=local(w,go); return V(b[0]-7*S(rad(yaw)),b[1]-7*C(rad(yaw)),z,p,yaw)
class Swing:
    def __init__(s,name,start=None,fr=None,fl=None,after=None,at=0.0):
        s.name=name
        if after is None: s.row={n:{0.0:float({**BOTH,**start}[n])} for n in BODY}; s.fr,s.fl=fr,fl
        else:          # 앞 타의 자세와 빠르기를 이어 받는다
            s.row={n:{**{k-at:v for k,v in after.row[n].items() if k<at-.012},0.0:line(after.row[n],at)} for n in BODY}
            v=[f.pose(after.name,at,(0,0,0)) for f in (after.fr,after.fl)]; s.fr,s.fl=(Foot(float(p[0]),float(p[1]),float(p[4])) for p in v)
    def k(s,t,**v):
        for n,x in v.items(): s.row[n][t]=float(x)
        return s
    def values(s,t): return {n:line(r,t) for n,r in s.row.items()}
    def pose(s,t):
        v=s.values(t); hips=(v['px'],v['py'],v['pz']); axis=way(v['az'],v['el'])
        k=dict(v,holdr=1,palm=0); return dict(pelvis=V(*hips),lh=V(v['lx'],v['ly'],v['lz']),rh=V(14,10,40),fr=s.fr.pose(s.name,t,hips),fl=s.fl.pose(s.name,t,hips),
                                             axis=axis,butt=heart(v)+way(v['ha'],v['he'])*v['hl']-axis*v['gr'],s=V(*[k[n] for n in rig.SCALARS]),t=t)
def polar(v,hand):
    d=V(*hand)-heart(v); return dict(v,ha=math.degrees(math.atan2(d[0],d[1])),he=math.degrees(math.asin(d[2]/np.linalg.norm(d))),hl=float(np.linalg.norm(d)))
# ---------- 검을 들고 서는 자세: 오른쪽 뒤로 끈다. 앞의 두 번은 여기서 나와 여기로 돌아온다
GUARD=polar(dict(px=.6,py=-.2,pz=36.4,hip=11,chest=29,lean=9,tip=3,roll=2,head=-3,look=-10,az=116.5,el=-3,gr=20,gl=12),(14.6,2.9,41.5))
def settle(s,t,round_=0):
    """검을 든 자세로 돌아온다. round_ = 검이 등 뒤로 돌아온 바퀴"""
    return s.k(t,**{**GUARD,'pz':35.4,'py':.2,'az':GUARD['az']+360*round_})
def first(rise):
    """1타. 앞발에 체중을 실으며 어깨를 감고, 오른발을 크게 내디뎌 디디는 순간 온몸으로 돌려 벤다. rise = 오른쪽 아래에서 왼쪽 위로"""
    s=Swing('strike1',GUARD,Foot(9.5,-7,50),Foot(-11.5,5,-24))
    s.fr.step(.08,.28,9.5,9,12,high=7.5); s.fl.face(.2,-34).step(.20,.365,-10,-20,-32,high=3,toe=40)
    s.k(.10,hip=27,px=1.0).k(.13,chest=49,roll=5,py=1.6,look=-24).k(.20,hip=14,chest=51).k(.28,hip=-9,py=2.4).k(.30,chest=30,look=-14).k(.36,hip=-19,chest=2,look=0).k(.41,hip=-25,chest=-21,look=9).k(.47,hip=-28,chest=-39,look=17,py=3.4,px=-1.0).k(.58,hip=-26,chest=-51,look=25,py=3.0)
    if rise:
        s.k(.14,pz=29.5,lean=28,tip=13,head=1).k(.22,pz=31).k(.30,pz=29.4,lean=26,tip=13,roll=4).k(.36,pz=32,lean=17,tip=8,roll=-1).k(.42,pz=35.4,lean=9,tip=4,head=-4,roll=-4).k(.49,pz=36.2,lean=5,tip=2,roll=-5).k(.58,pz=34.4,lean=6,tip=2,head=-3)
        s.k(.13,ha=91,he=-55,hl=19,az=136,el=-9).k(.225,ha=88,az=146,el=-13).k(.30,ha=64,he=-48,hl=19.5,az=116,el=-11).k(.36,ha=20,he=-28,hl=21,az=22,el=10).k(.41,ha=-13,he=-11,hl=20.5,az=-56,el=30).k(.47,ha=-36,he=1,hl=17,az=-106,el=40).k(.58,ha=-52,he=8,hl=12.5,az=-152,el=33)
    else:
        s.k(.12,pz=32,lean=11,tip=5).k(.21,pz=35,lean=6,tip=3,head=-3).k(.30,pz=32.4,lean=15,tip=7,roll=4).k(.36,pz=29.4,lean=25,tip=12,roll=-1).k(.42,pz=26.8,lean=31,tip=15,head=1,roll=-4).k(.48,pz=26.4,lean=32,tip=16,roll=-6).k(.58,pz=28.8,lean=26,tip=12)
        s.k(.12,ha=96,he=-22,hl=12,az=132,el=30).k(.20,ha=98,he=-6,hl=11,az=145,el=44).k(.25,az=142,el=48).k(.30,ha=66,he=-2,hl=15,az=118,el=45).k(.36,ha=22,he=-14,hl=20,az=24,el=18).k(.41,ha=-10,he=-36,hl=19.5,az=-54,el=-5).k(.47,ha=-38,he=-50,hl=17.5,az=-104,el=-14).k(.58,ha=-60,he=-46,hl=15,az=-152,el=-5)
    # 이어 베지 않으면 검을 머리 위로 넘겨 등 뒤로 돌려 내리고, 두 발을 하나씩 옮겨 선다
    s.fl.step(.66,.84,-9,9,-15,high=4); s.fr.step(.82,1.0,10,-18,47,high=4)
    s.k(.74,hip=-16,chest=-30,pz=33.5,lean=8,tip=3,roll=-2,head=-4,look=16,ha=-40,he=24,hl=12.5,az=-172,el=30,py=.6).k(.88,hip=2,chest=8,pz=35,lean=4,ha=36,he=24,hl=14,az=-210,el=24,look=-2,head=-3).k(.99,ha=80,he=-30,hl=17,az=-236,el=8,chest=26)
    return settle(s,LENGTH['strike1'],-1)
def second(one,rise):
    """2타. 왼쪽에 감긴 힘을 왼발을 내디디며 풀어 되벤다"""
    s=Swing('strike2',after=one,at=CHAIN['strike1'])
    s.fl.step(.05,.25,-9.5,9,-10,high=7); s.fr.step(.18,.345,10.5,-18,45,high=3,toe=40)
    s.k(.06,hip=-25).k(.09,chest=-54,look=30,px=-1.4,py=2.0).k(.18,hip=-8,chest=-46).k(.25,hip=9,chest=-20,look=12,py=2.6).k(.30,hip=17,chest=4,look=-2).k(.345,hip=22,chest=23,look=-12).k(.40,hip=25,chest=38,look=-20,px=1.0,py=3.0).k(.54,hip=22,chest=48,look=-24,py=2.0)
    if rise:
        s.k(.05,pz=30,lean=22,tip=10).k(.13,pz=27.2,lean=31,tip=15,head=1,roll=-6).k(.21,pz=28.2,lean=30,tip=15).k(.25,pz=29.4,lean=26,tip=13,roll=-3).k(.30,pz=32.2,lean=18,tip=9,roll=0).k(.36,pz=35.6,lean=9,tip=4,roll=3,head=-4).k(.43,pz=36.4,lean=5,tip=2,roll=5).k(.54,pz=34.6,lean=7,tip=3,head=-3)
        s.k(.065,ha=-68,he=-34,hl=13.5,az=-176,el=12).k(.19,ha=-60,he=-55,hl=16.5,az=-146,el=-15).k(.25,ha=-40,he=-50,hl=18.5,az=-108,el=-13).k(.30,ha=-2,he=-30,hl=20.5,az=-32,el=6).k(.345,ha=32,he=-13,hl=20.5,az=46,el=27).k(.39,ha=54,he=2,hl=17.5,az=92,el=40).k(.46,ha=74,he=12,hl=14,az=130,el=42).k(.57,ha=92,he=10,hl=11.5,az=162,el=26)
    else:
        s.k(.10,pz=32.6,lean=7,tip=2,roll=-6).k(.19,pz=35.2,lean=5,tip=2,head=-4).k(.25,pz=33.4,lean=12,tip=6,roll=-3).k(.30,pz=30.4,lean=22,tip=11,roll=0).k(.36,pz=27.2,lean=30,tip=15,head=1,roll=4).k(.43,pz=26.4,lean=32,tip=16,roll=6).k(.54,pz=28.2,lean=27,tip=13,head=0)
        s.k(.075,ha=-62,he=16,hl=11,az=-184,el=10).k(.18,ha=-60,he=14,hl=12,az=-152,el=44).k(.25,ha=-44,he=2,hl=15.5,az=-108,el=45).k(.30,ha=-2,he=-14,hl=20,az=-32,el=21).k(.345,ha=32,he=-35,hl=20,az=46,el=-3).k(.39,ha=56,he=-49,hl=19,az=92,el=-13).k(.54,ha=80,he=-55,hl=19,az=135,el=-12)
    s.k(.74,hip=16,chest=39,pz=34,lean=12,tip=5,look=-16,roll=4)
    # 손이 먼저 내려오고 손목은 젖힌 채 남아, 검 끝이 3타가 나올 뒤쪽에 조금 더 머문다
    s.k(.74,**(dict(ha=94,he=-26,hl=16,az=151,el=9) if rise else dict(ha=84,he=-55,hl=20,az=136,el=-10))).k(.88,az=131 if rise else 129)
    return settle(s,LENGTH['strike2'])
def third(two,rise):
    """3타. 오른발을 들어 땅을 구르며 깊이 가라앉고(여기서 한 박자 늦춘다), 그 발을 딛고 한 바퀴 돌아 크게 긋는다"""
    s=Swing('strike3',after=two,at=CHAIN['strike2'])
    s.fr.step(.05,.24,10,11.5,14,share=.30,high=12,toe=10).face(.42,40).step(.42,.57,11,16,16,high=8,toe=20)
    s.fl.face(.30,-30).step(.30,.44,-6,-6,-8,share=.80,high=8,toe=30).face(.62,-36).heel((.46,20),(.60,34),(.72,34),(.84,24))
    s.k(.12,pz=34.4,lean=6,tip=2,py=1.4,hip=20,chest=46).k(.27,pz=27.4,lean=26,tip=13,hip=29,chest=55,roll=6,head=0,look=-20,py=2.4).k(.31,pz=27.8,hip=27,chest=54).k(.42,pz=36.5).k(.48,pz=35.4)
    s.k(.34,hip=20,chest=43,look=0,py=1.0).k(.41,hip=0,chest=12,look=16).k(.47,hip=-15,chest=-20,look=24,py=0).k(.525,hip=-16,chest=-35,look=22).k(.57,hip=-1,chest=-15,look=8,py=2).k(.61,hip=13,chest=9,look=-6).k(.655,hip=22,chest=30,look=-16,py=3.6).k(.74,hip=25,chest=45,look=-24,px=1.2).k(.84,hip=21,chest=41,look=-21,py=2.4)
    s.k(.12,**(dict(ha=94,he=-8,hl=13,az=162,el=10) if rise else dict(ha=92,he=-32,hl=16,az=162,el=12))).k(.27,ha=88,he=-46,hl=18.5,az=131,el=-10).k(.31,az=125,el=-11).k(.35,ha=66,az=92).k(.41,ha=28,he=-28,hl=18,az=36).k(.47,ha=-12,hl=18,az=-20).k(.525,ha=-36,hl=17,az=-46).k(.57,ha=-12,hl=19.5,az=-6).k(.61,ha=20,hl=21,az=44).k(.655,ha=46,hl=20,az=82).k(.73,ha=64,hl=17.5,az=112).k(.86,ha=74,hl=16,az=126)
    if rise:
        s.k(.36,lean=16,tip=8,roll=2).k(.47,lean=20,tip=10,roll=-4).k(.54,pz=29.4,lean=27,tip=13,roll=-5).k(.585,pz=28.4,lean=24,tip=12,roll=0).k(.64,pz=31.8,lean=14,tip=6,roll=4,head=-4).k(.74,pz=34.2,lean=5,tip=2,roll=7,head=-5).k(.84,pz=33.4,lean=7,tip=3,roll=6)
        s.k(.41,el=-8).k(.47,he=-32,el=-12).k(.525,he=-46,el=-16).k(.57,he=-38,el=-7).k(.61,he=-20,el=13).k(.655,he=-4,el=35).k(.73,he=8,el=50).k(.86,he=6,el=50)
    else:
        s.k(.36,lean=12,tip=6,roll=2).k(.47,lean=5,tip=2,roll=-5).k(.54,pz=33.6,lean=8,tip=4,roll=-5).k(.585,pz=29.6,lean=20,tip=10,roll=0).k(.64,pz=26.0,lean=32,tip=16,roll=4,head=1).k(.74,pz=25.4,lean=33,tip=17,roll=7,head=1).k(.84,pz=27.2,lean=28,tip=14,roll=6,head=0)
        s.k(.36,el=4).k(.41,he=-6,el=22).k(.47,he=10,el=42).k(.525,he=12,el=48).k(.57,he=0,el=34).k(.61,he=-30,el=5).k(.655,he=-49,el=-13).k(.73,he=-56,el=-16).k(.86,he=-54,el=-11)
    # 얼음이 부서지면 두 발을 모으며 지팡이를 고쳐 쥔다
    s.fl.step(.86,1.02,-12,5.5,-30,high=4); s.fr.step(1.0,1.17,9.5,-6,52,high=4)
    # 뿌린 힘이 다 빠지면 어깨가 한 번 더 내려앉았다가 일어선다
    s.k(.91,pz=32.2 if rise else 27.4,lean=12 if rise else 29,head=2)
    e=rest(); s.k(.97,ha=58,he=-24,hl=19,az=74,el=42,gr=28,gl=14,holdl=.75,hip=11,chest=17,lean=12 if rise else 19,tip=4 if rise else 8,roll=2,pz=32.8 if rise else 31.4,py=.8,px=.8,look=-9,head=-4,lx=-8,ly=15,lz=44).k(1.08,ha=50,he=-14,hl=18.5,az=20,el=72,gr=48,gl=30,holdl=0,curl=.6,hip=6,chest=0,lean=4,tip=2,pz=36.8,look=0,lx=-14,ly=8,lz=43.5)
    return s.k(LENGTH['strike3'],**e)
def carry(two,rise):
    """늦게 이을 때: 오른쪽 뒤의 검을 세워 머리 위로 넘기고, 그 힘으로 왼쪽 뒤로 떨어뜨리며 2타의 첫 JOIN 초까지 잇는다.
    2타의 첫머리는 1타가 뿌린 검을 받아 뒤로 더 젖힌다. 넘어온 검은 그 반대로 돌고 있어 거기로 이으면 되감긴다. 그래서 몸과 발만 2타를 따르고 검은 한쪽으로만 돈다"""
    s=Swing('carry',{**GUARD,'pz':35.4,'py':.2},Foot(10,-18,47),Foot(-9,9,-15))
    s.fr.step(.0,.15,9.5,9,12,share=0,high=5).step(CARRY+.18,CARRY+.345,10.5,-18,45,high=3,toe=40); s.fl.step(.11,CARRY,-10,-20,-32,share=0,high=4).step(CARRY+.05,CARRY+.25,-9.5,9,-10,high=7)
    s.k(.05,hip=16,chest=38,pz=33.6).k(.10,hip=0,chest=24,lean=7).k(.17,hip=-18,chest=-14,pz=34.5,lean=5).k(CARRY,hip=-26,chest=-50)
    arms=('ha','he','hl','az','el')
    for n in BODY:
        for k,v in two.row[n].items():
            if k>(.15 if n in arms else .06): s.row[n][k+CARRY]=v+360*(n=='az')
    s.k(.05,ha=80,he=-34,hl=17,az=121,el=11).k(.12,ha=48,he=24,hl=20.5,az=141,el=49).k(.20,ha=-12,he=52,hl=24,az=169,el=68)          # 자루가 두건 위로 넘어가게 손을 든다. 낮으면 날이 목을 지난다
    if rise: s.k(.28,ha=-42,he=30,hl=18,az=191,el=44).k(.36,ha=-54,he=-6,hl=13.5,az=204,el=10)
    else: s.k(.28,ha=-40,he=32,hl=18.5,az=188,el=60).k(.37,ha=-58,he=18,hl=12.5,az=201,el=48)
    return s
def rest():
    import moves; r=moves.REST; v=dict(px=r['pelvis'][0],py=r['pelvis'][1],pz=r['pelvis'][2],**{n:r[n] for n in ('hip','chest','tip','lean','roll','head','look')},gr=61.8,gl=33,holdl=0,curl=r['curl'],lx=r['lh'][0],ly=r['lh'][1],lz=r['lh'][2],az=90,el=92.1)
    return polar(v,V(*r['butt'])+unit(V(-.0368,0,1))*61.8)
SCORE={}
for _v,_up in (('',False),('b',True)):          # b 가 붙은 셋은 검이 지나는 면이 반대로 기운 짝이다(HeroBlade.Cut)
    a=first(_up); b=second(a,not _up); SCORE.update({'strike1'+_v:a,'strike2'+_v:b,'strike3'+_v:third(b,not _up),'carry'+_v:carry(b,not _up)})
def frames(name): return round((CARRY+JOIN if base(name)=='carry' else LENGTH[base(name)])*FPS)+1
FRAMES={n:frames(n) for n in SCORE}
def pose(name,t): return SCORE[name].pose(t)
