"""문지기 기사의 동작 악보를 쓰는 틀. 동작은 acts.py 에 적고, 이 파일을 돌려 게임 코드(GateKnightMoves.cs)로 뽑는다.

    python score.py <GateKnightMoves.cs>

각도는 도, 자리는 모형 단위(9.1px)다. 앞이 -y, 그의 왼쪽이 +x 다. 방위는 그의 왼쪽이 +, 0 이 앞이다.
  px,py,pz 몸 자리 · h* 골반 · c* 가슴 · k* 고개(숙임 p, 돌림 y, 기울임 r) · ha,he,hl 손(가슴에서 방위, 높이, 거리)
  ba,be,bl 칼날(방위, 높이, 날을 세운 각: 가로 베기 0, 내려치기 90, 오른쪽 아래에서 왼쪽 위로 올려 베기는 음수). be 가 90 을 넘으면 머리 뒤다
  rx,ry,rz,rw,rt 오른발(자리, 든 높이, 돌림, 뒤꿈치를 든 각) · l* 왼발
  st 칼끝이 땅에 박힌 정도(자리는 바로 앞의 내려찍은 곳) · fl 앞으로 구르기 · sp 왼쪽으로 돌기(한 바퀴 단위로 끝낸다) · wx 옆으로 옮겨 가는 길 · lo 왼손을 놓은 정도, la,le 그 팔이 뻗은 쪽
자세의 수마다 때가 따로 있어 몸·손·칼이 같은 순간에 멈추지 않는다. 골반이 먼저 돌고 칼이 끌려오는 시간차는 게임 쪽(GateKnightBody.Lead)이 더한다.
"""
import math
import os
import sys

GUARD = dict(px=0, py=0, pz=-.95, hp=6, hy=-12, hr=0, cp=14, cy=-16, cr=0, kp=2, ky=22, kr=0, ha=-34, he=-52, hl=4.3, ba=-74, be=-24, bl=80,
             rx=-2.3, ry=1.5, rz=0, rw=-42, rt=0, lx=1.9, ly=-1.8, lz=0, lw=8, lt=0, fl=0, sp=0, wx=0, lo=0, la=60, le=-40, st=0)
FEET = {'r': ('rx', 'ry', 'rz', 'rw', 'rt'), 'l': ('lx', 'ly', 'lz', 'lw', 'lt')}


def roll(p):
    """발은 뒤꿈치를 들 때 앞꿈치를, 디딜 때 뒤꿈치를 축으로 구른다. 발목이 앞으로 가고 오르는 만큼."""
    s, c = math.sin(math.radians(abs(p))), math.cos(math.radians(p))
    return (1.5 * (1 - c) + 1.73 * s, 1.5 * s - 1.73 * (1 - c)) if p > 0 else (-.64 * (1 - c) - 1.73 * s, .64 * s - 1.73 * (1 - c))


class Act:
    """동작 하나. k 로 자세의 수를 찍고, foot·heel 로 발을 옮긴다."""

    def __init__(self, move, note):
        self.move, self.note = move, note
        self.keys = {n: {0.: v} for n, v in GUARD.items()}
        self.plant = {s: [GUARD[n] for n in names] for s, names in FEET.items()}
        self.blows, self.slams, self.aims, self.neck, self.glide = [], [], [], [], None
        self.length = self.chain = 0

    def k(self, t, *poses, **v):
        for pose in (*poses, v):
            for n, x in pose.items():
                self.keys[n][round(t, 4)] = x
        return self

    def hold(self, t, *names):
        """그 수들을 이때까지 붙들어 둔다."""
        for n in names:
            row = self.keys[n]
            row[round(t, 4)] = row[max(q for q in row if q <= t)]
        return self

    def _sole(self, side, t, x, y, turn, pitch, lift=0.):
        f, up = roll(pitch)
        a = math.radians(turn)
        self.k(t, **dict(zip(FEET[side], (x + f * math.sin(a), y - f * math.cos(a), up + lift, turn, pitch))))

    def foot(self, side, t0, t1, x, y, turn=None, lift=.9, toe=26, land=0, mid=None):
        """t0 에 떼어 t1 에 (x, y) 를 딛는다. toe 는 떼면서 젖힌 각, land 는 디디고 난 뒤 뒤꿈치를 든 각이다."""
        px, py, _, pw, pt = self.plant[side]
        turn = pw if turn is None else turn
        self._sole(side, t0, px, py, pw, pt)
        tm = t0 + (t1 - t0) * .45
        mx, my = mid or (px + (x - px) * .42, py + (y - py) * .42)
        self._sole(side, tm, mx, my, (pw + turn) / 2, toe, lift)
        self._sole(side, t1, x, y, turn, land)
        self.plant[side] = [x, y, 0, turn, land]
        return self

    def heel(self, side, t0, t1, pitch, turn=None):
        """디딘 채로 뒤꿈치를 들거나 내리고, 앞꿈치로 돌아선다."""
        x, y, _, w, p = self.plant[side]
        self._sole(side, t0, x, y, w, p)
        turn = w if turn is None else turn
        self._sole(side, t1, x, y, turn, pitch)
        self.plant[side] = [x, y, 0, turn, pitch]
        return self

    def drag(self, side, t0, t1, x, y, turn=None, land=0):
        """땅에 댄 채 미끄러진다."""
        px, py, _, pw, pt = self.plant[side]
        turn = pw if turn is None else turn
        self._sole(side, t0, px, py, pw, pt)
        self._sole(side, t1, x, y, turn, land)
        self.plant[side] = [x, y, 0, turn, land]
        return self

    def back(self, t0, t1, y, spin=0., flip=0., first='r'):
        """겨눈 자세로 돌아온다. 두 발을 하나씩 옮겨 딛는다."""
        m = t0 + (t1 - t0) * .5
        for side, a, b in ((first, t0, m + .04), ('l' if first == 'r' else 'r', m - .04, t1)):
            x, dy, _, w, _ = (GUARD[n] for n in FEET[side])
            self.foot(side, a, b, x, y + dy, w, lift=.5, toe=14)
        body = {n: v for n, v in GUARD.items() if n[0] not in 'rl' or n in ('lo', 'la', 'le')}
        body.update(py=y, sp=spin, fl=flip)
        body.pop('wx')
        for n in body:
            row = self.keys[n]
            row[round(t0, 4)] = row[max(q for q in row if q <= t0)]
        # 칼과 손이 먼저 풀리고 몸이 천천히 선다.
        for n, v in body.items():
            self.keys[n][round(t1 - (.10 if n in ('ha', 'he', 'hl', 'ba', 'be', 'bl') else 0), 4)] = v
        self.length = t1
        return self

    def blow(self, on, off, damage, knock, line=False):
        self.blows.append((on, off, damage, knock, line))
        return self

    def slam(self, t, x=None, y=None, burst=0, crater=22, round_=False):
        """땅을 때린다. 자리를 적지 않으면 그때의 칼끝이다."""
        self.slams.append((t, x, y, burst, crater, round_))
        return self

    def stick(self, t0, t1):
        """내려찍은 t0 부터 칼끝을 그 자리에 박아 두었다가 t1 에 뽑는다. 그동안 몸은 마음대로 꺼지고 비틀 수 있다."""
        return self.k(t0 + .02, st=0).k(t0 + .06, st=1).k(t1, st=1).k(t1 + .05, st=0)

    def aim(self, *spans):
        self.aims += spans
        return self

    def pace(self, until, by):
        """until 까지의 앞머리를 by 배로 늘인다. 뒤는 그만큼 밀린다. 예고를 읽을 틈을 맞출 때 쓴다."""
        def at(t):
            return round(t * by if t < until else t + until * (by - 1), 4)
        self.keys = {n: {at(t): v for t, v in row.items()} for n, row in self.keys.items()}
        self.blows = [(at(b[0]), at(b[1]), *b[2:]) for b in self.blows]
        self.slams = [(at(s[0]), *s[1:]) for s in self.slams]
        self.aims = [(at(f), at(t), r) for f, t, r in self.aims]
        self.neck = [(at(n[0]), *n[1:]) for n in self.neck]
        self.glide = self.glide and (at(self.glide[0]), at(self.glide[1]), *self.glide[2:])
        self.length, self.chain = at(self.length), at(self.chain)
        return self

    def rows(self, rows):
        """때마다 여러 수를 한꺼번에 적은 옛 표. 적지 않은 수는 앞줄을 잇는다."""
        now = dict(GUARD)
        for t, d in rows:
            now.update(d)
            self.k(max(0., t), **now)
        self.length = max(t for t, _ in rows)
        return self


def number(v):
    s = format(round(v, 3) + 0., '.3f').rstrip('0').rstrip('.')
    return s.replace('0.', '.', 1) if s.startswith(('0.', '-0.')) else s


def real(v):
    return number(v) + 'f'


def track(row, rest):
    marks = sorted(row.items())
    kept = [m for i, m in enumerate(marks) if not (0 < i < len(marks) - 1 and marks[i - 1][1] == m[1] == marks[i + 1][1])]
    while len(kept) > 1 and kept[-1][1] == kept[-2][1]:
        kept.pop()
    return None if len(kept) == 1 and kept[0][1] == rest else kept


def write(path, acts):
    out = ['// tools/GateKnight/score.py 가 만든다. 동작은 tools/GateKnight/acts.py 에서 고치고 다시 뽑는다.', 'namespace DiabloDefenceRemastered.Core.Art;', '',
           '/// <summary>기사의 동작 악보. 읽는 법은 <see cref="KnightSheet"/> 와 <see cref="KnightStance"/> 에 있다.</summary>',
           'internal static class GateKnightMoves', '{', '    /// <summary>겨눈 자세.</summary>',
           '    public const string Guard = "' + ' '.join(f'{n}={number(v)}' for n, v in GUARD.items()) + '";', '',
           '    public static readonly KnightSheet[] All =', '    [']
    for a in acts:
        blows = ', '.join(f'new({real(on)}, {real(off)}, {real(d)}, {real(kn)}{", true" if line else ""})' for on, off, d, kn, line in a.blows)
        slams = ', '.join(f'new({real(t)}, {"float.NaN" if x is None else real(x)}, {"float.NaN" if y is None else real(y)}, {real(b)}, {real(c)}{", true" if r else ""})' for t, x, y, b, c, r in a.slams)
        aims = ', '.join(f'({real(f)}, {real(t)}, {real(r)})' for f, t, r in a.aims)
        out += [f'        // {a.note}', f'        new(KnightMove.{a.move}, {real(a.length)}, {real(a.chain)}, [{blows}], [{slams}], [{aims}], """']
        for n, row in a.keys.items():
            if marks := track(row, GUARD[n]):
                out.append('            ' + n + ' ' + ' '.join(f'{number(t)}:{number(v)}' for t, v in marks))
        tail = '            """'
        if a.neck:
            tail += ', "' + ' | '.join(' '.join(number(q) for q in (t, *at, *turn)) for t, at, turn in a.neck) + '"'
        if a.glide:
            tail += (', ' if a.neck else ', Glide: ') + 'new(' + ', '.join(real(q) for q in a.glide) + ')'
        out.append(tail + '),')
    out += ['    ];', '}', '']
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(out))


if __name__ == '__main__':
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    sys.modules['score'] = sys.modules['__main__']
    import acts
    write(sys.argv[1], acts.ALL)
