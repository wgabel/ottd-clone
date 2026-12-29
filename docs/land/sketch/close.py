from pic import *
from PIL import ImageDraw
from scipy.ndimage import map_coordinates as mc
pool=np.load('pool.npy');W=world(12345);CF=cof({**W,'grown':W['grown']*0},pool);X,Y=map(float,open('at.txt').read().split())
Hs=g(W['H'],1.6);GY,GX=np.gradient(Hs,PX)
def tex(n,px,big,N,ox,oy):
  im=np.asarray(Image.open(T+n+'.webp').convert('RGB'),float);im=im/im.mean((0,1))
  k=max(1,round(px/(big/512)));q=np.stack([g(im[...,a],k/2,mode='wrap') for a in range(3)],-1)
  u=((ox+np.arange(N)*px)/big*512).astype(int)%512;v=((oy+np.arange(N)*px)/big*512).astype(int)%512
  return q[v][:,u]
def render(name,size,N=900,sun=True,far=False):
  px=size/N;x=X-size/2+(np.arange(N)+.5)*px;y=Y+size/2-(np.arange(N)+.5)*px
  A,B=np.meshgrid((7000-y)/25-.5,(x+7000)/25-.5,indexing='ij');S=lambda q,o=3:mc(q,[A,B],order=o,mode='nearest')
  c0=S(CF);grown=R(name,'grown',N);c=c0+.12*grown*np.clip((c0-.68)/.12,0,1)
  # direction downhill
  dx,dy=-S(GX,1),-S(GY,1);l=np.hypot(dx,dy)+1e-6;dx/=l;dy/=l
  wx=np.tile(x,(N,1));wy=np.tile(y[:,None],(1,N))
  def field(seed,s):  # world-fixed noise, cells of s metres
    n=512;q=noise(seed,2.2,n);return lambda a,b:mc(q,[(b/s*2.2)%n,(a/s*2.2)%n],order=1,mode='grid-wrap')
  def streak(seed,s,length,steps=9):
    f=field(seed,s);I,J=np.mgrid[0:N,0:N].astype(float);tot=0
    for way in(1,-1):
      a,b=J.copy(),I.copy()
      for k in range(steps):
        tot=tot+f(X-size/2+a*px,Y+size/2-b*px)
        d1=mc(dx,[b,a],order=1,mode='nearest');d2=mc(dy,[b,a],order=1,mode='nearest');st=length/2/steps/px*way
        a+=d1*st;b+=d2*st
    return tot/tot.std()
  wide=streak(3,26,420);thin=streak(4,7,130);patch=field(5,60)(wx,wy);clump=field(6,22)(wx,wy)
  open_=1-np.clip((c-.88)/.1,0,1)
  cg=c+open_*(.085*wide+.045*thin+.03*patch)
  im=ramp(cg.clip(0,1))
  z=lambda a,b,cc:np.clip((cg-a)/(b-a),0,1)[...,None]
  big=max(120,px*190);t=lambda n:tex(n,px,big,N,X,Y)
  tx=t('marl')*(1-z(.2,.4,0))+t('loess')*z(.2,.4,0)*(1-z(.45,.65,0))+t('pasture')*z(.45,.65,0)*(1-z(.75,.9,0))+t('sage')*z(.75,.9,0)
  im=im*(1+(tx-1)*.75)
  f=forest(c+.022*clump+.02*wide)
  im=im*(1-.55*f[...,None])+WOOD*1.1*.55*f[...,None]
  r=np.clip((R(name,'rock',N)-.85)/.15,0,1)[...,None];im=im*(1-r)+np.array([132,118,112])*r
  h=g(R(name,'height',N),6/px if px<6 else .6);gy,gx=np.gradient(h,px);light=np.clip(1+1.7*gx,.55,1.3)
  im=im*light[...,None]
  lake=S(W['L'])<=W['lev'];im[lake]=(62,112,140)
  K=3 if px<2 else 2;pic=Image.fromarray(im.clip(0,255).astype('u1')).resize((N*K,N*K),Image.BICUBIC);d=ImageDraw.Draw(pic,'RGBA')
  rng=np.random.default_rng(9);cell=6.;m=int(size/cell);jj,ii=np.mgrid[0:m,0:m];tx_=(ii+rng.random((m,m)))*cell/px;ty_=(jj+rng.random((m,m)))*cell/px
  f=np.where(lake,0,f)
  F=f[ty_.astype(int).clip(0,N-1),tx_.astype(int).clip(0,N-1)];go=(rng.random((m,m))<F*.9)&(r[...,0][ty_.astype(int).clip(0,N-1),tx_.astype(int).clip(0,N-1)]<.5)
  T_=[(b,a,q) for a,b,q in zip(tx_[go],ty_[go],F[go])]
  R_=rng.random(len(T_));Q_=rng.random(len(T_))
  for (b,a,q),u in zip(T_,R_):
    s=(1.6+2.2*u+1.2*q)/px*K;d.ellipse((a*K+s*.5,b*K-s*.7,a*K+s*2.3,b*K+s*.8),fill=(25,28,30,95))
  for (b,a,q),u,v in zip(T_,R_,Q_):
    s=(1.6+2.2*u+1.2*q)/px*K;e=.75+.5*v;d.ellipse((a*K-s,b*K-s,a*K+s,b*K+s),fill=(int(48*e),int(64*e),int(36*e),255));d.ellipse((a*K-s*.75,b*K-s*.6,a*K+s*.15,b*K+s*.3),fill=(int(72*e),int(88*e),int(48*e),255))
  pic.resize((960,960),Image.LANCZOS).save(f'{name}.png');print(name,'trees',len(T_),'c range',np.quantile(c,[.02,.5,.98]).round(2))
import sys;render(*(('mid',3000) if sys.argv[1]=='mid' else ('close',700)))
