import 'package:intl/intl.dart';

import '../i18n/i18n.dart';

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
      return tr('{field} must be between {min} and {max} characters long.', {'field': field, 'min': min, 'max': max});
    }
    return null;
  }

  static String? optionalMax(String? value, int max, String field) =>
      (value?.trim().length ?? 0) > max ? tr('{field} can be at most {max} characters long.', {'field': field, 'max': max}) : null;

  static String? email(String? value) {
    if (value == null || value.trim().isEmpty) {
      return tr('Email is required.');
    }
    return RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$').hasMatch(value.trim()) ? null : tr('Enter the email in the format name@domain.com.');
  }

  static String? phone(String? value) {
    if (value == null || value.trim().isEmpty) {
      return null;
    }
    return RegExp(r'^\+?[0-9 ]{6,20}$').hasMatch(value.trim()) ? null : tr('The phone number must look like +387 61 234 567 (6-20 digits).');
  }

  static String? username(String? value) {
    if (value == null || value.trim().isEmpty) {
      return tr('Username is required.');
    }
    return RegExp(r'^[a-zA-Z0-9_.]{3,30}$').hasMatch(value.trim()) ? null : tr('Username: 3-30 characters (letters, digits, dot, underscore).');
  }

  static String? password(String? value) {
    if (value == null || value.isEmpty) {
      return tr('Password is required.');
    }
    return RegExp(r'^(?=.*[A-Za-z])(?=.*\d).{8,64}$').hasMatch(value) ? null : tr('The password must have at least 8 characters, including a letter and a digit.');
  }

  static String? intRange(String? value, int min, int max, String field) {
    final parsed = int.tryParse(value?.trim() ?? '');
    if (parsed == null) {
      return tr('{field} must be a whole number.', {'field': field});
    }
    return parsed < min || parsed > max ? tr('{field} must be between {min} and {max}.', {'field': field, 'min': min, 'max': max}) : null;
  }

  static String? money(String? value, int minCents, int maxCents, String field) {
    final cents = Fmt.parseMoneyToCents(value ?? '');
    if (cents == null) {
      return tr('Enter {field} as an amount in EUR, e.g. 25.00.', {'field': field});
    }
    return cents < minCents || cents > maxCents ? tr('{field} must be between {min} and {max}.', {'field': field, 'min': Fmt.money(minCents), 'max': Fmt.money(maxCents)}) : null;
  }
}
