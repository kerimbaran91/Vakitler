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
k, j = al('/openapi/v1.json')
o = j['paths']['/api/PrayerTime/DateRange']['post']; print('DR', json.dumps(o, ensure_ascii=False)[:900])
for n, v in j['components']['schemas'].items():
    if 'Range' in n: print('SEMA', n, json.dumps(v)[:500])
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
def aralik(a, b):
    k, j = al('/api/PrayerTime/DateRange', {'cityId': 10518, 'startDate': a, 'endDate': b}, tok)
    d = j.get('data') if isinstance(j, dict) else None
    if not d: yaz(f'❌ {a} – {b}: {k}', json.dumps(j, ensure_ascii=False)[:400]); return
    r = {gun(x): ([str(x.get(v))[:5] for v in V], x.get('hijriDateLong')) for x in d}
    n = [g for g in r if g in tablo]
    f = [(g, r[g][0], tablo[g]['t']) for g in n if r[g][0] != tablo[g]['t']]
    h = [(g, r[g][1], tablo[g]['hicri']) for g in n if r[g][1] != tablo[g]['hicri']]
    yaz(f'**{a} – {b}: API {len(r)} gün verdi ({min(r)} … {max(r)}), {len(n)} gün / {len(n)*6} vakit karşılaştırıldı, {len(f)} gün farklı, hicri {len(h)} farklı**')
    print('FARK', f[:12], 'HICRI', h[:5])
aralik('2027-01-01', '2027-12-31')
aralik('2028-01-01', '2028-12-31')
k, j = al('/api/Quota/My', tok=tok); print('KOTA', json.dumps(j, ensure_ascii=False)[:2500])
