import numpy as np, cv2
from PIL import Image
src=open('/home/claude/design/scroll/gen.py').read().split('img=np.zeros')[0]
exec(src)
K=2; W=380*K; H=1500*K
sheet=parchment(W,H).astype(np.float32)
mask=np.zeros((H,W),np.float32)
e1=noise(1,H,20,5)[:,0]; e2=noise(1,H,20,5)[:,0]
for y in range(H):
    l=int(7*K+(e1[y]-0.5)*9*K); r=int(W-7*K+(e2[y]-0.5)*9*K); mask[y,max(0,l):min(W,r)]=1
dist=cv2.distanceTransform((mask>0.5).astype(np.uint8),cv2.DIST_L2,5)
burn=np.clip(1-dist/(11*K),0,1)**1.3; bn=noise(W,H,30,3); burn=np.clip(burn*(0.55+0.9*bn),0,1)[...,None]
sheet=sheet*(1-burn*0.85)+np.array([40,18,4],np.float32)*burn*0.85
img=np.zeros((H,W,3),np.float32)+np.array([10,8,6],np.float32)
m3=cv2.GaussianBlur(mask,(3,3),0)[...,None]
img=img*(1-m3)+sheet*m3
Image.fromarray(np.clip(img,0,255).astype(np.uint8)).resize((380,1500),Image.LANCZOS).save('/home/claude/design/scroll/paper.png')
# rolo (com alfa)
rh=34*K
tex=parchment(W,rh).astype(np.float32)
shade=np.array([0.35,0.55,0.85,1.05,1.12,1.0,0.8,0.55,0.32],np.float32)
sh=cv2.resize(shade[:,None],(1,rh),interpolation=cv2.INTER_CUBIC)[:,0]
t2=tex*sh[:,None,None]
m=np.zeros((rh,W),np.float32); ee=noise(1,rh,10,2)[:,0]; ee2=noise(1,rh,10,2)[:,0]
for y in range(rh):
    cv=abs(y-rh/2)/(rh/2); l=int(1*K+cv*cv*5*K+(ee[y]-0.5)*5*K); r=int(W-1*K-cv*cv*5*K-(ee2[y]-0.5)*5*K); m[y,max(0,l):min(W,r)]=1
d=cv2.distanceTransform((m>0.5).astype(np.uint8),cv2.DIST_L2,5); b=(np.clip(1-d/(10*K),0,1)**1.2)[...,None]
t2=t2*(1-b*0.8)+np.array([35,15,3],np.float32)*b*0.8
a=(cv2.GaussianBlur(m,(3,3),0)*255)
rgba=np.dstack([np.clip(t2,0,255),a]).astype(np.uint8)
Image.fromarray(rgba,'RGBA').resize((380,34),Image.LANCZOS).save('/home/claude/design/scroll/roll.png')
print('ok')
