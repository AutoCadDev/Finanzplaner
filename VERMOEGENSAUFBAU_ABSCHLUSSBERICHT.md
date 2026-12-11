# Vermögensaufbau und Finanzautomatisierung V1.0

## Start unter Windows

1. Den Branch `feature/vermoegensaufbau-finanzautomatisierung` auschecken oder die ZIP-Datei entpacken.
2. In Visual Studio mit .NET 8 und der Workload **.NET-Desktopentwicklung** die Datei
   `Finanzplaner.WPF/Finanzplaner.WPF/Finanzplaner.csproj` öffnen und **F5** drücken.
3. Bestehende Haushaltsdaten werden aus dem bisherigen lokalen Speicher geladen.

Alternativ in PowerShell im Projektordner:

```powershell
dotnet run --project Finanzplaner.WPF/Finanzplaner.WPF/Finanzplaner.csproj
```

## Bedienung

| Bereich | Einstieg |
|---|---|
| Finanzübersicht | Haushaltsüberschuss, Vermögen, Schulden, Notgroschen und die vorgeschlagene Stabilitätsphase ansehen. Unter **Phasen und Schwellenwerte** lassen sich Grenzwerte und eine manuelle Phase einstellen. |
| Vermögensübersicht | Konten mit Eigentümer, Institut und Verfügbarkeit anlegen. **Stand und Verlauf** erfasst Stände je Datum. **Interner Transfer** aktualisiert beide Konten zusammen und führt einen Transferverlauf. Vorhandene Trade-Republic-Stände lassen sich auf zwei Konten übernehmen. |
| Notgroschen und Rücklagen | Unter **Notwendige Ausgaben auswählen** die Ausgaben festlegen oder einen Monatsbetrag eingeben. Danach Zielstufe wählen und kurzfristig verfügbares Guthaben in der Vermögensübersicht zuordnen. |
| Sparübersicht | Bestehende Sparziele um Kategorie, Begünstigte, Konto, Verzinsung, Priorität und Status ergänzen. Unter **Prognose und Einzahlungen** sind Sollrate und Termin sichtbar. Für Kinder lassen sich Zielalter und dokumentierte Geschenke erfassen. Der rechtliche Kontoinhaber stammt vom Konto. |
| Zahlungsverpflichtungen | Unter **Schuldenstrategie und Fristen** Konditionen erfassen und zusätzliche Tilgung nach Schneeball, Lawine und Priorität vergleichen. Bereits in der Restschuld enthaltene Kosten nicht erneut als zukünftige Gebühren erfassen. |
| Finanzautomatisierung | Geldquelle und Monat wählen, Regeln mit Priorität, Limits und Phase pflegen und Vorschlag prüfen. **Ausnahmen für diesen Vorschlag** lässt Regeln aus. Bestätigte Vorschläge stehen in der Auftragsliste zum manuellen Einrichten oder Anpassen. |
| Sparpläne und Investitionen | Aktuelle Werte, Einzahlungen und Anlageannahmen eingeben. Vorhandenes Vermögen über das Konto abbilden und die Anlage damit verknüpfen. |
| Vermögensprognose | Renditen, Kosten, Inflation, Sparbeträge und Einzahlungen simulieren. Mit und ohne Wiederanlage entfallender Raten vergleichen. **Berechnete Strategie übernehmen** speichert die Modellannahmen. |
| Monatsabschluss | Monat wählen, zehn Prüfpunkte bestätigen und Soll/Ist erfassen. Frühere Monate anhand der Unterlagen prüfen. Für eine Korrektur den Monat wählen und den Grund eintragen. |
| Vermögensmeilensteine | Standardziele und eigene Schwellen verfolgen. Ein erreichtes Ziel bestätigen oder das tatsächliche Datum nachtragen. |


## Datenmodelle und Dateien

- `Models/WealthPlan.cs` enthält Konten, Kontostände und Transfers, Zieldetails,
  Einzahlungen, Schuldenkonditionen, Anlagen, Regeln, Quellen, bestätigte
  Vorschläge, Prognoseannahmen, Monatsabschlüsse und Meilensteine.
- `Models/FinanceData.cs`, `Services/DataStorageService.cs`,
  `Services/WealthDataValidation.cs` und `MainWindow.xaml.cs` binden die
  Daten an den bestehenden lokalen Speicher, Sicherungen und Validierung an.
- `MainWindow.Wealth*.cs` und `MainWindow.xaml` enthalten die neuen Ansichten
  und Navigation. `MainWindow.Savings.cs`, `MainWindow.Obligations.cs`,
  `MainWindow.Forecast.cs` und `FinanceForm.cs` integrieren vorhandene
  Sparziele, Gläubiger, Diagramme und Formulare.
- `Services/WealthCalculationService.cs`, `CompoundGrowthService.cs`,
  `DebtSimulationService.cs`, `WealthAllocationService.cs`,
  `WealthHistoryService.cs` und `WealthMilestoneService.cs` enthalten
  die Fachrechnungen.
- `tests/FinanceChecks/WealthChecks.cs` ergänzt die bestehenden Fachtests.

## Migration und Datensicherung

Das JSON-Format steigt von Version 1 auf Version 2. Beim Laden wird der
Vermögensbereich ergänzt. Bestehende Einnahmen, Ausgaben, Zuordnungen,
Verpflichtungen, Buchungen, Sparziele und Depotstände bleiben erhalten.
Beim ersten Speichern einer vorhandenen V1-Datei wird ihre Originalfassung
zusätzlich als `finanzen.json.v1.bak` gesichert. Die normale atomare Sicherung
`finanzen.json.bak` bleibt verfügbar. Die Wiederherstellung ist in den
Einstellungen integriert. Das alte Programm kann bei einem Downgrade die
migrationsgesicherte V1-Datei verwenden. Änderungen im neuen Modul sind
ausschließlich in der V2-Datei enthalten.

## Tests

```sh
dotnet build Finanzplaner.WPF/Finanzplaner.WPF/Finanzplaner.csproj -p:EnableWindowsTargeting=true
dotnet run --project tests/FinanceChecks
```

Erfolgreich geprüft wurden die vorhandenen Haushalts- und Speichertests,
V1-Migration und Originalsicherung, Nettovermögen, interner Transfer,
Reserve, Sparquote, positive und negative Rendite, Nullrendite,
Sondertilgung, Einmal- und Dauerquellen, Cent-Rundung, Zielerreichung,
Regelbudget und erneutes Laden. Der Windows-Zielbuild hat null Fehler.
Drei bestehende NU1701-Warnungen betreffen transitive Diagramm-Abhängigkeiten.

## Modellgrenzen und offene Punkte

- Der Laufzeittest der WPF-Ansichten unter Windows steht aus. Die verfügbare
  Umgebung konnte das Windows-Ziel kompilieren und die Fachtests ausführen.
- Kontostände, Anlagenpreise und Monats-Ist-Werte werden manuell erfasst.
  Historische Abschlusswerte sind dokumentierte Stichtagsstände. Ein
  früherer Haushaltsplan lässt sich aus einem späteren Datenstand nicht
  lückenlos rekonstruieren.
- Die Zinsrechnung ist eine Schätzung mit monatlicher Verzinsung. Fehlende
  Zinssätze werden mit 0 % modelliert und sichtbar markiert. Steuern,
  produktspezifische Zinskonventionen und Anbietergebühren außerhalb der
  Eingaben sind nicht eingerechnet.
- Entfallende Raten werden anhand vollständiger Tilgung und einer erfassten
  letzten Zahlung erkannt. Für ältere, ohne Buchung übernommene
  Verbindlichkeiten lässt sich die Entlastung als manuelle Quelle erfassen.
- Dauerhafte Gehaltserhöhungen oder entfallende Fixkosten werden zuerst in
  der Haushaltsplanung dokumentiert. Die Verteilungsquelle markiert den
  Teil des Überschusses, der dafür vorgesehen ist. Frühere Bestätigungen
  bleiben bis zur Rücknahme wirksam.
- Für Bank- und Depotimporte ist ein typisierter Vertrag für Kontostände
  vorhanden. CSV-Import, Bankabgleich, Livekurse, FINOM, Erinnerungen,
  PDF-/Excel-Export und langfristige Rentenplanung bleiben Folgearbeiten.
  Es gibt keine Onlinebanking-Anmeldung, Überweisungen oder Wertpapierkäufe.
