import json, re, sys
sys.path.insert(0, 'tool')
from de_ayet import AYET_DE
from de_hadis import HADIS_DE
S = {
"Bakara":("Al-Baqara","البقرة"),"Âl-i İmrân":("Al Imran","آل عمران"),"Nisâ":("An-Nisa","النساء"),"Mâide":("Al-Maida","المائدة"),
"En'âm":("Al-An'am","الأنعام"),"A'râf":("Al-A'raf","الأعراف"),"Enfâl":("Al-Anfal","الأنفال"),"Tevbe":("At-Tauba","التوبة"),
"Yûnus":("Yunus","يونس"),"Hûd":("Hud","هود"),"Yûsuf":("Yusuf","يوسف"),"Ra'd":("Ar-Ra'd","الرعد"),"İbrâhîm":("Ibrahim","إبراهيم"),
"Hicr":("Al-Hijr","الحجر"),"Nahl":("An-Nahl","النحل"),"İsrâ":("Al-Isra","الإسراء"),"Kehf":("Al-Kahf","الكهف"),"Tâhâ":("Ta-Ha","طه"),
"Enbiyâ":("Al-Anbiya","الأنبياء"),"Hac":("Al-Hajj","الحج"),"Mü'minûn":("Al-Mu'minun","المؤمنون"),"Nûr":("An-Nur","النور"),
"Furkân":("Al-Furqan","الفرقان"),"Şuarâ":("Asch-Schu'ara","الشعراء"),"Neml":("An-Naml","النمل"),"Kasas":("Al-Qasas","القصص"),
"Ankebût":("Al-Ankabut","العنكبوت"),"Rûm":("Ar-Rum","الروم"),"Lokmân":("Luqman","لقمان"),"Ahzâb":("Al-Ahzab","الأحزاب"),
"Fâtır":("Fatir","فاطر"),"Zümer":("Az-Zumar","الزمر"),"Mü'min":("Ghafir","غافر"),"Fussilet":("Fussilat","فصلت"),"Şûrâ":("Asch-Schura","الشورى"),
"Muhammed":("Muhammad","محمد"),"Hucurât":("Al-Hujurat","الحجرات"),"Kâf":("Qaf","ق"),"Zâriyât":("Adh-Dhariyat","الذاريات"),
"Rahmân":("Ar-Rahman","الرحمن"),"Hadîd":("Al-Hadid","الحديد"),"Haşr":("Al-Haschr","الحشر"),"Cuma":("Al-Jumu'a","الجمعة"),
"Münâfikûn":("Al-Munafiqun","المنافقون"),"Teğâbün":("At-Taghabun","التغابن"),"Talâk":("At-Talaq","الطلاق"),"Tahrîm":("At-Tahrim","التحريم"),
"Mülk":("Al-Mulk","الملك"),"Kalem":("Al-Qalam","القلم"),"İnsan":("Al-Insan","الإنسان"),"A'lâ":("Al-A'la","الأعلى"),"Fecr":("Al-Fajr","الفجر"),
"Beled":("Al-Balad","البلد"),"Duhâ":("Ad-Duha","الضحى"),"İnşirâh":("Asch-Scharh","الشرح"),"Alak":("Al-Alaq","العلق"),
"Zilzâl":("Az-Zalzala","الزلزلة"),"Asr":("Al-Asr","العصر"),"İhlâs":("Al-Ikhlas","الإخلاص"),
}
AD = '٠١٢٣٤٥٦٧٨٩'
ar_num = lambda n: ''.join(AD[int(c)] for c in str(n))
d = json.load(open('tool/daily_src.json'))
assert len(AYET_DE) == len(d['ayet']) and len(HADIS_DE) == len(d['hadis'])
out = {'ayet': [], 'hadis': []}
for x, de in zip(d['ayet'], AYET_DE):
    m = re.match(r"(.+) Sûresi, (\d+)\. ayet", x['src'])
    name, v = m.group(1), int(m.group(2))
    sde, sar = S[name]
    out['ayet'].append({'ar': x['ar'], 'tr': x['tr'], 'de': de, 'src_tr': x['src'],
        'src_de': f'Sure {sde}, Vers {v}', 'src_ar': f'سورة {sar}، الآية {ar_num(v)}'})
for x, de in zip(d['hadis'], HADIS_DE):
    n = int(x['src'].split('No. ')[1])
    tr = x['tr'].rstrip()
    if tr.count('"') % 2: tr += '"'
    out['hadis'].append({'ar': x['ar'], 'tr': tr, 'de': de, 'src_tr': x['src'],
        'src_de': f'Imam an-Nawawi, 40 Hadithe – Nr. {n}', 'src_ar': f'الأربعون النووية – الحديث {ar_num(n)}'})
json.dump(out, open('assets/daily.json', 'w'), ensure_ascii=False, indent=0)
print('ok', len(out['ayet']), len(out['hadis']))
