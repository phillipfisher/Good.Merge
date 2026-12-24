#!/usr/bin/env python3
"""Alternative offline screenshot renderer for Linux GTK3/WebKitGTK 4.1.
Run against an available X11 display with GDK_SCALE=2. Renders the identical HTML/CSS source.
Only open local fixtures; do not reuse this utility as a general web browser.
"""
import argparse, ctypes as C, json, tempfile, os, sys
from pathlib import Path
from ctypes import c_void_p as P,c_int as I,c_uint as U,c_char_p as S,c_ulong as L,c_ssize_t as Z
from PIL import Image
import render as R

libs={k:C.CDLL(v) for k,v in {'gtk':'libgtk-3.so.0','webkit':'libwebkit2gtk-4.1.so.0','gobject':'libgobject-2.0.so.0','glib':'libglib-2.0.so.0','cairo':'libcairo.so.2','jsc':'libjavascriptcoregtk-4.1.so.0'}.items()}
def fn(lib,name,args,ret=None):
    f=getattr(libs[lib],name);f.argtypes=args;f.restype=ret;return f
init=fn('gtk','gtk_init',[P,P]); winnew=fn('gtk','gtk_window_new',[I],P); resize=fn('gtk','gtk_window_resize',[P,I,I]); setreq=fn('gtk','gtk_widget_set_size_request',[P,I,I]); add=fn('gtk','gtk_container_add',[P,P]); show=fn('gtk','gtk_widget_show_all',[P]); main=fn('gtk','gtk_main',[]); quit=fn('gtk','gtk_main_quit',[]); newview=fn('webkit','webkit_web_view_new',[],P); load=fn('webkit','webkit_web_view_load_uri',[P,S]); get_snap=fn('webkit','webkit_web_view_get_snapshot',[P,I,I,P,P,P]); finish=fn('webkit','webkit_web_view_get_snapshot_finish',[P,P,P],P); write=fn('cairo','cairo_surface_write_to_png',[P,S],I); destroy=fn('cairo','cairo_surface_destroy',[P]); signal=fn('gobject','g_signal_connect_data',[P,S,P,P,P,I],L); timeout=fn('glib','g_timeout_add',[U,P,P],U); evaluate=fn('webkit','webkit_web_view_evaluate_javascript',[P,S,Z,S,S,P,P,P]); evaluate_finish=fn('webkit','webkit_web_view_evaluate_javascript_finish',[P,P,P],P); asstring=fn('jsc','jsc_value_to_string',[P],P); free=fn('glib','g_free',[P]); unref=fn('gobject','g_object_unref',[P])
CHECK=b'''JSON.stringify({images:[...document.images].filter(i=>!i.complete||!i.naturalWidth).map(i=>i.src),viewport:[innerWidth,innerHeight],horizontal:document.documentElement.scrollWidth>innerWidth,scrollSections:[...document.querySelectorAll('.body,.sheetbody')].filter(e=>e.scrollHeight>e.clientHeight+2).map(e=>({class:e.className,overflow:e.scrollHeight-e.clientHeight})),board:[...document.querySelectorAll('.board')].map(b=>({width:b.clientWidth,height:b.clientHeight,cellCount:b.children.length})),clipping:[...document.querySelectorAll('.btn,.header h1,.setting .name')].filter(e=>e.scrollWidth>e.clientWidth+2).map(e=>e.textContent)})'''

def run(args):
    R.init(args.content.resolve());R.build();out=args.out.resolve();out.mkdir(parents=True,exist_ok=True)
    css=R.CSS+'\n.large-text .setting .name{font-size:19px}.large-text .setting .desc{font-size:15px}.large-text .setting{min-height:74px;align-items:center}.large-text .header h1{font-size:25px}'
    meta={id:{k:v for k,v in s.items() if k!='markup'}|{'file':f'mockups/{id}.jpg'} for id,s in R.SCREENS.items()}
    ids=[id for id in R.SCREENS if not args.only or id in args.only];report=[]; errors=[]; current=-1
    init(None,None);window=winnew(0);view=newview();add(window,view);show(window)
    with tempfile.TemporaryDirectory(prefix='merge-webkit-') as td:
        tmp=Path(td)
        def fail(e):errors.append(str(e));print('ERROR',e,flush=True);quit()
        @C.CFUNCTYPE(I,P)
        def next_page(data):
            nonlocal current
            try:
                current+=1
                if current==len(ids):quit();return 0
                id=ids[current];s=R.SCREENS[id];w,h=s['size'];setreq(view,w,h);resize(window,w,h)
                path=tmp/f'{id}.html';path.write_text(f'<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{R.E(s["title"])}</title><style>{css}</style></head><body>{s["markup"]}</body></html>');load(view,path.as_uri().encode());return 0
            except Exception as e:fail(e);return 0
        @C.CFUNCTYPE(None,P,P,P)
        def snapdone(src,res,data):
            try:
                id=ids[current];s=R.SCREENS[id]; surface=finish(view,res,None); assert surface,'No screenshot surface'
                png=tmp/'current.png';assert write(surface,str(png).encode())==0;destroy(surface)
                with Image.open(png) as im:
                    expect=tuple(x*int(os.getenv('GDK_SCALE','1')) for x in s['size']); assert im.size==expect,(id,im.size,expect); im.save(out/f'{id}.jpg',quality=88,subsampling=2)
                c=report[-1];print(id,s['size'],c['scrollSections'],c['clipping'],flush=True);timeout(10,next_page,None)
            except Exception as e:fail(e)
        @C.CFUNCTYPE(None,P,P,P)
        def checkdone(src,res,data):
            try:
                id=ids[current];v=evaluate_finish(view,res,None);assert v,'JavaScript check failed';r=asstring(v);s=C.string_at(r).decode();free(r);unref(v);c=json.loads(s);report.append({'id':id,**c})
                assert not c['images'],(id,c['images']);assert not c['horizontal'],id;assert c['viewport']==list(R.SCREENS[id]['size']),(id,c['viewport'])
                for bo in c['board']:assert bo['cellCount']==36 and abs(bo['width']-bo['height'])<3 and bo['width']>0,(id,bo)
                get_snap(view,0,0,None,snapdone,None)
            except Exception as e:fail(e)
        @C.CFUNCTYPE(I,P)
        def check(data):evaluate(view,CHECK,len(CHECK),None,None,None,checkdone,None);return 0
        @C.CFUNCTYPE(None,P,I,P)
        def loaded(view,event,data):
            if event==3:timeout(250,check,None)
        signal(view,b'load-changed',loaded,None,None,0);timeout(50,next_page,None);main()
    if errors:raise RuntimeError(errors)
    if not args.only:
        (out.parent/'screen-index.json').write_text(json.dumps(meta,indent=2,ensure_ascii=False)+'\n');(out.parent/'render-check.json').write_text(json.dumps(report,indent=2)+'\n')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--content',required=True,type=Path);p.add_argument('--out',default=R.HERE.parent/'mockups',type=Path);p.add_argument('--only',nargs='*');run(p.parse_args())
