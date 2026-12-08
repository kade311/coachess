import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:path_provider/path_provider.dart';

import 'bosnian.dart';

/// Languages the Coachess apps can be shown in. English is the default.
enum AppLanguage {
  en('English', 'EN'),
  bs('Bosanski', 'BS');

  const AppLanguage(this.nativeName, this.short);

  final String nativeName;
  final String short;
}

/// Holds the selected UI language and remembers it between app starts.
///
/// The source code is written in English; [tr] looks up the Bosnian translation
/// in [bosnianTranslations] when Bosnian is selected.
class I18n extends ChangeNotifier {
  I18n._();

  static final I18n instance = I18n._();
  static const _fileName = 'coachess_language.txt';

  AppLanguage _language = AppLanguage.en;
  final Set<String> _reportedMissing = {};

  AppLanguage get language => _language;
  bool get isBosnian => _language == AppLanguage.bs;

  /// Locale code sent to the API in the Accept-Language header.
  String get code => _language.name;

  Future<void> load() async {
    try {
      final file = await _file();
      if (await file.exists()) {
        final saved = (await file.readAsString()).trim();
        _language = AppLanguage.values.firstWhere((l) => l.name == saved, orElse: () => AppLanguage.en);
      }
    } on Exception catch (e) {
      debugPrint('Could not read the saved language: $e');
    }
  }

  Future<void> setLanguage(AppLanguage language) async {
    if (language == _language) return;
    _language = language;
    notifyListeners();
    try {
      await (await _file()).writeAsString(language.name);
    } on Exception catch (e) {
      debugPrint('Could not save the language: $e');
    }
  }

  Future<File> _file() async => File('${(await getApplicationSupportDirectory()).path}${Platform.pathSeparator}$_fileName');

  /// A key may carry a context after `|` (e.g. `Open|tournament status`) to tell apart
  /// English words that translate differently; the context is never shown.
  String translate(String english) {
    final bosnian = isBosnian ? bosnianTranslations[english] : null;
    if (bosnian != null) return bosnian;
    if (isBosnian && kDebugMode && _reportedMissing.add(english)) {
      debugPrint('Missing Bosnian translation: "$english"');
    }
    final bar = english.indexOf('|');
    return bar < 0 ? english : english.substring(0, bar);
  }
}

/// Translates an English UI text into the selected language.
///
/// Placeholders in braces are replaced from [args]: `tr('Hello {name}', {'name': n})`.
String tr(String english, [Map<String, Object?>? args]) {
  var text = I18n.instance.translate(english);
  if (args != null) {
    args.forEach((key, value) => text = text.replaceAll('{$key}', '${value ?? ''}'));
  }
  return text;
}
