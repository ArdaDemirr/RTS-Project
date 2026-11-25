import json
FPS=60
def F(t): return round(t*FPS)
B=60/140
down=[round(i*4*B,4) for i in range(53)]
shots=[]  # (t, kind, take, trim, opts)
def S(t,take,trim,**o): shots.append(dict(t=t,type='clip',src=f'v2/{take}.mp4',trimIn=trim,id=f'{take}@{t:.2f}',**o))
# cold open
S(0,'C1',2.0,drift=.06,fadeInSec=.7,ga=-30); S(1.7143,'C2',3.0,drift=.05,ga=-30)
shots.append(dict(t=3.4286,type='logo',id='LOGO',transition='flash',transitionDur=.16,ga=-99))
for t,k,tr in [(5.1429,'E1',1.0),(6.8571,'E2',2.0),(8.5714,'E3',3.2),(10.2857,'E4',2.5),(12.0,'E5',1.5),(13.7143,'E6',1.5),(15.4286,'E4',5.5),(17.1429,'E2',5.0)]:
    S(t,k,tr)
for t,k,tr in [(18.8571,'A1',2.0),(20.5714,'A2',1.0),(22.2857,'A3',2.0),(24.0,'A4',2.5),(25.7143,'A5',2.6),(26.5714,'A2',3.5),(27.4286,'A1',5.0),(28.2857,'A5',3.8),(29.1429,'A3',5.5),(30.0,'A4',4.5),(30.8571,'A2',5.5),(31.7143,'A5',4.8)]:
    S(t,k,tr)
for t,k,tr in [(32.5714,'W2',5.8),(34.2857,'W3',1.0),(36.0,'W1',2.5),(36.8571,'W4',1.5),(37.7143,'W3',4.5),(38.5714,'W2',1.0),(39.4286,'W1',4.5),(40.2857,'W4',4.5),(41.1429,'W3',6.0),(42.0,'W2',2.8),(42.8571,'W4',6.0),(43.7143,'W3',6.5)]:
    S(t,k,tr)
# AI segment with punches
s_ = 1.04*1.4
def pt(sc,T,p):  # point mapping with base 1.04
    return (960+sc*(p[0]-960)+T[0], 540+sc*(p[1]-540)+T[1])
cardT=(-437,246)
S(44.5714,'I1',4.3,drift=0,ga=-30,punch=[dict(t=0,scale=1.4,x=cardT[0],y=cardT[1])])
S(46.2857,'I1',7.2,drift=0,ga=-30,punch=[dict(t=0,scale=1.4,x=cardT[0],y=cardT[1])])
unitsT=(499,-281)
S(48.0,'I2',0.3,drift=0,ga=-30,punch=[dict(t=0,scale=1.5,x=unitsT[0],y=unitsT[1])])
S(49.7143,'I2',2.3,drift=0,ga=-30,punch=[dict(t=0,scale=1.5,x=unitsT[0],y=unitsT[1])])
S(51.4286,'I3',1.3,drift=0,ga=-30,punch=[dict(t=0,scale=1.5,y=-150)])
S(52.2857,'I3',2.6,drift=0,ga=-30,punch=[dict(t=0,scale=1.5,y=-150)])
S(53.1429,'A2',4.0); S(53.5714,'A5',3.3); S(54.0,'C2',6.5,ga=-30)
shots.append(dict(t=54.4286,type='black',id='VACUUM'))
# DROP
drop=[(54.8571,'B1',5.0,{}),(55.7143,'B7',0.8,{}),(56.5714,'B2',2.0,{}),(57.4286,'B6',1.0,{}),(58.2857,'B2',5.6,dict(speed=.5)),(60.0,'B3',0.2,dict(speed=.5)),(60.8571,'B4',5.0,{}),
(61.7143,'B8',3.0,{}),(62.1429,'B7',5.0,{}),(62.5714,'B6',3.0,{}),(63.0,'B1',7.0,{}),(63.4286,'B5',1.743,dict(speed=.5,shake=dict(at=1.714,dur=.5,amp=24))),
(65.5714,'B7',7.0,{}),(66.0,'B2',7.0,{}),(66.4286,'B4',6.3,{}),(66.8571,'B6',6.0,{}),(67.2857,'B1',6.2,{}),(67.7143,'B8',5.0,{}),(68.1429,'B7',2.0,{}),(68.5714,'B9',1.0,{}),
(69.0,'A5',3.4,{}),(69.4286,'B2',3.2,{}),(69.8571,'B6',4.5,{}),(70.2857,'B7',3.8,{}),(70.7143,'B1',4.5,{}),(71.1429,'B8',6.0,{}),(71.5714,'B9',3.0,{})]
clim=[(72.0,'B1',7.8),(72.4286,'B2',7.0),(72.8571,'B7',6.5),(73.2857,'B6',6.5),(73.7143,'A2',2.0),(74.1429,'B7',0.4),(74.5714,'B4',7.0),(75.0,'B8',6.5),(75.4286,'B5',2.55)]
e8=[('B7',3.5),('B6',2.0),('B2',4.8),('B1',5.5),('B8',4.0),('B7',7.5),('B6',5.0),('B2',6.5),('B4',4.5),('B7',1.5),('B1',6.5),('B8',2.5),('B2',0.5),('B7',5.2),('B9',2.2)]
for t,k,tr,o in drop: S(t,k,tr,ga=-17,**o)
for t,k,tr in clim: S(t,k,tr,ga=-17)
for i,(k,tr) in enumerate(e8): S(round(75.6429+i*0.2143,4),k,tr,ga=-18)
for t,k,tr,o in [(78.8571,'V1',5.5,{}),(79.7143,'V3',1.0,{}),(80.5714,'V1',7.0,{}),(81.4286,'V3',5.0,{})]: S(t,k,tr,ga=-24,**o)
S(82.2857,'V2',6.0,drift=0,ga=-30,punch=[dict(t=0,scale=1.45,y=40)])
S(84.0,'V3',6.2,whiteout=dict(at=1.2857,dur=.4286),ga=-24)
shots.append(dict(t=85.7143,type='end',id='END',plate=dict(src='v2/P1.mp4',trimIn=2.0),flashIn=.5,fadeOutSec=1.4,drift=.05,
  end=dict(tagline='A TOY SOLDIER WAR',ctaAt=103)))
# first drop hit
for s in shots:
    if s['id'].startswith('B1@54.86'): s['transition']='flash'; s['transitionDur']=.2; s['shake']=dict(at=0,dur=.4,amp=30); s['punch']=[dict(t=0,scale=1.18),dict(t=.35,scale=1.0)]
    elif 54.8<s['t']<78.86 and any(abs(s['t']-d)<0.01 for d in down) and 'shake' not in s and not s['id'].startswith('B1@54'):
        s['shake']=dict(at=0,dur=.28,amp=26 if s['t']>=72 else 16); s['punch']=[dict(t=0,scale=1.1),dict(t=.26,scale=1.0)]
shots.sort(key=lambda s:s['t'])
segs=[]
for i,s in enumerate(shots):
    nxt=shots[i+1]['t'] if i+1<len(shots) else 90.0
    d=dict(s); d.pop('t')
    d['duration']=(F(nxt)-F(s['t']))/FPS
    assert d['duration']>0,s
    segs.append(d)
assert F(shots[0]['t'])==0
total=sum(round(s['duration']*FPS) for s in segs); print('segments',len(segs),'frames',total)
# overlays
lx,ly=pt(1.04*1.4,cardT,(1450,193))
ov=[
 dict(id='t-build',t=8.5714,dur=3.4286,title=dict(text='BUILD YOUR TOY EMPIRE',position='lower',accentWords=[3],fontSize=92)),
 dict(id='t-army',t=22.2857,dur=3.4286,title=dict(text='COMMAND A LIVING ARMY',position='lower',accentWords=[3],fontSize=92)),
 dict(id='t-wall',t=34.2857,dur=3.4286,title=dict(text='DEFEND YOUR WALLS',position='lower',accentWords=[2],fontSize=100)),
 dict(id='t-rival',t=41.1429,dur=3.4286,title=dict(text='OUTTHINK YOUR RIVAL',position='lower',accentWords=[1],fontSize=100)),
 dict(id='t-ai1',t=44.5714,dur=3.4286,title=dict(text='AN AI COMMANDER AT YOUR SIDE',position='lower',left=True,fontSize=80,accentWords=[1],delaySec=.5)),
 dict(id='callout',t=44.5714,dur=3.2,callout=dict(target=dict(x=round(lx-70),y=round(ly-14),w=140,h=30),label='Laya · 0.1 s',sub='Fast decision layer',side='left',delaySec=.35)),
 dict(id='t-ai2',t=48.0,dur=3.4286,title=dict(text='DECIDES IN 0.1 SECONDS',position='lower',left=True,fontSize=80,accentWords=[2,3],delaySec=.1)),
 dict(id='t-ai3',t=51.4286,dur=1.7143,title=dict(text='TEACH IT YOUR STRATEGY',position='lower',left=True,fontSize=72,accentWords=[2],delaySec=.05)),
 dict(id='t-conquer',t=83.8,dur=1.6,title=dict(text='CONQUER THE TABLETOP',position='center',accentWords=[2],fontSize=110,delaySec=.02)),
]
print('callout target',ov[5]['callout']['target'])
edl=dict(fps=60,width=1920,height=1080,
 music=dict(src='audio/music_edit.wav',trimIn=0,volume=0.5,fadeIn=0,fadeOut=0),
 mix=dict(music=.5,stem='audio/sfx_stem.wav',stemVol=1.0),
 beats=down, sfx=[],
 grade=dict(contrast=1.05,saturate=1.05,brightness=1.0,tint=.12,vignette=.45,grain=.06,letterbox=None,beatPulse=.05),
 overlays=ov, segments=segs)
json.dump(edl,open('remotion/src/edl.json','w'),indent=1)
