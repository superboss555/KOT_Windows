from PIL import Image, ImageDraw as D, ImageFont as F, ImageFilter as B
import random as R, math as M
from pathlib import Path
import os
W,H=2560,1440
out=Path(__file__).resolve().parent

def rgb(h): return tuple(bytes.fromhex(h))
def mix(a,b,t): return tuple(round(x+(y-x)*t) for x,y in zip(a,b))
def tone(a,f):return tuple(round(x*f) for x in a)
def rgba(a,n):return (*a,n)
params={
'dawn':('102f72','4a78b9','fba993','fff0a7','22244a','3f5485','ff71b2','6ef1ff','ffdf65','01: CREPUSCULE'),
'day':('fbf346','fafa5a','baffef','faffb5','11254a','1e6684','ed385f','45e4fe','f6f949','02: SOLAR'),
'dusk':('2c164b','a32e75','ff825b','ffcf92','2b123c','562c65','ff51aa','ad84fd','ffc767','03: AFTERGLOW'),
'night':('0a122d','261253','63318c','b5efff','091639','25174c','ff41b8','34d5ff','eafc4e','04: NEON')}
def font(size,bold=False):
 return F.truetype(r'C:\Windows\Fonts\consola'+('b' if bold else '')+'.ttf',size)
def scene(name,P):
 top,mid,low,solar,f0,f1,neon,blue,gold=map(rgb,P[:9])
 rng=R.Random(19721); air=Image.new('RGB',(W,H)); dr=D.Draw(air)
 for y in range(H):
  k=y/960
  c=mix(top,mid,min(k/.58,1)) if k<.58 else mix(mid,low,min((k-.58)/.42,1))
  if y>960:c=mix(low,tone(f0,.49),min((y-960)/480,1)**.55)
  dr.line((0,y,W,y),fill=c)
 air=air.convert('RGBA')
 def layer(): return Image.new('RGBA',(W,H))
 # haze, celestial disc and luminous dust
 sky=layer(); s=D.Draw(sky)
 sunx,suny={'dawn':(-1000,700),'day':(1280,157),'dusk':(2040,627),'night':(2050,291)}[name]
 sr=139 if name in ('dawn','dusk') else 97
 s.ellipse((sunx-sr*2,suny-sr*2,sunx+sr*2,suny+sr*2),fill=rgba(solar,76 if name=='night' else 165))
 for j in range(37):
  x=rng.randrange(0,W); y=rng.randrange(470,965)
  ww=rng.randrange(60,570)
  s.ellipse((x,y,x+ww,y+rng.randrange(10,45)),fill=rgba(solar,rng.randrange(4,24)))
 air=Image.alpha_composite(air,sky.filter(B.GaussianBlur(47)))
 sky=layer();s=D.Draw(sky)
 s.ellipse((sunx-sr,suny-sr,sunx+sr,suny+sr),fill=rgba(solar,196 if name=='night' else 235))
 if name=='night':
  for i in range(14):
   yy=suny+rng.randint(-80,80);xx=sunx+rng.randint(-72,72);rr=rng.randint(4,15)
   s.ellipse((xx-rr,yy-rr,xx+rr,yy+rr),fill=rgba(top,29))
 else:
  for i in range(0,10):
   yy=suny+int(sr*.28)+i*9; hh=1+i//3
   edge=int(M.sqrt(max(0,sr**2-(yy-suny)**2)))
   s.rectangle((sunx-edge,yy,sunx+edge,yy+hh),fill=rgba(mid,90))
 air=Image.alpha_composite(air,sky)
 arch=layer();a=D.Draw(arch); lights=layer();L=D.Draw(lights);water=layer();q=D.Draw(water)
 def glow_line(pts,c,n=196,w=2):
  L.line(pts,fill=rgba(c,n),width=w)
 def building(x,y,ww,base,depth,style,br,idx):
  cut=max(8,int(ww*.15)); bw=x+ww; shift=round(ww*.45)
  c=mix(f0,f1,br); side=tone(c,.67); ed=mix(c,blue,.22)
  roof=[(x,base),(x,y+cut),(x+cut,y),(bw,y),(bw,base)]
  a.polygon([(bw,y),(bw+shift,y+cut),(bw+shift,base),(bw,base)],fill=rgba(side,255))
  a.polygon(roof,fill=rgba(c,255))
  a.line(roof[1:4],fill=rgba(ed,180),width=1+depth)
  if depth>0:
   a.line((bw,y,bw,base),fill=rgba(ed,100),width=1)
   if style%3==0:
    a.polygon([(x+ww*.27,y),(x+ww*.38,y-cut*1.55),(x+ww*.73,y-cut*1.55),(x+ww*.82,y)],fill=rgba(c,255))
    a.line((x+ww*.6,y-cut*1.55,x+ww*.6,y-cut*3.3),fill=rgba(ed,230),width=2)
    if name!='day':
     glow_line((x+ww*.6,y-cut*3.3,x+ww*.6,y-cut*3.3+4),neon,240,3)
   if style%4==1:
    a.rectangle((x+ww*.15,y+cut,bw-ww*.11,base),fill=rgba(mix(c,ed,.27),255))
   if depth>1 and style%2==0:
    for ii in range(1,4):
     line_x=x+ww*ii*.17
     a.line((line_x,y+cut+5,line_x,base),fill=rgba(ed,129),width=1)
   if depth==2 and ww>60:
    if style%2==0:
     cc=neon if idx%2 else blue
     glow_line([(x+cut,y+5),(bw-6,y+5),(bw-6,base-10)],cc,170 if name=='day' else 235,2)
    elif style%5==1:
     glow_line([(x+5,y+cut+18),(x+5,base-8)],gold,120 if name=='day' else 205,2)
  step=8+3*depth; sx=9+5*depth
  for yy in range(y+cut+10,base-14,step):
   for xx in range(x+5,bw-8,sx):
    r=rng.random()
    if depth==0 and r>.33:continue
    if depth>0 and r>.61:continue
    cc=rng.choice([blue,gold,neon,solar]) if name in ('night','dusk','dawn') else rng.choice([ed,blue,c,solar])
    # dark windows create facade rhythm; scattered rows glow in the three low-light scenes
    shine=(r<(.09 if name=='day' else .26))
    a.rectangle((xx,yy,min(xx+sx-4,bw-5),yy+max(1,step//4)),fill=rgba(cc if shine else tone(ed,.70),190))
    if shine and depth and name!='day':
     L.line((xx,yy,xx+sx-4,yy),fill=rgba(cc,62),width=2)
  if depth>1 and idx%3==1 and ww>58:
   st=['KOT','NEON','NOVA','GRID','夜'][idx%5]
   st=st if st!='夜' else 'IX'
   fs=font(max(15,min(23,ww//4)),True)
   yy=y+cut+46
   a.rectangle((x+5,yy-3,bw-4,yy+29),fill=rgba(tone(f0,.7),255))
   a.text((x+10,yy),st,font=fs,fill=rgba(neon if idx%2 else blue,240))
   if name!='day':L.text((x+10,yy),st,font=fs,fill=rgba(neon if idx%2 else blue,210))
  if depth>0:
   for j in range((8+depth*8)):
    rx=x+rng.randrange(max(ww,1)); yy=base+rng.randrange(8,120)
    q.line((rx,yy,rx+rng.randrange(4,36),yy),fill=rgba(rng.choice((neon,blue,solar,gold)),rng.randrange(18,100)),width=rng.randrange(1,4))
 # Distant low skyline left, aggregate layers with dense skyline on right.
 for dep,base in enumerate((1010,1045,1084)):
  geo=R.Random(400+dep); x=-30
  while x<W:
   ww=geo.randint(22+dep*16,55+dep*31); center=x+ww/2
   mass=max(.10,min(1,(center/W-.18)*1.6))
   v=(.62+geo.random()*.55)*(.45+.55*mass)
   hh=round((110+dep*85)*v+geo.randint(10,80+dep*20)*mass)
   if dep==2 and center>900 and (center<2180 or center>2450) and geo.random()<.35:hh+=geo.randint(110,275)
   building(x,base-hh,ww,base,dep,geo.randrange(30),.64-dep*.20+geo.random()*.16,geo.randrange(40))
   x+=int(ww*(.85 if dep<2 else 1.19))+geo.randrange(-8,19)
 # Distinctive three-tier communications tower in the middle-right.
 x,bw,base=1875,2015,1086
 roofsteps=[(x,base),(x,680),(x+15,661),(x+15,563),(x+35,543),(x+35,489),(x+68,463),(x+103,489),(x+103,557),(bw,610),(bw,base)]
 a.polygon(roofsteps,fill=rgba(f0,255))
 a.polygon([(x+82,476),(x+104,490),(x+105,558),(bw,610),(bw,base),(x+81,base)],fill=rgba(tone(f0,.68),255))
 a.line(roofsteps[1:-1],fill=rgba(mix(f1,blue,.48),220),width=3)
 a.line((x+68,463,x+68,389),fill=rgba(blue,210),width=3)
 for yy in range(601,base-8,12):
  for xx in range(x+17,bw-15,17):
   if rng.random()<.62:a.rectangle((xx,yy,xx+8,yy+3),fill=rgba(mix(gold,blue,rng.random()),rng.randrange(43,175)))
 for pos in (x+19,x+72,x+100):glow_line((pos,620,pos,base-27),neon if pos==x+72 else blue,218 if name!='day' else 148,2)
 for yy in (752,759,819):glow_line((x+1,yy,bw-2,yy),gold if yy==819 else blue,193,2)
 # Mist along waterfront and light trails around raised embankment.
 air=Image.alpha_composite(air,arch)
 air=Image.alpha_composite(air,water.filter(B.GaussianBlur(3.4)))
 air=Image.alpha_composite(air,lights.filter(B.GaussianBlur(11 if name!='day' else 5)))
 air=Image.alpha_composite(air,lights)
 fg=layer();g=D.Draw(fg)
 g.polygon([(0,1178),(487,1142),(1130,1118),(1280,1100),(1450,1100),(775,1175),(390,1291),(300,1440),(0,1440)],fill=rgba(tone(f0,.50),255))
 g.line([(0,1178),(487,1142),(1130,1118),(1280,1100),(1450,1100)],fill=rgba(blue,143),width=2)
 g.line([(0,1188),(552,1148),(1130,1121)],fill=rgba(neon,120),width=1)
 g.polygon([(2560,1129),(2153,1110),(1995,1105),(1976,1108),(2230,1155),(2494,1270),(2560,1370)],fill=rgba(tone(f0,.47),255))
 g.line([(2560,1131),(2153,1110),(2000,1107)],fill=rgba(neon,145),width=2)
 for x in range(25,610,93):
  y=int(1170-x*.048)
  g.line((x,y+4,x,y-30),fill=rgba(mix(f0,blue,.30),183),width=2)
 for j in range(105):
  xx=rng.randrange(380,W);yy=rng.randrange(1107,H)
  color=neon if j%3==0 else blue if j%3==1 else solar
  length=rng.randrange(3,68)
  g.line((xx,yy,xx+length,yy),fill=rgba(color,rng.randrange(10,42)),width=rng.choice([1,1,2]))
 air=Image.alpha_composite(air,fg)
 # Subtle edge falloff leaves shortcut space calm.
 shade=Image.new('RGBA',(W,H));v=D.Draw(shade)
 for x in range(780):v.line((x,0,x,H),fill=rgba(tone(top,.43),round((85 if name=='day' else 67)*(1-x/780)**2)))
 air=Image.alpha_composite(air,shade)
 return air.convert("RGB")
from cyber_lettering import terminal_signature as signature

def desert():
 rng=R.Random(497)
 img=Image.new('RGB',(W,H)); p=D.Draw(img)
 for y in range(H):
  p.line((0,y,W,y),fill=mix((59,158,208),(255,224,152),min(y/940,1)) if y<930 else mix((208,150,92),(88,51,63),(y-930)/510))
 for k in range(3):
  floor=940+k*36
  ridge=[(x,floor-120+k*30-int(80*M.sin(x/300+k)+rng.randrange(35))) for x in range(0,W+32,32)]
  p.polygon(ridge+[(W,floor),(0,floor)],fill=mix((122,140,165),(160,112,105),k/2))
 p.polygon([(0,990),(550,1004),(W,978),(W,H),(0,H)],fill=(185,125,72))
 for _ in range(3900):
  x=rng.randrange(W); y=rng.randrange(994,H); z=(y-925)//55
  p.line((x,y,x+rng.randrange(2,7+z*4),y-rng.randrange(1,3)),fill=rng.choice([(192,134,80),(166,110,69),(140,91,67),(202,143,78),(220,168,108)]))
 for x,y,h in [(285,989,255),(488,1003,170),(710,983,137),(1830,986,140),(2075,1005,255),(2320,994,218),(2440,987,111)]:
  p.polygon([(x-9,y),(x+11,y),(x+4,y-h),(x-4,y-h)],fill=(74,84,96))
  for step in range(3):
   a=step*M.tau/3+.22
   ex=x+M.sin(a)*h*.30;ey=y-h-M.cos(a)*h*.30
   p.polygon([(x-4,y-h),(x+5,y-h+4),(ex+4,ey),(ex,ey-11)],fill=(74,84,96))
  p.ellipse((x-12,y-h-12,x+12,y-h+12),fill=(248,196,90),outline=(71,79,94),width=4)
 for i,(x,y,w,h) in enumerate([(157,1136,244,112),(442,1065,174,82),(568,1235,259,108),(1681,1140,230,104),(2025,1170,286,119),(2310,1255,220,104)]):
  p.polygon([(x,y),(x+w,y),(x+w+132,y+68),(x+77,y+60)],fill=(113,75,69))
  p.rectangle((x,y-h,x+w,y),fill=(48,59,70))
  p.polygon([(x,y-h),(x+27,y-h-22),(x+w+29,y-h-22),(x+w,y-h)],fill=(239,192,120))
  p.polygon([(x+w,y-h),(x+w+29,y-h-22),(x+w+29,y-21),(x+w,y)],fill=(32,46,61))
  for xx in range(x+8,x+w-14,13):p.line((xx,y-h+3,xx,y-5),fill=(70,84,88),width=2)
  p.rectangle((x+13,y-h+19,x+w-14,y-h+23),fill=(64,220,236))
  p.rectangle((x+w-65,y-51,x+w-23,y-7),fill=(22,38,56))
  p.text((x+28,y-h+30),('RELAY 06','BADLANDS','DUST CAMP')[i%3],font=font(20,True),fill=(255,224,105))
 return img

def finish_public(export=None):
 import sys
 import numpy as np
 from PIL import ImageDraw, ImageFilter
 global out
 out=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else Path(__file__).resolve().parent.parent/'assets'/'neon-public'
 for name in ('underlay','lockscreen-ring','static','stars'):(out/name).mkdir(exist_ok=True,parents=True)
 board=Image.new('RGB',(1280,720))
 xx,yy=np.meshgrid(np.arange(W,dtype='float32')-W//2,np.arange(H,dtype='float32')-H//2)
 rad=np.hypot(xx,yy)
 ring=round(.274*H)
 for i,(name,P) in enumerate(params.items()):
  shape=scene(name,P) if name!='day' else desert()
  if name!='day':
   positions=[]
   rng=R.Random(5071+i)
   p=D.Draw(shape)
   for j in range((43,0,52,93)[i]):
    x,y=rng.randrange(40,W-40),rng.randrange(34,424)
    if (name=='night' and (x-2050)**2+(y-291)**2<139**2) or (name=='dusk' and (x-2040)**2+(y-627)**2<154**2):continue
    r=rng.choice([1,2,2,3]); positions.append(f'{x} {y} {r}')
    p.ellipse((x-r,y-r,x+r,y+r),fill=(184,218,243) if r==1 else (217,238,255))
  else: positions=[]
  if not export:(out/'stars'/f'{name}.txt').write_text('\n'.join(positions),encoding='ascii')
  tone0=(22,21,52) if name!='day' else (28,35,57)
  ink=Image.new('RGB',(W,H),tone0)
  alpha=np.clip((ring+18-rad)/44,0,1)**.86*.88
  if export:
   ink.putalpha(Image.fromarray(np.uint8(alpha*255)))
   export(out,name,shape,ink)
   continue
  shape=Image.composite(ink,shape,Image.fromarray(np.uint8(alpha*255)))
  shape=signature(shape,name).convert("RGB")
  shape.save(out/'underlay'/f'{name}.jpg',quality=94,optimize=True)
  with Image.open(out/'foreground'/f'{name}.png') as cat:
   Image.alpha_composite(shape.convert('RGBA'),cat.convert('RGBA')).convert('RGB').save(out/f'{name}.jpg',quality=94,optimize=True)
   d=np.abs(rad-ring)
   a,b=map(rgb,[('44d9ff','aa79ff'),('5fe1fb','c580ee'),('ae75ff','ff6bb2'),('54cfff','d783ff')][i])
   t=np.clip(.5+xx[:,:,None]/(2*ring),0,1)
   glow=np.asarray(a)*(1-t)+np.asarray(b)*t
   opacity=np.clip(.26*np.exp(-.5*(d/5)**2)+.78*np.exp(-.5*(d/1.16)**2),0,.97)[:,:,None]
   ready=Image.fromarray((np.asarray(shape)*(1-opacity)+glow*opacity).astype('uint8'))
   ready=Image.alpha_composite(ready.convert('RGBA'),cat.convert('RGBA')).convert('RGB')
   ready.save(out/'lockscreen-ring'/f'{name}.jpg',quality=94,optimize=True)
   board.paste(ready.resize((640,360),Image.Resampling.LANCZOS),((i%2)*640,(i//2)*360))
 if len(sys.argv)>2: board.save(sys.argv[2],quality=93)
if __name__=='__main__':
 finish_public()
