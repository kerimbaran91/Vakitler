"""Lädt Jahrestabellen einzelner Orte von der amtlichen Diyanet-Schnittstelle (Zugang nur aus GitHub-Secrets)."""
import datetime, json, os, pathlib, re, sys, time, urllib.error, urllib.request

API = 'https://awqatsalah.diyanet.gov.tr'
FELDER = ('fajr', 'sunrise', 'dhuhr', 'asr', 'maghrib', 'isha')
tok = None


def al(yol, veri=None):
    h = {'Accept': 'application/json', 'User-Agent': 'NamazVakitleri'}
    if tok: h['Authorization'] = 'Bearer ' + tok
    if veri is not None: veri = json.dumps(veri).encode(); h['Content-Type'] = 'application/json'
    try:
        with urllib.request.urlopen(urllib.request.Request(API + yol, veri, h), timeout=60) as r:
            return json.loads(r.read().decode('utf-8'))['data']
    except urllib.error.HTTPError as e:
        print('HTTP', e.code, yol, e.read().decode('utf-8', 'replace')[:300]); raise


def norm(s):
    s = s.strip().replace('İ', 'i').replace('I', 'i').replace('ı', 'i').lower()
    return ''.join({'ş': 's', 'ğ': 'g', 'ü': 'u', 'ö': 'o', 'ç': 'c', 'â': 'a', '̇': ''}.get(c, c) for c in s)


def finde(liste, name):
    t = [x for x in liste if norm(name) in (norm(x['name']), norm(x.get('code') or ''))]
    if not t: sys.exit(f'Bulunamadı: {name} · ' + ', '.join(x['name'] for x in liste)[:1500])
    return t[0]


def tage(xs):
    r = {}
    for x in xs:
        g = re.match(r'\d{4}-\d\d-\d\d', x['gregorianDateLongIso8601'])[0]
        t = [x[f][:5] for f in FELDER]
        if not all(re.match(r'([01]\d|2[0-3]):[0-5]\d$', v) for v in t) or t[:5] != sorted(t[:5]): raise SystemExit(f'Hatalı gün {g} {t}')
        r[g] = {'hicri': x['hijriDateLong'], 't': t}
    return r


tok = al('/Auth/Login', {'email': os.environ['DIYANET_USER'].strip(), 'password': os.environ['DIYANET_PASS'].strip()})['accessToken']
print('::add-mask::' + tok)
ordner = pathlib.Path('sehirler'); ordner.mkdir(exist_ok=True)
lp = ordner / 'liste.json'
liste = json.loads(lp.read_text(encoding='utf-8')) if lp.exists() else []
heute = datetime.date.today()
laender = None
for z in pathlib.Path('sehirler.txt').read_text(encoding='utf-8').splitlines():
    if not z.strip() or z.startswith('#'): continue
    land, il, ilce, zone = [p.strip() for p in z.split('|')]
    laender = laender or al('/api/Place/Countries')
    L = finde(laender, land); S = finde(al(f"/api/Place/States/{L['id']}"), il); C = finde(al(f"/api/Place/Cities/{S['id']}"), ilce)
    p = ordner / f"{C['id']}.json"
    alt = json.loads(p.read_text(encoding='utf-8'))['gunler'] if p.exists() else {}
    neu = dict(alt)
    y = heute.year
    if f'{y}-12-31' not in neu or heute.isoformat() not in neu:
        neu.update(tage(al(f"/api/PrayerTime/Monthly/{C['id']}")))
        if f'{y}-12-31' not in neu:
            neu.update(tage(al('/api/PrayerTime/DateRange', {'cityId': C['id'], 'startDate': heute.isoformat(), 'endDate': f'{y}-12-31'})))
    if f'{y + 1}-12-31' not in neu:
        neu.update(tage(al('/api/PrayerTime/DateRange', {'cityId': C['id'], 'startDate': f'{y + 1}-01-01', 'endDate': f'{y + 1}-12-31'})))
    ks = sorted(neu)
    n = (datetime.date.fromisoformat(ks[-1]) - datetime.date.fromisoformat(ks[0])).days + 1
    if n != len(ks): sys.exit(f'Eksik gün var: {n} yerine {len(ks)}')
    p.write_text(json.dumps({'id': C['id'], 'gunler': {k: neu[k] for k in ks}}, ensure_ascii=False, separators=(',', ':')), encoding='utf-8')
    det = al(f"/api/Place/CityDetail/{C['id']}")
    print('DETAY', json.dumps(det, ensure_ascii=False)[:600])
    kible = float(str(det.get('geographicQiblaAngle') or det['qiblaAngle']).replace(',', '.'))
    e = {'id': C['id'], 'kible': round(kible, 2), 'ad': C['name'].title() if C['name'].isascii() else C['name'], 'il': S['name'], 'ulke': L['name'], 'zone': zone, 'son': ks[-1]}
    liste = [x for x in liste if x['id'] != C['id']] + [e]
    print('TAMAM', e, len(ks), 'gün', ks[0], ks[-1], neu[heute.isoformat()])
lp.write_text(json.dumps(sorted(liste, key=lambda x: x['ad']), ensure_ascii=False, indent=0), encoding='utf-8')
