# Vermögensaufbau und Finanzautomatisierung

## VA-01 · Bestand

Basis ist der Branch `codex/finanzplaner-2.0`. Die Desktop-Anwendung nutzt
.NET 8, WPF, zentrale XAML-Stile, partielle Fensterklassen und LiveCharts.
Sie speichert den Zustand als versionierte lokale JSON-Datei mit atomarem
Dateiaustausch und Sicherung. Es gibt keine SQL-Datenbank. Das Konsolenprojekt
bleibt außerhalb dieser Erweiterung. Die Haushaltsprognose liefert Fälligkeiten,
bereits gebuchte Raten, Sondertilgungen und Überschuss. Die Sparübersicht verwaltet
bereits Sparziele und manuelle Trade-Republic-Stände.

Für die Erweiterung bleiben Vermögensbestand, Zielreservierungen,
Haushaltszahlungen und Sparvorschläge eigenständige Daten. Konten sind die Quelle
für Vermögenswerte, bestehende Ratenbuchungen für tatsächliche Tilgung.
Sparziele und Sparpläne können mit einem Konto verknüpft sein. Vorschläge und
Simulationen sind lokal und lösen keine Banktransaktionen aus.

## Arbeitspakete

| Paket | Abhängigkeit | Abnahme |
|---|---|---|
| VA-01 Analyse | – | Projekt, Speicherung, UI und Wiederverwendung dokumentiert |
| VA-02 Modelle und Migration | 01 | Alte JSON-Dateien laden, neue Daten überstehen einen Neustart |
| VA-03 Konten | 02 | Konten und Historie, Transfers erhalten das Gesamtvermögen |
| VA-04 Dashboard | 03 | Haushalts- und Vermögenszahlen aus bestehenden Daten |
| VA-05 Notgroschen und Ziele | 03 | 3.000 € × 6 = 18.000 €, Ziele werden nicht als zusätzliche Kontostände gezählt |
| VA-06 Schuldenstrategien | 04 | Bestehende Gläubiger, Fristen, Simulation mit nachvollziehbaren Annahmen |
| VA-07 Finanzautomatisierung | 05, 06 | Verteilung bleibt im Budget, Einmalvorschläge getrennt, Bestätigung gespeichert |
| VA-08 Sparpläne | 03, 05 | Bestand, Einzahlungen und Prognose ohne doppelte Vermögensbuchung |
| VA-09 Prognose | 06, 08 | 150 € × 120 = 18.000 € bei 0 %, Szenarien und Kaufkraft |
| VA-10 Monatsabschluss | 04, 07 | Checkliste, Soll/Ist, fortlaufende Korrekturen und Jahresübersicht |
| VA-11 Meilensteine | 05, 09, 10 | Fortschritt, erwarteter und dokumentierter Erreichungstermin |
| VA-12 Integration | 02–11 | Automatisierte Abnahme, Build und Bedienungsdokumentation |

## Prüfumgebung

Das Windows-Ziel kann mit `EnableWindowsTargeting=true` gebaut werden.
Die vorhandene Linux-Umgebung kann die WPF-Oberfläche nicht starten. Die
Fachtests laufen plattformunabhängig über `tests/FinanceChecks`.

## Entwicklungsstand und Abnahme

| Paket | Implementierung | Prüfung |
|---|---|---|
| VA-01 | Bestehende WPF- und Speicherarchitektur analysiert und dokumentiert | Ausgangsbuild erfolgreich |
| VA-02 | Neue Modelldaten, JSON-Migration V1 → V2, Original-Sicherung und Validierung | Build, Lade- und Migrationstests |
| VA-03 | Vermögenskonten, Historie, Transfers und explizite Übernahme alter Depotstände | Build, Transfer- und Nettovermögenstest |
| VA-04 | Finanzübersicht, Finanzkennzahlen, Diagramme und fünf konfigurierbare Phasen | Build, Überschuss-, Phasen- und Sparquotentests |
| VA-05 | Notgroschen auf Basis ausgewählter oder manueller Ausgaben, Zielrechner, Kinderziele | Build, 18.000-€-Reserve und Zieltests |
| VA-06 | Schuldenkonditionen, Fristen, Schneeball, Lawine und freie Reihenfolge | Build, Vergleich Laufzeit und Zinskosten |
| VA-07 | Finanzquellen, flexible Regeln, Ausnahmen, Entlastungen und explizite Bestätigung | Build, 150-€-Grenze, Einmalzahlung, Unterdeckung, Rundung und Zielneuordnung |
| VA-08 | Sparplan- und Anlageverwaltung mit Kontozuordnung | Build, Modell- und Gesamtvermögensprüfungen |
| VA-09 | Mehrere Renditeszenarien, Inflationswert, Einmalzahlungen, frei werdende Raten und Strategieübernahme | Build, Nullrendite, Zinseszins, Verluste und Einmalzahlungen |
| VA-10 | Geführte Monatsabschlüsse, Korrekturverlauf und Jahresbericht | Build, Soll/Ist- und Historientests |
| VA-11 | Konfigurierbare Meilensteine, Fortschritt, geschätzte und bestätigte Termine | Build, Meilensteinberechnungen |
| VA-12 | Funktionsübergreifende Abnahme, vorhandene Fachtests und Abschlussbericht | Windows-Ziel erfolgreich kompiliert. Fachtests erfolgreich. WPF-Laufzeittest unter Windows ausstehend. |

## Hinweise zur Modellierung

Konten sind die Quelle für das Nettovermögen. Verknüpfte Anlagen und
Sparzielreservierungen werden darin kein zweites Mal addiert. Geldquellen
mit monatlichem Rhythmus beschreiben Anteile des bereits in der
Haushaltsprognose enthaltenen Überschusses. Einmalige, separat erfasste
Quellen sind auf ihren Monat begrenzt. Bestätigte Vorschläge sind lokale
Planungsdaten und enthalten keinen Zahlungsauftrag an einen Dienst.
