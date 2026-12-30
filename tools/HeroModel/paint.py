"""trace.py 의 선대로 디자인 그림을 펴서 strip/*.png 와 자리(strip/geo.npz)로 만든다.
띠 = 심지를 따라 편 그림(행 = 뿌리→끝, 열 = 그림의 왼쪽→오른쪽). 남이 가린 자리는 제 결로 메운다."""
import sys,os,numpy as np,OpenImageIO as oiio
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import trace as T
R=1.6                                   # 원화 1px 에 띠 몇 px
img=oiio.ImageBuf('concept.png').get_pixels(oiio.FLOAT)[...,:3]; H,W=img.shape[:2]
mat=oiio.ImageBuf('matte.png').get_pixels(oiio.FLOAT); assert mat.shape[:2]==(H,W),mat.shape
matte=mat[...,3]
bg=np.load('bg.npy')
# 깃 사이로 비치는 바탕은 깃이 아니다. 바탕과 빛깔이 같고 결이 없는 자리를 뺀다
db=np.abs(img-bg).max(2); fine=np.zeros((H,W))
for d,ax in ((1,0),(-1,0),(1,1),(-1,1),(3,0),(-3,0),(3,1),(-3,1)): fine=np.maximum(fine,np.abs(img-np.roll(img,d,ax)).max(2))
feath=matte*np.clip((db+fine*.8-.045)/.05,0,1)
def inside(poly,X,Y):
    P=np.asarray(poly,float); x,y=np.asarray(X,float),np.asarray(Y,float); o=np.zeros(x.shape,bool)
    for (ax,ay),(bx,by) in zip(P,np.roll(P,-1,0)):
        c=(ay>y)!=(by>y)
        with np.errstate(divide='ignore',invalid='ignore'): o^=c&(x<(bx-ax)*(y-ay)/(by-ay)+ax)
    return o
YY,XX=np.mgrid[0:H,0:W]+.5
MASK={k:inside(v,XX,YY) for k,v in T.POLY.items()}
PRI=['handR','staff','brooch','button','buckle','loop','book','pouch','handL','bracerL','mask','scarf','hood','tassetR','tassetL','belt','tail','shredR','shredC','shredL','tabard','cuffR','cuffL','bootR','bootL','sleeveL','bracerR','sleeveR','torso','legR','legL']
owner=np.full((H,W),-1)
cool=(img[...,2]>img[...,0]*.93)&(YY>180)
soft=cool.astype(float)
for ax in (0,1): soft=sum(np.roll(soft,d,ax) for d in range(-3,4))/7
soft=soft>.5
for q in T.MANTLE: soft|=inside(q,XX,YY)
for i,k in reversed(list(enumerate(PRI))):
    m=MASK[k]&(matte>.35)
    if k=='staff':      # 막대와 헝겊 사이로 보이는 깃은 막대가 아니다
        m=MASK[k]&(matte>.35)&~((img[...,2]>img[...,0]*.98)&(YY>420)&((XX<140)|(XX>196)))
    if k in ('torso','sleeveL','sleeveR','tassetR','tassetL','legR','legL','hood','belt'): m&=~soft
    owner[m]=i
lum=img@np.array([.3,.59,.11])
def samp(a,x,y):
    """겹선형"""
    x=np.clip(x-.5,0,W-1.001); y=np.clip(y-.5,0,H-1.001); i=y.astype(int); j=x.astype(int); fy=y-i; fx=x-j
    if a.ndim==3: fy,fx=fy[...,None],fx[...,None]
    return (a[i,j]*(1-fx)+a[i,j+1]*fx)*(1-fy)+(a[i+1,j]*(1-fx)+a[i+1,j+1]*fx)*fy
def curve(pts,n):
    """점을 지나는 부드러운 선(캣멀롬)을 고른 간격으로 n 개"""
    P=np.asarray(pts,float)
    if len(P)==2: return P[0]+(P[1]-P[0])*np.linspace(0,1,n)[:,None]
    Q=np.concatenate([[2*P[0]-P[1]],P,[2*P[-1]-P[-2]]]); o=[]
    for a,b,c,d in zip(Q[:-3],Q[1:-2],Q[2:-1],Q[3:]):
        t=np.linspace(0,1,24,endpoint=False)[:,None]; o.append(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3))
    o=np.concatenate(o+[P[-1:]]); s=np.concatenate([[0],np.cumsum(np.linalg.norm(np.diff(o,axis=0),axis=1))]); u=np.linspace(0,s[-1],n)
    return np.stack([np.interp(u,s,o[:,k]) for k in (0,1)],1)
def smooth(a,r):
    if r<1: return a
    p=np.pad(a,(r,r),'edge'); k=np.hanning(2*r+3)[1:-1]; k/=k.sum(); return np.convolve(p,k,'valid')
def side(c):
    t=np.gradient(c,axis=0); t/=np.linalg.norm(t,axis=1,keepdims=True)+1e-9; return np.stack([t[:,1],-t[:,0]],1)
def fill(a,v):
    """안 보이는 칸을 같은 열의 보이는 데서 되비춰 메우고, 열이 통째로 안 보이면 옆 열에서 가져온다."""
    a=a.copy(); n,m=v.shape; dead=[]
    for j in range(m):
        col=np.flatnonzero(v[:,j])
        if len(col)<max(3,.04*n): dead.append(j); continue
        up=np.maximum.accumulate(np.where(v[:,j],np.arange(n),-1)); dn=np.minimum.accumulate(np.where(v[:,j],np.arange(n),10**9)[::-1])[::-1]
        for i in np.flatnonzero(~v[:,j]):
            o,w=0,0
            for b,s in ((up[i],-1),(dn[i],1)):
                if 0<=b<n:
                    d=abs(i-b); k=b+s*d
                    while not(0<=k<n and v[k,j]):
                        d//=2; k=b+s*d
                        if d==0: break
                    q=1/(abs(i-b)+2)**2; o=o+a[k,j]*q; w+=q
            a[i,j]=o/w
    live=np.array([j for j in range(m) if j not in set(dead)])
    for j in dead: a[:,j]=a[:,live[np.abs(live-j).argmin()]] if len(live) else a[:,j]
    return a
def save(name,a):
    a=np.clip(a,0,1).astype(np.float32); sp=oiio.ImageSpec(a.shape[1],a.shape[0],a.shape[2],oiio.UINT8)
    if a.shape[2]==4: sp.attribute('oiio:UnassociatedAlpha',1)
    b=oiio.ImageBuf(sp); b.set_pixels(oiio.ROI(0,a.shape[1],0,a.shape[0]),a.copy()); b.write(f'strip/{name}.png')
GEO={}
def bleed(a,al,n=6):
    """알파 밖으로 색을 번지게 해 가장자리에 바탕색이 묻지 않게 한다"""
    c=a*al[...,None]; w=al.copy()
    for _ in range(n):
        c2=c.copy(); w2=w.copy()
        for d,ax in ((1,0),(-1,0),(1,1),(-1,1)): c2+=np.roll(c,d,ax); w2+=np.roll(w,d,ax)
        k=w2>1e-4; o=np.zeros_like(c); o[k]=c2[k]/w2[k][:,None]; keep=al>.6; o[keep]=a[keep]; w=np.where(k,1.0,0); c=o*w[...,None]
    return np.where(w[...,None]>0,c,a)
def strip(name,spine,poly=None,widths=None,warm=True,alpha=False,key=None,n=64,sm=3,only=None,most=None):
    """폭은 다각형에서 잰다(widths 를 주면 그대로 쓴다)."""
    c=curve(spine,n); L=side(c); poly=poly or name
    if widths is None:
        M=MASK[poly]; w=[]
        for s in (-1,1):
            d=np.arange(0,160,.5); P=c[:,None]+L[:,None]*s*d[None,:,None]
            x=np.clip(P[...,0].astype(int),0,W-1); y=np.clip(P[...,1].astype(int),0,H-1); q=M[y,x]; k=np.where(q.all(1),len(d)-1,np.argmin(q,1)); w.append(smooth(d[k],sm))
        wl,wr=w; c=c+L*((wr-wl)/2)[:,None]; hw=(wr+wl)/2
    else: hw=widths
    if most: hw=np.minimum(hw,np.interp(np.linspace(0,1,n),np.linspace(0,1,len(most)),most))
    long=np.linalg.norm(np.diff(c,axis=0),axis=1).sum(); nt=max(16,int(hw.max()*2*R)); ns=max(16,int(long*R))
    u=np.linspace(0,n-1,ns); ci=np.stack([np.interp(u,np.arange(n),c[:,k]) for k in (0,1)],1); Li=np.stack([np.interp(u,np.arange(n),L[:,k]) for k in (0,1)],1); wi=np.interp(u,np.arange(n),hw)
    t=np.linspace(-1,1,nt); P=ci[:,None]+Li[:,None]*(wi[:,None]*t[None])[...,None]
    a=samp(img,P[...,0],P[...,1]); ow=owner[np.clip(P[...,1].astype(int),0,H-1),np.clip(P[...,0].astype(int),0,W-1)]
    v=ow==PRI.index(poly) if poly in PRI else np.isin(ow,[-1])
    if only: v|=np.isin(ow,[PRI.index(k) for k in only])
    if warm: v&=~cool[np.clip(P[...,1].astype(int),0,H-1),np.clip(P[...,0].astype(int),0,W-1)]
    a=fill(a,v)
    if alpha:
        al=samp(matte,P[...,0],P[...,1])*samp(MASK[poly].astype(float),P[...,0],P[...,1])
        if key=='red': al*=np.clip((a[...,0]-a[...,1]*1.22-.012)/.03,0,1)
        if key=='staff': al=np.where(np.isin(ow,[PRI.index('handR')]),(np.abs(t)<.62)[None]*1.0,samp((owner==PRI.index('staff')).astype(float),P[...,0],P[...,1]))
        a=np.concatenate([bleed(a,al),al[...,None]],-1)
    save(name,a); GEO[name+'_c'],GEO[name+'_L'],GEO[name+'_w']=c,L,hw
def feather(name,k):
    n=28; c=curve(k['pts'],n); L=side(c); s=np.linspace(0,1,n)
    env=np.interp(s,[0,.10,.30,.60,.82,.94,1],[.42,.72,.96,1,.74,.42,.10])
    # 심지가 아래로 갈 때 L 은 그림의 오른쪽. wa = 오른쪽(위) 폭, wb = 왼쪽(아래) 폭
    wa,wb=k['wa']*env,k['wb']*env; long=np.linalg.norm(np.diff(c,axis=0),axis=1).sum(); ns=int(long*R); nt=int((k['wa']+k['wb'])*R)
    u=np.linspace(0,n-1,ns); I=lambda a:np.interp(u,np.arange(n),a); ci=np.stack([I(c[:,0]),I(c[:,1])],1); Li=np.stack([I(L[:,0]),I(L[:,1])],1); a_,b_=I(wa),I(wb)
    t=np.linspace(-1,1,nt)[None]; off=np.where(t<0,b_[:,None]*t,a_[:,None]*t); P=ci[:,None]+Li[:,None]*off[...,None]
    x,y=np.clip(P[...,0].astype(int),0,W-1),np.clip(P[...,1].astype(int),0,H-1); a=samp(img,P[...,0],P[...,1]); ow=owner[y,x]; seen=(ow==-1)&(matte[y,x]>.25)
    body=ow>=0
    a=fill(a,~body)
    l=a@np.array([.3,.59,.11]); q=np.sort(l.ravel()); lo,hi=q[int(.12*len(q))],q[int(.75*len(q))]; e=np.clip((l-lo)/(hi-lo+1e-3),0,1)
    # 어두운 틈은 깃 가지 사이로 비워 두고, 심지 가까이는 늘 채운다
    al=np.clip(((1-np.abs(t))*2.2+e*1.35-.72)*3.0,0,1)*np.where(body,1,np.clip((samp(feath,P[...,0],P[...,1])-.3)*2.5,0,1)); al=np.where(np.abs(off)<2.2,np.maximum(al,np.where(body,1,samp(feath,P[...,0],P[...,1]))),al)
    save('f_'+name,np.concatenate([bleed(a,al),al[...,None]],-1)); GEO['f_'+name+'_c'],GEO['f_'+name+'_L'],GEO['f_'+name+'_wa'],GEO['f_'+name+'_wb']=c,L,wa,wb
def flat(name,poly=None,box=None,warm=False,key=None,grow=0,only=(),hide=()):
    """그림 그대로 오린 것. 자리는 box 로 남긴다."""
    p=poly or name; M=MASK[p]
    x0,y0=int(XX[M].min())-3,int(YY[M].min())-3; x1,y1=int(XX[M].max())+4,int(YY[M].max())+4
    a=img[y0:y1,x0:x1].copy(); own=owner[y0:y1,x0:x1]; m=M[y0:y1,x0:x1]; v=(own==PRI.index(p))|np.isin(own,[PRI.index(k) for k in only])
    if warm: v&=~cool[y0:y1,x0:x1]
    a=np.where((m&~v)[...,None],fill(a,v&m),a); al=m*np.where((own>=0)&~v,1.0,matte[y0:y1,x0:x1])
    save(name,np.concatenate([bleed(a,al),al[...,None]],-1)); GEO[name+'_box']=np.array([x0,y0,x1,y1])
def main():
    strip('sleeveL',[(628,345),(645,420),(662,480),(672,555)],n=40,sm=2)
    strip('bracerL',[(676,528),(682,600),(685,660),(684,712)],n=30,sm=1)
    strip('sleeveR',[(354,474),(322,490),(290,496),(262,484),(238,468)],n=30,sm=2)
    strip('bracerR',[(272,478),(235,455),(195,425),(170,395)],n=30,sm=2)
    strip('handR',[(185,288),(185,340),(186,398)],n=24,sm=1)
    strip('torso',[(468,286),(465,420),(465,564)],n=40,sm=3)
    strip('belt',[(464,532),(462,583)],n=8,sm=0,only=('buckle','button','loop','torso'))
    strip('legR',[(392,762),(362,860),(350,980),(338,1060),(328,1150)],n=48,sm=1)
    strip('legL',[(520,757),(548,860),(578,960),(605,1050),(642,1160)],n=48,sm=1)
    strip('cuffR',[(331,1112),(322,1190)],n=10,sm=1); strip('cuffL',[(636,1118),(650,1210)],n=10,sm=1)
    strip('shaftR',[(326,1146),(312,1240),(310,1300),(306,1372)],'bootR',n=30,sm=2,most=[60,60,48,46,44]); strip('shaftL',[(646,1160),(662,1260),(670,1320),(678,1392)],'bootL',n=30,sm=2,most=[60,60,48,44,42])
    strip('tassetR',[(420,574),(405,650),(385,740),(362,830),(348,888)],n=44,sm=0,alpha=True)
    strip('tassetL',[(505,574),(522,650),(541,740),(560,830),(570,888)],n=44,sm=0,alpha=True)
    strip('tail',[(458,578),(461,755)],n=24,sm=0,alpha=True,widths=np.interp(np.linspace(0,1,24),[0,1],[20,44]))
    strip('tabard',[(470,750),(476,860),(475,970),(470,1090),(460,1178)],n=40,sm=0,alpha=True,key='red',widths=np.full(40,68.))
    strip('shredR',[(430,746),(420,850),(405,980)],n=24,sm=0,alpha=True,key='red',widths=np.full(24,30.))
    strip('shredC',[(487,752),(500,790),(516,832)],n=12,sm=0,alpha=True,key='red',widths=np.full(12,18.))
    strip('shredL',[(597,860),(599,980)],n=16,sm=0,alpha=True,key='red',widths=np.full(16,18.))
    strip('staff',[(192,6),(192,190),(187,390),(180,560),(168,760),(161,960),(154,1160),(148,1330),(144,1445)],n=120,sm=0,alpha=True,key='staff',warm=False,widths=np.interp(np.linspace(0,1,120),[0,.10,.16,.22,.36,.40,.50,.56,1],[92,92,60,40,40,66,60,42,30]))
    for k in ('mask','scarf','pouch','book','handL','brooch','button','buckle','loop','bootR','bootL'): flat(k,warm=False)
    flat('hood')
    # 두건 속: 가면과 목도리가 가린 자리는 어둠
    a=img.copy(); hid=(owner==PRI.index('mask'))|(owner==PRI.index('scarf')); 
    for _ in range(4): hid|=np.roll(hid,1,0)|np.roll(hid,-1,0)|np.roll(hid,1,1)|np.roll(hid,-1,1)
    a[hid]=(.045,.035,.032); save('hoodin',a[0:300,340:620])
    # 두건 왼쪽에 풀린 실
    X0,Y0,X1,Y1=338,45,412,225; q=np.clip((img[Y0:Y1,X0:X1].max(2)-bg[Y0:Y1,X0:X1].max(2)-.05)/.08,0,1)*matte[Y0:Y1,X0:X1]; a=img[Y0:Y1,X0:X1]
    # 두건 천 안쪽(테두리 오른쪽)은 뺀다
    ex=np.interp(np.arange(Y0,Y1),[45,60,80,105,125,145,165,185,215,225],[412,404,398,390,381,374,371,372,368,364]); q*=np.arange(X0,X1)[None]<ex[:,None]+2
    save('threads',np.concatenate([bleed(a,q),q[...,None]],-1))
    for k,v in T.F.items(): feather(k,v)
    np.savez('strip/geo.npz',**GEO)
    # 깃 밑에 깔 바탕: 몸이 가린 자리는 어두운 깃 빛깔로
    a=img.copy(); b=owner>=0; dark=np.array([.055,.052,.065]); a[b]=dark; 
    out=np.isin(owner,[PRI.index(k) for k in ('staff','bootR','bootL','cuffR','cuffL','handR','bracerR','hood','mask','brooch')])|((owner>=PRI.index('legR'))&(YY>1180))
    # 몸 뒤는 허리 위만 어둡게 깔고, 부위 윤곽 둘레에 남는 실금은 지운다
    core=np.isin(owner,[PRI.index(k) for k in ('torso','belt','tassetR','tassetL','pouch','book','loop','buckle','button','sleeveL','bracerL','sleeveR','tail')])&(YY<760)
    edge=b.astype(float)
    for ax in (0,1): edge=np.max([np.roll(edge,d,ax) for d in range(-7,8)],0)
    # 팔·다리·허리 천 둘레는 망토 안쪽이 이어져야 한다: 깃 덩어리가 에워싼 자리를 메우고(지름 90점까지) 이웃 깃을 옮겨 심는다
    good=(feath>.6)&(edge<=0)&(YY>215)
    def grow(m,r):
        for ax in (0,1):
            k=np.pad(np.cumsum(m.astype(np.int32),ax),[(r+1,r) if i==ax else (0,0) for i in (0,1)],'edge'); n=m.shape[ax]; m=(np.take(k,np.arange(2*r+1,n+2*r+1),ax)-np.take(k,np.arange(0,n),ax))>0
        return m
    solid=(feath>.6)|(core&(YY>215)); shut=~grow(~grow(solid,46),46)&(YY<1230)&(YY>240)
    body=b&~np.isin(owner,[PRI.index(k) for k in ('staff','handR','bracerR','hood','mask','bootR','bootL','cuffR','cuffL')])&~((owner==PRI.index('sleeveR'))&(XX<318)); shut&=grow(body,13)
    # 바깥(배경)으로는 번지지 않는다: 몸 밖으로 나온 메움은 깃이 이미 있던 쪽에만
    shut&=b|grow(feath>.6,9); shut&=YY<1080+130*(np.abs((XX/37+.3*np.sin(XX/61))%1-.5)*2)**1.4*(.65+.35*np.sin(XX/53)) ; hole=shut&~good
    for d in (-130,-185,-90,-240,130,185):
        s=np.roll(good,d,1); m=hole&s; a[m]=np.roll(img,d,1)[m]*.72; hole&=~m
    a[hole]=dark
    al=np.where(shut|core,1.0,np.where(edge>0,0,feath))*(shut|~out)*(YY>215)
    for ax in (0,1): al=sum(np.roll(al,d,ax) for d in range(-2,3))/5
    al=np.clip(al*2-.8,0,1); al=np.where((XX<116)&(YY<905),0,al); save('under',np.concatenate([bleed(a,al),al[...,None]],-1))
if __name__=='__main__': main()
