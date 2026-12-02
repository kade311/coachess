# Coachess – mobilna aplikacija

Pokretanje na Android emulatoru (API na host računaru):

```
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5000
```

Release build: `flutter build apk --release --dart-define=API_BASE_URL=http://10.0.2.2:5000`
