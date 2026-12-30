"""실시간 3D 주인공 내보내기: python mesh.py <나올 폴더> [동작,…] → crow.mesh(gzip), crow_atlas.png, check.bin

점을 장마다 담지 않는다. 몸은 뼈에 매단 자리와 몫만 담고 장마다는 뼈의 자리만 담는다. 게임(Core/Art/HeroMesh.cs)이 그때그때 푼다.
보는 쪽에 따라 달라지는 것(둥근 부위의 그림 자리, 오른팔, 지팡이, 발)도 게임이 같은 셈으로 낸다. check.bin 은 여기서 푼 점으로, 게임 쪽 셈이 맞는지 견주는 데 쓴다.
망토는 제 모양(rest)과 물리 격자(cape.py)에 매달린 몫만 담고, 움직임은 게임이 푼다. 격자(점의 줄·칸)는 모양과 그림이 어긋나지 않는 데까지 줄인다."""
import sys,os,gzip,struct,time,math
import numpy as np, OpenImageIO as oiio
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import body as h, cape
OUT=sys.argv[1]; MOVES=sys.argv[2].split(',') if len(sys.argv)>2 else list(h.rig.FRAMES); os.makedirs(OUT,exist_ok=True)
PITCH=math.radians(60); TOL=.14; TEX=.5; NEAR=6; GRAIN=400; T0=time.time()
BONES=['C','UR','VR','WR','staff','OR','OL','H','M','K','N','F','UL','VL','WL','TR','TL','SR','SL','grip']          # 앞의 일곱은 게임이 이름으로 쓴다
GEM=80.5                                                                                                            # 지팡이 아래 끝에서 수정 한가운데까지
def view(d):
    a=math.radians(180+45*d); s,c=math.sin(a),math.cos(a); R=np.array([[c,-s,0],[s,c,0],[0,0,1.]]); return R@np.array([0,-math.sin(PITCH),math.cos(PITCH)]),R@np.array([1.,0,0])
V8=[view(d) for d in range(8)]; AZ=[math.degrees(math.atan2(D[0],D[1])) for D,_ in V8]
CELLS=[(m,f) for m in MOVES for f in range(h.rig.FRAMES[m])]; NC=len(CELLS)
def look(z,d):
    """몸이 눕거나 깊이 숙이면 보이는 쪽이 달라진다. 몸의 축으로 잰 카메라에 가장 가까운 여덟 방향"""
    a=np.array([0,0,1.]); D=V8[d][0]; k=1+z[2]; S=D if k<1e-3 else D-(a+z)*float((a+z)@D)/k+2*a*float(z@D); az=math.degrees(math.atan2(S[0],S[1]))
    if math.hypot(S[0],S[1])<.12: return d
    gap=[abs((az-A+180)%360-180) for A in AZ]
    if d%4==0: return d if gap[d]<=90 else (d+4)%8                                  # 카메라 쪽으로 똑바로 숙이면 앞이 아니면 등이다. 옆모습은 거치지 않는다
    return d if gap[d]<=26 else int(np.argmin(gap))
BASE=[h.context(m,f,*V8[0]) for m,f in CELLS]
LOOK=[[[look(c['B'][b][1][:,2],d) for d in range(8)] for b in ('F','C')] for c in BASE]          # 머리, 몸
HEADS=('mask','hood','hoodB','hoodS','hoodT','hoodin','threads','scarf','cowl','rbust','lbust')
def ctx(i,d,head=False):
    c=dict(BASE[i]); c['D'],c['right']=V8[d]; c['S']=V8[LOOK[i][0 if head else 1][d]][0]; return c
def spread_cape(m,f,d):
    """망토가 뒤로 펴져 날릴 때는 앞에서도 그 겉이 보인다. 더 그릴 쪽"""
    low=m=='dash' and f<6 or m=='die' and f>=12 or m=='response' and f in (8,9,13,17); run=m in ('run','jog','run_on','push_run') or m=='run_off' and f%6<1 or m=='response' and (4<=f<8 or 17<=f<21)
    return {0:4,1:3,7:5}.get(d) if low else 4 if run and d==0 else None
# 부르는 값을 엿들어 어디에 매단 점인지 얻는다
CALL=[]; blow=h.blow
def spy(c,P,a=None,seed=0.0,N=None): CALL.append((P,a,seed,N)); return blow(c,P,a,seed,N)
h.blow=spy; HUNG=[]; skin=h.skin
def tap(c,P,W): HUNG.append((P,W)); return skin(c,P,W)
h.skin=tap
g=cape.rest(); RG=g.reshape(-1,3)
def grid(p):
    F=np.asarray(p.faces); q=np.abs(F[0]-F[0,0]); c=int(q[q>1].min()); return p.n//c,c,F
def best(n,X,axis,tol):
    """줄 n 개 가운데 남길 줄. X = [(…값, 허용 오차)] 이고 axis 쪽으로 줄인다"""
    for k in range(2,n+1):
        i=np.unique(np.round(np.linspace(0,n-1,k)).astype(int)); t=np.interp(np.arange(n),i,np.arange(len(i))); a=np.minimum(t.astype(int),len(i)-2); w=t-a; ok=True
        for A,lim in X:
            A=np.moveaxis(A,axis,0); w_=w.reshape(-1,*([1]*(A.ndim-1)))
            e=np.linalg.norm(A[i[a]]*(1-w_)+A[i[a+1]]*w_-A,axis=-1)
            if np.percentile(e,99)>lim or e.max()>lim*4: ok=False; break
        if ok: return i
    return np.arange(n)
IMG={}
def image(tex,alpha):
    """그림을 반으로 줄이고 뚫린 자리에 가장자리 색을 번지게 한다"""
    if (tex,alpha) in IMG: return IMG[tex,alpha]
    conf=oiio.ImageSpec(); conf.attribute('oiio:UnassociatedAlpha',1); a=oiio.ImageBuf(f'{h.HERE}/strip/{tex}.png',0,0,conf).get_pixels(oiio.FLOAT); H,W=a.shape[:2]
    if a.shape[2]==3: a=np.concatenate([a,np.ones((H,W,1),np.float32)],-1)
    if not alpha: a[...,3]=1
    k=int(round(1/TEX)) if min(H,W)>=12 else 1; H2,W2=-(-H//k),-(-W//k); a=np.pad(a,((0,H2*k-H),(0,W2*k-W),(0,0)),'edge'); lin=np.where(a[...,:3]<=.04045,a[...,:3]/12.92,((a[...,:3]+.055)/1.055)**2.4)
    pre=np.concatenate([lin*a[...,3:],a[...,3:]],-1).reshape(H2,k,W2,k,4).mean((1,3)); al=pre[...,3:]; c=pre[...,:3]/np.maximum(al,1e-5); ok=al[...,0]>.02
    for _ in range(6):
        s=np.zeros_like(c); n=np.zeros(ok.shape)
        for dy,dx in ((0,1),(0,-1),(1,0),(-1,0)): m=np.roll(ok,(dy,dx),(0,1)); s+=np.roll(c,(dy,dx),(0,1))*m[...,None]; n+=m
        fill=~ok&(n>0); c[fill]=s[fill]/n[fill][:,None]; ok=ok|fill
    if tex in ('lleg','legL','legR'): c=c*np.array([.82,.90,.88])          # 바지는 장화보다 푸른 기가 도는 천이다. 작게 그려도 둘이 갈려 보이게 조금 더 벌린다
    if tex=='staff':          # 수정의 속빛: 원화에서 갈라진 틈이 빛나는 자리를 가운데로 번진다. 작게 그려도 빛나는 돌로 보이게 한다
        y,x=np.mgrid[:H2,:W2].astype(float); v=(c[...,2]>c[...,1]*1.4)&(y<106); q=v.astype(float)
        for _ in range(4): q=(q+np.roll(q,1,0)+np.roll(q,-1,0)+np.roll(q,1,1)+np.roll(q,-1,1))/5
        g_=np.exp(-((x-82)**2/(2*17**2)+(y-66)**2/(2*26**2)))*np.clip(q*1.6-.3,0,1)
        c=c*(1+(.7*np.clip(q,0,1)+2.6*g_)[...,None])+g_[...,None]*np.array([.20,.045,.62])
    c=np.clip(c,0,1); c=np.where(c<=.0031308,c*12.92,1.055*np.power(np.maximum(c,1e-8),1/2.4)-.055); IMG[tex,alpha]=(np.concatenate([c,al],-1).astype(np.float32),W/(W2*k),H/(H2*k),W,H); return IMG[tex,alpha]
def spread(n,k): return [int(round(x)) for x in np.linspace(0,n-1,min(n,k))]
def groups(m):
    """날 선 깃을 켜고 끄는 것을 함께 정할 장들: 이어서 보이는 장끼리 묶는다"""
    n=h.rig.FRAMES[m]; G=getattr(h,'GROUPS',{}).get(m); return G or [range(n)]
SAMPLE=[i for m in MOVES for i in [CELLS.index((m,f)) for f in spread(h.rig.FRAMES[m],3 if m in ('idle','walk') else 4)]]
EDGE={}
def edge_on(p,N,i,d):
    """이 장·방향에서 깃이 카메라에 얼마나 날을 세우나(묶음의 평균)"""
    m,f=CELLS[i]; first=i-f; gr=next(k for k,r in enumerate(groups(m)) if f in r); r=list(groups(m)[gr]); key=(p.name,id(p),m,gr,d)
    if key not in EDGE:
        s=[r[k] for k in spread(len(r),4)]
        if os.path.exists(f'{h.HERE}/sim/cape_{m}.npz'): EDGE[key]=np.mean([abs(h.facing(np.asarray(p.place(ctx(first+k,d))).reshape(-1,5,3))@V8[d][0]) for k in s])
        else: EDGE[key]=np.mean([abs((BASE[first+k]['B']['C'][1]@h.B0['C'][1].T@N)@V8[d][0]) for k in s])
    return EDGE[key]
def bind(P,W,shape):
    """뼈마다의 자리와 몫"""
    out=[]
    for b,w in W:
        w=np.broadcast_to(np.asarray(w,float),shape).reshape(-1) if not np.isscalar(w) else np.full(int(np.prod(shape)),float(w))
        if np.abs(w).max()<.004: continue
        o0,R0=h.B0[b]; k=(P-o0)@R0*h.girth(b)
        if b=='C': k=k*np.stack([1-.34*h.ss(60,68,P[...,2])]*2+[np.ones(P.shape[:-1])],-1)
        out.append((BONES.index(b),w,k.reshape(-1,3)))
    A=np.round(np.stack([w for _,w,_ in out])*255); top=A.argmax(0); A[top,np.arange(A.shape[1])]+=255-A.sum(0); return [(b,A[j]/255,k) for j,(b,_,k) in enumerate(out)]          # 합은 꼭 1
def solve(data,i):
    """뼈에 매단 자리를 장 i 로 옮긴다(담는 꼴 그대로 줄인 값으로)"""
    return sum(w[:,None]*(BASE[i]['B'][BONES[b]][0]+(np.round(k*GRAIN)/GRAIN)@BASE[i]['B'][BONES[b]][1].T) for b,w,k in data)
parts=[]; names={}; full=0
for p in h.PARTS:
    ident=names.setdefault(p.ident,len(names)+1); r,c,F=grid(p); full+=p.n; head=p.name in HEADS
    del CALL[:],HUNG[:]; P0=np.asarray(p.place(ctx(0,0,head))).reshape(-1,3); cape_=CALL[0] if CALL else None; hung=HUNG[0] if HUNG and not cape_ and not p.foot else None
    # 보이는 방향
    show=np.zeros(NC,np.uint8); memo={}
    for i,(m,f) in enumerate(CELLS):
        for d in range(8):
            if p.foot: ok=p.foot['pick'](ctx(i,d))[0]==p.foot['im']
            elif p.name[:4]=='boot': ok=False                                    # 정면 그림에서 뜬 납작한 장화는 내려다보는 카메라에서 쓰지 않는다
            else:
                k=(LOOK[i][0 if head else 1][d],m,h.calm(BASE[i]))
                if k not in memo: memo[k]=bool(p.show is None or p.show(ctx(i,d,head)))
                ok=memo[k]
                if cape_ and not ok and (e:=spread_cape(m,f,d)) is not None:
                    k=('cape',e,m)
                    if k not in memo: c_=dict(ctx(i,d)); c_['S']=V8[e][0]; memo[k]=bool(p.show is None or p.show(c_))
                    ok=memo[k]
                if ok and p.thin: ok=edge_on(p,cape_[3],i,d)>=p.thin
            if ok: show[i]|=1<<d
    if not show.any(): continue
    img=image(p.tex,p.alpha); size=np.array([img[3],img[4]])/h.K; seen=[(i,d) for i in SAMPLE for d in range(8) if show[i]>>d&1] or [(i,d) for i in range(NC) for d in range(8) if show[i]>>d&1]
    seen=seen[::max(1,len(seen)//8)][:10]
    kind='cape' if cape_ else 'pipe' if p.pipe else 'pole' if p.pole else 'foot' if p.foot else 'ring' if p.ring else 'skin'
    pos={(i,d):np.asarray(p.place(ctx(i,d,head))).reshape(-1,3) for i,d in seen} if kind!='cape' else {}
    uvs={}; looks={}
    if p.uv is None:
        for i,d in seen: uvs[i,d]=np.asarray(p.uvat(ctx(i,d,head),pos[i,d]*np.array([1,1,h.TALL])))
        if kind=='skin':
            for i in range(NC):
                for d in range(8):
                    if show[i]>>d&1 and LOOK[i][0][d] not in looks: looks[LOOK[i][0][d]]=np.asarray(p.uvat(ctx(i,d,True),None))
    if kind=='foot': ri,ci=np.arange(r),np.arange(c)
    else:
        X=[(cape_[0].reshape(r,c,3),TOL*.8)] if cape_ else [(np.stack([v.reshape(r,c,3) for v in pos.values()],2),TOL)]
        U=[p.uv] if p.uv is not None else list(looks.values()) or list(uvs.values()); X.append((np.stack([(u*size).reshape(r,c,2) for u in U],2),TOL*1.6))
        if np.ptp(p.tint)>.02: X.append((p.tint.reshape(r,c,3)*.8,.12))
        ri,ci=best(r,X,0,TOL),best(c,X,1,TOL)
    keep=(ri[:,None]*c+ci[None]).ravel(); R_,C_=len(ri),len(ci)
    have=np.zeros((r-1,c-1),bool); q=F.min(1); have[q//c,q%c]=True; Q=[]
    for a in range(R_-1):
        for b in range(C_-1):
            if have[ri[a]:ri[a+1],ci[b]:ci[b+1]].mean()>=.5: k=a*C_+b; Q.append((k,k+1,k+C_+1,k+C_) if F[0,1]==F[0,0]+1 else (k,k+C_,k+C_+1,k+1))
    if not Q: continue
    x=dict(p=p,ident=ident,kind=kind,head=head,show=show,keep=keep,Q=np.array(Q),cape=cape_,img=(p.tex,p.alpha),rows=R_,cols=C_,ri=ri,ci=ci,r=r,c=c,looks=looks)
    if kind in ('skin','ring'):
        P,W=hung; shape=P.shape[:-1]; data=bind(P,W,shape); at=solve(data,0); off=next(o for o in (0,len(at)-p.n) if np.abs(at[o:o+p.n]-P0).max()<.6); data=[(b,w[off:off+p.n],k[off:off+p.n]) for b,w,k in data]
        x['bind']=[(b,w[keep],k[keep]) for b,w,k in data]
        if kind=='ring': x['bind']=[(b,np.concatenate([w[keep],w.reshape(r,c)[ri,0]]),np.concatenate([k[keep],k.reshape(r,c,3)[ri,:-1].mean(1)])) for b,w,k in data]          # 뒤에 줄마다의 가운데를 붙인다
    parts.append(x)
print(f'{len(parts)}/{len(h.PARTS)} 부품, 점 {full} → {sum(len(x["keep"]) for x in parts)}, {time.time()-T0:.1f}s',flush=True)
# 그림을 한 장에 모은다
PAD=3; W=2048; order=sorted(IMG,key=lambda k:-IMG[k][0].shape[0]); X=Y=H=0; at={}
for k in order:
    a=IMG[k][0]; hh,ww=a.shape[0]+2*PAD,a.shape[1]+2*PAD
    if X+ww>W: X,Y,H=0,Y+H,0
    at[k]=(X+PAD,Y+PAD); X+=ww; H=max(H,hh)
HT=-(-(Y+H)//4)*4; A=np.zeros((HT,W,4),np.float32)
for k,(x,y) in at.items():
    a=IMG[k][0]; q=np.pad(a,((PAD,PAD),(PAD,PAD),(0,0)),'edge')
    if k[1]: z=np.zeros(q.shape[:2],bool); z[PAD:-PAD,PAD:-PAD]=True; q[~z,3]=0
    A[y-PAD:y-PAD+q.shape[0],x-PAD:x-PAD+q.shape[1]]=q
sp=oiio.ImageSpec(W,HT,4,oiio.UINT8); sp.attribute('oiio:UnassociatedAlpha',1); b=oiio.ImageBuf(sp); b.set_pixels(oiio.ROI(0,W,0,HT),A); b.write(OUT+'/crow_atlas.png')
def place_uv(u,k):
    a,fx,fy,w,h_=IMG[k]; x,y=at[k]; lo=(0,0) if k[1] else (.5/a.shape[1],.5/a.shape[0]); u=np.stack([np.clip(u[:,0]*fx,lo[0],1-lo[0]),np.clip(u[:,1]*fy,lo[1],1-lo[1])],1); return np.stack([(x+u[:,0]*a.shape[1])/W,(y+u[:,1]*a.shape[0])/HT],1)
def across(k,half,v):
    """둥근 부위의 그림 자리: 가운데, 화면 폭 절반, 줄마다의 세로"""
    n=len(v); a=place_uv(np.stack([np.full(n,.5-half),v],1),k); b=place_uv(np.stack([np.full(n,.5+half),v],1),k); return (a[0,0]+b[0,0])/2,(b[0,0]-a[0,0])/2,a[:,1]
o=bytearray(); w=lambda f,*v:o.extend(struct.pack('<'+f,*v)); arr=lambda a,t:o.extend(np.ascontiguousarray(a).astype(t).tobytes())
u16=lambda u:np.clip(np.round(u*65535),0,65535)
w('4s',b'CRW4'); w('3f',h.TALL,h.SIZE,GEM); w('i',len(MOVES))
for m in MOVES:
    s=m.encode(); M=h.MOTION[m]; n,st=h.rig.FRAMES[m],h.rig.STEP[m]; w('B',len(s)); o.extend(s); w('i5f',n,st if M.get('steps',True) else 0,float(m in h.rig.LOOP),M['m']/(st*n),M['flap'],M['wave'])
w('i',len(BONES))
for i,c in enumerate(BASE):
    q=c['q']
    for b in BONES: arr(c['B'][b][0],'<f4'); arr(c['B'][b][1],'<f4')
    a,b_,ra,rb,out=cape.caps(q); w('i',len(a)); arr(np.concatenate([a,b_,ra[:,None],rb[:,None],out],1),'<f4'); w('2f',math.radians(q['toeR']),math.radians(q['toeL']))
    flip=[0,0]
    for x in parts:
        if x['kind']=='foot':
            for d in range(8):
                if x['show'][i]>>d&1 and x['p'].foot['pick'](ctx(i,d))[1]: flip['RL'.index(x['p'].foot['t'])]|=1<<d
    w('2B',*flip); arr(LOOK[i],'u1')
w('3i',cape.NV,cape.NU,cape.PIN); arr(h.B0['K'][0],'<f4'); arr(h.B0['K'][1],'<f4'); arr(RG,'<f4')
KINDS=['skin','cape','ring','pipe','pole','foot']; w('i',len(parts)); stat=dict(몸점=0,망토점=0,삼각형=0); size={k:0 for k in KINDS}
for x in parts:
    p,k=x['p'],x['keep']; n=len(k); t=p.tint[k].mean(1); mark=len(o); w('HBBii',x['ident'],KINDS.index(x['kind']),int(p.name[:2]=='f_'),n,len(x['Q'])*6)
    arr(x['show'],'u1'); arr(np.clip(np.round(t*160),0,255),'u1'); Q=x['Q']; arr(np.stack([Q[:,0],Q[:,1],Q[:,2],Q[:,0],Q[:,2],Q[:,3]],1),'<u2')
    if x['kind'] in ('skin','cape','pole'):          # 그림 자리: 그대로 하나이거나 머리가 보이는 쪽마다
        L=x['looks']; w('B',sum(1<<d for d in L))
        for u in ([L[d] for d in sorted(L)] if L else [p.uv]): arr(u16(place_uv(u[k],x['img'])),'<u2')
    if x['kind'] in ('skin','ring'):
        D=x['bind']
        if x['kind']=='ring': w('i',x['rows'])
        w('B',len(D)); arr([b for b,_,_ in D],'u1'); lim=max(np.abs(q).max() for _,_,q in D); assert lim*GRAIN<32767,(p.name,lim)
        for b,wt,q in D: arr(np.round(wt*255),'u1'); arr(np.round(q*GRAIN),'<i2')
        hem=p.hem is not None; 
        if x['kind']=='skin': w('B',int(hem))
        if hem: P=p.hem[k]; arr(np.stack([np.clip((44-P[:,2])/30,0,1),P[:,0]],1),'<f4')
    if x['kind']=='ring': u0,u1,v=across(x['img'],.4925,p.ring['v'][x['ri']]); w('2f',u0,u1); arr(v,'<f4')
    if x['kind']=='pipe':
        z=p.pipe; w('3i',z['n'],x['rows'],x['cols']); arr(z['r'],'<f4'); arr(x['ri'],'<i4'); a=np.linspace(-np.pi,np.pi,z['m']+1)[x['ci']]; arr(a,'<f4'); u0,u1,v=across(x['img'],.49,z['v'][x['ri']]); w('2f',u0,u1); arr(v,'<f4')
        # 길의 마디는 어깨·팔꿈치·손목을 섞고 가슴의 오른쪽과 위로 옮긴 자리다. 섞는 몫을 길에서 거꾸로 얻는다
        def probe(d):
            c=ctx(0,0); c['S']=V8[d][0]; c['motion']='walk'; Z=np.zeros(3); I=np.eye(3)
            def pts(S,E,W_,X_): return np.array(z['path'](dict(SR=S,ER=E,WR=W_,C=np.stack([X_,Z,Z],1)),c))
            base=pts(Z,Z,Z,Z); e=I[0]; return np.stack([pts(e,Z,Z,Z)[:,0]-base[:,0],pts(Z,e,Z,Z)[:,0]-base[:,0],pts(Z,Z,e,Z)[:,0]-base[:,0],pts(Z,Z,Z,e)[:,0]-base[:,0],base[:,2]],1),z['slim'](c) if z['slim'] else 1.0
        T=[probe(d) for d in range(8)]; w('i',len(T[0][0]))
        for a,s in T: arr(a,'<f4'); w('f',s)
    if x['kind']=='pole': z=p.pole; w('2i',x['rows'],x['cols']); arr(np.stack([z['al'],z['off'],z['w']],1)[x['ri']],'<f4'); arr(z['t'][x['ci']],'<f4')
    if x['kind']=='foot':
        z=p.foot; w('B','RL'.index(z['t'])|(2 if z['im']=='S' else 0)); arr(z['P'].reshape(-1,3),'<f4'); ar,bx=z['ar'],z['box']; s=np.linspace(0,1,64); X_=ar[0]+5+s*(ar[1]-ar[0]-10); t_,b_=[np.interp(X_,ar[4],ar[j]) for j in (5,6)]
        top=place_uv(np.stack([(X_-bx[0])/(bx[2]-bx[0]),(t_+3-bx[1])/(bx[3]-bx[1])],1),x['img']); low=place_uv(np.stack([(X_-bx[0])/(bx[2]-bx[0]),(b_-4-bx[1])/(bx[3]-bx[1])],1),x['img']); arr(np.stack([top[:,0],top[:,1],low[:,1]],1),'<f4')
    if x['cape']:
        P,a,seed,N=x['cape']; P=np.asarray(P).reshape(-1,3)[k]; Wd=h.wide(P); d2=((Wd[:,None]-RG[None])**2*np.array([1,.55,1])).sum(-1); i=np.argsort(d2,1)[:,:NEAR]; d=np.take_along_axis(d2,i,1); q=np.exp(-(d-d[:,:1])/14); q/=q.sum(1,keepdims=True)
        arr(Wd,'<f4'); arr(i,'<u2'); arr(np.round(q*255),'u1'); arr(np.zeros(n) if a is None else np.broadcast_to(a,np.asarray(x['cape'][0]).shape[:-1]).reshape(-1)[k]*255,'u1'); arr(np.zeros(4) if N is None else np.array([*N,seed]),'<f4'); stat['망토점']+=n
    else: stat['몸점']+=n
    size[x['kind']]+=len(o)-mark; stat['삼각형']+=len(x['Q'])*2
z=gzip.compress(bytes(o),9,mtime=0); open(OUT+'/crow.mesh','wb').write(z)
# 여기서 푼 점과 그림 자리: 게임 쪽 셈과 견준다(망토는 빼고, 늘어진 천은 일렁임의 첫 위상으로)
h.skin=skin; o2=bytearray(); worst={}; pick=sorted({int(x) for x in np.linspace(0,NC-1,24)}); o2+=struct.pack('<i',len(pick)*8)
class Still:
    T=1.0
    def __init__(s,name): s.p=dict(wave=h.MOTION[name]['wave'],m=0)
    def at(s,t): return np.zeros((*np.shape(t),3))
h.sway=Still
for i in pick:
    for d in range(8):
        o2+=struct.pack('<2i',i,d)
        for x in parts:
            p,k=x['p'],x['keep']
            if not x['show'][i]>>d&1: continue
            o2+=struct.pack('<2i',KINDS.index(x['kind']),len(k))
            if x['kind']=='cape': continue
            c=ctx(i,d,x['head']); P=np.asarray(p.place(c)).reshape(-1,3); u=p.uv if p.uv is not None else np.asarray(p.uvat(c,P*np.array([1,1,h.TALL]))); o2+=P[k].astype('<f4').tobytes()+place_uv(u[k],x['img']).astype('<f4').tobytes()
            if x['kind'] in ('skin','ring'): worst[p.name]=max(worst.get(p.name,0),np.abs(solve(x['bind'],i)[:len(k)]-P[k]).max())
open(OUT+'/check.bin','wb').write(o2)
print('줄인 값의 어긋남(단위)',[(k,round(float(v),3)) for k,v in sorted(worst.items(),key=lambda x:-x[1])[:5]])
for d in range(8):
    v=[x for x in parts if x['show'][min(NC-1,24)]>>d&1]; print('방향',d,'부품',len(v),'점',sum(len(x['keep']) for x in v),'삼각형',sum(len(x['Q'])*2 for x in v),'망토점',sum(len(x['keep']) for x in v if x['cape']))
odd=[(m,f+1,d,LOOK[i][0][d],LOOK[i][1][d]) for i,(m,f) in enumerate(CELLS) for d in range(8) if LOOK[i][0][d]!=d or LOOK[i][1][d]!=d]; print('다르게 보이는 칸',len(odd),odd[:12])
print(stat,'그림',W,HT,'바이트',{k:round(v/1e6,2) for k,v in size.items()},f'파일 {len(z)/1e6:.2f}MB(풀면 {len(o)/1e6:.1f}MB) {time.time()-T0:.1f}s')
