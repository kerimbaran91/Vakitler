import os, re, json, html, urllib.request, urllib.error
B = 'https://awqatsalah.diyanet.gov.tr'
U, P = os.environ.get('DU', '').strip(), os.environ.get('DP', '').strip()
out = open(os.environ['GITHUB_STEP_SUMMARY'], 'a', encoding='utf8')
def yaz(*a):
    s = ' '.join(str(x) for x in a)
    for g in (P, U):
        if g: s = s.replace(g, '***')
    print(s, flush=True); out.write(s + '\n\n'); out.flush()
def al(path, data=None, tok=None, ham=False):
    h = {'Accept': '*/*' if ham else 'application/json', 'User-Agent': 'NamazVakitleri-deneme'}
    if tok: h['Authorization'] = 'Bearer ' + tok
    if data is not None: data = json.dumps(data).encode(); h['Content-Type'] = 'application/json'
    try:
        with urllib.request.urlopen(urllib.request.Request(B + path, data, h), timeout=40) as r: k, t = r.status, r.read().decode('utf8', 'replace')
    except urllib.error.HTTPError as e: k, t = e.code, e.read().decode('utf8', 'replace')
    except Exception as e: return 0, repr(e)
    if ham: return k, t
    try: return k, json.loads(t)
    except Exception: return k, t[:300]
yaz('## 0. Bilgiler:', 'kullanıcı adı', 'var' if U else 'YOK', '· şifre', 'var' if P else 'YOK')
k, t = al('/', ham=True)
print('ANA SAYFA', k)
print(re.sub(r'\n\s*\n+', '\n', html.unescape(re.sub(r'<[^>]+>', '\n', re.sub(r'(?s)<(script|style).*?</\1>', '', t))))[:7000])
print('BAGLANTILAR', sorted(set(re.findall(r'href="([^"]+)"', t))))
for s in ('/swagger/v1/swagger.json', '/openapi/v1.json', '/swagger/index.html', '/scalar/v1'):
    k, j = al(s); print('DOK', s, k)
    if isinstance(j, dict) and 'paths' in j:
        for p, v in j['paths'].items(): print('  ', ','.join(v).upper(), p, [x.get('name') for m in v.values() if isinstance(m, dict) for x in m.get('parameters', [])])
        break
yaz('## 1. Giriş')
tok = None
for p in ('/Auth/Login', '/api/Auth/Login'):
    k, j = al(p, {'email': U, 'password': P})
    tok = (j.get('data') or {}).get('accessToken') if isinstance(j, dict) and isinstance(j.get('data'), dict) else None
    if tok: print('::add-mask::' + tok); yaz('✅ Giriş başarılı', p); break
    yaz('❌', p, k, str(j.get('message') if isinstance(j, dict) else j)[:200])
if not tok: raise SystemExit(1)
k, j = al('/api/Quota/My', tok=tok); print('KOTA', k, json.dumps(j, ensure_ascii=False)[:3500])
tablo = {}
for y in ('2026', '2027'): tablo.update(json.load(open(f'assets/diyanet/{y}.json', encoding='utf8'))['gunler'])
V = ('fajr', 'sunrise', 'dhuhr', 'asr', 'maghrib', 'isha')
def gun(x):
    for n in ('gregorianDateShortIso8601', 'gregorianDateShort', 'gregorianDateLongIso8601'):
        s = str(x.get(n) or '')
        if m := re.match(r'(\d\d)\.(\d\d)\.(\d{4})', s): return f'{m[3]}-{m[2]}-{m[1]}'
        if m := re.match(r'\d{4}-\d\d-\d\d', s): return m[0]
for ad in ('Daily', 'Monthly'):
    k, j = al(f'/api/PrayerTime/{ad}/10518', tok=tok)
    d = j.get('data') if isinstance(j, dict) else None
    yaz(f'## 2. {ad} – Vilsbiburg (10518):', k, '' if d else str(j)[:300])
    if not d: continue
    d = d if isinstance(d, list) else [d]
    print('ORNEK', json.dumps(d[0], ensure_ascii=False)[:900])
    n = f = 0; yok = []
    for x in d:
        g = gun(x); a = [str(x.get(v))[:5] for v in V]; b = tablo.get(g, {}).get('t')
        if not b: yok.append(g); continue
        n += 1; m = [(v, p, q) for v, p, q in zip(V, a, b) if p != q]; f += len(m)
        yaz(g, ' '.join(a), '✅' if not m else f'❌ {m}')
    yaz(f'**{ad}: {n} gün, {n*6} vakit karşılaştırıldı, {f} fark**' + (f', tabloda olmayan: {yok}' if yok else ''))
k, j = al('/api/Quota/My', tok=tok); print('KOTA SONRA', k, json.dumps(j, ensure_ascii=False)[:3500])
