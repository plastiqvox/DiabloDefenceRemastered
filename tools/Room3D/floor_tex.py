"""층별 바닥 질감 굽기: Poly Haven(CC0) 원본의 높이 지도로 게임 규칙에 맞는 색 질감을 다시 만든다.
실행: blender -b --factory-startup --python-exit-code 1 -P floor_tex.py -- <원본 폴더> <출력 폴더>
  원본 = <이름>_diff.jpg·<이름>_disp.jpg·<이름>_nor.jpg(2K, OpenGL 법선). 출력 = floor_2~4/diff.png·nor.png.
게임은 색 질감의 밝기를 높이로 읽는다(RoomMesh.fx ParallaxDepth·WaterFilm: 0.33 아래 = 줄눈, 0.47 위 = 돌등).
그래서 밝기는 높이 지도에서 만들고, 원본 색은 돌결과 옅은 색조로만 얹는다."""
import sys
from pathlib import Path
import bpy
import numpy as np

SRC, OUT = map(Path, sys.argv[sys.argv.index('--')+1:])
N = 1254
LUMA = np.array([.299,.587,.114], np.float32)

def load(path):
    image = bpy.data.images.load(str(path.resolve()))
    image.scale(N, N)
    a = np.empty(N*N*4, np.float32)
    image.pixels.foreach_get(a)
    return a.reshape(N,N,4)[:,:,:3].copy()

def save(rgb, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    image = bpy.data.images.new('floor', N, N, alpha=False)
    a = np.ones((N,N,4), np.float32)
    a[:,:,:3] = np.clip(rgb, 0, 1)
    image.pixels.foreach_set(a.ravel())
    image.filepath_raw = str(path.resolve())
    image.file_format = 'PNG'
    image.save()

def blur(a, radius):
    """반복 이음매를 지키는 둥근 흐림."""
    f = np.fft.fftfreq(N)*N
    g = np.exp(-2*(np.pi*radius/N)**2*(f[:,None]**2+f[None,:]**2))
    return np.real(np.fft.ifft2(np.fft.fft2(a)*g)).astype(np.float32)

def ramp(a, b, x):
    t = np.clip((x-a)/(b-a), 0, 1)
    return t*t*(3-2*t)

def plain(*tint):
    return lambda luma: (np.array(tint,np.float32), np.float32(1))

def checker(luma):
    """4×4 바둑판 대리석. 판 경계는 floor_tiles_06 그림에서 잰 값이고, 판마다 가운데 밝기로 짙은 판을 고른다.
    두 판의 밝기 차이는 문양·융단·보스 예고와 다투지 않게 작게 둔다."""
    size = N/4
    ix = np.floor((np.arange(N)-3*N/640)/size).astype(int)%4
    iy = np.floor((np.arange(N)-N+115*N/640)/size).astype(int)%4
    tone = np.array([[np.median(luma[np.ix_(iy==j,ix==i)]) for i in range(4)] for j in range(4)])
    pale = (tone > np.median(tone))[np.ix_(iy,ix)].astype(np.float32)
    dark, light = np.array([1.12,.95,.87],np.float32), np.array([1.05,1.0,.90],np.float32)
    return dark*(1-pale)[:,:,None]+light*pale[:,:,None], .86+.11*pale

def bake(floor, name, joint, crest, grain, low, high, chroma, paint, gain=1.0, level=0):
    """joint..crest = 줄눈에서 돌등까지의 높이 백분위, low..high = 그 밝기, chroma = 남길 원본 색의 비율.
    level = 이보다 넓은 높낮이는 뺀다(통째로 기운 판이 구멍처럼 어두워지지 않게)."""
    color, normal = load(SRC/f'{name}_diff.jpg'), load(SRC/f'{name}_nor.jpg')
    height = load(SRC/f'{name}_disp.jpg')[:,:,0]
    if level: height = height-blur(height, level)
    top = ramp(*np.percentile(height, [joint,crest]), height)
    luma = color@LUMA
    fine = luma/np.maximum(blur(luma,34), .02)-1
    broad = blur(luma,150)/max(luma.mean(), .01)-1
    value = low+(high-low)*top + np.clip(fine*grain,-.12,.12)*(.35+.65*top) + .10*np.clip(broad,-.4,.4)
    tint, shade = paint(luma)
    hue = (color/np.maximum(luma,.03)[:,:,None]*chroma + 1-chroma)*tint
    hue /= np.maximum(hue@LUMA, .05)[:,:,None]
    out = hue*(value*shade*np.float32(gain))[:,:,None]
    save(out, OUT/f'floor_{floor}'/'diff.png')
    save(normal, OUT/f'floor_{floor}'/'nor.png')
    print('BAKED', floor, name, 'luma p5/p50/p95', *np.round(np.percentile(out@LUMA,[5,50,95]),3), flush=True)

bake(2, 'cobblestone_floor_09', 10, 55, .34, .27, .485, .35, plain(.93,1.0,.95))
bake(3, 'floor_tiles_06', 3, 12, .46, .27, .505, .30, checker, level=30)
bake(4, 'stone_tiles_02', 8, 32, .42, .25, .475, .40, plain(1.03,.985,.95), gain=.98, level=26)
