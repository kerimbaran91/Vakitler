import 'package:flutter/foundation.dart';
import 'package:hijri/hijri_calendar.dart';

import 'diyanet.dart';

/// Sprachen: Türkisch, Deutsch, Arabisch.
class L {
  /// Vakit isimleri: Arapça ve Almanca (Türkçe = t(k))
  static const ar = {'imsak': 'الفجر', 'gunes': 'الشروق', 'ogle': 'الظهر', 'ikindi': 'العصر', 'aksam': 'المغرب', 'yatsi': 'العشاء'};
  static const de = {
    'imsak': 'Morgengebet', 'gunes': 'Sonnenaufgang', 'ogle': 'Mittagsgebet',
    'ikindi': 'Nachmittagsgebet', 'aksam': 'Abendgebet', 'yatsi': 'Nachtgebet'
  };

  static final lang = ValueNotifier<String>('tr');
  static String get code => lang.value;
  static bool get rtl => code == 'ar';

  static const _t = <String, Map<String, String>>{
    'imsak': {'tr': 'İmsak', 'de': 'Imsak', 'ar': 'الإمساك'},
    'gunes': {'tr': 'Güneş', 'de': 'Sonnenaufgang', 'ar': 'الشروق'},
    'ogle': {'tr': 'Öğle', 'de': 'Dhuhr', 'ar': 'الظهر'},
    'ikindi': {'tr': 'İkindi', 'de': 'Asr', 'ar': 'العصر'},
    'aksam': {'tr': 'Akşam', 'de': 'Maghrib', 'ar': 'المغرب'},
    'yatsi': {'tr': 'Yatsı', 'de': 'Ischa', 'ar': 'العشاء'},
    'next': {'tr': 'SIRADAKİ VAKİT', 'de': 'NÄCHSTES GEBET', 'ar': 'الصلاة القادمة'},
    'tomorrow': {'tr': 'yarın', 'de': 'morgen', 'ar': 'غدًا'},
    'ayet': {'tr': 'GÜNÜN AYETİ', 'de': 'VERS DES TAGES', 'ar': 'آية اليوم'},
    'hadis': {'tr': 'GÜNÜN HADİSİ', 'de': 'HADITH DES TAGES', 'ar': 'حديث اليوم'},
    'more': {'tr': 'Devamını oku ▼', 'de': 'Weiterlesen ▼', 'ar': 'اقرأ المزيد ▼'},
    'less': {'tr': 'Daha az göster ▲', 'de': 'Weniger anzeigen ▲', 'ar': 'عرض أقل ▲'},
    'title': {'tr': 'Namaz Vakitleri', 'de': 'Gebetszeiten', 'ar': 'مواقيت الصلاة'},
    'city': {'tr': 'Vilsbiburg', 'de': 'Vilsbiburg', 'ar': 'فيلسبيبورغ'},
    'note': {
      'tr': 'Vilsbiburg için otomatik hesaplanır · Diyanet takviminden 1–2 dk farklı olabilir',
      'de': 'Automatisch für Vilsbiburg berechnet · kann 1–2 Min. vom Diyanet-Kalender abweichen',
      'ar': 'تُحسب تلقائيًا لمدينة فيلسبيبورغ · قد تختلف دقيقة أو دقيقتين عن تقويم ديانت',
    },
    'fullscreen': {'tr': 'Tam ekran', 'de': 'Vollbild', 'ar': 'ملء الشاشة'},
    'escHint': {'tr': 'Esc: tam ekrandan çık · F11: tam ekran', 'de': 'Esc: Vollbild verlassen · F11: Vollbild', 'ar': 'Esc: الخروج من ملء الشاشة · F11: ملء الشاشة'},
    'show': {'tr': 'Göster', 'de': 'Anzeigen', 'ar': 'عرض'},
    'compact': {'tr': 'Küçük kutu', 'de': 'Kleine Box', 'ar': 'نافذة صغيرة'},
    'big': {'tr': 'Büyük pencere', 'de': 'Großes Fenster', 'ar': 'نافذة كبيرة'},
    'autostart': {'tr': 'Windows ile başlat', 'de': 'Mit Windows starten', 'ar': 'التشغيل مع ويندوز'},
    'autoupdate': {'tr': 'Otomatik güncelle', 'de': 'Automatisch aktualisieren', 'ar': 'تحديث تلقائي'},
    'ontop': {'tr': 'Hep üstte', 'de': 'Immer im Vordergrund', 'ar': 'دائمًا في المقدمة'},
    'language': {'tr': 'Dil', 'de': 'Sprache', 'ar': 'اللغة'},
    'quit': {'tr': 'Çıkış', 'de': 'Beenden', 'ar': 'خروج'},
    'version': {'tr': 'Sürüm', 'de': 'Version', 'ar': 'الإصدار'},
    'settings': {'tr': 'Ayarlar', 'de': 'Einstellungen', 'ar': 'الإعدادات'},
    'updating': {'tr': 'Güncelleme yükleniyor…', 'de': 'Update wird installiert…', 'ar': 'جارٍ تثبيت التحديث…'},
    'checkupdate': {'tr': 'Güncellemeyi kontrol et', 'de': 'Nach Updates suchen', 'ar': 'البحث عن تحديثات'},
    'uptodate': {'tr': 'Program güncel', 'de': 'Programm ist aktuell', 'ar': 'البرنامج محدّث'},
    'left': {'tr': 'kaldı', 'de': 'verbleibend', 'ar': 'متبقٍ'},
    'h': {'tr': 'sa', 'de': 'Std.', 'ar': 'س'},
    'm': {'tr': 'dk', 'de': 'Min.', 'ar': 'د'},
  };

  static String t(String k) => _t[k]?[code] ?? _t[k]?['tr'] ?? k;

  static const _months = {
    'tr': ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'],
    'de': ['Januar', 'Februar', 'März', 'April', 'Mai', 'Juni', 'Juli', 'August', 'September', 'Oktober', 'November', 'Dezember'],
    'ar': ['يناير', 'فبراير', 'مارس', 'أبريل', 'مايو', 'يونيو', 'يوليو', 'أغسطس', 'سبتمبر', 'أكتوبر', 'نوفمبر', 'ديسمبر'],
  };
  static const _days = {
    'tr': ['Pazartesi', 'Salı', 'Çarşamba', 'Perşembe', 'Cuma', 'Cumartesi', 'Pazar'],
    'de': ['Montag', 'Dienstag', 'Mittwoch', 'Donnerstag', 'Freitag', 'Samstag', 'Sonntag'],
    'ar': ['الاثنين', 'الثلاثاء', 'الأربعاء', 'الخميس', 'الجمعة', 'السبت', 'الأحد'],
  };
  static const _hijri = {
    'tr': ['Muharrem', 'Safer', 'Rebiülevvel', 'Rebiülahir', 'Cemaziyelevvel', 'Cemaziyelahir', 'Recep', 'Şaban', 'Ramazan', 'Şevval', 'Zilkade', 'Zilhicce'],
    'de': ['Muharram', 'Safar', 'Rabi al-Awwal', 'Rabi al-Achir', 'Dschumada al-Ula', 'Dschumada al-Achira', 'Radschab', 'Schaban', 'Ramadan', 'Schawwal', 'Dhul-Qada', 'Dhul-Hiddscha'],
    'ar': ['محرم', 'صفر', 'ربيع الأول', 'ربيع الآخر', 'جمادى الأولى', 'جمادى الآخرة', 'رجب', 'شعبان', 'رمضان', 'شوال', 'ذو القعدة', 'ذو الحجة'],
  };

  static String miladi(DateTime d) {
    final day = _days[code]![d.weekday - 1], mon = _months[code]![d.month - 1];
    if (code == 'de') return '$day, ${d.day}. $mon ${d.year}';
    if (code == 'ar') return '$day ${d.day} $mon ${d.year}';
    return '${d.day} $mon ${d.year} $day';
  }

  static String hicri(DateTime d) {
    final dy = Diyanet.hicri(d.year, d.month, d.day);
    if (dy != null && code == 'tr') return dy.replaceAll('Rebiulevvel', 'Rebiülevvel').replaceAll('Rebiulahir', 'Rebiülahir');
    try {
      final h = HijriCalendar.fromDate(DateTime(d.year, d.month, d.day));
      final suffix = code == 'ar' ? ' هـ' : (code == 'de' ? ' n. H.' : '');
      return '${h.hDay} ${_hijri[code]![h.hMonth - 1]} ${h.hYear}$suffix';
    } catch (_) {
      return '';
    }
  }

  /// Großschreibung mit türkischem İ/I
  static String upper(String s) => code == 'tr' ? s.replaceAll('i', 'İ').replaceAll('ı', 'I').toUpperCase() : s.toUpperCase();

  /// „1 sa 12 dk“
  static String remain(int secs) {
    final h = secs ~/ 3600, m = (secs % 3600) ~/ 60;
    final parts = <String>[];
    if (h > 0) parts.add('$h ${t('h')}');
    parts.add('$m ${t('m')}');
    return parts.join(' ');
  }
}
