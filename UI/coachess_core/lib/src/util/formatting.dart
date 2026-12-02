import 'package:intl/intl.dart';

class Fmt {
  static final _date = DateFormat('dd.MM.yyyy.');
  static final _dateTime = DateFormat('dd.MM.yyyy. HH:mm');
  static final _time = DateFormat('HH:mm');
  static final _money = NumberFormat('#,##0.00', 'en_US');

  static String money(int cents, [String currency = 'EUR']) {
    final symbol = currency.toUpperCase() == 'EUR' ? '€' : currency.toUpperCase();
    return '${_money.format(cents / 100).replaceAll(',', ' ').replaceAll('.', ',')} $symbol';
  }

  static String date(DateTime value) => _date.format(value.toLocal());

  static String dateTime(DateTime value) => _dateTime.format(value.toLocal());

  static String time(DateTime value) => _time.format(value.toLocal());

  static String percent(double value, {int digits = 0}) => '${value.toStringAsFixed(digits)}%';

  static String clock(int ms) {
    final total = (ms / 1000).ceil().clamp(0, 1 << 30);
    final minutes = total ~/ 60;
    final seconds = total % 60;
    return '$minutes:${seconds.toString().padLeft(2, '0')}';
  }

  static int? parseMoneyToCents(String input) {
    final normalized = input.trim().replaceAll(' ', '').replaceAll(',', '.');
    final value = double.tryParse(normalized);
    return value == null ? null : (value * 100).round();
  }
}

class Validators {
  static String? required(String? value, String message) => value == null || value.trim().isEmpty ? message : null;

  static String? length(String? value, int min, int max, String field) {
    final text = value?.trim() ?? '';
    if (text.length < min || text.length > max) {
      return '$field mora imati između $min i $max znakova.';
    }
    return null;
  }

  static String? optionalMax(String? value, int max, String field) =>
      (value?.trim().length ?? 0) > max ? '$field može imati najviše $max znakova.' : null;

  static String? email(String? value) {
    if (value == null || value.trim().isEmpty) {
      return 'E-mail je obavezan.';
    }
    return RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$').hasMatch(value.trim()) ? null : 'Unesite e-mail u formatu ime@domena.com.';
  }

  static String? phone(String? value) {
    if (value == null || value.trim().isEmpty) {
      return null;
    }
    return RegExp(r'^\+?[0-9 ]{6,20}$').hasMatch(value.trim()) ? null : 'Telefon mora biti u formatu +387 61 234 567 (6-20 cifara).';
  }

  static String? username(String? value) {
    if (value == null || value.trim().isEmpty) {
      return 'Korisničko ime je obavezno.';
    }
    return RegExp(r'^[a-zA-Z0-9_.]{3,30}$').hasMatch(value.trim()) ? null : 'Korisničko ime: 3-30 znakova (slova, brojevi, tačka, donja crta).';
  }

  static String? password(String? value) {
    if (value == null || value.isEmpty) {
      return 'Lozinka je obavezna.';
    }
    return RegExp(r'^(?=.*[A-Za-z])(?=.*\d).{8,64}$').hasMatch(value) ? null : 'Lozinka mora imati najmanje 8 znakova, barem jedno slovo i jedan broj.';
  }

  static String? intRange(String? value, int min, int max, String field) {
    final parsed = int.tryParse(value?.trim() ?? '');
    if (parsed == null) {
      return '$field mora biti cijeli broj.';
    }
    return parsed < min || parsed > max ? '$field mora biti između $min i $max.' : null;
  }

  static String? money(String? value, int minCents, int maxCents, String field) {
    final cents = Fmt.parseMoneyToCents(value ?? '');
    if (cents == null) {
      return '$field unesite kao iznos u EUR, npr. 25,00.';
    }
    return cents < minCents || cents > maxCents ? '$field mora biti između ${Fmt.money(minCents)} i ${Fmt.money(maxCents)}.' : null;
  }
}
