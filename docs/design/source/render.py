#!/usr/bin/env python3
"""Render Good Merge design references from the pinned Garden content checkout (not a game engine).
Requires Python 3 + Playwright + Chromium. See README.md in this directory."""
from __future__ import annotations
import argparse, hashlib, html, json, os, tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
CSS = (HERE/'style.css').read_text()
E = html.escape
SCREENS = {}

def read(p): return json.loads(Path(p).read_text())
def check_manifest(p):
    m=read(p/'manifest.json')
    for path,digest in m['files'].items():
        assert hashlib.sha256((p/path).read_bytes()).hexdigest()==digest, f'Asset mismatch: {path}'
    return m

def init(content):
    global G,C,GAS,CAS,N,DEC,PROJ,ITEM,GEN,LAY,ORD,CHAL,REC
    G=content/'zones/garden'; C=content/'themes/garden/christmas'
    gm=check_manifest(G); cm=check_manifest(C)
    assert gm['contentVersion']==cm['contentVersion']=='1.0.0'
    GAS=read(G/'assets.json'); CAS=read(C/'assets.json'); N=read(G/'localization/en-US.json')
    DEC={x['id']:x for x in read(G/'decorations.json')}; PROJ={x['id']:x for x in read(G/'projects.json')}
    ITEM={x['id']:x for x in read(G/'items.json')}; GEN={x['id']:x for x in read(G/'generators.json')}
    LAY=read(G/'layout.json'); ORD={x['id']:x for x in read(G/'orders.json')}; CHAL={x['id']:x for x in read(G/'challenges.json')}; REC=read(G/'recipes.json')

def name(x): return E(N.get(x,x))
def asset(id,theme=False):
    if theme and id in CAS: return (C/CAS[id]['path']).as_uri()
    return (G/GAS[id]['path']).as_uri()
def art(id,cls='square',theme=False,style=''):
    return f'<img class="art {cls}" src="{asset(id,theme)}" alt="{name(id)}" style="{style}">'
def b(t,style='',full=False): return f'<button type="button" class="btn {style} {"full" if full else ""}">{t}</button>'
def icon(t): return f'<button class="iconbtn">{t}</button>'
def chip(t,style=''): return f'<span class="chip {style}">{t}</span>'
def txt(t,cls='sub'): return f'<div class="{cls}">{t}</div>'
def row(*c): return f'<div class="row">{"".join(c)}</div>'
def grow(*c): return f'<div class="grow">{"".join(c)}</div>'
def stack(*c): return f'<div class="stack">{"".join(c)}</div>'
def card(*c,cls=''): return f'<div class="card {cls}">{"".join(c)}</div>'
def divider(): return '<div class="divider"></div>'
def bar(n): return f'<div class="progress"><i style="width:{n}%"></i></div>'
def progress(n,label): return row(bar(n),txt(label,'small'))
def heading(t,detail=''): return f'<div class="heading"><div class="h2">{t}</div>{txt(detail,"small") if detail else ""}</div>'
def buttons(*c):return f'<div class="btnrow">{"".join(c)}</div>'
def status(t,typ=''): return f'<div class="status {typ}">{t}</div>'
def avatar(letter='P',frame=False): return f'<div class="avatar" style="{"border:3px solid #d9ac52;box-shadow:0 0 0 2px #fff1bd" if frame else ""}">{letter}</div>'
def player(): return f'<button class="player">{avatar("P")}<span>Player ⌄</span></button>'
def header(title,sub='',back=True,actions=''):
    return f'<header class="header">{icon("‹") if back else ""}<h1>{title}{f"<span class=subtitle>{sub}</span>" if sub else ""}</h1>{actions}</header>'
def body(*c,cls=''):return f'<main class="body {cls}">{"".join(c)}</main>'
def screen(content,cls=''):return f'<div class="screen {cls}">{content}</div>'
def nav(active='Merge'):return '<nav class="nav">'+''.join(f'<button class="{"active" if s==active else ""}"><span class="nicon">{i}</span>{s}</button>' for s,i in [('Merge','▦'),('World','♧')])+'</nav>'
def footer(*c):return f'<footer class="footer">{"".join(c)}</footer>'
def toolbar(world=False,ready=True):
    labels=[('Projects '+('<span class=dot></span>' if ready else '')),('Themes' if world else 'Collection'),('Decorate' if world else 'Storage')]
    return '<div class="toolbar">'+''.join(b(t,'outline smallbtn') for t in labels)+'</div>'
def segments(labels,active):return '<div class="segments">'+''.join(f'<span class="{"active" if a==active else ""}">{a}</span>' for a in labels)+'</div>'
def info_row(title,desc='',right='',symbol='',kind=''):
    return f'<div class="setting">{f"<span class=si>{symbol}</span>" if symbol else ""}<div class="grow"><div class="name">{title}</div>{f"<div class=desc>{desc}</div>" if desc else ""}</div>{right or ("<span class=chev>›</span>" if kind=="link" else "")}</div>'
def switch(t,desc='',on=True):return info_row(t,desc,f'<span class="switch {"on" if on else ""}" role="switch" aria-checked="{str(on).lower()}"></span>')
def link(t,desc='',val='',sym=''):return info_row(t,desc,(f'<span class=value>{val}</span>' if val else '')+'<span class=chev>›</span>',sym)
def radio(t,active=False,desc=''):return info_row(t,desc,f'<span class="radio {"on" if active else ""}"></span>')
def listcard(*c):return card(*c,cls='settings')
def slider(t,val):return card(row(grow(txt(t,'label')),txt(f'{val}%','small')),f'<div class="slider"><i style="width:{val}%"></i></div>')
def empty(t,d,ic='◇',cta=''):
    return f'<div class="empty"><div class="bigicon">{ic}</div>{txt(t,"title")}{txt(d)}{cta}</div>'
def page(title,*c,sub='',actions='',foot='',cls=''):return screen(header(title,sub,actions=actions)+body(*c)+foot,cls)
def preview(theme=False,cls='preview'):return art('world.preview',cls,theme)
def sheet(bg,title,*c,foot='',center=False):
    return bg.replace('</div>', '</div>',1)[:-6]+f'<div class="sheetoverlay"><section class="sheet {"center" if center else ""}"><div class="handle"></div><header class="sheeth"><div class="title">{title}</div>{icon("×")}</header><main class="sheetbody">{"".join(c)}</main>{f"<div class=sheetfoot>{foot}</div>" if foot else ""}</section></div></div>'
def add(id,title,where,behavior,markup,size=(390,844),group='Main'):
    assert id not in SCREENS
    SCREENS[id]={'title':title,'where':where,'behavior':behavior,'markup':markup,'size':size,'group':group}

# Render actual terrain and sprites at declared front-corner anchors. This is a reference fixture;
# the production renderer must read content and use true camera transforms, picking and depth.
STYLES=['decor.greenhouse.victorian','decor.fountain.classic','decor.pavilion.gazebo','decor.flowers.tulip','decor.paths.stone','decor.vegetables.raised']
COMPLETION=['slot.flowers','slot.paths','slot.vegetables','slot.greenhouse','slot.fountain','slot.pavilion']
SLOTS={x['id']:x for x in LAY['slots']} if 'LAY' in globals() else {}
def scene(stage=5,theme=False,sites=False,extras=True,placement=None,invalid=False):
    a=['<div class="worldscene"><div class="isometric">',f'<img class="terrain" src="{asset("world.terrain",theme)}" alt="Isometric terrain">']
    placed=[]
    def pos(x,y):return ((1280+(x-y)*64)/2560*100,(192+(x+y)*32)/1600*100)
    for sl,style in zip(LAY['slots'],STYLES):
        if sl['id'] in COMPLETION[:stage]:placed.append((sl['x']+sl['width'],sl['y']+sl['height'],style))
    if extras and stage>=5: placed.extend([(3,17,'decor.extra.bench'),(8,17,'decor.extra.planter'),(12,18,'decor.extra.statue')] + ([(16,17,'decor.extra.birdbath')] if placement!='decor.extra.birdbath' else []))
    if placement:
        x,y=(10,18) if not invalid else (10,10);xp,yp=pos(x-.5,y-.5)
        a.append(f'<div class="footprint {"invalid" if invalid else ""}" style="left:{xp}%;top:{yp}%;width:12%;height:9%"></div>')
        placed.append((x,y,placement))
    for x,y,id in sorted(placed,key=lambda it:it[0]+it[1]):
        spec=GAS[id];xp,yp=pos(x,y);opacity='.58' if placement==id and (x,y)==((10,18) if not invalid else (10,10)) else '1'; an=spec['anchor']; w=spec['logicalWidth']/2560*100
        a.append(f'<img class="sprite" src="{asset(id,theme)}" alt="{name(id)}" style="left:{xp}%;top:{yp}%;width:{w}%;--ax:{-100*an["x"]}%;--ay:{-100*an["y"]}%;opacity:{opacity}">')
    if sites and stage<6:
        s=next(s for s in LAY['slots'] if s['id']==COMPLETION[stage]); xp,yp=pos(s['x']+s['width']/2,s['y']+s['height']/2)
        a.append(f'<div class="site" style="left:{xp}%;top:{yp}%">+</div>')
    return ''.join(a)+'</div></div>'
def worldpanel(stage=5,theme=False,sites=True,caption='Pinch to zoom · Drag to pan',placement=None,invalid=False):
    return f'<section class="worldpanel">{scene(stage,theme,sites,placement=placement,invalid=invalid)}<div class="worldcontrols">{icon("⌂")}</div><div class="worldcaption">{caption}</div></section>'

BOARD={0:'generator.seeds',3:'generator.materials',5:'generator.vegetables',6:'flower.seed',7:'flower.seed',8:'flower.seedling',10:'material.bundle',11:'material.bundle',12:'flower.tulip',13:'flower.tulip',15:'flower.rose-bunch',17:'flower.rose-bunch',16:'material.panel',18:'vegetable.seed',19:'vegetable.sprout',21:'material.kit',22:'flower.sunflower',24:'material.frame',26:'vegetable.carrot-basket',28:'flower.seedling',30:'vegetable.tomato',33:'flower.rose'}
INITIAL={0:'generator.seeds',14:'flower.seed',15:'flower.seed',20:'flower.seedling'}
def board(items=BOARD,selected=15,hints=False,tier=False):
    cells=[]
    for i in range(36):
        id=items.get(i); gp=id in GEN; classes='cell'+(' generator' if gp else '')+(' selected' if i==selected else '')+(' hint' if hints and i in [14,15] else '')
        contents=art(id,'tile') if id else ''; contents+=('<span class="genbadge">✦</span>' if gp else (f'<span class="tier">{ITEM[id]["tier"]}</span>' if id and tier else ''))
        cells.append(f'<div class="{classes}">{contents}</div>')
    return '<div class="boardwrap"><div class="board">'+''.join(cells)+'</div></div>'
def panel(id='flower.rose-bunch',count=2,storage=True):
    if not id:return card(txt('Select an item to see details.','label'),txt('Drag two compatible items together to merge.'))
    if id in GEN:
        out=' · '.join(name(x['itemId']) for x in GEN[id]['outputs']); return card(row(art(id),grow(txt(name(id),'title'),txt('Generator · Unlimited use'))),buttons(b('Outputs','secondary'),b('Generate')) ,cls='itempanel')
    return card(row(art(id),grow(txt(name(id),'title'),txt(f'Tier {ITEM[id]["tier"]} · {count} on board'))),buttons(b('Details','outline'),b('Store','outline' if storage else 'disabled'),b('Recycle','outline')),cls='itempanel')
def game(which='Merge',stage=5,selected=15,items=BOARD,theme=False,extra='',tier=False,split=False):
    if split:
        h=header('The Garden','5 of 6 projects complete',actions=icon('▣')+icon('⚙'))
        content='<div class="split"><div class="splitcol">'+toolbar()+board(items,selected,tier=tier)+panel(items.get(selected),count=list(items.values()).count(items.get(selected)))+'</div><div class="splitcol">'+toolbar(True)+worldpanel(stage,theme)+buttons(b('Maximize world','outline'),b('Decorate'))+'</div></div>'
        return screen(h+content+footer(b('Maximize Merge','secondary'),b('Split view'),b('Maximize World','secondary')),'wide')
    h=header('The Garden',f'{stage} of 6 projects complete',actions=icon('⚙'))
    if which=='Merge':c=body(toolbar(),board(items,selected,tier=tier),extra,panel(items.get(selected),count=list(items.values()).count(items.get(selected)),storage=stage>=4),cls='playbody')
    else:c=body(toolbar(True),worldpanel(stage,theme),extra,cls='playbody')
    return screen(h+c+nav(which))

def home(stage=5,theme=False,first=False):
    h='<header class="header">'+player()+'<div class="spacer"></div>'+icon('⚙')+'</header>'
    title='<div class="home-title"><h1>Good Merge<span class="leaf">✿</span></h1></div>'
    hero=f'<div class="hero">{scene(stage,theme,False,extras=True)}</div>'
    main=card(row(grow(txt('The Garden','title'),txt('Your next project: Build a pavilion' if stage==5 else 'A new garden awaits')),chip('Original' if not theme else 'Christmas')),progress(round(stage/6*100),f'{stage} of 6 projects'),b('Start Playing' if first else 'Continue Playing','',True))
    return screen(h+body(title,hero,main,'<div class="home-actions">'+b('▣  Explore Zones','secondary')+b('◈  Themes','secondary')+'</div>',txt('Good games. No ads. No strings attached.','smallbrand'),cls='homebody'))

def zonecard(state='continue'):
    desc='Grow a garden, build enchanting places and make it your own.'
    if state=='locked':return card(txt('Example locked zone','title'),txt('Complete The Garden to unlock.'),chip('Locked','gray'),b('View requirements','outline'),' ',cls='flat')
    state_details={'continue':('5 of 6 projects','Continue',83),'download':('5.2 MiB · Not downloaded','Download',0),'downloading':('Downloading · 62%','Cancel download',62),'start':('Ready to play','Start Playing',0),'complete':('6 of 6 projects · Complete','Revisit',100),'missing':('Progress saved · Download required','Download again',50)}
    label,cta,p=state_details[state]
    return '<article class="card zonecard">'+preview()+f'<div class="zoneinfo">{row(grow(txt("The Garden","title")),chip("Completed" if state=="complete" else "Original"))}{txt(desc)}{progress(p,label) if state in ("continue","downloading","complete") else txt(label)}{b(cta,"outline" if state=="downloading" else "",True)}</div></article>'
def zones(state='continue',filter='All'):
    return page('Explore Zones',segments(['All','In progress','Not started','Completed','Downloaded'],filter),zonecard(state),sub='Choose a world to build and decorate.')
def themecards(scope='Zone themes',state='download'):
    theme1='<article class="card zonecard">'+preview()+f'<div class="zoneinfo">{row(grow(txt("Original","title")),chip("Active"))}{txt("Included with The Garden")}</div></article>'
    theme2='<article class="card zonecard">'+preview(True)+f'<div class="zoneinfo">{row(grow(txt("Christmas Garden","title")),chip("Installed" if state=="installed" else "3.9 MiB","gray"))}{txt("Snowy scenery and festive decorations. Same gameplay.")}{b("Preview" if state=="installed" else "Download","",True)}</div></article>'
    return page('Themes',segments(['Zone themes','Global themes'],scope),row(grow(txt('The Garden','title')),chip('Zone')),theme1,theme2) if scope=='Zone themes' else page('Themes',segments(['Zone themes','Global themes'],scope),card(row(grow(txt('Original','title'),txt('Included interface appearance')),chip('Active'))),empty('No additional interface themes','New themes will appear here when published.','◈'))
def req(r,done=0,available=0,inline=True):
    id=r.get('itemId') or ({'flower-display':'flower.tulip-display','flower-bunch':'flower.rose-bunch','produce-basket':'vegetable.carrot-basket','produce-crate':'vegetable.carrot-crate'}[r['tag']]); q=r['quantity']; label=name(id) if 'itemId' in r else 'Any '+E(r['tag'].replace('-',' '));
    return (f'<span class="req {"ok" if done>=q else ""}">{art(id,"")} {label} {done}/{q}</span>' if inline else f'<div class="reqline">{art(id,"")}{grow(txt(label,"label"),txt(f"{available} available · {done} delivered"))}<span class="qty">{done}/{q}</span></div>')
def stylecard(id,state,selected=False,delivered=None):
    d=DEC[id]; delivered=delivered or [0]*len(d['requirements'])
    return f'<div class="stylecard {"selected" if selected else ""}">{art(id,"medium")}{grow(row(grow(txt(name(id),"title")),chip(state,"gold" if state=="In progress" else "gray" if state=="Not built" else "")),tabreq(d,delivered) if state not in ("Current","Owned") else txt("Switch freely" if state=="Owned" else "Displayed in your world"))}</div>'
def tabreq(d,delivered):return '<div class="reqrow">'+''.join(req(r,n) for r,n in zip(d['requirements'],delivered))+'</div>'
def artcard(id,detail='',sel=False,unknown=False):
    a='<div class="unknown">?</div>' if unknown else art(id,''); title='Undiscovered' if unknown else name(id)
    return f'<div class="artcard {"selected" if sel else ""}">{a}{txt(title,"label")}{txt(detail,"sub") if detail else ""}</div>'
def artgrid(*c):return '<div class="artgrid">'+''.join(c)+'</div>'
def dialog(bg,title,desc,primary='OK',secondary='Cancel',danger=False,extra=''):
    return sheet(bg,title,txt(desc),extra,foot=(b(secondary,'outline') if secondary else '')+b(primary,'danger' if danger else ''),center=True)

def build():
    A=add
    A('01-home','Living main menu','Shell → eligible active player','Render actual last zone and selected theme. Continue restores last view; profile badge delegates to Good.Frame.',home())
    A('02-home-first','First launch home','No zone started','Bundled Garden available, Start Playing opens real tutorial; no profile creation UI.',home(0,first=True))
    A('03-home-christmas','Living menu · Christmas','After theme activation','Render same placed objects in selected Christmas presentation.',home(5,True))
    picker=page('Who is playing?',card(row(avatar('P',True),grow(txt('Player','title'),txt('The Garden · 5 of 6 projects')),chip('Continue'))),card(row(avatar('D'),grow(txt('Dad','title'),txt('The Garden · 3 of 6 projects')),chip('PIN','gray'))),card(row(avatar('M'),grow(txt('Mom','title'),txt('Not started')),chip('PIN','gray'))),txt('Profiles are managed in Good Family.','small'),b('Open Good Family','outline',True),sub='Good.Frame shared shell')
    A('04-profile-picker','Profile picker (host skin)','Main menu badge / shell startup','Good.Frame owns this UI and eligibility; sample names/initials only, use real avatar or photo.',picker,group='Family shell')
    pin=sheet(picker,'Unlock Dad',txt('Enter the profile PIN.'),'<div class="mask">••••</div>','<div class="pinpad">'+''.join(f'<button>{i}</button>' for i in [1,2,3,4,5,6,7,8,9,'',0,'⌫'])+'</div>',foot=b('Cancel','outline')+b('Unlock'),center=True)
    A('05-profile-pin','Profile PIN (host skin)','Good.Frame picker → protected profile','Masked entry delegated to Good.Frame; shown PIN length is illustrative, not fixed. No local management.',pin,group='Family shell')
    A('06-family-restricted','Family restriction (host skin)','Shell → time exhausted','Save and close session, use Good.Frame restriction and extension flow. No bypass.',page('Time for a break',empty('Today’s play time is used up.','Your progress is saved. Ask a parent if you need more time.','◷',b('Request more time')),foot=footer(b('Choose another profile','outline'))),group='Family shell')
    A('07-zones','Zone library','Home → Explore Zones','All catalog entries in progression order; filters do not change eligibility. Current catalog has Garden only.',zones(),group='Zones & themes')
    A('08-zone-download','Zone download state','Explore Zones → not installed','Download unlocked zone explicitly; preserve local save if previously played. Actual Garden size shown.',zones('download'),group='Zones & themes')
    A('09-zone-downloading','Zone download progress','Explore Zones → downloading','Cancellable, verified atomic install; percent from real byte count.',zones('downloading'),group='Zones & themes')
    A('10-zone-locked','Locked zone card','Library → future locked entry','Illustrative locked state only; no fictional zone offered in current catalog.',page('Explore Zones',segments(['All','In progress','Not started','Completed','Downloaded'],'All'),zonecard(),zonecard('locked')),group='Zones & themes')
    A('11-zone-completed','Completed zone','Library → completed filter','Revisit indefinitely, remaining styles and mastery remain available.',zones('complete','Completed'),group='Zones & themes')
    A('12-zone-download-error','Download failed','Download → error','Keep installed content and saves; retry or cancel, no forced network.',dialog(zones('download'),'Download unsuccessful','Could not finish downloading The Garden. Your saved progress is safe.','Try again','Close'),group='Zones & themes')
    A('13-zones-empty','Empty filter','Zone library → completed, no matches','Clear filter; not an error or paywall.',page('Explore Zones',segments(['All','In progress','Not started','Completed','Downloaded'],'Completed'),empty('No completed zones yet','Completed worlds will appear here.','▣',b('Show all zones','secondary'))),group='Zones & themes')
    A('14-themes','Zone theme library','Home or World → Themes','Static package previews before download. Download never auto-applies; original included.',themecards(),group='Zones & themes')
    A('15-global-themes','Global theme library','Themes → Global themes','Original only in current catalog; show actual eligible global packs when published.',themecards('Global themes'),group='Zones & themes')
    A('16-theme-live-preview','Live theme preview','Installed theme → Preview','Show player world with temporary theme; leave save untouched until Apply. Cancel restores previous presentation.',page('Christmas Garden',status('Preview only · Not applied'),worldpanel(5,True,False,'Your world · Christmas preview'),card(row(grow(txt('Christmas Garden','title'),txt('Same buildings, layout and progress')),chip('Installed'))),foot=footer(b('Cancel','outline'),b('Apply theme'))),group='Zones & themes')
    A('17-merge-board','Merge board','Continue / Merge tab','Full board visible. Selected item actions below. Projects, collection, storage are modals. No pan/zoom.',game(),group='Gameplay')
    A('18-merge-generator','Selected generator','Tap permanent generator','Unlimited output, no currency, no cooldown. Generate into first free cell; never recycle/store generator.',game(selected=0,stage=4),group='Gameplay')
    A('19-generator-outputs','Generator outputs','Generator panel → Outputs','Show exact weighted odds from content (80/20), no speculative tiers.',sheet(game(selected=0,stage=4),'Seed box',card(row(art('generator.seeds','medium'),grow(txt('Unlimited generator','title'),txt('Tap to generate one item into a free cell.')))),heading('Possible outputs'),card(row(art('flower.seed'),grow(txt('Flower seed','label')),chip('80%')),divider(),row(art('flower.seedling'),grow(txt('Seedling','label')),chip('20%'))),foot=b('Done')),group='Gameplay')
    full={i:('generator.seeds' if i==0 else 'flower.seed' if i%3 else 'flower.seedling') for i in range(36)}
    A('20-board-full','Full board recovery','Generate with no free cell','Inform no space; no RNG advancement/cost. Merge, store if available, or recycle.',game(items=full,selected=0,stage=1,extra=status('Board full · Merge or recycle an item to make space.','warn')),group='Gameplay')
    A('21-item-detail','Item details and recipe','Item panel → Details','Show discovered seedling and immediate outcomes; base probability and contextual guarantee if relevant.',sheet(game(selected=8),'Seedling',card(row(art('flower.seedling','medium'),grow(txt('Seedling','title'),txt('Tier 2 · Flowers')))),heading('How to make it'),card(row(art('flower.seed'),txt('× 2','title'),grow(txt('Merge two flower seeds','label')))),heading('Merge two seedlings'),artgrid(artcard('flower.tulip','45%'),artcard('flower.sunflower','35%'),artcard('flower.rose','20%')),txt('If an active requirement has a focused outcome, the sixth eligible attempt after five misses is guaranteed.'),foot=b('Done')),group='Gameplay')
    A('22-recycle-confirm','Recycle confirmation','Selected item → Recycle','Confirm exact item, no refund implied; irreversible board item removal only.',dialog(game(),'Recycle Rose bunch?','This item will be permanently removed from your board.','Recycle','Keep item',True,row(art('flower.rose-bunch','medium'),grow(txt('Rose bunch','title'),txt('Tier 4')))),group='Gameplay')
    A('23-storage','Storage modal','Merge → Storage','Six spaces unlocked by greenhouse; retrieve into free board cell; full board blocks safely.',sheet(game(),'Storage',row(grow(txt('2 of 6 slots used','label')),chip('4 available')),'<div class="storagegrid">'+''.join(f'<div class="cell {"selected" if i==0 else ""}">{art(id,"tile") if id else ""}</div>' for i,id in enumerate(['material.frame','flower.tulip-bunch',None,None,None,None]))+'</div>',card(row(art('material.frame'),grow(txt('Structural frame','title'),txt('Select Retrieve to move to a free board cell.')))),foot=b('Close','outline')+b('Retrieve')),group='Gameplay')
    A('24-storage-locked','Storage locked','Before first greenhouse completion','Show unlock requirement, no purchases; do not deposit.',sheet(game(stage=2),'Storage',empty('Storage is not unlocked','Complete the greenhouse project to unlock six storage slots.','▣'),foot=b('View Projects')),group='Gameplay')
    A('25-collection','Item collection','Merge → Collection','Discovered items and immediate outcome previews; more distant items unknown.',sheet(game(),'Collection',row(grow(txt('Flowers','title')),chip('6 discovered')),segments(['Flowers','Materials','Vegetables','Crafted'],'Flowers'),artgrid(artcard('flower.seed','Tier 1'),artcard('flower.seedling','Tier 2'),artcard('flower.tulip','Tier 3'),artcard('flower.sunflower','Tier 3'),artcard('flower.rose','Tier 3'),artcard('flower.tulip-bunch','Discovered'),artcard('flower.sunflower-bunch','Next outcome'),artcard('flower.rose-bunch','Next outcome'),artcard('flower.tulip-display',unknown=True)),foot=b('Done')),group='Gameplay')
    A('26-world','World view','World tab','Actual 5-project state; unfinished pavilion marker, zoom/pan/reset camera. Tap to inspect; edits only in Decorate Mode.',game('World'),group='Gameplay')
    A('27-world-inspect','Inspect built structure','World → tap greenhouse','Show current style, own/renovate; enter Decorate mode for edits.',sheet(game('World'),'Victorian greenhouse',f'<div class="centerhero">{art("decor.greenhouse.victorian","medium",style="width:190px;height:150px")}<h2>Victorian greenhouse</h2>{chip("Current style")}</div>',txt('This completed project unlocked six storage slots.'),foot=b('Close','outline')+b('Renovate')),group='Gameplay')
    A('28-projects-construction','Projects · Construction','Merge or World → Projects','Only unlocked projects actionable; completed projects remain eligible for renovation. Active target persisted.',sheet(game(),'Projects',segments(['Construction','Orders','Mastery'],'Construction'),card(row(art('decor.pavilion.gazebo','medium'),grow(txt('Build a pavilion','title'),chip('Ready to deliver','gold'),txt('Select a style and deliver materials.'))),b('Choose style','',True)),heading('Completed projects'),listcard(*[link(name(x),'Completed','Renovate') for x in ['project.flowers','project.paths','project.vegetables','project.greenhouse','project.fountain']]),foot=b('Done')),group='Projects')
    A('29-projects-orders','Projects · Orders','Projects → Orders','One active optional order; skip without cost, only atomic fulfillment. Points lifetime stat, not currency.',sheet(game(),'Projects',segments(['Construction','Orders','Mastery'],'Orders'),card(txt('Flower delivery','title'),txt('Optional repeatable order'),req(ORD['order.flowers']['requirements'][0],0,2,False),row(grow(txt('Reward','label')),chip('+50 lifetime points','gold')),buttons(b('Skip order','outline'),b('Deliver order'))),status('Optional orders never block zone progression.'),foot=b('Done')),group='Projects')
    A('30-projects-mastery','Projects · Mastery','Projects → Mastery','Permanent achievements and counters; use content conditions, no expiry.',sheet(game(),'Projects',segments(['Construction','Orders','Mastery'],'Mastery'),row(grow(txt('Mastery challenges','title')),chip('3 / 8')),card(txt('Discover all three flowers','label'),progress(100,'3/3 · Complete'),divider(),txt('Complete 25 optional orders','label'),progress(28,'7/25'),divider(),txt('Build all six projects','label'),progress(83,'5/6'),divider(),txt('Discover every mergeable item','label'),progress(60,'18/30'),divider(),txt('Place ten decorations','label'),progress(30,'3/10')),foot=b('Done')),group='Projects')
    styleids=PROJ['project.pavilion']['decorations']
    A('31-construction-styles','Construction style selector','Projects → choose style / tap site','Use real style costs; select one active style. Separate per-style contributions are planned contract extension.',sheet(game('World'),'Build a pavilion',txt('Choose a style. Progress is kept separately for each.'),*[stylecard(x,'In progress' if i==0 else 'Not built',i==0,[1,0] if i==0 else None) for i,x in enumerate(styleids)],foot=b('Cancel','outline')+b('View requirements')),group='Construction')
    gazebo=DEC['decor.pavilion.gazebo']
    A('32-construction-deliver','Construction requirements','Style → requirements','Deliver available distinct items atomically, credit per style. Partial delivery and data format must be implemented first.',sheet(game(),'Classic gazebo',card(row(art('decor.pavilion.gazebo','medium'),grow(txt('Build a pavilion','title'),chip('In progress','gold'),progress(33,'1 of 3 delivered')))),heading('Required items'),card(req(gazebo['requirements'][0],1,1,False),req(gazebo['requirements'][1],0,0,False)),status('1 item ready to deliver.'),foot=b('Change style','outline')+b('Deliver Available Items')),group='Construction')
    A('33-construction-celebration','Construction celebration','Final requirement delivered','Automatic completion, actual first-completion reward; use idempotent save before animation.',sheet(game('World',stage=4),'Project complete!',f'<div class="centerhero">{art("decor.greenhouse.victorian","",style="width:220px;height:170px")}<h2>Your greenhouse is built!</h2>{chip("4 of 6 projects complete","gold")}</div>',card(txt('Unlocked','title'),row(txt('▣','title'),grow(txt('6 storage slots','label'))),divider(),row(art('decor.fountain.classic'),grow(txt('Next project','small'),txt('Install a fountain','label')))),foot=b('Continue')),group='Construction')
    green=PROJ['project.greenhouse']['decorations']
    A('34-renovation','Renovation style selector','World → inspect → Renovate','Reuse style selector: current, owned, in progress, not built. Existing structure remains until replacement completes.',sheet(game('World'),'Renovate greenhouse',txt('Previously built styles can be switched for free.'),stylecard(green[0],'Current'),stylecard(green[1],'Owned',True),stylecard(green[2],'In progress',False,[1,0]),foot=b('Cancel','outline')+b('Apply owned style')),group='Construction')
    A('35-renovation-in-progress','Renovation requirements','Select unbuilt style','Preserve old structure until full requirements delivered; no duplicate completion rewards.',sheet(game('World'),'Modern greenhouse',card(row(art(green[2],'medium'),grow(txt('Renovation','title'),txt('Victorian remains in place until finished.')))),card(*[req(r,1 if i==0 else 0,0 if i==0 else 1,False) for i,r in enumerate(DEC[green[2]]['requirements'])]),foot=b('Change style','outline')+b('Deliver Available Items')),group='Construction')
    A('36-zone-celebration','Zone completion','Sixth main project completed','Stay playable; only show actual published unlocked next zone, otherwise browse or keep playing.',sheet(game('World',stage=6),'Garden complete!',f'<div class="centerhero">{preview()}<h2>What a beautiful garden!</h2>{chip("6 of 6 projects complete","gold")}</div>',txt('Your garden is yours to keep. Continue decorating, discovering items and completing mastery challenges.'),foot=b('Explore zones','outline')+b('Keep playing')),group='Construction')
    def decorate(mode='inventory',invalid=False):
        placing=mode in ['place','move']; selected='decor.extra.birdbath' if mode=='move' else 'decor.extra.bench'
        h=header('Decorate','The Garden',actions=b('Done','secondary smallbtn'))
        world=worldpanel(5,sites=False,caption=('Invalid location · Choose a free area' if invalid else 'Valid location · Confirm to place') if placing else 'Tap a decoration or select one below',placement=selected if placing else None,invalid=invalid)
        if placing:
            drawer='<div class="drawer">'+row(art(selected),grow(txt(name(selected),'title'),txt('Move within an available decoration area.')))+status('Occupied footprint' if invalid else '✓  Placement fits', 'error' if invalid else '')+buttons(b('Flip','outline'),b('Cancel','outline'),b('Confirm','disabled' if invalid else ''))+'</div>'
        elif mode=='selected':
            drawer='<div class="drawer">'+row(art('decor.extra.birdbath'),grow(txt('Birdbath','title'),txt('Placed decoration')))+buttons(b('Move'),b('Store','secondary'),b('Close','outline'))+'</div>'
        else:
            drawer='<div class="drawer">'+row(grow(txt('Decorations','title')),b('Layouts','outline smallbtn'))+segments(['All','Owned','Buildable'],'All')+artgrid(artcard('decor.extra.bench','1 owned',True),artcard('decor.extra.birdbath','1 owned'),artcard('decor.extra.planter','Build'),artcard('decor.extra.lamp','Build'),artcard('decor.extra.table','Build'),artcard('decor.extra.statue','1 owned'))+'</div>'
        return screen(h+body(world,drawer,cls='playbody'))
    A('37-decorate-inventory','Decorate mode · inventory','World → Decorate','Scrollable drawer of owned unplaced and buildable items; no accidental edits outside mode.',decorate(),group='Decoration')
    A('38-decorate-place','Place decoration · valid','Drawer → select/drag item → valid location','Snap by logical grid. Confirm commits placement, Flip when compatible, Cancel preserves prior state.',decorate('place'),group='Decoration')
    A('39-decorate-invalid','Place decoration · invalid','Placement over occupied/fixed area','Invalid icon and text, not only color. Confirm disabled. No inventory mutation.',decorate('place',True),group='Decoration')
    A('40-decorate-selected','Redecorate · selected decoration','Decorate mode → tap placed item','Move or Store, not recycle. Store returns owned instance without refund/loss.',decorate('selected'),group='Decoration')
    A('41-decorate-move','Redecorate · move decoration','Placed object → Move','Preview new pose while prior position is retained until confirmation; cancel restores.',decorate('move'),group='Decoration')
    A('42-decorate-store','Store decoration','Placed object → Store','Explicitly return the same instance to inventory; no materials returned.',dialog(decorate('selected'),'Store Birdbath?','The birdbath will return to your decoration inventory. You can place it again for free.','Store','Keep placed',extra=row(art('decor.extra.birdbath','medium'),grow(txt('Birdbath','title')))),group='Decoration')
    dd=DEC['decor.extra.planter']
    A('43-decorate-build','Build movable decoration','Drawer → Build','Per-instance craft. Show requirements from definition; deliver atomically until partial-delivery contract is approved for extras.',sheet(decorate(),'Build Flower planter',card(row(art('decor.extra.planter','medium'),grow(txt('Flower planter','title'),txt('Creates one movable decoration.')))),card(*[req(r,0,r['quantity'],False) for r in dd['requirements']]),foot=b('Cancel','outline')+b('Build')),group='Decoration')
    A('44-saved-layouts','Saved layouts','Decorate mode → layouts action','Named snapshots reference owned instances, not extra copies. Apply atomically; invalid/missing ownership blocks.',sheet(decorate(),'Saved layouts',card(row(grow(txt('Morning garden','title'),txt('5 buildings · 4 decorations')),chip('Saved'))),card(row(grow(txt('Flower walk','title'),txt('4 buildings · 2 decorations')),chip('Saved'))),b('Save current layout','secondary',True),txt('Switching a layout keeps all owned decorations.'),foot=b('Close','outline')+b('Restore selected')),group='Decoration')
    settings=page('Settings',listcard(*[link(n,d,sym=s) for n,d,s in [('Gameplay','Controls, hints and tutorial','▦'),('Audio & Haptics','Music, sound effects and vibration','♪'),('Appearance','Interface and world themes','◈'),('Accessibility','Text, movement and controls','◉'),('Storage & Downloads','Manage downloaded content','▤'),('Save Data & Backups','Export, import and reset progress','↥'),('Language','Display language','A'),('About Good Merge','Version, credits and Good Games','ⓘ')]]))
    A('45-settings','Main settings','Home gear / Quick Settings → All Settings','Eight approved categories; no profile administration. Scroll at large text sizes.',settings,group='Settings')
    gp=listcard(switch('Merge hints','Highlight possible merges.'),switch('Confirm recycling','Ask before recycling items.'),switch('Generator output preview','Show possible generator outputs.'),switch('Construction celebrations','Show completion celebrations.'),switch('Tutorial tips','Show contextual instructions.'),link('Replay tutorial','Practice using your current game.'))
    A('46-settings-gameplay','Gameplay settings','Settings → Gameplay','All five approved preferences enabled by default; safely replay tutorial without resetting.',page('Gameplay',gp),group='Settings')
    audio=listcard(switch('Background music','Relaxing instrumental music.'),switch('Sound effects','Merge, construction and interface sounds.'),switch('Haptic feedback','Gentle gameplay vibration.'))
    A('47-settings-audio','Audio & Haptics','Settings → Audio & Haptics','Independent enable and volume; defaults 50% music, 75% effects. Mix without interrupting external audio.',page('Audio & Haptics',audio,slider('Music volume',50),slider('Sound effects volume',75)),group='Settings')
    appearance=page('Appearance',card(txt('Interface mode','title'),segments(['Light','Dark','System'],'System')),listcard(link('Interface theme','Applies to menus and controls','Original'),link('Zone themes','Customize worlds independently'),switch('Ambient animations','Gentle environmental movement.')))
    A('48-settings-appearance','Appearance','Settings → Appearance','System default; light/dark interface only. Global/zone themes independent; reduced motion takes precedence.',appearance,group='Settings')
    A('49-settings-accessibility','Accessibility','Settings → Accessibility','Respect OS accessibility preferences; tier labels, non-color cues, tap-to-merge, high contrast, motion and text.',page('Accessibility',listcard(switch('Reduce motion','Minimize animations and transitions.',False),switch('High contrast','Improve interface and selection visibility.',False),switch('Show item tier numbers','Display tier numbers on merge items.',False),switch('Color-independent indicators','Use symbols alongside color.',False),switch('Tap-to-merge controls','Select and merge items without dragging.',False)),card(txt('Interface text size','title'),segments(['System','Large','Extra large'],'System'))),group='Settings')
    A('50-settings-storage','Storage & Downloads','Settings → Storage & Downloads','Device-wide installed content, per-profile saves preserved; counts example. Daily metadata checks, manual downloads only.',page('Storage & Downloads',card(txt('Installed content','small'),txt('9.1 MiB','title'),'<div class="meter"><i style="width:57%;background:#72977b"></i><i style="width:43%;background:#e7b65c"></i></div>','<div class="legend"><span><i style="background:#72977b"></i>Zones 5.2 MiB</span><span><i style="background:#e7b65c"></i>Themes 3.9 MiB</span></div>'),listcard(link('Manage downloaded zones'),link('Manage downloaded themes'),link('Storage limit','No automatic deletion','Unlimited'),switch('Download over cellular','Wi-Fi only when off.',False),link('Check for new content','Catalog refreshed daily'),link('Clear temporary cache','Preserves installed content and saves'))),group='Settings')
    A('51-storage-zones','Manage downloaded zones','Storage & Downloads → Zones','Bundled starter protected. Optional zone packages removable, progress retained; reinstallation restores.',page('Downloaded zones',card(row(art('world.preview','medium'),grow(txt('The Garden','title'),txt('5.2 MiB · Bundled starter')),chip('Required','gray'))),txt('Removing optional zone files never removes saved progress.','small')),group='Settings')
    A('52-storage-themes','Manage downloaded themes','Storage & Downloads → Themes','Remove optional theme; if applied revert to Original; no gameplay changes.',page('Downloaded themes',card(row(art('world.preview','medium',True),grow(txt('Christmas Garden','title'),txt('3.9 MiB · Installed')),chip('Active')),b('Remove theme','outline',True)),txt('Original themes are included with zones.','small')),group='Settings')
    A('53-storage-limit','Storage limit','Storage & Downloads → Storage limit','Choose proposed presets; prevent optional installs over limit, never silently purge. Family/device authorization where applicable.',page('Storage limit',listcard(radio('Unlimited',True),radio('250 MB'),radio('500 MB'),radio('1 GB'),radio('2 GB'),radio('Custom limit')),status('Existing content will not be deleted if you lower the limit.'),foot=footer(b('Cancel','outline'),b('Save'))),group='Settings')
    A('54-storage-remove','Remove optional theme','Downloaded themes → Remove','Confirm, revert to Original if active, preserve game progress.',dialog(themecards(state='installed'),'Remove Christmas Garden?','The optional theme files will be removed. Your garden and progress stay the same, and you can download the theme again.','Remove','Cancel',True),group='Settings')
    backup=page('Save Data & Backups',card(row(txt('✓','title'),grow(txt('Progress saved','title'),txt('Automatic local saving enabled')))),listcard(link('Export game progress','Export a selected zone'),link('Import game progress','Restore a compatible zone save'),link('Reset a zone','Start that zone again'),link('Reset all game progress','Only the active Good Merge player')))
    A('55-settings-saves','Save Data & Backups','Settings → Save Data & Backups','Game-owned save only; no identity or shared credentials. v1 exports single zone; validate and require replacement confirmation.',backup,group='Settings')
    A('56-save-export','Export game progress','Backups → Export','Choose zone and native file destination; v1 .goodmergesave is single-zone, unencrypted, assets/credentials excluded.',page('Export game progress',card(row(art('world.preview','medium'),grow(txt('The Garden','title'),txt('5 of 6 projects · Current Player')),chip('Selected'))),status('The export includes zone progress and owned decorations, not theme files or profile credentials.'),foot=footer(b('Choose destination'))),group='Settings')
    A('57-save-import','Import game progress','Backups → Import','Native document picker, parse/validate before staging; required compatible zone content, current profile only.',page('Import game progress',card(txt('Selected file','small'),txt('Garden.goodmergesave','title'),txt('The Garden · 1.0.0 · Validated'),row(grow(txt('Imported progress','label')),chip('4 of 6 projects'))),card(txt('Current player progress','title'),progress(83,'5 of 6 projects')),status('Importing replaces this player’s existing Garden progress.','warn'),foot=footer(b('Cancel','outline'),b('Review replacement'))),group='Settings')
    A('58-save-conflict','Confirm replacement','Import → review','No automatic merge/duplicate family profile; user explicitly confirms. Keep old save if anything fails.',dialog(backup,'Replace Garden progress?','Player currently has 5 of 6 projects complete. This backup has 4 of 6. Only this player’s Garden progress is affected.','Replace progress','Keep current',True),group='Settings')
    A('59-save-invalid','Invalid or incompatible save','Import → validation failure','No mutation. Explain exact validation/compatibility issue and let player choose another file.',dialog(backup,'Cannot import this save','The file is damaged or incompatible with the installed zone. Your current progress has not changed.','Choose another','Close'),group='Settings')
    A('60-reset-zone','Reset zone confirmation','Backups → Reset zone','Confirm explicit active player and zone; reset that zone only. Check policy and offer export first.',dialog(backup,'Reset The Garden?','Player will lose this zone’s progress, unlocked styles and decorations. Other players and games are unaffected.','Reset zone','Cancel',True,b('Export a backup first','outline',True)),group='Settings')
    A('61-reset-all','Reset all progress confirmation','Backups → Reset all','Only active player Good Merge namespace; policy gate. Never alter Family profiles or other apps. Preserve content installs.',dialog(backup,'Reset all Good Merge progress?','This permanently removes all Good Merge zone progress for Player. Other profiles, Good Family and downloaded zones are not changed.','Reset all progress','Cancel',True,b('Export zone backups first','outline',True)),group='Settings')
    A('62-settings-language','Language','Settings → Language','System default, English initially; fall back and update immediately. Only actual translations listed.',page('Language',listcard(radio('System default',True,'Use device language when available'),radio('English',False,'English')),txt('More languages will appear when translations are available.')),group='Settings')
    about=page('About Good Merge',card('<div class="centerhero"><div class="aboutmark">GM</div><h2>Good Merge</h2>'+txt('Version 1.0.0 · Example build')+txt('Good games. No ads. No strings attached.','label')+'</div>'),listcard(*[link(x) for x in ['Explore Good Games','Good Family','Our philosophy','Rate Good Merge','Contact & feedback','Privacy policy','Credits & open-source licenses','Technical information']]),txt('Developed by Phillip Fisher','smallbrand'))
    A('63-settings-about','About Good Merge','Settings → About','No unsolicited rating prompts. Links to Good Games, Family, privacy and licensed credits; GM tile is temporary textual branding, not app icon.',about,group='Settings')
    A('64-about-technical','Technical information','About → Technical information','Populate actual build, engine, schema and installed content versions. Copy diagnostics without sensitive data.',page('Technical information',listcard(info_row('Application version',right=txt('1.0.0')),info_row('Build number',right=txt('Example')),info_row('Engine version',right=txt('1.0.0')),info_row('Content format',right=txt('v1')),info_row('Garden content',right=txt('1.0.0')),info_row('Christmas Garden',right=txt('1.0.0'))),b('Copy technical information','secondary',True)),group='Settings')
    A('65-about-licenses','Credits & licenses','About → Credits','Display accurate runtime package notices, artwork provenance and repository license. No fabricated licenses.',page('Credits & licenses',card(txt('Game development','title'),txt('Phillip Fisher · Good Games')),card(txt('Artwork and content','title'),txt('Garden and Christmas Garden · Good.Merge.Content')),card(txt('Open-source licenses','title'),txt('Display actual app and dependency license notices from the build.'),b('View license notices','outline',True))),group='Settings')
    A('66-quick-settings','Quick Settings','Gameplay gear','Music, sound, haptics quick switches; All Settings opens full menu; resume stable play without resetting selection.',sheet(game(),'Quick Settings',audio,b('All Settings','secondary',True),foot=b('Resume')),group='Settings')
    callout='<div class="tutorialcallout">'+txt('Tap the Seed box','title')+txt('It creates a new item in an empty cell. You can generate as often as you like.')+buttons(b('Skip tutorial','outline'),b('Next'))+'</div>'
    A('67-tutorial-generate','Tutorial · generate','First Garden start / Replay tutorial','Use real zone and real progress. Skip anytime, no disposable tutorial data.',game(stage=0,items=INITIAL,selected=0,extra=callout),group='Tutorial & interruption')
    A('68-tutorial-merge','Tutorial · merge','After first generator interaction','Drag compatible pair, or tap-select + tap; tutorial can advance by actual success.',game(stage=0,items=INITIAL,selected=14,extra='<div class="tutorialcallout">'+txt('Merge two flower seeds','title')+txt('Drag one seed onto the other to create a seedling.')+buttons(b('Skip tutorial','outline'),b('Next'))+'</div>'),group='Tutorial & interruption')
    A('69-tutorial-deliver','Tutorial · construction','First style requirements','Guide actual delivery; preserve all progress on skip. No forced style choice.',sheet(game(stage=0,items=INITIAL,selected=20),'Build your garden',card(row(art('decor.flowers.tulip','medium'),grow(txt('Build a flower bed','title'),txt('Choose a style and deliver required items.')))),status('Construction projects unlock generators and new parts of the world.'),foot=b('Skip tutorial','outline')+b('Choose style')),group='Tutorial & interruption')
    A('70-save-failure','Save failure / interruption','Save checkpoint failed','Stay in safe current session, retry. Do not switch or navigate after failed save; Family shell manages forced expiry safety.',dialog(game(),'Progress could not be saved','Your latest changes have not been confirmed on disk. Try saving again before leaving this game.','Retry save','Stay here'),group='Tutorial & interruption')
    A('71-placement-cancel','Discard placement preview','Leave Decorate during unconfirmed placement','Pending preview only; no saved changes lost. Confirm discard or keep editing.',dialog(decorate('place'),'Cancel placement?','Your current layout is unchanged. The decoration stays in inventory.','Discard preview','Keep editing'),group='Tutorial & interruption')
    A('72-catalog-offline','Offline catalog','Refresh failed with cached content','Installed zone remains playable; stale catalog notice, retry when connected.',page('Explore Zones',status('Offline · Showing last downloaded catalog.','warn'),zonecard(),b('Retry catalog refresh','outline',True)),group='Tutorial & interruption')
    A('73-tablet-split','Adaptive tablet split view','Large usable landscape viewport','Simultaneous board/world; maximize either; board fit and state retained.',game(split=True),size=(1120,760),group='Responsive')
    A('74-desktop-split','Adaptive desktop split view','Desktop wide window','Use keyboard/pointer and normal resize; split view maximization controls. No artificial stretching.',game(split=True,tier=True),size=(1440,900),group='Responsive')
    A('75-small-phone','Small phone Merge view','Compact phone','All 36 cells visible; top controls and action bar remain reachable.',game(stage=5),size=(320,640),group='Responsive')
    A('76-tablet-zone-library','Tablet zone library','Wide Explore Zones','Responsive multiple columns; current catalog has one actual card, second locked example illustrative only.',page('Explore Zones',segments(['All','In progress','Not started','Completed','Downloaded'],'All'),'<div class="zonegrid">'+zonecard()+zonecard('locked')+'</div>',cls='wide'),size=(1024,768),group='Responsive')
    A('77-dark-mode','Dark mode Merge view','Appearance dark / system dark','Dark interface, original item art preserved; selected item contrast and icons retain state.',game(tier=True).replace('class="screen "','class="screen dark"',1),group='Responsive')
    A('78-large-text','Large text settings','Accessibility extra-large / platform scale','Use scrolling with enlarged readable labels; no clipping or loss of actions.',settings.replace('class="screen "','class="screen large-text"',1).replace('class="body ','class="body large-text ',1),group='Responsive')
    A('79-family-frame-award','Earned avatar frame (host skin)','Game achievement with configured frame reward','Only if a configured frame award exists. Use Good.Frame registry and presentation, never award an avatar or auto-equip; sample ring placeholder.',sheet(game('World',stage=6),'New avatar frame!',f'<div class="centerhero">{avatar("P",True)}<h2>Frame unlocked</h2>{txt("A new cosmetic frame is available for this game.")}</div>',foot=b('Maybe later','outline')+b('Equip frame')),group='Family shell')
    A('80-family-unavailable','Family store unavailable (host skin)','Shell → store error','Retry or open Good Family; never treat corruption/incompatible store as empty or bypass PIN.',page('Profiles unavailable',empty('Could not load profiles','Good Family data could not be accessed. Your game saves are safe.','!',b('Retry')),foot=footer(b('Open Good Family','outline'))),group='Family shell')


def render(args):
    from playwright.sync_api import sync_playwright
    init(args.content.resolve());build()
    out=args.out.resolve();out.mkdir(parents=True,exist_ok=True)
    css=CSS+'\n.large-text .setting .name{font-size:19px}.large-text .setting .desc{font-size:15px}.large-text .setting{min-height:74px;align-items:center}.large-text .header h1{font-size:25px}'
    report=[]
    with tempfile.TemporaryDirectory(prefix='merge-design-') as tmp, sync_playwright() as p:
        browser=p.chromium.launch(executable_path=args.chromium,args=['--no-sandbox','--allow-file-access-from-files'])
        for id,s in SCREENS.items():
            if args.only and id not in args.only:continue
            w,h=s['size']; context=browser.new_context(viewport={'width':w,'height':h},device_scale_factor=2,locale='en-US')
            page=context.new_page(); path=Path(tmp)/f'{id}.html'
            path.write_text(f'<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{E(s["title"])}</title><style>{css}</style></head><body>{s["markup"]}</body></html>')
            page.goto(path.as_uri(),wait_until='load');page.evaluate('document.fonts.ready');page.evaluate('Promise.all([...document.images].map(i=>i.decode().catch(()=>{})))')
            check=page.evaluate('''() => ({images:[...document.images].filter(i=>!i.complete||!i.naturalWidth).map(i=>i.src), viewport:[innerWidth,innerHeight], horizontal:document.documentElement.scrollWidth>innerWidth, scrollSections:[...document.querySelectorAll('.body,.sheetbody')].filter(e=>e.scrollHeight>e.clientHeight+2).map(e=>({class:e.className, overflow:e.scrollHeight-e.clientHeight})), board:[...document.querySelectorAll('.board')].map(b=>({width:b.clientWidth,height:b.clientHeight,cellCount:b.children.length})), clipping:[...document.querySelectorAll('.btn,.header h1,.setting .name')].filter(e=>e.scrollWidth>e.clientWidth+2).map(e=>e.textContent)})''')
            assert not check['images'], (id,check['images']); assert not check['horizontal'], id
            for bo in check['board']: assert bo['cellCount']==36 and abs(bo['width']-bo['height'])<3 and bo['width']>0, (id,bo)
            page.screenshot(path=str(out/f'{id}.jpg'),type='jpeg',quality=88,animations='disabled',full_page=False)
            context.close();report.append({'id':id,**check}); print(id,w,h,check['scrollSections'],check['clipping'],flush=True)
        browser.close()
    if not args.only:
        meta={id:{k:v for k,v in s.items() if k!='markup'}|{'file':f'mockups/{id}.jpg'} for id,s in SCREENS.items()}
        (out.parent/'screen-index.json').write_text(json.dumps(meta,indent=2,ensure_ascii=False)+'\n')
        (out.parent/'render-check.json').write_text(json.dumps(report,indent=2)+'\n')
    if args.html:
        # Review source as local HTML: all frames are visual compositions, controls inert by design.
        args.html.mkdir(parents=True,exist_ok=True)
        for id,s in SCREENS.items():
            (args.html/f'{id}.html').write_text(f'<!doctype html><html lang=en><meta charset=utf-8><title>{E(s["title"])}</title><style>{css}</style>{s["markup"]}')

if __name__=='__main__':
    ap=argparse.ArgumentParser();ap.add_argument('--content',type=Path,required=True,help='Good.Merge.Content checkout');ap.add_argument('--out',type=Path,default=HERE.parent/'mockups');ap.add_argument('--chromium',default=os.environ.get('CHROMIUM','/usr/bin/chromium'));ap.add_argument('--only',nargs='*');ap.add_argument('--html',type=Path);render(ap.parse_args())
