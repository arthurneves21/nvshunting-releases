import numpy as np, cv2, math, random
from PIL import Image
rng=np.random.default_rng(7); random.seed(7)
W,H=760,1440            # 2x do app (380x720)
def noise(w,h,scale,oct=5):
    acc=np.zeros((h,w),np.float32); amp=1; tot=0
    for o in range(oct):
        s=max(2,int(scale/(2**o)))
        g=rng.random((h//s+2,w//s+2)).astype(np.float32)
        acc+=amp*cv2.resize(g,(w,h),interpolation=cv2.INTER_CUBIC)[:h,:w]; tot+=amp; amp*=0.55
    return acc/tot
def parchment(w,h,seed_dark=1.0):
    n=noise(w,h,180); n2=noise(w,h,40,3)
    base=np.array([200,130,50],np.float32)/255     # dourado-pergaminho
    dark=np.array([105,52,14],np.float32)/255
    light=np.array([232,176,92],np.float32)/255
    t=np.clip((n-0.5)*1.8+0.5,0,1)[...,None]
    img=light*(1-t)+base*t
    img=img*(0.88+0.24*n2[...,None])
    blot=np.clip((noise(w,h,260,3)-0.62)*3.5,0,1)[...,None]
    img=img*(1-blot*0.45)+dark*blot*0.45
    img=(np.clip(img,0,1)*255).astype(np.uint8)
    # fibras e riscos
    ov=np.zeros((h,w),np.uint8)
    for _ in range(int(w*h/2600)):
        x,y=rng.integers(0,w),rng.integers(0,h); L=rng.integers(8,70); a=rng.random()*math.pi; c=rng.random()*0.6-0.3
        pts=[]
        for i in range(8):
            tt=i/7; aa=a+c*tt
            pts.append((int(x+math.cos(aa)*L*tt),int(y+math.sin(aa)*L*tt)))
        cv2.polylines(ov,[np.array(pts)],False,int(rng.integers(40,110)),1,cv2.LINE_AA)
    for _ in range(int(w*h/1800)):
        x,y=rng.integers(0,w),rng.integers(0,h); cv2.circle(ov,(int(x),int(y)),int(rng.integers(1,3)),int(rng.integers(60,140)),-1,cv2.LINE_AA)
    ovf=(ov.astype(np.float32)/255)[...,None]
    img=(img.astype(np.float32)*(1-ovf*0.55)+np.array([70,38,12],np.float32)*ovf*0.55).astype(np.uint8)
    return img
img=np.zeros((H,W,3),np.uint8)   # fundo preto
roll_h=92; sheet_x0,sheet_x1=44,W-44; sy0,sy1=roll_h-14,H-roll_h+14
sheet=parchment(W,H)
# máscara com bordas rasgadas/queimadas (lados)
mask=np.zeros((H,W),np.float32)
e1=noise(1,H,24,5)[:,0]; e2=noise(1,H,24,5)[:,0]
for y in range(sy0,sy1):
    l=int(sheet_x0+(e1[y]-0.5)*44); r=int(sheet_x1+(e2[y]-0.5)*44)
    mask[y,l:r]=1
mask=cv2.GaussianBlur(mask,(3,3),0)
# queimado: escurece perto da borda
dist=cv2.distanceTransform((mask>0.5).astype(np.uint8),cv2.DIST_L2,5)
burn=np.clip(1-dist/60,0,1)**1.4
bn=noise(W,H,30,3); burn=np.clip(burn*(0.55+0.9*bn),0,1)[...,None]
sheetb=sheet.astype(np.float32)*(1-burn*0.85)+np.array([40,18,4],np.float32)*burn*0.85
# vinheta interna suave
yy,xx=np.mgrid[0:H,0:W]; vig=((xx-W/2)/(W/2))**2*0.25+((yy-H/2)/(H/2))**2*0.18
sheetb*=(1-np.clip(vig,0,0.35))[...,None]
m3=mask[...,None]
img=(img*(1-m3)+sheetb*m3).astype(np.uint8)
# rolos em cima e embaixo
def roll(yc):
    rh=roll_h; x0,x1=14,W-14
    tex=parchment(W,rh).astype(np.float32)
    shade=np.array([0.35,0.55,0.85,1.05,1.12,1.0,0.8,0.55,0.32],np.float32)
    sh=cv2.resize(shade[:,None],(1,rh),interpolation=cv2.INTER_CUBIC)[:,0]
    t2=tex*sh[:,None,None]
    m=np.zeros((rh,W),np.float32)
    ee=noise(1,rh,10,2)[:,0]; ee2=noise(1,rh,10,2)[:,0]
    for y in range(rh):
        cv=abs(y-rh/2)/(rh/2)
        l=int(x0+cv*cv*6+(ee[y]-0.5)*14); r=int(x1-cv*cv*6+(ee2[y]-0.5)*14); m[y,l:r]=1
    d=cv2.distanceTransform((m>0.5).astype(np.uint8),cv2.DIST_L2,5)
    b=(np.clip(1-d/22,0,1)**1.2)[...,None]
    t2=t2*(1-b*0.8)+np.array([35,15,3],np.float32)*b*0.8
    # sombra de onde o papel entra no rolo
    y0=yc-rh//2
    reg=img[y0:y0+rh].astype(np.float32); mm=m[...,None]
    img[y0:y0+rh]=np.clip(reg*(1-mm)+t2*mm,0,255).astype(np.uint8)
roll(roll_h//2+2); roll(H-roll_h//2-2)
cv2.imwrite('/home/claude/design/scroll/scroll_bg.png',img[...,::-1])
print('ok')
