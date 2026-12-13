"""Diyanet: Vilsbiburg-Jahrestabelle holen -> assets/diyanet/<jahr>.json
Wird von GitHub Actions ausgeführt (nicht vom Programm)."""
import json, re, sys, os, urllib.request, html, pathlib

UA = {'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120 Safari/537.36',
      'Accept-Language': 'tr-TR,tr;q=0.9'}
BASE = 'https://namazvakitleri.diyanet.gov.tr'
DBG = pathlib.Path('out'); DBG.mkdir(exist_ok=True)

def get(url):
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=40) as r:
        return r.read().decode('utf-8', 'replace')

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
        if len(cells) >= 8 and re.match(r'\d\d\.\d\d\.\d{4}$', cells[0]):
            d, mth, y = cells[0].split('.')
            times = cells[-6:]
            if all(re.match(r'\d\d:\d\d$', t) for t in times):
                data[f'{y}-{mth}-{d}'] = {'hicri': cells[1], 't': times}
    return data

if __name__ == '__main__':
    rid = os.environ.get('DIYANET_ID') or discover()
    print('ID', rid)
    if not rid:
        sys.exit('Vilsbiburg bulunamadı')
    data = year_table(rid)
    years = {}
    for k, v in data.items():
        years.setdefault(k[:4], {})[k] = v
    for y, d in years.items():
        print('yıl', y, 'gün', len(d))
        if len(d) >= 360:
            p = pathlib.Path(f'assets/diyanet/{y}.json')
            new = json.dumps({'id': rid, 'yer': 'Vilsbiburg', 'gunler': dict(sorted(d.items()))}, ensure_ascii=False, indent=0)
            if not p.exists() or p.read_text() != new:
                p.write_text(new)
                print('YENİ', p)
