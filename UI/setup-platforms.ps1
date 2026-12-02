# Generise standardne Flutter platformske foldere (android/ i windows/) bez prepisivanja postojecih datoteka.
# Pokrenuti jednom nakon kloniranja repozitorija: powershell -ExecutionPolicy Bypass -File UI\setup-platforms.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

Push-Location (Join-Path $root 'coachess_mobile')
flutter create --platforms=android --org ba.fit.coachess --project-name coachess_mobile .
flutter pub get
Pop-Location

Push-Location (Join-Path $root 'coachess_desktop')
flutter create --platforms=windows --org ba.fit.coachess --project-name coachess_desktop .
flutter pub get
Pop-Location

Push-Location (Join-Path $root 'coachess_core')
flutter pub get
Pop-Location

foreach ($app in 'coachess_mobile', 'coachess_desktop') {
    $generatedTest = Join-Path $root "$app\test\widget_test.dart"
    if ((Test-Path $generatedTest) -and (Select-String -Path $generatedTest -Pattern 'Counter increments smoke test' -Quiet)) {
        Remove-Item $generatedTest
    }
}
