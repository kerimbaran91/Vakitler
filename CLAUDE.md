# Namaz Vakitleri – Arbeitsanleitung für Claude

Windows-Programm (Flutter) für den Bildschirm der Merkez Camii Vilsbiburg (Muslimgemeinde Vilsbiburg e.V.).
Läuft dauerhaft im Vollbild auf dem PC **MUSLIMGEMEINDE** (Moschee). **Kerim-PC** ist Kerims Test-PC.
Besitzer: Kerim (kein Programmierer). Mit ihm **auf Deutsch** schreiben (Programmoberfläche ist Türkisch).

## Oberstes Ziel
Der Moschee-Bildschirm darf **nie ausfallen** und muss immer die richtigen Gebetszeiten zeigen.
Lieber gar nichts ändern als etwas Riskantes veröffentlichen.

## Aufbau
- `lib/` Dart-Code: `ui.dart` (Vollbild 1920×1080, skaliert), `prayer.dart` (Zeiten: zuerst Diyanet-Tabelle, dann Vorjahr, dann Berechnung),
  `diyanet.dart`, `ramazan.dart` (+ `ramazan_deco.dart`, blaues Thema), `services.dart` (Fenster, Tray, Autostart, Updater),
  `reporter.dart` (Protokolle an GitHub), `version.dart` (**appVersion** – bei jedem Release erhöhen).
- `assets/diyanet/*.json`, `assets/diyanet_vakitler.json`: Diyanet-Jahrestabelle Vilsbiburg (ID 10518), gepflegt von `.github/workflows/diyanet.yml` (täglich, bei Änderung automatisches Patch-Release).
- `tool/patch_windows.py` (Windows-Runner anpassen), `tool/setup.iss` (Inno-Installer, /SPLASH=1 = schwarzer Hinweis beim Update).
- `.github/workflows/build.yml`: baut auf windows-latest, Screenshots (normal, Ramazan, Bayram, Datumstests, Update-Bildschirm),
  schreibt alles in den Branch `build-windows` (STATUS.txt, shots.txt, app-log.txt, build-log.txt, *.png, Installer).
  Release nur bei `workflow_dispatch` mit `release=true` (oder Commit-Text `[release]`):
  `gh api -X POST repos/kerimbaran91/Vakitler/actions/workflows/build.yml/dispatches -f ref=main -F 'inputs[release]=true'`

## Protokolle (privates Repo kerimbaran91/Vakitler-Protokoll, Issues)
- `💥` Absturz, `⚠️ Hata` Fehler, `❌ Güncelleme …` Update-Problem, `✅ Güncelleme başarılı`, `📨` manuell, `📋 Günlük raporlar – <Monat>` (Tagesbericht 02:00 als Kommentar; „gecikmeli“ = PC war nachts aus).
- `👁 Ekran olayı`: Bildschirm-Ereignis, das ein Flackern erklären kann (fremdes Fenster davor, Auflösung/Bildschirm gewechselt …), höchstens alle 2 Std./4 pro Tag. Tagesbericht enthält auch Grafikkarte, Treiberfehler und die letzten 200 Protokollzeilen (nur Programmnamen, nie Fenstertitel).
- `🎥`: 10-s-Aufnahme beim Vakit-Wechsel (`lib/kayit.dart`, Video als AVI in `kayit/` des Protokoll-Repos). Auffällige immer (max. 2/Tag), saubere nur İkindi bis 31.12.2026; Ergebnis jeder Aufnahme steht im Protokoll („Kayıt bitti: …“). Sieht nur, was Windows zeichnet, nicht Fernseher/Kabel. Aufblitzen < 70 ms kann fehlen.
- `🎬 Kayıt iste: MUSLIMGEMEINDE` (genau dieser Titel, neuer Eintrag): Programm sieht alle 90 s nach, nimmt 10 s auf, lädt `kayit/…_istek.avi` hoch, antwortet als Kommentar und schließt den Eintrag. Gilt 60 Min.; nicht in den 3 Min. vor einem Vakit. Build-Test: Eintrag `🎬 Kayıt iste: TEST` anlegen, Commit-Text `[istektest]`.
- „Hep önde“ NIE periodisch aus-/einschalten (v1.5.6–1.5.8, Verdacht auf Flackern); nur bei echter Verdeckung `Native.raise()`.
- Lesen: `gh api "repos/kerimbaran91/Vakitler-Protokoll/issues?state=all&per_page=30"` und `.../issues/<n>/comments`.
- Kerim-PC ist oft aus – fehlende Berichte von dort sind normal. Fehlende Berichte von MUSLIMGEMEINDE sind ein Warnsignal (PC aus / kein Internet / Programm läuft nicht).

## Regeln für selbstständige Korrekturen
1. Nur echte, im Protokoll belegte Fehler beheben. Keine neuen Funktionen, kein Umgestalten ohne Kerims OK.
2. Jede Änderung: Version erhöhen (Patch, z. B. 1.5.5 → 1.5.6), pushen, Build abwarten, im Branch `build-windows` prüfen:
   STATUS.txt = success, alle Zeilen in shots.txt `alive: True`, `Kurulum çıkış kodu: 0`, keine `HATA` in app-log.txt, Screenshots ansehen.
   Erst dann Release auslösen. Schlägt etwas fehl: **nicht** veröffentlichen, Kerim informieren.
3. Nicht veröffentlichen freitags 11:00–14:30 (Cuma) und nicht in den 15 Minuten vor einem Gebet (der Updater wartet zusätzlich selbst 2 Min.).
4. Nach dem Release prüfen, ob von MUSLIMGEMEINDE ein `✅ Güncelleme başarılı` kommt (ca. 10–20 Min.). Kommt `❌`, sofort Ursache suchen; notfalls die vorige Version als neue höhere Version neu veröffentlichen (Rollback).
5. Kerim danach kurz auf Deutsch informieren: was war, was geändert, welche Version. Installer-Datei mit Versionsnummer im Dateinamen mitschicken.
6. Unsicher oder größere Änderung nötig → nichts veröffentlichen, Kerim das Problem und den Lösungsvorschlag schreiben.
7. Geheimnisse nie ausgeben: Secret `PROTOKOL_TOKEN` (nur Issues und Contents im Protokoll-Repo).
