from far import *
from PIL import Image
from scipy.ndimage import zoom
T='/home/user/ottd-clone/src/Transport.Client.Godot/terrain/'
def mean(n):return np.asarray(Image.open(T+n+'.webp').convert('RGB'),float).mean((0,1))
# bare soil, thin grass, dry grass, meadow
STOPS=[0,.22,.42,.62,.80,.93];COL=np.array([(150,118,96),(178,144,108),(196,160,100),(172,150,90),(138,134,74),(104,112,58)],float)
WOOD=np.array([46,62,34.])
def ramp(c):return np.stack([np.interp(c,STOPS,COL[:,k]) for k in range(3)],-1)
def forest(c):return np.interp(c,[.80,.86,.92,.97],[0,.08,.55,1])
def cof(w,pool):
  c=np.searchsorted(pool,w['veg'])/len(pool)
  # an overgrown crater is greener than its surroundings, but only where the land is not barren
  return c+.12*w['grown']*np.clip((c-.68)/.12,0,1)
def paint(w,c,px,sub,extra=1):
  f=forest(c)[...,None];im=ramp(c)*(1-f)+WOOD*f
  r=np.clip((w['rock']-.85)/.15,0,1)[...,None];im=im*(1-r)+np.array([128,116,112])*r
  h=g(w['height'],.6);gy,gx=np.gradient(h,px);im=im*np.clip(1+1.5*gx,.55,1.3)[...,None]
  im[w['water']]=(62,112,140);return im.clip(0,255)
if __name__=='__main__':
  pool=np.load('pool.npy')
  for s in(12345,1,2,3):
    w=world(s);c=cof(w,pool);I=w['I']
    Image.fromarray(paint(w,c,PX,0)[I,I].astype('u1')).resize((960,960),Image.LANCZOS).save(f'far{s}.png')
