"""검수된 빈틈 영역에서만 불투명한 생성 배경을 제거한다. 기본 동작은 작업 폴더에 준비만 한다."""
from pathlib import Path
import argparse
import hashlib
import json
import cv2
import numpy as np


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def down4(image):
    h, w = image.shape[:2]
    assert h % 4 == w % 4 == 0
    blocks = image.astype(np.uint32).reshape(h // 4, 4, w // 4, 4, 4)
    alpha = blocks[..., 3]
    total = alpha.sum((1, 3))
    result = np.zeros((h // 4, w // 4, 4), np.uint8)
    result[..., 3] = (total + 8) // 16
    for channel in range(3):
        weighted = (blocks[..., channel] * alpha).sum((1, 3))
        result[..., channel] = (weighted + total // 2) // np.maximum(total, 1)
    return result


def gap_mask(image, rule):
    h, w = image.shape[:2]
    permitted = np.zeros((h, w), np.uint8)
    for polygon in rule['regions']:
        points = np.rint(np.array(polygon) * [w, h]).astype(np.int32)
        cv2.fillPoly(permitted, [points], 1)
    rgb = image[..., :3].astype(np.int16)
    low, high = rgb.min(2), rgb.max(2)
    candidates = (permitted > 0) & (low >= rule['grow_min']) & (high - low <= rule['grow_spread']) & (image[..., 3] > 0)
    core = candidates & (low >= rule['core_min']) & (high - low <= rule['core_spread'])
    edge = cv2.dilate((image[..., 3] == 0).astype(np.uint8), np.ones((3,3),np.uint8)) > 0
    count, labels, stats, _ = cv2.connectedComponentsWithStats(candidates.astype(np.uint8), 8)
    mask = np.zeros((h, w), bool)
    for label in range(1, count):
        component = labels == label
        if np.count_nonzero(component & core) >= rule['core_pixels'] and (not rule.get('edge_only', False) or np.any(component & edge)):
            mask |= component
    return mask


def composite(image, background):
    alpha = image[..., 3:4].astype(float) / 255
    return np.rint(image[..., :3] * alpha + np.array(background) * (1 - alpha)).astype(np.uint8)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('project', type=Path)
    parser.add_argument('work', type=Path)
    parser.add_argument('--install', action='store_true')
    args = parser.parse_args()
    project, work = args.project.resolve(), args.work.resolve()
    own = project / 'OwnAssets'
    manifest = json.loads((work / 'regions.json').read_text('utf-8-sig'))
    previous = work / 'repair-report.json'
    if args.install and previous.exists():
        prior = json.loads(previous.read_text('utf-8'))
        if prior.get('installed'):
            assert all(digest(project / f['path']) == f['after'] for f in prior['files']), '설치 후 대상이 변경됨'
            print('Already installed; hashes verified')
            return
    for rel, expected in manifest.get('input_sha256', {}).items():
        assert digest(project / rel) == expected, '검수한 원본과 다른 입력: ' + rel
    pages, originals = {}, {}
    metas, records, contacts = {}, [], []
    for rule in manifest['rules']:
        rel = Path(rule['asset'])
        meta_file = own / 'remaster/own' / rel.with_suffix('.json')
        meta = json.loads(meta_file.read_text('utf-8-sig'))
        assert meta['format'] == 3 and meta['scale'] == 4
        metas[str(meta_file.relative_to(project))] = digest(meta_file)
        clip = meta['actions'][rule['action']]
        direction = rule['direction']
        for frame in range(clip['frames']):
            rect = clip['rects'][direction * clip['frames'] + frame]
            page, x, y, w, h, ox, oy = rect
            page_rel = rel.with_name(rel.stem + ('' if page == 0 else f'_p{page+1}') + '.png')
            key = page_rel.as_posix()
            if key not in pages:
                originals[key] = cv2.imread(str(own / 'remaster/own' / page_rel), cv2.IMREAD_UNCHANGED)
                pages[key] = originals[key].copy()
            image = originals[key][y:y+h, x:x+w]
            mask = gap_mask(image, rule)
            if not mask.any():
                continue
            changed = image.copy()
            changed[mask] = 0
            assert np.array_equal(changed[~mask], image[~mask])
            assert mask.sum() / max(1, np.count_nonzero(image[..., 3])) < rule['max_fraction']
            pages[key][y:y+h, x:x+w] = changed
            records.append({'asset':key, 'action':rule['action'], 'direction':direction, 'frame':frame+1, 'pixels':int(mask.sum())})
            for mirror in ([8-direction] if 0 < direction < 4 else []):
                mr = clip['rects'][mirror * clip['frames'] + frame]
                mp, mx, my, mw, mh, mox, moy = mr
                mirror_rel = rel.with_name(rel.stem + ('' if mp == 0 else f'_p{mp+1}') + '.png')
                mk = mirror_rel.as_posix()
                if mk not in pages:
                    originals[mk] = cv2.imread(str(own / 'remaster/own' / mirror_rel), cv2.IMREAD_UNCHANGED)
                    pages[mk] = originals[mk].copy()
                assert (mw, mh) == (w, h)
                assert mox == clip['cell'][0] - ox - w and moy == oy
                assert np.array_equal(originals[mk][my:my+mh, mx:mx+mw], image[:, ::-1]), (key, rule['action'], frame+1, 'mirror')
                pages[mk][my:my+mh, mx:mx+mw] = changed[:, ::-1]
                records.append({'asset':mk, 'action':rule['action'], 'direction':mirror, 'frame':frame+1, 'pixels':int(mask.sum())})
            # 같은 배율·자리에서 원본/수정본/변경 마스크를 함께 확인한다.
            tile = np.full((330, 720, 3), 20, np.uint8)
            k = min(230/w, 280/h, 1)
            for j, view in enumerate((composite(image, [34, 24, 18]), composite(changed, [34, 24, 18]), cv2.cvtColor(mask.astype(np.uint8)*255, cv2.COLOR_GRAY2BGR))):
                view = cv2.resize(view, (round(w*k), round(h*k)), interpolation=cv2.INTER_AREA)
                hh, ww = view.shape[:2]
                tile[5:5+hh, j*240+(240-ww)//2:j*240+(240-ww)//2+ww] = view
            cv2.putText(tile, f'{rel.stem} {rule["action"]} d{direction} f{frame+1}: before / after / mask', (5,315), cv2.FONT_HERSHEY_SIMPLEX, .44, (230,230,230), 1)
            contacts.append(tile)

    outputs = []
    for key, result in pages.items():
        original = originals[key]
        if np.array_equal(original, result):
            continue
        delta = np.any(original != result, axis=2)
        assert np.all(result[delta] == 0), key
        low_file = own / key
        low_original = cv2.imread(str(low_file), cv2.IMREAD_UNCHANGED)
        reduced = down4(result)
        assert low_original.shape == reduced.shape
        touched = delta.reshape(delta.shape[0]//4,4,delta.shape[1]//4,4).any((1,3))
        low_result = low_original.copy()
        low_result[touched] = reduced[touched]
        assert np.array_equal(low_result[~touched], low_original[~touched])
        for relative, image in [(Path('OwnAssets/remaster/own')/key, result),(Path('OwnAssets')/key,low_result)]:
            staged, source = work/'pack'/relative, project/relative
            backup = work/'backup'/relative
            staged.parent.mkdir(parents=True, exist_ok=True)
            backup.parent.mkdir(parents=True, exist_ok=True)
            if not backup.exists(): backup.write_bytes(source.read_bytes())
            assert digest(backup) == digest(source), '초기 백업 이후 대상이 변경됨: ' + str(relative)
            assert cv2.imwrite(str(staged),image)
            outputs.append({'path':relative.as_posix(), 'before':digest(source), 'after':digest(staged), 'changed_pixels':int(np.any(cv2.imread(str(source),-1)!=image,axis=2).sum())})
    for i in range(0,len(contacts),6):
        cv2.imwrite(str(work/f'changes-{i//6+1:02d}.png'),np.concatenate(contacts[i:i+6],axis=0))
    report={'frames':records, 'files':outputs, 'metadata_unchanged':metas, 'installed':args.install}
    (work/'repair-report.json').write_text(json.dumps(report,indent=2), 'utf-8')
    if args.install:
        for f in outputs:
            target=project/f['path']
            assert digest(target)==f['before'], '검수 이후 대상이 변경됨: '+f['path']
        for rel,h in metas.items(): assert digest(project/rel)==h
        for f in outputs:
            target=project/f['path']
            target.write_bytes((work/'pack'/f['path']).read_bytes())
            assert digest(target)==f['after']
    print(f'Prepared {len(outputs)} PNG files, {len(records)} frames; installed={args.install}')


if __name__ == '__main__':
    main()
