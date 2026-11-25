// 효과를 걷어낸 시전 몸 동작(RemasterSprites 로 4배로 만든 <겉모습>cc 팩)을 리마스터 주인공 그림에 합친다(2026-11-23).
// 겉모습 메타(<리마스터>/d1/hero/<겉모습>.json)에 cc 페이지를 뒤에 붙이고 cast_fire·cast_lightning·cast_magic 세 동작이 그 페이지를 가리키게 한다.
// overlay.json 의 파일 목록(크기·SHA-256)도 고친다. 처음 돌 때 원래 메타·overlay.json 을 <백업 폴더>에 두고, 다시 돌리면 늘 백업에서 다시 만든다.
// 실행: node merge_cast.cjs <cc 팩 폴더(pack/)> <Assets/remaster> <백업 폴더>
const fs=require("fs"),path=require("path"),crypto=require("crypto");
const [,,pack,root,backup]=process.argv;
if(!pack||!root||!backup){console.error("사용: node merge_cast.cjs <cc 팩 폴더> <Assets/remaster> <백업 폴더>");process.exit(2);}
fs.mkdirSync(backup,{recursive:true});
const ovPath=path.join(root,"overlay.json");const ov=JSON.parse(fs.readFileSync(ovPath));
if(!fs.existsSync(path.join(backup,"overlay.json")))fs.copyFileSync(ovPath,path.join(backup,"overlay.json"));
const pageFile=(base,p)=>p===0?`${base}.png`:`${base}_p${p+1}.png`;
for(const L of "sln slu slt smn smu smt shn shu sht".split(" ")){
  const mp=path.join(root,"d1/hero",L+".json");
  const bk=path.join(backup,L+".json");if(!fs.existsSync(bk))fs.copyFileSync(mp,bk);
  const meta=JSON.parse(fs.readFileSync(bk));            // 늘 백업(원래 메타)에서 다시 만든다
  const cc=JSON.parse(fs.readFileSync(path.join(pack,"Assets/d1/hero",L+"cc.json")));
  if(cc.scale!==meta.scale)throw new Error("scale "+L);
  const N=meta.pages.length;
  cc.pages.forEach((pg,i)=>{
    const rel=`d1/hero/${pageFile(L,N+i).split("/").pop()}`;
    const src=path.join(pack,"Assets/d1/hero",pageFile(L+"cc",i));
    fs.copyFileSync(src,path.join(root,rel));
    const buf=fs.readFileSync(src);
    ov.files=ov.files.filter(f=>f.path!==rel);
    ov.files.push({path:rel,size:buf.length,sha256:crypto.createHash("sha256").update(buf).digest("hex"),sources:[],scale:cc.scale});
  });
  meta.pages=meta.pages.concat(cc.pages);
  const act=cc.actions.cast;
  for(const name of ["cast_fire","cast_lightning","cast_magic"]){
    const old=meta.actions[name];
    if(old.cell[0]!==act.cell[0]||old.cell[1]!==act.cell[1]||old.directions!==act.directions||old.frames!==act.frames)throw new Error("shape "+L+" "+name);
    meta.actions[name]={...act,rects:act.rects.map(r=>r[2]===0&&r[3]===0&&r[4]===0?r:[r[0]+N,...r.slice(1)])};
  }
  fs.writeFileSync(mp,JSON.stringify(meta));
  const mb=fs.readFileSync(mp);const e=ov.files.find(f=>f.path===`d1/hero/${L}.json`);
  if(e){e.size=mb.length;e.sha256=crypto.createHash("sha256").update(mb).digest("hex");}
  console.log(L,"pages",N,"->",meta.pages.length);
}
fs.writeFileSync(ovPath,JSON.stringify(ov,null,2));
