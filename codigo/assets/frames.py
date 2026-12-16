import numpy as np, cv2
from PIL import Image, ImageFilter
ref = np.asarray(Image.open('/mnt/user-data/uploads/1b88aef0-image.jpg').convert('RGB')).astype(np.float32)

def resize(a, w, h): return cv2.resize(a, (max(1,w), max(1,h)), interpolation=cv2.INTER_AREA if (w < a.shape[1] or h < a.shape[0]) else cv2.INTER_CUBIC)

def hslice(band, W, cl, cr, c0, c1):
    """band: rows; keep left cl cols, right cr cols, center [c0:c1] fixed; stretch the two gaps"""
    L = band[:, :cl]; R = band[:, band.shape[1]-cr:]; C = band[:, c0:c1]
    gap = W - cl - cr - C.shape[1]; g1 = gap // 2; g2 = gap - g1
    A = resize(band[:, cl:c0], g1, band.shape[0]); B = resize(band[:, c1:band.shape[1]-cr], g2, band.shape[0])
    return np.concatenate([L, A, C, B, R], 1)

def smoke(W, H, seed, base=(19,18,24)):
    rng = np.random.default_rng(seed)
    def noise(sc):
        n = rng.random((H//sc+3, W//sc+3)).astype(np.float32)
        return cv2.resize(n, (W+sc*3, H+sc*3), interpolation=cv2.INTER_CUBIC)[:H, :W]
    f = sum(noise(s)*w for s, w in [(64,.5),(32,.25),(16,.15),(8,.1)])
    f = (f - f.min())/(f.max()-f.min())
    g = sum(noise(s)*w for s, w in [(90,.6),(40,.3),(12,.1)]); g = (g-g.min())/(g.max()-g.min())
    out = np.zeros((H, W, 3), np.float32) + np.array(base, np.float32)
    out += (f[..., None]-0.5) * 10
    green = np.clip((g-0.62)/0.38, 0, 1)**1.6; purple = np.clip((0.38-g)/0.38, 0, 1)**1.8
    out += green[..., None]*np.array([8, 30, 16]) + purple[..., None]*np.array([22, 8, 30])
    # vinheta
    yy, xx = np.mgrid[0:H, 0:W]; d = np.sqrt(((xx-W/2)/(W/2))**2 + ((yy-H/2)/(H/2))**2)
    out *= (1 - 0.35*np.clip(d-0.5, 0, 1))[..., None]
    return out

# ---------- janela: ref x 22..452, y 14..750 ----------
win = ref[14:750, 22:452]           # 736 x 430
W, H = 380, 784
cs = 74                              # canto
cx0, cx1 = 236-22-44, 236-22+44     # ornamento do meio (ref x ~192..280)
top = hslice(win[:cs], W, cs, cs, cx0, cx1)
bot = hslice(win[-cs:], W, cs, cs, cx0, cx1)
midL = resize(win[cs:-cs, :cs], cs, H-2*cs); midR = resize(win[cs:-cs, -cs:], cs, H-2*cs)
mid = np.concatenate([midL, np.zeros((H-2*cs, W-2*cs, 3), np.float32), midR], 1)
fr = np.concatenate([top, mid, bot], 0)
# apaga o miolo (texto/painéis da referência) e põe fumaça
inner = smoke(W, H, 7)
m = np.zeros((H, W), np.float32)
cv2.rectangle(m, (17, 35), (W-18, H-33), 1, -1)
# rodapé tinha texto: apaga a faixa entre os cantos de baixo
m = cv2.GaussianBlur(m, (7, 7), 2)
fr = fr*(1-m[..., None]) + inner*m[..., None]
# sombra interna junto da moldura
sh = np.zeros((H, W), np.float32); cv2.rectangle(sh, (17, 35), (W-18, H-33), 1, 3)
sh = cv2.GaussianBlur(sh, (0, 0), 5); fr *= (1 - 0.5*np.clip(sh*2.5, 0, 1))[..., None]
Image.fromarray(np.clip(fr, 0, 255).astype(np.uint8)).save('/home/claude/gen/frame_win.png')

# ---------- régua: ref x 462..1330, y 316..440 ----------
bar = ref[316:440, 462:1330]        # 124 x 868
BW, BH = 840, 90
k = 0.8
sb = resize(bar, int(bar.shape[1]*k), int(bar.shape[0]*k))   # 99 x 694
csb = 40
bcx = int((896-462)*k)              # ornamento do meio (ref x ~896)
band_t = sb[:30]; band_b = sb[-30:]
tb = hslice(band_t, BW, csb, csb, bcx-26, bcx+26); bb = hslice(band_b, BW, csb, csb, bcx-26, bcx+26)
side_l = resize(sb[30:-30, :csb], csb, BH-60); side_r = resize(sb[30:-30, -csb:], csb, BH-60)
midb = np.concatenate([side_l, np.zeros((BH-60, BW-2*csb, 3), np.float32), side_r], 1)
fb = np.concatenate([tb, midb, bb], 0)
# alfa: só a moldura (metal + brilhos); dentro e fora transparentes
lum = fb.max(2)
bgc = 22.0
alpha = np.clip((lum - bgc - 3)/30, 0, 1)
# miolo transparente
im = np.zeros((BH, BW), np.float32); cv2.rectangle(im, (16, 20), (BW-17, BH-21), 1, -1)
# metal do aro é escuro: preenche um anel sólido onde está o aro
ring = np.zeros((BH, BW), np.float32)
Image.fromarray(np.clip(fb, 0, 255).astype(np.uint8)).save('/home/claude/gen/bar_rgb.png')
np.save('/home/claude/gen/bar_alpha.npy', alpha)
print(fr.shape, fb.shape)
