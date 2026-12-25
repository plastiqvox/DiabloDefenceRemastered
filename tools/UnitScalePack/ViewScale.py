import cv2,numpy as np,json,pathlib,sys,statistics
w=pathlib.Path(sys.argv[1]);refs=json.loads((w/"head-references.json").read_text());entries=json.loads((w/"review-data.json").read_text());out={}
for e in entries:
    if e["group"]=="heroes" and e["id"]!="sln":continue
    m=e["before"];c=m["actions"]["idle"];radii=[]
    for d in range(5):
        r=c["rects"][d*c["frames"]];p=w/e["beforeRoot"]/(e["id"]+("" if r[0]==0 else "_p"+str(r[0]+1))+".png")
        src=cv2.imread(str(p),cv2.IMREAD_UNCHANGED)[r[2]:r[2]+r[4],r[1]:r[1]+r[3]]
        canvas=np.zeros((c["cell"][1],c["cell"][0]),np.uint8);canvas[r[6]:r[6]+r[4],r[5]:r[5]+r[3]]=src[:,:,3]
        x,y,ww,hh=refs[e["id"]+"/"+str(d)]["roi"];mask=(canvas[y:y+hh,x:x+ww]>=200).astype(np.uint8)*255
        mask=cv2.morphologyEx(mask,cv2.MORPH_CLOSE,np.ones((3,3),np.uint8))
        mask=np.pad(mask,1);dist=cv2.distanceTransform(mask,cv2.DIST_L2,5)
        radii.append(float(dist[1:1+int(hh*.72),1:-1].max()))
    med=statistics.median(radii);factors=[max(.9,min(1.1,med/r)) for r in radii]
    out[e["id"]]={"radii":radii,"factors":factors}
(w/"view-scale.json").write_text(json.dumps(out,indent=2));print(json.dumps(out))
