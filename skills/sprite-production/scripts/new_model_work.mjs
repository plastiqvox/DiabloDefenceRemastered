// 모형 → GPT 그림 작업 폴더를 새로 꾸린다: node new_model_work.mjs <새 작업 폴더> [보존 폴더]
// 보존해 둔 모르덴 도구(모형·굽기·프롬프트·등록)를 복사하고, 스크립트에 박힌 옛 작업 폴더와 codex 경로를 새 것으로 바꾼다.
// 굽기·비슷한 장 찾기·모형으로 채우기는 여덟 방향 모두로 넓힌다(보존본은 반전하던 때의 다섯 방향이다).
// 그린 그림(paint/d0~d7)과 옛 결과 표(track·plan 등 json)는 옮기지 않는다. 있던 폴더는 비어 있을 때만 쓴다.
import fs from 'node:fs'; import path from 'node:path';
const OLD = /(?:G:|\/g)\/Workspace\/\.verify\/mordenmelee-1224/g;
const CODEX = 'C=$(ls -td "$HOME"/.vscode/extensions/openai.chatgpt-*-win32-x64/bin/windows-x86_64/codex.exe | head -n 1)';
const [dst, src = 'G:/Workspace/art-previews/DiabloDefenceRemastered/morden-moves-1225'] = process.argv.slice(2);
if (!dst) { console.error('쓰는 법: node new_model_work.mjs <새 작업 폴더> [보존 폴더]'); process.exit(2); }
const out = path.resolve(dst).replace(/\\/g, '/'), posix = out.replace(/^([A-Za-z]):/, (_, d) => '/' + d.toLowerCase());
if (!fs.existsSync(`${src}/model`)) { console.error(`보존 폴더가 없습니다: ${src}`); process.exit(1); }
if (fs.existsSync(out) && fs.readdirSync(out).length) { console.error(`비어 있지 않은 폴더입니다: ${out}`); process.exit(1); }

let copied = 0, changed = 0;
const take = (from, to, keep) => {
  fs.mkdirSync(to, { recursive: true });
  for (const e of fs.readdirSync(from, { withFileTypes: true })) {
    if (!e.isFile() || !keep(e.name)) continue;
    const old = fs.readFileSync(`${from}/${e.name}`, 'utf8');
    let now = old.replace(OLD, m => m[0] === '/' ? posix : out).replace(/^C="[^"\n]*codex\.exe"$/m, () => CODEX);
    if (e.name === 'bake.mjs') now = now.replace("'0,1,2,3,4'", "'0,1,2,3,4,5,6,7'").replace('다섯 방향', '여덟 방향');
    if (e.name === 'plan.mjs') now = now.replace('D=[0,1,2,3,4];', 'D=[0,1,2,3,4,5,6,7];').replaceAll('다섯 방향', '여덟 방향');
    if (e.name === 'fill.mjs') now = now.replace('of [0,1,2,3,4]', 'of [0,1,2,3,4,5,6,7]').replace('done=P.split', "done=(P??'').split")
      .replace('await Promise.all(', 'for(const [n] of seg)fs.mkdirSync(`${B}/${n}`,{recursive:true});\nawait Promise.all(');
    fs.writeFileSync(`${to}/${e.name}`, now); copied++; if (now !== old) changed++;
  }
};
const code = n => /\.(mjs|sh|py)$/.test(n);
take(`${src}/scripts`, out, n => code(n) || n === 'seg.json');
take(`${src}/model`, `${out}/model`, code);
take(`${src}/paint`, `${out}/paint`, code);
console.log(`${out}: ${copied}개 복사, ${changed}개 경로 교체`);
