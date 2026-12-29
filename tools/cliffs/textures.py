"""Writes soft, nearly neutral variants of the rock textures of the land. The color of each rock multiplies them."""
from PIL import Image
import numpy as np, os
G=os.path.dirname(os.path.abspath(__file__))+"/../../src/Transport.Client.Godot/"; T,TO=G+"terrain/",G+"cliffs/"
def wide(a,s):   # blur that wraps around, so tiles still fit together
    f=np.fft.fftfreq(a.shape[0]); g=np.exp(-2*(np.pi*s)**2*(f[:,None]**2+f[None]**2)); return np.real(np.fft.ifft2(np.fft.fft2(a)*g))
for name,spread in (("limestone",.075),("slate",.085),("basalt",.08),("oxide",.08)):
    a=np.asarray(Image.open(T+name+".webp").convert("RGBA")).astype(float)/255; t=np.asarray(Image.open(T+name+"-tilt.webp").convert("RGB")).astype(float)/255
    tone=a[...,:3]@[.3,.6,.1]; soft=tone-wide(tone,70)*.7; soft=(soft-soft.mean())/soft.std()
    soft=np.where(soft<0,-np.abs(soft)**.9,soft)
    hue=a[...,:3]/tone[...,None]; hue/=hue.mean((0,1)); hue=1+(hue-1)*.3      # a little of the painted color stays
    c=np.clip((.8+np.clip(soft,-3,2.2)*spread)[...,None]*hue,0,1); Image.fromarray((c*255+.5).astype("uint8")).save(TO+name+"-soft.webp",quality=88,method=6)
    x,y=(t[...,0]*2-1)*.55,(t[...,1]*2-1)*.55; z=np.sqrt(np.clip(1-x*x-y*y,.05,1)); Image.fromarray((np.stack([x,y,z],-1)*127.5+128).clip(0,255).astype("uint8")).save(TO+name+"-soft-normal.webp",quality=88,method=6)
    print(name,c.mean((0,1)).round(2),c.std().round(3))
