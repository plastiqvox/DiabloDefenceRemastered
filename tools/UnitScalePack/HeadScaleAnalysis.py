import cv2, numpy as np, json, sys, pathlib, statistics, hashlib, concurrent.futures
cv2.setNumThreads(1)
W=pathlib.Path(sys.argv[1]); mode=sys.argv[2] if len(sys.argv)>2 else "refs"
review_path=W/"review-data.json"
if not review_path.exists():
    entries=[]
    for group in ("heroes","monsters","bosses"):
        for path in sorted((W/"baseline"/"high"/group).glob("*.json")):
            meta=json.loads(path.read_text("utf-8-sig"))
            if "actions" not in meta:continue
            entries.append({"id":path.stem,"group":group,"beforeRoot":f"baseline/high/{group}","before":meta})
    if not entries:raise ValueError("No baseline/high sprites found")
    review_path.write_text(json.dumps(entries,indent=2),encoding="utf-8")
entries=json.loads(review_path.read_text("utf-8"))
cache={}
def page(e,p):
    key=(e["id"],p)
    if key not in cache:
        name=e["id"]+("" if p==0 else "_p"+str(p+1))+".png"
        cache[key]=cv2.imread(str(W/e["beforeRoot"]/name),cv2.IMREAD_UNCHANGED)
        assert cache[key] is not None
    return cache[key]
def frame(e,action,d,f):
    m=e["before"]; c=m["actions"][action]; r=c["rects"][d*c["frames"]+f]
    src=page(e,r[0])[r[2]:r[2]+r[4],r[1]:r[1]+r[3]]
    out=np.zeros((c["cell"][1],c["cell"][0],4),np.uint8)
    out[r[6]:r[6]+r[4],r[5]:r[5]+r[3]]=src
    return out
def gray(im):
    return cv2.cvtColor(im[:,:,:3],cv2.COLOR_BGR2GRAY).astype(np.float32)*(im[:,:,3].astype(np.float32)/255)
refs={}
overrides=json.loads((W/"head-reference-overrides.json").read_text("utf-8")) if (W/"head-reference-overrides.json").exists() else {}
for e in entries:
    for d in range(5):
        im=frame(e,"idle",d,0); a=im[:,:,3]; yy,xx=np.where(a>=200)
        H=int(yy.max()-yy.min()+1); origin=(128,232) if e["id"]=="skeleton_king" else (80,136)
        cx=origin[0]*4; left=max(0,int(cx-H*.4)); right=min(a.shape[1],int(cx+H*.4))
        need=max(12,int(H*.07)); picked=None
        for y in range(int(yy.min()),min(int(yy.max()),origin[1]*4-12)):
            hits=[]
            for y1 in range(y,min(y+3,a.shape[0])):
                row=(a[y1,left:right]>=200).astype(np.int8)
                dif=np.diff(np.r_[0,row,0]); starts=np.where(dif==1)[0]; ends=np.where(dif==-1)[0]
                spans=[(s,t) for s,t in zip(starts,ends) if t-s>=need]
                if not spans: break
                s,t=min(spans,key=lambda st:abs(left+(st[0]+st[1])/2-cx))
                hits.append(left+(s+t)/2)
            if len(hits)==3:
                picked=(int(round(statistics.mean(hits))),y);break
        if picked is None: raise RuntimeError("Head seed not found: "+e["id"]+str(d))
        x,y=picked; guess=int(np.clip(H*.23,36,136)); half=int(np.clip(H*.14,20,72))
        spans=[]
        for dy in range(int(guess*.65),int(guess*1.3)+1):
            y1=min(y+dy,a.shape[0]-1); row=np.where(a[y1,max(0,x-half):min(a.shape[1],x+half)]>=200)[0]
            width=int(row[-1]-row[0]+1) if len(row)>0 else half*2
            spans.append((width+.08*abs(dy-guess),dy))
        length=min(spans)[1]
        roi=[max(0,x-half),max(0,y-4),min(a.shape[1],x+half)-max(0,x-half),min(a.shape[0]-max(0,y-4),length+8)]
        k=e["id"]+"/"+str(d)
        if k in overrides:
            roi=overrides[k]["roi"];length=overrides[k]["head_length"]
        refs[k]={"id":e["id"],"group":e["group"],"direction":d,"roi":roi,"head_length":length}
for e in entries:
    for d in range(5):
        r=refs[e["id"]+"/"+str(d)]
        r["target_length"]=r["head_length"]
(W/"head-references.json").write_text(json.dumps(refs,indent=2),encoding="utf-8")
print("Head references:",len(refs),flush=True)
if mode=="refs": sys.exit()
def response(search,t):
    res=cv2.matchTemplate(search,t,cv2.TM_CCOEFF_NORMED)
    res=np.nan_to_num(res,nan=-1.,posinf=-1.,neginf=-1.)
    h,w=t.shape
    sums,squares=cv2.integral2(search,sdepth=cv2.CV_64F,sqdepth=cv2.CV_64F)
    s=sums[h:,w:]-sums[:-h,w:]-sums[h:,:-w]+sums[:-h,:-w]
    q=squares[h:,w:]-squares[:-h,w:]-squares[h:,:-w]+squares[:-h,:-w]
    variance=q/(w*h)-(s/(w*h))**2
    res[variance<max(2.,float(t.var())*.03)]=-1
    res[np.abs(res)>1.0001]=-1
    return res

bank={}
def template_for(e,d,angle):
    key=(e["id"],d,angle)
    if key in bank:return bank[key]
    ref_id="sln" if e["group"]=="heroes" else e["id"]
    ref_entry=next(v for v in entries if v["id"]==ref_id)
    rd=d if d<=4 else 8-d
    ref=refs[ref_id+"/"+str(rd)];r=list(ref["roi"])
    base=gray(frame(ref_entry,"idle",d,0))
    if d>4:r[0]=base.shape[1]-r[0]-r[2]
    tpl=base[r[1]:r[1]+r[3],r[0]:r[0]+r[2]]
    if angle:
        M=cv2.getRotationMatrix2D((tpl.shape[1]/2,tpl.shape[0]/2),angle,1.)
        tpl=cv2.warpAffine(tpl,M,(tpl.shape[1],tpl.shape[0]),flags=cv2.INTER_LINEAR)
    bank[key]=tpl
    return tpl
def search_template(im,tpl,roi,origin):
    x0=max(0,int(roi[0]-roi[2]*2));x1=min(im.shape[1],int(roi[0]+roi[2]*3))
    y0=max(0,int(roi[1]-roi[3]*2));y1=min(int(origin[1]*4-tpl.shape[0]*.4),int(roi[1]+roi[3]*2.5))
    search=im[y0:y1,x0:x1]
    small=cv2.resize(search,None,fx=.25,fy=.25,interpolation=cv2.INTER_AREA)
    best=(-2.,1.,(roi[0],roi[1]));used=set()
    for scale in np.arange(.76,1.341,.04):
        wh=(max(4,round(tpl.shape[1]*scale/4)),max(4,round(tpl.shape[0]*scale/4)))
        if wh in used or wh[0]>small.shape[1] or wh[1]>small.shape[0]:continue
        used.add(wh);t=cv2.resize(tpl,wh,interpolation=cv2.INTER_AREA)
        _,score,_,pos=cv2.minMaxLoc(response(small,t))
        if score>best[0]:best=(score,float(scale),(x0+pos[0]*4,y0+pos[1]*4))
    coarse=best
    xlo=max(0,coarse[2][0]-14);ylo=max(0,coarse[2][1]-14)
    xhi=min(im.shape[1],coarse[2][0]+round(tpl.shape[1]*(coarse[1]+.08))+15)
    yhi=min(im.shape[0],coarse[2][1]+round(tpl.shape[0]*(coarse[1]+.08))+15)
    search=im[ylo:yhi,xlo:xhi];best=(-2.,coarse[1],coarse[2]);used=set()
    for scale in np.arange(max(.72,coarse[1]-.06),min(1.38,coarse[1]+.06)+.005,.01):
        wh=(max(4,round(tpl.shape[1]*scale)),max(4,round(tpl.shape[0]*scale)))
        if wh in used or wh[0]>search.shape[1] or wh[1]>search.shape[0]:continue
        used.add(wh);t=cv2.resize(tpl,wh,interpolation=cv2.INTER_LINEAR)
        _,score,_,pos=cv2.minMaxLoc(response(search,t))
        actual=(wh[0]/tpl.shape[1]+wh[1]/tpl.shape[0])/2
        if score>best[0]:best=(score,actual,(xlo+pos[0],ylo+pos[1]))
    return best
def match_one(e,action,d,f):
    roi=refs[e["id"]+"/"+str(d)]["roi"]
    im=gray(frame(e,action,d,f));origin=(128,232) if e["id"]=="skeleton_king" else (80,136)
    tpl=template_for(e,d,0);best=search_template(im,tpl,roi,origin);picked=(d,0);rank=best[0]
    if mode=="explore" and (best[0]<.86 or not .86<best[1]<1.16):
        for td in ((d-1)%8,d,(d+1)%8):
            for angle in (-12,0,12):
                if td==d and angle==0:continue
                candidate=search_template(im,template_for(e,td,angle),roi,origin)
                quality=candidate[0]-(.025 if td!=d else 0)-(.008 if angle else 0)
                if quality>rank:best=candidate;picked=(td,angle);rank=quality
    tpl=template_for(e,*picked)
    return {"id":e["id"],"group":e["group"],"action":action,"direction":d,"frame":f+1,"score":best[0],"matched_scale":best[1],"correction":1/best[1],"template_direction":picked[0],"template_rotation":picked[1],"box":[*best[2],round(tpl.shape[1]*best[1]),round(tpl.shape[0]*best[1])]}

tasks=[]
for e in entries:
    for action,c in e["before"]["actions"].items():
        if action not in ("idle","walk","attack","cast"): continue
        for d in range(5):
            for f in range(c["frames"]): tasks.append((e,action,d,f))
rows=[]
with concurrent.futures.ThreadPoolExecutor(max_workers=4) as ex:
    for i,result in enumerate(ex.map(lambda a:match_one(*a),tasks),1):
        rows.append(result)
        if i%200==0: print("Matched",i,"/",len(tasks),flush=True)
(W/"head-matches.json").write_text(json.dumps(rows,indent=2),encoding="utf-8")
print("Matches complete:",len(rows),"low confidence:",sum(r["score"]<.55 for r in rows),flush=True)
