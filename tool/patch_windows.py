"""Passt das von `flutter create` erzeugte Windows-Projekt an."""
import re, shutil, pathlib
W = pathlib.Path('windows')

def sub(path, old, new, count=1):
    p = W / path
    t = p.read_text(encoding='utf-8')
    if old not in t:
        raise SystemExit(f'Nicht gefunden in {path}: {old!r}')
    p.write_text(t.replace(old, new, count), encoding='utf-8')

# Programmname
sub('CMakeLists.txt', 'set(BINARY_NAME "vakitler")', 'set(BINARY_NAME "NamazVakitleri")')

# Fenstertitel, Startgröße, nur ein Programm gleichzeitig
main = (W / 'runner/main.cpp').read_text(encoding='utf-8')
main = main.replace('L"vakitler"', 'L"Namaz Vakitleri"')
main = re.sub(r'Win32Window::Size size\(\d+, \d+\);', 'Win32Window::Size size(1280, 720);', main)
main = main.replace('_In_ wchar_t *command_line, _In_ int show_command) {', '''_In_ wchar_t *command_line, _In_ int show_command) {
  // Läuft das Programm schon? Dann nur das vorhandene Fenster zeigen.
  ::CreateMutexW(nullptr, TRUE, L"NamazVakitleri_SingleInstance");
  if (::GetLastError() == ERROR_ALREADY_EXISTS) {
    // Bekçi görevi: Programm läuft schon -> nichts tun
    if (wcsstr(command_line, L"--watchdog") != nullptr) return EXIT_SUCCESS;
    HWND existing = ::FindWindowW(L"FLUTTER_RUNNER_WIN32_WINDOW", L"Namaz Vakitleri");
    if (existing) {
      ::ShowWindow(existing, SW_SHOW);
      ::SetForegroundWindow(existing);
    }
    return EXIT_SUCCESS;
  }
  // Bildschirm und PC wach halten, solange das Programm läuft (Moschee-Bildschirm)
  ::SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
''', 1)
assert 'NamazVakitleri_SingleInstance' in main and 'L"Namaz Vakitleri"' in main
(W / 'runner/main.cpp').write_text(main, encoding='utf-8')

# Fenster erst zeigen, wenn Dart es will (window_manager)
fw = (W / 'runner/flutter_window.cpp').read_text(encoding='utf-8')
fw2 = re.sub(r'flutter_controller_->engine\(\)->SetNextFrameCallback\(\[&\]\(\) \{\s*this->Show\(\);\s*\}\);',
             '// Anzeigen übernimmt window_manager', fw)
assert fw2 != fw, 'SetNextFrameCallback nicht gefunden'
(W / 'runner/flutter_window.cpp').write_text(fw2, encoding='utf-8')

# Datei-Infos
rc = (W / 'runner/Runner.rc').read_text(encoding='utf-8')
rc = rc.replace('"de.merkezcamii"', '"Muslimgemeinde Vilsbiburg e.V."')
rc = rc.replace('"vakitler"', '"Namaz Vakitleri"').replace('"vakitler.exe"', '"NamazVakitleri.exe"')
(W / 'runner/Runner.rc').write_text(rc, encoding='utf-8')

shutil.copy('tool/app_icon.ico', W / 'runner/resources/app_icon.ico')
print('Windows-Projekt angepasst')
