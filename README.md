# Finanzplaner 2.0

Die Desktop-Anwendung liegt unter `Finanzplaner.WPF/Finanzplaner.WPF`.
Zum Starten unter Windows mit installiertem .NET-8-SDK:

```powershell
dotnet run --project Finanzplaner.WPF/Finanzplaner.WPF/Finanzplaner.csproj
```

Die WPF-Anwendung speichert lokal in `%LOCALAPPDATA%\Finanzplaner\finanzen.json`.
Unter **Einstellungen** lassen sich Sicherungen exportieren und wiederherstellen.
Beim Speichern wird der vorherige Datenstand als `finanzen.json.bak` vorgehalten.
Die bisherige WPF-Version hatte keine gespeicherte Datendatei. Beim ersten Start
erscheinen ihre 18 Ausgabenbezeichnungen als bearbeitbare Einträge mit Betrag null.

## Berechnungsregeln

- Der Ausgabendurchschnitt verteilt wiederkehrende Beträge über ihr Intervall.
  Der Monatsüberschuss berücksichtigt die tatsächlichen Fälligkeitsmonate.
  Mit **Verpflichtung zuordnen** wird eine Ausgabe aus der Haushaltsrechnung
  ausgeklammert. Ihre Daten bleiben verfügbar und die Zuordnung lässt sich lösen.
- Reguläre Zahlungen werden auf die ältesten offenen Raten angerechnet.
  Der vor der Erfassung gezahlte Betrag wird bei der Ersteinrichtung wie
  reguläre Tilgung behandelt. Sondertilgungen senken die Restschuld.
- Überfällige Raten gehen als offene Beträge in den laufenden Prognosemonat ein.
  Das vereinbarte Zahlungsende dient als Vertragsangabe. Das Prognoseende ergibt
  sich aus dem Tilgungsverlauf für den eingegebenen Gesamtbetrag.
- Pausierte und archivierte Verpflichtungen haben keinen laufenden Ratenplan.
  Beim Fortsetzen nach einer Pause startet die Planung mit der ersten
  vereinbarten Fälligkeit ab dem Fortsetzungstag auf Basis der bestehenden
  Restschuld. Buchungen bleiben in der Historie.
- Zukünftige Sondertilgungen können in den Verpflichtungsdetails geplant werden.
  **Als Zahlung erfassen** überführt eine Planung in eine tatsächliche Buchung.
  Die Prognose schreibt Einnahmen und Ausgaben fort und rechnet ohne zukünftige
  Zinsen oder Gebühren.

Die Geschäftslogik liegt in `Services`, die persistierten Datenstrukturen in
`Models`. Die Ansichten ergänzen das bestehende WPF-Code-behind. Berechnete
Kennzahlen entstehen beim Anzeigen aus den aktuellen Daten.

## Wer zahlt was?

Erfasste Ausgaben und Zahlungsverpflichtungen erscheinen automatisch in
**Wer zahlt was?**. Das Dropdown in der Spalte **Zahlt** speichert die Zuordnung
zu Ben, Janett oder dem gemeinsamen Konto direkt. Die Monatsübersicht zeigt
fällige Ausgaben, offene Raten und Tilgungen sowie bereits gebuchte Beträge
pro Zuordnung. Ohne Auswahl erscheint ein Posten unter **Nicht zugeordnet**.
Verknüpfte Ausgaben laufen über ihre Verpflichtung. Gebuchte Raten werden
in dieser Übersicht anhand der aktuellen Zuordnung der Verpflichtung gezeigt.

## Sparübersicht

Unter **Sparübersicht** kannst du Sparziele mit Zielbetrag, bisher erspartem
Betrag, geplanter Monatsrate und optionalem Zieldatum erfassen. Der Fortschritt
wird aus Zielbetrag und erspartem Betrag berechnet.

Unter **Trade Republic** kannst du Wertpapierwert und verfügbares
Verrechnungsguthaben je Stichtag manuell erfassen. Aus mehreren Ständen entsteht
ein Verlauf. Der Depotwert kann sich durch Einzahlungen, Auszahlungen und
Kursänderungen verändern. Er wird separat von den Sparzielen ausgewiesen.
Sparraten bleiben Planwerte und verändern den Haushaltsüberschuss nicht.
Die Spar- und Depotdaten werden zusammen mit den anderen Finanzdaten lokal
gespeichert und gesichert. Vorhandene Finanzdateien öffnen sich mit leeren
Sparzielen und Depotständen.

## Vermögensaufbau und Finanzautomatisierung

Die neue Finanzübersicht verbindet den Haushalt mit Vermögenskonten,
Rücklagen, Sparplänen und regelbasierten Vorschlägen. Bedienung,
Datenmigration und Prüfstatus stehen im [Abschlussbericht](VERMOEGENSAUFBAU_ABSCHLUSSBERICHT.md).
Die Arbeitspakete stehen in der [Roadmap](VERMOEGENSAUFBAU_ROADMAP.md).

## Prüfen

```sh
dotnet build Finanzplaner.WPF/Finanzplaner.WPF/Finanzplaner.csproj -p:EnableWindowsTargeting=true
dotnet run --project tests/FinanceChecks
```

Der zweite Befehl prüft die Berechnungen und Sicherungen mit synthetischen Daten
und funktioniert auch ohne WPF-Laufzeit. Für die Oberflächenprüfung unter Windows
eine Ausgabe und eine Verpflichtung hinzufügen, eine Zahlung korrigieren, eine
Ausgabe zuordnen und die Summe im Dashboard kontrollieren. Danach den
Prognosezeitraum wechseln, die Anwendung neu starten und den Datenstand prüfen.
