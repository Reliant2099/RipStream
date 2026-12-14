"""Assemble the offline RipStream manual. Python 3.10+ with the standard library."""
from pathlib import Path
import html, base64, mimetypes, math, re, sys
root=Path(__file__).resolve().parent
def read(f): return (root/f).read_text(encoding='utf-8')
def asset(name):
    mime={'.png':'image/png','.mp4':'video/mp4'}[Path(name).suffix]
    return 'data:'+mime+';base64,'+base64.b64encode((root/name).read_bytes()).decode('ascii')
def esc(s):return html.escape(s,quote=True)
icons={
'grid':'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
'play':'M9 7l8 5-8 5z M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0',
'gear':'M3 5h9m4 0h5M3 12h3m4 0h11M3 19h11m4 0h3M12 3h4v4h-4zM6 10h4v4H6zM14 17h4v4h-4z',
'monitor':'M4 4h16q2 0 2 2v9q0 2-2 2H4q-2 0-2-2V6q0-2 2-2z M12 17v4m-4 0h8',
'cut':'M10 10l10-7M10 14l10 7M10 7a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0M10 17a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0M9 9l4 3-4 3',
'list':'M3 5h17M3 10h11M3 15h7M3 20h7m5-8 7 4-7 4z',
'lock':'M5 10h14v11H5zM8 10V7a4 4 0 0 1 8 0v3M12 14v3',
'globe':'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M2 12h20M12 2q-8 10 0 20M12 2q8 10 0 20',
'phone':'M7 2h10q2 0 2 2v16q0 2-2 2H7q-2 0-2-2V4q0-2 2-2zM11 18h2',
'box':'M3 4h18v5H3zM5 9v11h14V9m-9 4h4',
'server':'M3 3h18v7H3zM3 14h18v7H3zM6 6.5h.7m-.7 11h.7',
'clock':'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M12 6v6l4 2',
'keys':'M2 5h20v14H2zM5 9h.5m4 0h.5m4 0h.5m4 0h.5M5 12h.5m4 0h.5m4 0h.5m4 0h.5M8 15h8',
'help':'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M9 9a3 3 0 0 1 6 0c0 2-3 2-3 5m0 3v.1',
'right':'M4 12h16m-6-6 6 6-6 6','left':'M20 12H4m6-6-6 6 6 6',
'expand':'M3 9V3h6m6 0h6v6m0 6v6h-6m-6 0H3v-6',
'search':'M18 10a8 8 0 1 1-16 0 8 8 0 1 1 16 0M16 16l5 5',
'sun':'M17 12a5 5 0 1 1-10 0 5 5 0 1 1 10 0M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1.5 1.5m11 11L19 19M5 19l1.5-1.5m11-11L19 5',
'moon':'M20.7 14A9 9 0 1 1 10 3.3 7.5 7.5 0 0 0 20.7 14Z',
'print':'M6 8V3h12v5M6 17H3V8h18v9h-3M6 13h12v8H6zm11-2h1',
'close':'M5 5l14 14M5 19 19 5','menu':'M3 6h18M3 12h18M3 18h18',
'copy':'M8 8h12v13H8zM4 16V3h12',
'info':'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M12 11v6m0-10v.2',
'down':'M12 3v12m-5-5 5 5 5-5M3 15v5h18v-5','film':'M3 4h18v16H3zM7 4v16M17 4v16M3 9h4m10 0h4M3 15h4m10 0h4M7 12h10',
'check':'M20 6 9 17l-5-5','note':'M9 18V5l11-2v13M9 9l11-2M9 18a3.5 2.5 0 1 1-7 0 3.5 2.5 0 1 1 7 0m11-2a3.5 2.5 0 1 1-7 0 3.5 2.5 0 1 1 7 0'}
def icon(name):
    return f'<svg class="ico" aria-hidden="true" viewBox="0 0 24 24"><use href="#i-{name}"/></svg>'
def wave():
    bars=''
    for x in range(0,493,5):
        scale=(.13+.87*abs(math.sin(x*.134)*math.cos(.032*x))**.9)
        height=sum(a*math.exp(-((x-p)/w)**2) for p,w,a in [(120,29,52),(201,36,93),(288,35,116),(367,31,63),(443,25,23)])
        h=1.6+height*(.30+.70*scale)
        bars+=f'<path d="M{x} {150-h:.1f}v{2*h:.1f}"/>'
    rulers=''.join(f'<path d="M{x} 39v{9 if x%60==0 else 4}M{x} 261v-{9 if x%60==0 else 4}"/>' for x in range(0,500,12))
    return f'''<svg class="wave" viewBox="0 0 490 300" preserveAspectRatio="none" aria-hidden="true">
    <defs><linearGradient id="tones" gradientUnits="userSpaceOnUse" x1="0" y1="0" x2="490" y2="0"><stop stop-color="#66ebbc" stop-opacity="0"/><stop offset=".27" stop-color="#70edbe"/><stop offset=".56" stop-color="#6dd3ff"/><stop offset=".81" stop-color="#b5a0fb"/><stop offset="1" stop-color="#b5a0fb" stop-opacity=".1"/></linearGradient>
    <pattern id="mesh" width="24" height="24" patternUnits="userSpaceOnUse"><circle cx="0.9" cy="0.9" r=".85" fill="#8fa5c2" opacity=".22"/></pattern></defs>
    <rect x="50" y="50" width="440" height="197" fill="url(#mesh)"/><g stroke="#98bddf" stroke-width="1" opacity=".23">{rulers}</g>
    <g stroke="url(#tones)" stroke-width="3.2" stroke-linecap="round">{bars}</g></svg>'''
def figure(match):
    name,alt=match.groups()
    return f'<figure class="{"wide" if name=="studio" else ""}"><button type="button" class="shot" aria-label="Enlarge {esc(alt)}"><img src="{asset(name+".png")}" alt="{esc(alt)}"><span class="zoom">{icon("expand")}</span></button><figcaption>{esc(alt)}</figcaption></figure>'
def body(s):
    s=re.sub(r'@@([a-z/]+)\|([^@\n]+)@@',figure,s)
    s=re.sub(r'\{\{(\w+)\}\}',lambda m:icon(m[1]),s)
    return s.replace('WAVEFORM',wave()).replace('SAMPLEFILE',asset('sample.mp4'))
def assemble():
    source=read('chapters.html').strip()
    pages=[];nav=[];group=''
    for part in source.split('<!--chapter ')[1:]:
        head,content=part.split('-->',1)
        category,page,ico,short,title,lead,search=head.strip().split('|')
        if category!=group:
            nav.append(f'<div class="group">{esc(category)}</div>');group=category
        nav.append(f'<a href="#{page}">{icon(ico)}<span>{esc(short)}</span></a>')
        intro='' if page=='start' else f'<header><div class="eyebrow">{icon(ico)} {esc(category)}</div><h1 tabindex="-1">{esc(title)}</h1><p>{esc(lead)}</p></header>'
        pages.append(f'<article id="{page}" data-name="{esc(short)}" data-search="{esc(search)}" aria-label="{esc(short)}">{intro}{body(content)}</article>')
    top=read('layout.html')
    symbols=''.join(f'<symbol id="i-{k}" viewBox="0 0 24 24"><path d="{v}"/></symbol>' for k,v in icons.items())
    return (top.replace('@@STYLE@@',read('style.css')).replace('@@SYMBOLS@@',symbols)
            .replace('@@LOGO@@',asset("logo.png")).replace('@@NAV@@','\n'.join(nav))
            .replace('@@BODY@@','\n'.join(pages)).replace('@@SCRIPT@@',read('controls.js')))
if __name__=='__main__':
    target=Path(sys.argv[1]) if len(sys.argv)>1 else root/'RipStream User Manual.html'
    text=assemble()
    assert '@@' not in text and '{{' not in text
    target.write_text(text,encoding='utf-8')
    print(f'{target.name} · {len(text.encode()):,} bytes · {text.count("<article ")} chapters')

