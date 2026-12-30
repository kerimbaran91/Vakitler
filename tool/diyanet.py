"""Vilsbiburg-Gebetszeiten von der amtlichen Diyanet-API (Awqat Salah) -> assets/diyanet/<jahr>.json
Einzige Quelle (Kerims Entscheidung vom 30.12.2026). Läuft nur in GitHub Actions, nie im Programm;
Zugang über die Secrets DIYANET_USER / DIYANET_PASS.
Grenzen je Ort: Monatsabruf 10 pro Tag, Zeitraum-Abruf (bis 1 Jahr) 10 pro Monat."""
import datetime, json, os, pathlib, re, sys, time, urllib.error, urllib.request
from zoneinfo import ZoneInfo

ID = 10518  # Vilsbiburg
API = 'https://awqatsalah.diyanet.gov.tr'
FELDER = ('fajr', 'sunrise', 'dhuhr', 'asr', 'maghrib', 'isha')
ORDNER = pathlib.Path('assets/diyanet')
BERLIN = ZoneInfo('Europe/Berlin')

class Api:
    tok = None

    def _al(self, yol, veri=None):
        h = {'Accept': 'application/json', 'User-Agent': 'NamazVakitleri'}
        if self.tok: h['Authorization'] = 'Bearer ' + self.tok
        if veri is not None: veri = json.dumps(veri).encode(); h['Content-Type'] = 'application/json'
        for n in range(5):  # bei Störung bis zu 5 Versuche; eine klare Absage (4xx) nicht wiederholen
            try:
                with urllib.request.urlopen(urllib.request.Request(API + yol, veri, h), timeout=60) as r:
                    return json.loads(r.read().decode('utf-8'))['data']
            except urllib.error.HTTPError as e:
                if e.code < 500 or n == 4: raise
            except Exception:
                if n == 4: raise
            time.sleep(30 * (n + 1))

    def giris(self):
        self.tok = self._al('/Auth/Login', {'email': os.environ['DIYANET_USER'].strip(), 'password': os.environ['DIYANET_PASS'].strip()})['accessToken']
        print('::add-mask::' + self.tok)
        print('API girişi başarılı')

    @staticmethod
    def _gunler(liste):
        r = {}
        for x in liste:
            t = [x[f][:5] for f in FELDER]
            r[re.match(r'\d{4}-\d\d-\d\d', x['gregorianDateLongIso8601'])[0]] = {'hicri': x['hijriDateLong'], 't': t}
        return r

    def ay(self):
        r = self._gunler(self._al(f'/api/PrayerTime/Monthly/{ID}')); print('API aylık:', len(r), 'gün'); return r

    def aralik(self, a, b):
        """Zeitraum; {} wenn Diyanet ihn (noch) nicht anbietet oder das Kontingent verbraucht ist"""
        try: r = self._gunler(self._al('/api/PrayerTime/DateRange', {'cityId': ID, 'startDate': a, 'endDate': b}))
        except urllib.error.HTTPError as e:
            print(f'API {a} – {b}: henüz verilmiyor ({e.code})'); return {}
        print(f'API {a} – {b}:', len(r), 'gün'); return r

def utc_dk(g, s):
    """Minuten seit Mitternacht in Weltzeit, damit die Zeitumstellung beim Vergleich nicht stört"""
    d = datetime.datetime.fromisoformat(f'{g}T{s}').replace(tzinfo=BERLIN)
    return int(s[:2]) * 60 + int(s[3:]) - d.utcoffset().total_seconds() / 60

def hatali(alt, neu):
    """Unplausible Werte finden: falsche Reihenfolge oder mehr als 6 Min. Abstand zum bisherigen Wert bzw. zum gleichen Tag des Vorjahres"""
    for g in sorted(neu):
        t = neu[g]['t']
        if len(t) != 6 or not all(re.match(r'([01]\d|2[0-3]):[0-5]\d$', v) for v in t) or t != sorted(t): return f'{g} {t}'
        v = g if g in alt else f'{int(g[:4]) - 1}{g[4:]}'
        if v.endswith('02-29') and v not in alt: v = v[:8] + '28'
        if v in alt and any(abs(utc_dk(g, a) - utc_dk(v, b)) > 6 for a, b in zip(t, alt[v]['t'])): return f'{g} {t} – önceki {v} {alt[v]["t"]}'
    return None

def topla(alt, api, bugun):
    """Neue Daten holen: täglich der nächste Monat, am 1. und 15. der Rest des Jahres, montags das Folgejahr, solange es fehlt."""
    neu = dict(api.ay())
    if not neu: raise RuntimeError('API boş cevap verdi')
    y = bugun.year
    if bugun.day in (1, 15): neu.update(api.aralik(bugun.isoformat(), f'{y}-12-31'))
    if sum(k[:4] == str(y + 1) for k in alt) < 365 and bugun.weekday() == 0:
        neu.update(api.aralik(f'{y + 1}-01-01', f'{y + 1}-12-31'))
    # Folgejahr nur am Stück übernehmen, sonst gäbe es im Dezember jeden Tag ein Update in der Moschee.
    # Fehlt es kurz vor Schluss immer noch, die nächsten Wochen aus dem Monatsabruf nehmen.
    son = max(alt)
    if max(neu) < f'{y + 1}-12-31' and son >= (bugun + datetime.timedelta(10)).isoformat():
        neu = {k: v for k, v in neu.items() if k <= son}
    return neu

if __name__ == '__main__':
    alt = {}
    for p in sorted(ORDNER.glob('*.json')): alt.update(json.loads(p.read_text(encoding='utf-8'))['gunler'])
    bugun = datetime.datetime.now(BERLIN).date()
    api = Api()
    try:
        api.giris()
        gelen = topla(alt, api, bugun)
    except Exception as e:
        sys.exit(f'::error::Diyanet API alınamadı ({type(e).__name__} {getattr(e, "code", "")}) – tablo olduğu gibi kaldı, son gün {max(alt)}')
    if h := hatali(alt, gelen): sys.exit(f'::error::API verisi şüpheli: {h} – hiçbir şey değiştirilmedi')
    fark = [k for k in gelen if k in alt and alt[k] != gelen[k]]
    print(f'Tablo ile API: {sum(k in alt for k in gelen)} gün karşılaştırıldı, {len(fark)} gün değişti, {sum(k not in alt for k in gelen)} yeni gün')
    neu = {**alt, **gelen}
    if neu != alt:
        for y in sorted({k[:4] for k in gelen}):
            d = {k: neu[k] for k in sorted(neu) if k[:4] == y}
            (ORDNER / f'{y}.json').write_text(json.dumps({'id': str(ID), 'yer': 'Vilsbiburg', 'gunler': d}, ensure_ascii=False, indent=0), encoding='utf-8')
        pathlib.Path('assets/diyanet_vakitler.json').write_text(json.dumps({k: neu[k] for k in sorted(neu)}, ensure_ascii=False, separators=(',', ':')), encoding='utf-8')
    print('YENİ' if neu != alt else 'Değişiklik yok', '· son gün', max(neu))
    if gh := os.environ.get('GITHUB_OUTPUT'):
        with open(gh, 'a') as f: f.write(f'changed={"true" if neu != alt else "false"}\n')
