import 'package:flutter_test/flutter_test.dart';
import 'package:vakitler/kayit.dart';

void main() {
  final t = [for (var i = 0; i < 150; i++) i * 67];
  List<List<int>> leer() => [for (var i = 0; i < 150; i++) List.filled(360, 40)];

  test('ruhiges Bild ist sauber', () => expect(flackernSuchen(leer(), t), isEmpty));
  test('bleibender Wechsel zaehlt nicht', () {
    final b = leer();
    for (var i = 75; i < 150; i++) {
      for (var k = 200; k < 240; k++) {
        b[i][k] = 140;
      }
    }
    expect(flackernSuchen(b, t), isEmpty);
  });
  test('kurzes Aufblitzen der Taskleiste wird gefunden', () {
    final b = leer();
    for (var k = 336; k < 360; k++) {
      b[80][k] = 180;
    }
    expect(flackernSuchen(b, t).single, contains('alt kenar'));
  });
  test('kurz schwarz wird gefunden', () {
    final b = leer();
    b[80] = List.filled(360, 0);
    b[81] = List.filled(360, 0);
    expect(flackernSuchen(b, t), isNotEmpty);
  });
}
