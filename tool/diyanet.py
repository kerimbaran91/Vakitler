"""Diyanet: Vilsbiburg-Jahrestabelle holen -> assets/diyanet/<jahr>.json
Wird von GitHub Actions ausgeführt (nicht vom Programm)."""
import json, re, sys, os, urllib.request, html, pathlib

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

if __name__ == '__main__':
    rid = os.environ.get('DIYANET_ID', '10518') or discover()
    print('ID', rid)
    if not rid:
        sys.exit('Vilsbiburg bulunamadı')
    data = year_table(rid)
    years = {}
    for k, v in data.items():
        years.setdefault(k[:4], {})[k] = v
    changed = False
    for y, d in sorted(years.items()):
        p = pathlib.Path(f'assets/diyanet/{y}.json')
        old = json.loads(p.read_text())['gunler'] if p.exists() else {}
        full_new, full_old = len(d) >= 360, len(old) >= 360
        if not old:
            merged = d                      # neues Jahr (auch teilweise)
        elif full_new and not full_old:
            merged = d                      # komplettes Jahr ist jetzt da
        else:
            # nur Korrekturen an vorhandenen Tagen übernehmen
            merged = dict(old)
            for k, v in d.items():
                if k in old and old[k] != v:
                    merged[k] = v
        if merged != old:
            p.write_text(json.dumps({'id': rid, 'yer': 'Vilsbiburg', 'gunler': dict(sorted(merged.items()))}, ensure_ascii=False, indent=0))
            print('YENİ', p, len(merged), 'gün')
            changed = True
        else:
            print('aynı', y, len(old), 'gün')
    # Alles zusammen für das Programm
    allg = {}
    for p in sorted(pathlib.Path('assets/diyanet').glob('*.json')):
        allg.update(json.loads(p.read_text())['gunler'])
    pathlib.Path('assets/diyanet_vakitler.json').write_text(json.dumps(allg, ensure_ascii=False, separators=(',', ':')))
    gh = os.environ.get('GITHUB_OUTPUT')
    if gh:
        with open(gh, 'a') as f:
            f.write(f'changed={"true" if changed else "false"}\n')
