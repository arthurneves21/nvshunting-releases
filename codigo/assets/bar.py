import numpy as np, cv2
from PIL import Image
ref = np.asarray(Image.open('/mnt/user-data/uploads/1b88aef0-image.jpg').convert('RGB')).astype(np.float32)
def resize(a, w, h): return cv2.resize(a, (max(1,w), max(1,h)), interpolation=cv2.INTER_AREA)
def hslice(band, W, cl, cr, c0, c1):
    L = band[:, :cl]; R = band[:, band.shape[1]-cr:]; C = band[:, c0:c1]
    gap = W - cl - cr - C.shape[1]; g1 = gap // 2; g2 = gap - g1
    A = cv2.resize(band[:, cl:c0], (g1, band.shape[0]), interpolation=cv2.INTER_LINEAR); B = cv2.resize(band[:, c1:band.shape[1]-cr], (g2, band.shape[0]), interpolation=cv2.INTER_LINEAR)
    return np.concatenate([L, A, C, B, R], 1)
bg = np.array([21, 21, 27], np.float32)
bar = ref[312:444, 460:1332]
k = 0.7
sb = resize(bar, int(bar.shape[1]*k), int(bar.shape[0]*k))
d = lambda y, x: np.abs(sb[y, x]-bg).max()
col = sb.shape[1]//2 - 120
rows = [y for y in range(sb.shape[0]) if d(y, col) > 30]
mt0, mt1 = rows[0], [r for r in rows if r < sb.shape[0]//2][-1]
mb0, mb1 = [r for r in rows if r > sb.shape[0]//2][0], rows[-1]
row = sb.shape[0]//2
cols = [x for x in range(sb.shape[1]) if d(row, x) > 30]
ml0, ml1 = 6, 13
mr0, mr1 = 595, 603
print(sb.shape, mt0, mt1, mb0, mb1, ml0, ml1, mr0, mr1)
T = mt1 + 2; Tb = sb.shape[0] - mb0 + 2; S = ml1 + 2; Sr = sb.shape[1] - mr0 + 2
INNER = 50
BW = 840; BH = T + INNER + Tb
csb = 56; bcx = int((896-460)*k)
tb = hslice(sb[:T], BW, csb, csb, bcx-25, bcx+25); bb = hslice(sb[-Tb:], BW, csb, csb, bcx-25, bcx+25)
sl = resize(sb[T:-Tb, :S], S, INNER); sr = resize(sb[T:-Tb, -Sr:], Sr, INNER)
mid = np.concatenate([sl, np.tile(bg, (INNER, BW-S-Sr, 1)), sr], 1)
fb = np.concatenate([tb, mid, bb], 0)
diff = np.abs(fb - bg).max(2)
a = np.clip((diff - 12) / 22, 0, 1)
# aro sólido
ox0, oy0, ox1, oy1 = ml0, mt0, BW - (sb.shape[1]-mr1), BH - (sb.shape[0]-mb1)
ring = np.zeros((BH, BW), np.float32)
cv2.rectangle(ring, (ox0, oy0), (ox1, oy1), 1, -1)
cv2.rectangle(ring, (S, T), (BW-Sr-1, BH-Tb-1), 0, -1)
a = np.maximum(a, ring)
a[T:BH-Tb, S:BW-Sr] = 0
a = np.clip(a, 0, 1)
c = np.where(a[..., None] > 0.02, (fb - bg*(1-a[..., None])) / np.maximum(a[..., None], 0.02), 0)
rgba = np.dstack([np.clip(c, 0, 255), a*255]).astype(np.uint8)
Image.fromarray(rgba, 'RGBA').save('/home/claude/gen/frame_bar.png')
print('BH', BH, 'inner', T, BH-Tb, 'sides', S, BW-Sr)
