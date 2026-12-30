"""Diyanet: Vilsbiburg-Jahrestabelle holen -> assets/diyanet/<jahr>.json
Wird von GitHub Actions ausgeführt (nicht vom Programm)."""
import datetime, json, re, sys, os, urllib.request, html, pathlib

UA = {'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120 Safari/537.36',
      'Accept-Language': 'tr-TR,tr;q=0.9'}
BASE = 'https://namazvakitleri.diyanet.gov.tr'
AYLAR = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık']
DBG = pathlib.Path('out'); DBG.mkdir(exist_ok=True)

def get(url):
    # Diyanet antwortet manchmal langsam: bis zu 5 Versuche mit Wartezeit
    import time
    last = None
    for attempt in range(5):
        try:
            req = urllib.request.Request(url, headers=UA)
            with urllib.request.urlopen(req, timeout=60) as r:
                return r.read().decode('utf-8', 'replace')
        except Exception as e:
            last = e
            print(f'Deneme {attempt + 1} başarısız: {e}')
            time.sleep(30 * (attempt + 1))
    raise last

def discover():
    """Vilsbiburg-ID über die Bölge-Auswahl suchen."""
    home = get(BASE + '/tr-TR')
    (DBG / 'home.html').write_text(home)
    for m in re.finditer(r'(GetRegList[^"\']*)', home):
        print('endpoint', m.group(1))
    # Länder-Optionen
    countries = re.findall(r'<option[^>]*value="(\d+)"[^>]*>\s*([^<]+?)\s*</option>', home)
    de = [c for c in countries if 'ALMANYA' in c[1].upper()]
    print('countries', len(countries), de)
    cid = de[0][0] if de else '13'
    st = get(f'{BASE}/tr-TR/home/GetRegList?ChangeType=country&CountryId={cid}&Culture=tr-TR')
    (DBG / 'states.json').write_text(st)
    states = json.loads(st)
    sl = states.get('StateList') or []
    bay = [s for s in sl if 'BAYERN' in json.dumps(s, ensure_ascii=False).upper() or 'BAVYERA' in json.dumps(s, ensure_ascii=False).upper()]
    print('states', len(sl), bay)
    sid = bay[0]['SehirID'] if bay else None
    ct = get(f'{BASE}/tr-TR/home/GetRegList?ChangeType=state&CountryId={cid}&StateId={sid}&Culture=tr-TR')
    (DBG / 'cities.json').write_text(ct)
    cities = json.loads(ct).get('StateRegionList') or []
    v = [c for c in cities if 'VILSBIBURG' in json.dumps(c, ensure_ascii=False).upper()]
    print('cities', len(cities), v)
    return v[0]['IlceID'] if v else None

def year_table(rid):
    page = get(f'{BASE}/tr-TR/{rid}')
    (DBG / 'vakit.html').write_text(page)
    title = re.search(r'<title>(.*?)</title>', page, re.S)
    print('title', html.unescape(title.group(1).strip()) if title else '?')
    rows = re.findall(r'<tr[^>]*>(.*?)</tr>', page, re.S)
    data = {}
    for r in rows:
        cells = [html.unescape(re.sub(r'<[^>]+>', '', c)).strip() for c in re.findall(r'<td[^>]*>(.*?)</td>', r, re.S)]
        if len(cells) < 8:
            continue
        m1 = re.match(r'(\d\d)\.(\d\d)\.(\d{4})$', cells[0])
        m2 = re.match(r'(\d{1,2}) (\S+) (\d{4})', cells[0])
        if m1:
            d, mth, y = m1.groups()
        elif m2 and m2.group(2) in AYLAR:
            d, mth, y = m2.group(1).zfill(2), str(AYLAR.index(m2.group(2)) + 1).zfill(2), m2.group(3)
        else:
            continue
        if True:
            times = cells[-6:]
            if all(re.match(r'\d\d:\d\d$', t) for t in times):
                data[f'{y}-{mth}-{d}'] = {'hicri': cells[1], 't': times}
    return data

# ---- Amtliche Schnittstelle (Awqat Salah) als zweite Quelle ----
# Zugang nur über die GitHub-Secrets DIYANET_USER / DIYANET_PASS, nie im Programm.
# Grenzen je Ort: Monatsabruf 10 pro Tag, Zeitraum-Abruf 10 pro Monat -> Zeitraum nur, wenn es etwas zu prüfen oder zu ergänzen gibt.
API = 'https://awqatsalah.diyanet.gov.tr'
FELDER = ('fajr', 'sunrise', 'dhuhr', 'asr', 'maghrib', 'isha')

class Api:
    def __init__(self, rid):
        self.rid, self.tok = int(rid), None
        u, p = os.environ.get('DIYANET_USER', '').strip(), os.environ.get('DIYANET_PASS', '').strip()
        if not (u and p):
            print('::warning::Diyanet API: giriş bilgisi yok'); return
        try:
            self.tok = self._al('/Auth/Login', {'email': u, 'password': p})['accessToken']
            print('::add-mask::' + self.tok)
            print('API girişi başarılı')
        except Exception as e:
            print('::warning::Diyanet API girişi olmadı:', type(e).__name__, getattr(e, 'code', ''))

    def _al(self, yol, veri=None):
        h = {'Accept': 'application/json', 'User-Agent': 'NamazVakitleri'}
        if self.tok: h['Authorization'] = 'Bearer ' + self.tok
        if veri is not None: veri = json.dumps(veri).encode(); h['Content-Type'] = 'application/json'
        with urllib.request.urlopen(urllib.request.Request(API + yol, veri, h), timeout=60) as r:
            return json.loads(r.read().decode('utf-8'))['data']

    def _gunler(self, ad, *a):
        """{gün: {'hicri', 't'}} oder None, wenn nicht erreichbar"""
        if not self.tok: return None
        try:
            r = {}
            for x in self._al(*a):
                g = re.match(r'\d{4}-\d\d-\d\d', x['gregorianDateLongIso8601'])[0]
                t = [x[f][:5] for f in FELDER]
                if not all(re.match(r'\d\d:\d\d$', v) for v in t) or t != sorted(t): raise ValueError(f'{g} {t}')
                r[g] = {'hicri': x['hijriDateLong'], 't': t}
            print(f'API {ad}: {len(r)} gün'); return r or None
        except Exception as e:
            print(f'::warning::Diyanet API {ad} alınamadı:', type(e).__name__, getattr(e, 'code', '')); return None

    def ay(self): return self._gunler('aylık', f'/api/PrayerTime/Monthly/{self.rid}')
    def aralik(self, a, b): return self._gunler(f'{a} – {b}', '/api/PrayerTime/DateRange', {'cityId': self.rid, 'startDate': a, 'endDate': b})

def birlestir(alt, site):
    """Neue Tage und Korrekturen der Webseite in die Tabelle übernehmen (Jahr für Jahr)."""
    neu = dict(alt)
    for y in sorted({k[:4] for k in site}):
        d = {k: v for k, v in site.items() if k[:4] == y}
        old = {k: v for k, v in alt.items() if k[:4] == y}
        if not old or (len(d) >= 360 and len(old) < 360): neu.update(d)
        else: neu.update({k: v for k, v in d.items() if k in old})
    return neu

def karar(alt, site, api, bugun):
    """-> (neue Tabelle, Fehlertext oder None). Bei Widerspruch bleibt die alte Tabelle."""
    neu = birlestir(alt, site)
    # Webseite ausgefallen und die Tabelle geht zu Ende: Folgejahr von der API holen
    if not site and alt and (datetime.date.fromisoformat(max(alt)) - bugun).days < 40:
        y = int(max(alt)[:4]) + 1
        neu.update({k: v for k, v in (api.aralik(f'{y}-01-01', f'{y}-12-31') or {}).items() if k not in alt})
    diff = sorted(k for k in neu if neu[k] != alt.get(k) and k >= bugun.isoformat())
    if diff and site:
        for y in sorted({k[:4] for k in diff}):
            t = [k for k in diff if k[:4] == y]
            a = api.aralik(t[0], t[-1])
            if a is None: print('::warning::Değişiklik API ile doğrulanamadı, site esas alındı'); continue
            f = [k for k in t if k in a and a[k]['t'] != neu[k]['t']]
            if f: return alt, f'Site ve API farklı ({len(f)} gün, ilk: {f[0]} site {neu[f[0]]["t"]} API {a[f[0]]["t"]}) – hiçbir şey değiştirilmedi'
    a = api.ay()
    if a:
        o = [k for k in a if k in neu]; f = [k for k in o if a[k]['t'] != neu[k]['t']]
        print(f'Tablo ile API karşılaştırması: {len(o)} gün, {len(o) * 6} vakit, {len(f)} gün farklı')
        if f: return alt, f'Tablo ve API farklı ({len(f)} gün, ilk: {f[0]} tablo {neu[f[0]]["t"]} API {a[f[0]]["t"]}) – hiçbir şey değiştirilmedi'
    return neu, None

if __name__ == '__main__':
    rid = os.environ.get('DIYANET_ID', '10518') or discover()
    print('ID', rid)
    if not rid:
        sys.exit('Vilsbiburg bulunamadı')
    api = Api(rid)
    try:
        site = year_table(rid)
        print('Site:', len(site), 'gün')
    except Exception as e:
        site = {}
        print('::warning::Diyanet sitesine ulaşılamadı:', e)
        if not api.tok: sys.exit('Ne site ne API ulaşılabilir')
    ordner = pathlib.Path('assets/diyanet')
    alt = {}
    for p in sorted(ordner.glob('*.json')):
        alt.update(json.loads(p.read_text(encoding='utf-8'))['gunler'])
    neu, fehler = karar(alt, site, api, datetime.date.today())
    changed = neu != alt
    for y in sorted({k[:4] for k in neu}):
        d = {k: neu[k] for k in sorted(neu) if k[:4] == y}
        if d == {k: v for k, v in alt.items() if k[:4] == y}:
            print('aynı', y, len(d), 'gün'); continue
        (ordner / f'{y}.json').write_text(json.dumps({'id': rid, 'yer': 'Vilsbiburg', 'gunler': d}, ensure_ascii=False, indent=0), encoding='utf-8')
        print('YENİ', y, len(d), 'gün')
    if changed:
        pathlib.Path('assets/diyanet_vakitler.json').write_text(json.dumps({k: neu[k] for k in sorted(neu)}, ensure_ascii=False, separators=(',', ':')), encoding='utf-8')
    gh = os.environ.get('GITHUB_OUTPUT')
    if gh:
        with open(gh, 'a') as f:
            f.write(f'changed={"true" if changed else "false"}\n')
    if fehler: sys.exit('::error::' + fehler)
