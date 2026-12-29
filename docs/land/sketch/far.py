import numpy as np
from scipy.ndimage import gaussian_filter as g,label
N=560;PX=25
R=lambda n,k,N=560:np.fromfile(f'{n}-{k}.f','f4').reshape(N,N).astype(float)
def noise(seed,s,N=560):
  q=g(np.random.default_rng(seed).standard_normal((N,N)),s,mode='wrap');return q/q.std()
def world(s):
  w={k:R(f'far{s}',k) for k in('low','near','plain','height','burnt','grown','rock')}
  low=w['low'];low=(low-low.min())/(low.max()-low.min())
  # smaller basins, then uneven shores; both fade out near ranges
  keep=1-np.clip(w['near'],0,1)
  low=low+.10*noise(s+5,1100/PX)*keep+.022*noise(s+6,170/PX)*keep
  low+=np.clip(w['plain']-4,0,None)*.02
  low=(low-low.min())/(np.quantile(low,.995)-low.min());low=low.clip(0,1)
  I=slice(40,520)
  lev=np.quantile(low[I,I],.05);water=low<=lev
  rank=np.searchsorted(np.sort(low[I,I].ravel()),low)/480**2
  H=g(w['plain'],1)+60*low;gy,gx=np.gradient(H,PX);slope=np.hypot(gx,gy)
  hollow=np.clip((g(H,350/PX)-H)/8,-1,1);shade=np.clip(-gx/.12,-1,1);steep=np.clip((slope-.12)/.25,0,1)
  shore=1-np.clip((low-lev)/.05,0,1)
  veg=.55*(1-rank)+.22*hollow+.13*shade-.35*steep+.05*shore
  w.update(L=low,lev=lev,water=water,H=H,veg=veg,I=I);return w
if __name__=='__main__':
  W={s:world(s) for s in(12345,1,2,3)}
  pool=np.sort(np.concatenate([w['veg'][w['I'],w['I']][~w['water'][w['I'],w['I']]] for w in W.values()]))
  np.save('pool.npy',pool[::50])
  for s,w in W.items():
    I=w['I'];wa=w['water'][I,I];c=np.searchsorted(pool,w['veg'][I,I])/len(pool);l,n=label(wa);z=np.bincount(l.ravel())[1:]*PX*PX/1e6
    print(s,'water %.3f'%wa.mean(),'lakes>1ha',(z>.01).sum(),'largest km2',np.sort(z)[::-1][:4].round(2),'forest %.2f meadow %.2f drygrass %.2f bare %.2f'%tuple(((c>=a)&(c<b)&~wa).sum()/(~wa).sum() for a,b in((.9,2),(.75,.9),(.4,.75),(-1,.4))),
     'crater green share',round(float((w['grown'][I,I]>.3).mean()),3),'burnt',round(float((w['burnt'][I,I]>.3).mean()),3))
