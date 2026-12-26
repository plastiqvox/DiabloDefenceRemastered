"""뒷모습 그림(back.png)을 trace_b.py 의 선대로 편다. 빛깔은 디자인 그림의 깃·가죽·두건에 맞춘다."""
import sys,os,numpy as np,OpenImageIO as oiio
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import trace as T, trace_b as B, paint as M
from paint import inside,XX,YY
a=oiio.ImageBuf('back.png').get_pixels(oiio.FLOAT); H,W=a.shape[:2]; img=a[...,:3].copy(); matte=np.clip(a[...,3],0,1)
front,fo,fm=M.img.copy(),M.owner.copy(),M.feath.copy()
MASK={k:inside(v,XX,YY) for k,v in B.POLY.items()}
warm=img[...,0]>img[...,2]*1.12
for ax in (0,1): warm=sum(np.roll(warm.astype(float),d,ax) for d in range(-2,3))/5
warm=warm>.5
owner=np.full((H,W),-1)
for i,k in reversed(list(enumerate(B.PRI))):
    m=MASK[k]&(matte>.35)
    if k in ('bstaff','blegs','blegs2','bcuffL','bcuffR'): m&=warm|((YY<180)&(k=='bstaff'))
    owner[m]=i
# ---------- 빛깔 맞춤: 부위마다 밝기 분포(평균·흩어짐)를 디자인 그림의 같은 부위에 맞춘다
def match(m,ref):
    """로그에 가까운 자리에서 채널마다 평균과 흩어짐을 맞춘다"""
    g=lambda x:np.log(np.clip(x,0,1)+.03); s,r=g(img[m]),g(ref); k=np.clip(r.std(0)/s.std(0),.8,1.25); o=np.exp((s-s.mean(0))*k+r.mean(0))-.03; print('  평균',img[m].mean(0).round(3),'→',o.mean(0).round(3),'기준',ref.mean(0).round(3)); return np.clip(o,0,1)
fi=lambda *n:np.isin(fo,[M.PRI.index(k) for k in n]); bi=lambda *n:np.isin(owner,[B.PRI.index(k) for k in n]); new=img.copy()
cool=~warm&(owner==-1)&(matte>.6); print('깃'); new[(owner==-1)]=0; 
for m,ref in ((owner==-1)&(matte>.02),front[(fo==-1)&(fm>.8)&(YY>215)]),(bi('bhood'),front[fi('hood')]),(bi('bsleeveR'),front[fi('sleeveL')]),(bi('bbracerR'),front[fi('bracerL')]),(bi('bhandR'),front[fi('handL','handR')]),(bi('bcuffL','bcuffR','bbootL','bbootR','blegs','blegs2'),front[fi('cuffL','cuffR','bootL','bootR')]): new[m]=match(m,ref)
new[owner==B.PRI.index('bstaff')]=img[owner==B.PRI.index('bstaff')]
M.img,M.matte,M.feath,M.owner,M.MASK,M.PRI,M.GEO=new,matte,matte,owner,MASK,B.PRI,{}
M.cool=(~warm)&(YY>180); M.T=B
def main():
    M.strip('bbracerR',[(792,486),(812,450),(832,410),(845,358)],n=30,sm=1); M.strip('bhandR',[(842,298),(842,350),(842,398)],n=24,sm=1); M.strip('bsleeveR',[(724,414),(745,470),(775,532)],n=30,sm=2)
    for t,x in (('L',353),('R',691)):
        M.strip('bcuff'+t,[(x,1220),(x-1,1290)],n=10,sm=1); M.strip('bshaft'+t,[(x+(0 if t=='L' else 3),1272),(x-6 if t=='L' else x+6,1335),(x-10 if t=='L' else x+10,1400)],'bboot'+t,n=30,sm=2,most=[60,60,44,42,42])
        M.flat('bboot'+t)
    M.flat('bhood')
    # 소매는 그림 그대로 비춘다. 깃과 팔보호대가 가린 둘레는 제 천으로 메운다
    x0,y0,x1,y1=670,370,850,570; v=bi('bsleeveR')[y0:y1,x0:x1]; q=new[y0:y1,x0:x1]; q=M.fill(np.where(v[...,None],q,0),v); M.save('bsleeveF',q); M.GEO['bsleeveF_box']=np.array([x0,y0,x1,y1])
    for k,v in B.F.items(): M.feather(k,v)
    # 목둘레 깃과 바탕(망토 전체)
    x0,y0,x1,y1=300,180,780,360; al=(matte*(owner==-1))[y0:y1,x0:x1]; m=MASK['bcollar'][y0:y1,x0:x1].astype(float); soft=m.copy()
    for ax in (0,1): soft=sum(np.roll(soft,d,ax) for d in range(-3,4))/7
    q=new[y0:y1,x0:x1]; l=q@np.array([.3,.59,.11]); e=np.clip((l-np.quantile(l[m>.5],.10))/.03,0,1); al=al*np.where(soft>.97,1,np.clip(soft*1.6-.2,0,1)*e)
    M.save('bcollar',np.concatenate([M.bleed(q,al),al[...,None]],-1)); M.GEO['bcollar_box']=np.array([x0,y0,x1,y1])
    # 팔이 가린 자리는 왼쪽 이웃 깃을 옮겨 심는다
    q=new.copy(); arm=bi('bsleeveR','bbracerR','bhandR'); near=(owner>=0)&(XX<830)&(YY>400)&(YY<560)&(XX<790); q[near]=np.roll(new,112,1)[near]; al=np.where(near,1,matte*(owner==-1)); al*=(YY>205)
    leg=bi('bcuffL','bcuffR','bbootL','bbootR').astype(float)
    for ax in (0,1): leg=np.max([np.roll(leg,d,ax) for d in range(-5,6)],0)
    al=np.where(leg>0,0,al)
    st=(XX>826)&(YY<1500)&~((YY>780)&(YY<985)); al=np.where(st,0,al); M.save('bunder',np.concatenate([M.bleed(q,al),al[...,None]],-1))
    np.savez('strip/geo_b.npz',**M.GEO)
main()
