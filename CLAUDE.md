# Namaz Vakitleri – Arbeitsanleitung für Claude

Windows-Programm (seit v2.0.0 C#/WPF, davor Flutter) für den Bildschirm der Merkez Camii Vilsbiburg (Muslimgemeinde Vilsbiburg e.V.).
Läuft dauerhaft im Vollbild auf dem PC **MUSLIMGEMEINDE** (Moschee). **Kerim-PC** ist Kerims Test-PC.
Besitzer: Kerim (kein Programmierer). Mit ihm **auf Deutsch** schreiben (Programmoberfläche ist Türkisch).

## Oberstes Ziel
Der Moschee-Bildschirm darf **nie ausfallen** und muss immer die richtigen Gebetszeiten zeigen.
Lieber gar nichts ändern als etwas Riskantes veröffentlichen.

## Aufbau
- `win/` C#-Code (.NET 10, WPF, zeichnet nur mit dem Prozessor – `RenderMode.SoftwareOnly`, unabhängig vom Grafiktreiber):
  `Prayer.cs` (Zeiten: Diyanet-Tabelle → Vorjahr → Berechnung; Ramazan, Texte), `Saat.cs` (genaue Uhr: PTB über NTP → PC-Uhr; GitHub-Zeit nur ab 30 s Abweichung, sie schwankt selbst bis 10 s – Fehler bis v2.0.3, von Kerim am 25.12.2026 in der Moschee gemessen), `Ekran.cs` (Anzeige 1920×1080 skaliert, Fenster),
  `Cizim.cs` (Schrift, Schatten, wandernder Hintergrund), `Bekci.cs` (Donma-Bekçisi), `Kayit.cs` (Aufnahmen, Anfragen), `Rep.cs` (Protokolle),
  `Services.cs` (Autostart, Tray, Updater), `Program.cs` (Start, Neustart, `Bellek`), `Version.cs` (**AppVersion** – bei jedem Release erhöhen).
- `win/Gizli.cs` enthält im Repo KEINEN Schlüssel; der Build schreibt das Secret hinein. Nie einen echten Schlüssel eintragen.
- `win/fonts/`: feste Schriftstärken aus `assets/fonts` (WPF kann keine variablen Schriften).
- Daten auf dem PC: `%LOCALAPPDATA%\NamazVakitleri\` (ayarlar.json, protokol.txt, kayit/).
- **Warum C#:** Am 23.12.2026 23:14 blieb das Bild in der Moschee stehen (Flutter-Programm zeichnete weiter, Bild kam nicht mehr an; Neustart half). Verdacht: bekannter Flutter-Windows-Fehler, nicht bewiesen.
- **Zurück zum alten Programm:** Workflow `geri-don.yml` starten (dauert ca. 1 Min., veröffentlicht die fertige Flutter-Fassung v2.9.0 aus Branch `geri`; Quelltext Branch `flutter`). Danach muss C# mit v3.0.0 weitergehen.
- Testschalter: `--ci --test-tarih= --test-saat= --test-ramazan --test-bayram --render=datei.png --rapor=datei.md --dump= --hiz=60 --bellek --donma-test --asili-test --bekci-hizli --istek-test`.
- `assets/diyanet/*.json`, `assets/diyanet_vakitler.json`: Diyanet-Jahrestabelle Vilsbiburg (ID 10518), gepflegt von `.github/workflows/diyanet.yml` (täglich, bei Änderung automatisches Patch-Release). Seit 30.12.2026 **einzige Quelle: amtliche API Awqat Salah** (Kerims Entscheidung, Webseite nicht wieder einbauen; `tool/diyanet.py`, Secrets `DIYANET_USER`/`DIYANET_PASS`, nie ausgeben, nie ins Programm). API nicht erreichbar oder Werte unplausibel (> 6 Min. Abstand) → nichts ändern, Lauf schlägt fehl; dann Kerim informieren. Folgejahr wird montags abgefragt und am Stück übernommen (Zeitraum-Abruf: nur 10 pro Monat).
- `tool/setup.iss` (Inno-Installer, /SPLASH=1 = schwarzer Hinweis beim Update).
- `.github/workflows/csharp.yml` („Uzun test“): Dauertest in Full-HD, Ergebnis im Branch `uzun-test`; vor größeren Änderungen am Zeichnen laufen lassen.
- `.github/workflows/build.yml`: baut auf windows-latest, Screenshots (normal, Ramazan, Bayram, Datumstests, Update-Bildschirm),
  schreibt alles in den Branch `build-windows` (STATUS.txt, shots.txt, app-log.txt, build-log.txt, *.png, Installer).
  Release nur bei `workflow_dispatch` mit `release=true` (oder Commit-Text `[release]`):
  `gh api -X POST repos/kerimbaran91/Vakitler/actions/workflows/build.yml/dispatches -f ref=main -F 'inputs[release]=true'`

## Protokolle (privates Repo kerimbaran91/Vakitler-Protokoll, Issues)
- `💥` Absturz, `⚠️ Hata` Fehler, `❌ Güncelleme …` Update-Problem, `✅ Güncelleme başarılı`, `📨` manuell, `📋 Günlük raporlar – <Monat>` (Tagesbericht 02:00 als Kommentar; „gecikmeli“ = PC war nachts aus).
- `👁 Ekran olayı`: Bildschirm-Ereignis, das ein Flackern erklären kann (fremdes Fenster davor, Auflösung/Bildschirm gewechselt …), höchstens alle 2 Std./4 pro Tag. Tagesbericht enthält auch Grafikkarte, Treiberfehler und die letzten 200 Protokollzeilen (nur Programmnamen, nie Fenstertitel).
- `🪟`: wichtiges Windows-Ereignis (`win/WinOlay.cs`, seit v2.0.2): Absturz/Bluescreen, erzwungenes Abschalten, Stromausfall, Neustart durch Update, installierte/fehlgeschlagene Updates, Disk-/Hardware-/Grafikfehler; höchstens 6 pro Tag. Alle 5 Min. gelesen, stehen auch im Protokoll, in jeder Kayıt-Antwort und im Tagesbericht. Dazu Prozessorlast (`Yuk`) und Temperatur, falls lesbar.
- `🔌` im Protokoll (`win/Aygit.cs`, seit v2.0.3): welches Gerät ein- oder ausgesteckt wurde; Monitor zusätzlich als `👁`.
- **Bluescreen am 24.12.2026 17:27** (0x50, OptiPlex 7060, Intel-UHD-630-Treiber 30.0.100.9864 von 2021), zeitlich beim Start einer angeforderten Aufnahme; Ursache offen. Bei weiteren Abstürzen Uhrzeit mit den Aufnahmen vergleichen. Empfehlung an Kerim: Treiber vor Ort aktualisieren.
- **Releases möglichst, wenn die Moschee leer ist** (nach Yatsı), weil der Bildschirm dabei ca. 10 s schwarz ist.
- `🎥`: 10-s-Aufnahme bei jedem Vakit-Wechsel (`win/Kayit.cs`). **Kerim ausdrücklich wichtig – nie entfernen:** Seit v2.0.1 werden die Videos aller fünf Gebete hochgeladen (Güneş nur bei Auffälligkeit), je ein Kommentar im Monats-Eintrag „🎥 Vakit videoları – <Monat>“; Auffälliges („TİTREME“, „RESİM DURMUŞ“) zusätzlich als eigener Eintrag (max. 2/Tag). Die Videos liegen im Protokoll-Repo in Wochen-Zweigen `video-<Montag>`; laden: `gh api -H "Accept: application/vnd.github.raw" "repos/kerimbaran91/Vakitler-Protokoll/contents/kayit/<datei>?ref=video-<Montag>"`. Das Programm löscht Zweige, deren Montag > 21 Tage alt ist. Sieht nur, was Windows zeichnet, nicht Fernseher/Kabel. Aufblitzen < 70 ms kann fehlen.
- `🎬 Kayıt iste: MUSLIMGEMEINDE` (genau dieser Titel, neuer Eintrag): Programm sieht jede Minute nach, nimmt 10 s auf, lädt `kayit/…_istek.avi` hoch (Zweig steht in der Antwort), antwortet als Kommentar und schließt den Eintrag. Gilt 60 Min.; nicht in den 3 Min. vor einem Vakit. Build-Test: Eintrag `🎬 Kayıt iste: TEST` anlegen, Commit-Text `[istektest]`.
- `🔄 Yeniden aç: MUSLIMGEMEINDE` (genau dieser Titel): Programm öffnet sich innerhalb ca. 1 Min. neu und antwortet im Eintrag.
- `🧊`: Donma-Bekçisi – Bild stand still (jede Minute geprüft): zuerst neu zeichnen, dann Neustart (höchstens alle 30 Min.; hilft er nicht, kein weiterer, bis sich das Bild wieder bewegt).
- **Handy-Nachricht an Kerim:** Workflow `bildirim.yml` im Protokoll-Repo (seit 25.12.2026, ohne Änderung am Programm). Neue Einträge von MUSLIMGEMEINDE mit 🧊 💥 🪟 ❌ ⚠️ sowie 🎥 TİTREME/RESİM bekommen sofort einen Kommentar mit Erwähnung → GitHub-App meldet sich. Nachtruhe 00:00–07:00: Etikett `sabah`, gesammelte Nachricht um 07:03 (Kerims Wunsch, nicht ändern). Test: Eintrag `🔔 Deneme bildirimi`.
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
