"""paint_s.py <R|L>: 옆모습 그림(right.png·left.png)을 trace_s.py 의 선대로 편다. 빛깔은 디자인 그림에 맞춘다."""
import sys,os,numpy as np,OpenImageIO as oiio
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import trace as T, trace_s as B, paint as M
from paint import inside,XX,YY
s=sys.argv[1]; p=s.lower(); a=oiio.ImageBuf(dict(R='right.png',L='left.png')[s]).get_pixels(oiio.FLOAT); H,W=a.shape[:2]; img=a[...,:3].copy(); matte=np.clip(a[...,3],0,1)
front,fo,fm=M.img.copy(),M.owner.copy(),M.feath.copy(); PRI=B.PRI[s]
MASK={k:inside(v,XX,YY) for k,v in B.POLY[s].items()}
warm=(img[...,0]>img[...,2]*1.12).astype(float)
for ax in (0,1): warm=sum(np.roll(warm,d,ax) for d in range(-2,3))/5
warm=warm>.5; warm|=MASK[p+'bust']&(YY<205)
owner=np.full((H,W),-1)
for i,k in reversed(list(enumerate(PRI))): owner[MASK[k]&(matte>.35)&warm]=i
def match(m,ref):
    g=lambda x:np.log(np.clip(x,0,1)+.03); q,r=g(img[m]),g(ref); k=np.clip(r.std(0)/q.std(0),.75,1.3); o=np.exp((q-q.mean(0))*k+r.mean(0))-.03; return np.clip(o,0,1)
fi=lambda *n:np.isin(fo,[M.PRI.index(k) for k in n]); bi=lambda *n:np.isin(owner,[PRI.index(k) for k in n if k in PRI]); new=img.copy()
new[(owner==-1)&(matte>.02)]=match((owner==-1)&(matte>.02),front[(fo==-1)&(fm>.8)&(YY>215)])
lum=lambda x:x@np.array([.3,.59,.11]); red=(img[...,0]>img[...,1]*1.75)&(img[...,0]>.18); pale=(img.min(2)>.22)&(lum(img)>.38)
def part(m,ref):
    if m.sum()>300: new[m]=match(m,ref)
bust=bi(p+'bust'); part(bust&~red&~(pale&(XX>590 if s=='R' else XX<388)),front[fi('hood')]); part(bust&pale&(XX>590 if s=='R' else XX<388),front[fi('mask')]); part(bust&red,front[fi('scarf')])
part(bi(p+'front')&~red,front[fi('tassetR','tassetL','pouch','book','belt')]); part(bi(p+'front')&red,front[fi('tabard')&(front[...,0]>front[...,1]*1.6)])
part(bi(p+'cuff',p+'boot',p+'shaft'),front[fi('cuffL','cuffR','bootL','bootR')]); part(bi(p+'leg'),front[fi('legL','legR')])
if s=='L': part(bi('lsleeve'),front[fi('sleeveL')]); part(bi('lbracer'),front[fi('bracerL')]); part(bi('lhand'),front[fi('handL','handR')])
M.img,M.matte,M.feath,M.owner,M.MASK,M.PRI,M.GEO=new,matte,matte,owner,MASK,PRI,{}
M.cool=~warm; M.T=B
x=dict(R=((612,940),(590,1040),(565,1110),(550,1186)),L=((402,1010),(410,1090),(437,1176)))[s]; M.strip(p+'leg',x,n=30,sm=2,most=[40]*2)
M.strip(p+'cuff',dict(R=[(538,1182),(535,1255)],L=[(437,1169),(439,1247)])[s],n=10,sm=1)
M.strip(p+'shaft',dict(R=[(535,1250),(532,1330),(530,1412)],L=[(438,1242),(441,1320),(438,1398)])[s],n=30,sm=2,most=[52,48,46,46])
M.flat(p+'bust'); M.flat(p+'front')
if s=='R': M.flat('rboot')
else: M.strip('lsleeve',[(440,350),(457,440),(462,500),(456,570)],n=40,sm=2); M.strip('lbracer',[(457,562),(450,640),(433,728)],n=30,sm=1); M.flat('lhand'); M.flat('lbrooch')
for k,v in B.F[s].items(): M.feather(k,v)
def blur(m,r):
    for ax in (0,1): m=sum(np.roll(m,d,ax) for d in range(-r,r+1))/(2*r+1)
    return m
x0,y0,x1,y1=dict(R=(400,200,700,360),L=(360,180,700,350))[s]; al=(matte*(owner==-1))[y0:y1,x0:x1]; m=inside(B.COLLAR[s],XX,YY)[y0:y1,x0:x1].astype(float); soft=blur(m,3); q=new[y0:y1,x0:x1]; l=lum(q); e=np.clip((l-np.quantile(l[m>.5],.10))/.03,0,1); al=al*np.where(soft>.97,1,np.clip(soft*1.6-.2,0,1)*e)
M.save(p+'collar',np.concatenate([M.bleed(q,al),al[...,None]],-1)); M.GEO[p+'collar_box']=np.array([x0,y0,x1,y1])
# 바탕: 몸이 가린 자리는 뒤쪽 이웃 깃을 옮겨 심는다
q=new.copy(); hid=(owner>=0)&(YY>330)&(YY<1100)&((XX<632) if s=='R' else (XX>405)); sh=95 if s=='R' else -110; from_=np.roll(new,sh,1); ok=np.roll((owner==-1)&(matte>.9),sh,1); q[hid]=np.where(ok[hid][:,None],from_[hid],.05); al=np.where(hid,1,matte*(owner==-1)); al*=(YY>205)
leg=bi(p+'cuff',p+'boot',p+'shaft',p+'leg',p+'front').astype(float)*(~hid); leg=np.clip(blur(leg,5)*30,0,1); al=np.where((leg>0)&~hid&(YY>330),0,al); al*=~((YY>1140)&((XX>430)&(XX<720) if s=='R' else (XX<505)&(XX>300))); al*=(YY<1390)|(s=='R'); al*=~((YY<300)&((XX>640) if s=='R' else (XX<372)))
# 메운 자리의 앞 끝과 밑단은 원화의 깃 선을 따라 들쭉날쭉하게 끊는다
saw=lambda v,w:(np.abs((v/w+.25*np.sin(v/(w*1.7)))%1-.5)*2)**1.3
edge_=(np.interp(YY,[330,600,900,1100],[632,622,600,584])-26*saw(YY.astype(float),78.)) if s=='R' else (np.interp(YY,[330,600,900,1100],[405,414,436,456])+26*saw(YY.astype(float),78.))
al=np.where(hid&(((XX>edge_) if s=='R' else (XX<edge_))|(YY>1010+90*saw(XX.astype(float),46.))),0,al)
M.save(p+'under',np.concatenate([M.bleed(q,al),al[...,None]],-1)); np.savez(f'strip/geo_{p}.npz',**M.GEO)
