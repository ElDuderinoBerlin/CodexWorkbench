# Code-Review der Visual-Studio-Solution

## Aktueller Stand · 9 Befunde umgesetzt

19. Dezember 2026 · [Version 1.3.36](Directory.Build.props#L3) · Review-Basis `a52d81c` (1.3.35) · [Phasen 11–15](#review-1335) · [Freigabe 1.3.36](#freigabe-1336)

> **Behoben · 2 × P1**
>
> ✅ **[R14 · Undo und Redo ändern die falsche Stelle](#r14)** — Im Test blieb die manuell bearbeitete Zeile 6 erhalten. Undo änderte stattdessen Zeile 15.
>
> ✅ **[R15 · Gelöschte Nachricht wird gesendet](#r15)** — Während die WebView auf die Sendefreigabe wartete, wurde die Nachricht gelöscht. Die WebView gab sie anschließend trotzdem an den Versand weiter.

| Erledigt | Phase | Ursprüngliche Priorität | Befund |
| --- | ---: | --- | --- |
| ✅ [**R14**](#r14) | 11 | 🔴 **P1** | **Undo und Redo verändern einen unbeteiligten Abschnitt.** |
| ✅ [**R15**](#r15) | 12 | 🔴 **P1** | **Die Warteschlange ignoriert nachträgliches Löschen, Pausieren und Umsortieren.** |
| ✅ [**R16**](#r16) | 12 | 🟠 P2 | Beim Speichern kann die Warteschlange eines anderen Gesprächs verloren gehen. |
| ✅ [**R17**](#r17) | 12 | 🟠 P2 | Zwei Prozesse können dieselbe Nachricht zum Versand freigeben. |
| ✅ [**R18**](#r18) | 13 | 🟠 P2 | Bei zwei unmittelbar aufeinanderfolgenden Turns fehlen beide Shell-Vergleiche. |
| ✅ [**R19**](#r19) | 14 | 🟠 P2 | Ein Dateilink mit `%23` kann das falsche Dokument öffnen. |
| ✅ [**R20**](#r20) | 14 | 🟠 P2 | Beim Ablegen eines Projektbilds erhält der Chat nur den Pfad. |
| ✅ [**R21**](#r21) | 14 | 🟠 P2 | Die WebView fordert KI-Vorschläge an, obwohl sie diese ausblendet. |
| ✅ [**R22**](#r22) | 15 | 🟡 P3 | Fünf Worker-Tests können ohne Prüfung der Git-Vergleiche bestehen. |

Die Nummern führen zu Reproduktion, Fundstellen und dokumentierter Umsetzung. P1 betrifft den Kernablauf, P2 konkrete Fehlfunktionen und Risiken, P3 die Testabdeckung. Die manuelle IDE-Abnahme für R20 ist noch offen.

---

## Bisheriger Reviewverlauf bis 1.3.16

Stand 15. Dezember 2026 · Version 1.3.8

Geprüft wurden beide Projekte aus [CodexVs2026Extension.sln](CodexVs2026Extension.sln). Für `CodexVsix` lag der Schwerpunkt auf dem Lebenszyklus des App-Servers, den WPF- und WebView2-Integrationen, der Git-/GitHub-Anbindung sowie Einstellungen und Dateisuche. Für `CodexVsix.Tests` habe ich die bestehende Abdeckung gegen die Befunde geprüft. Die drei projektspezifischen WebView-Skripte gehören zum Review. Das unverändert eingebundene OpenAI-WebView-Bundle wurde auf Paketebene geprüft. [Projekt](CodexVsix/CodexVsix.csproj) · [Testprojekt](CodexVsix.Tests/CodexVsix.Tests.csproj) · [Herkunft des Bundles](THIRD-PARTY-NOTICES.md)

**Zuerst den Turn-Abbruch korrigieren.** Die klassische Oberfläche kann einen abgebrochenen Turn bereits lokal abschließen, während der Server ihn noch ausführt. Zwei weitere Befunde sind praktisch nachvollzogen. Ein Git-Dateidiff stellt eine Umbenennung als neue Datei dar, und die WebView zeigt das Ergebnis einer Kontextkomprimierung im falschen Gespräch an.

## Phase 0 · Ausgangsstand sichern

- [x] ✅ Beide Projekte im Release-Testlauf kompiliert. 191 Tests bestanden, 0 fehlgeschlagen, 0 übersprungen.
- [x] ✅ JavaScript-Syntax aller drei projektspezifischen WebView-Skripte mit `node --check` geprüft.
- [x] ✅ Das vorhandene unsignierte Release-VSIX 1.3.8 mit dem Paketprüfskript verifiziert. [Paketprüfskript](scripts/Test-VsixPackage.ps1)
- [x] ✅ Den Git-Umbenennungsfall in einem isolierten temporären Repository und den Gesprächswechsel im JavaScript mit simulierten Host-Nachrichten geprüft.

P1 steht für einen Fehler im Kernablauf, P2 für eine konkrete Fehlfunktion oder ein Risiko für gespeicherten Zustand und P3 für eine Lücke in der Testabsicherung. Die Fundstellen beziehen sich auf den jeweiligen Befund im Ausgangsstand. Die Häkchen dokumentieren die anschließende Umsetzung und Prüfung.

## Phase 1 · Abbruch und Beenden des App-Servers

### R01 · P1 · Der Abbruch kann einen weiterlaufenden Turn als beendet behandeln

`CancelAsync` löst zuerst den CancellationToken aus und ruft danach `CancelActiveTurnAsync` auf. Die Token-Registrierung stößt ihren eigenen `turn/interrupt` an. Sobald dieser Pfad `InterruptRequested` setzt, wertet der zweite Aufruf das Flag als erfolgreichen Interrupt und schließt den lokalen Turn ab. Die Serverantwort kann zu diesem Zeitpunkt noch ausstehen. Wenn der Server den Interrupt ablehnt oder hängen bleibt, greift der Neustart-Fallback im zweiten Aufruf nicht. Die Oberfläche kann wieder Eingaben annehmen, während der vorherige Turn auf dem Server weiterläuft. [WPF-Abbruch, Zeile 1901](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L1901) · [Token-Registrierung, Zeile 180](CodexVsix/Services/CodexProcessService.cs#L180) · [Abbruch-Fallback, Zeile 245](CodexVsix/Services/CodexProcessService.cs#L245) · [Interrupt, Zeile 1947](CodexVsix/Services/CodexProcessService.cs#L1947)

- [x] ✅ Pro Turn einen gemeinsamen Abbruchvorgang mit begrenzter Wartezeit verwenden. Das Ergebnis des tatsächlichen Interrupts steuert den Fallback. Protokolltests prüfen Bestätigung, Ablehnung, ausbleibende Antwort und einen weiterhin laufenden Turn.
- [x] ✅ Mit einem simulierten JSON-RPC-App-Server geprüft. Bei verzögerter Beendigung blieb der Turn bis zum Abschluss aktiv. Bei Ablehnung oder ausbleibender Antwort wurde der Server ersetzt. Pro Turn ging genau ein Interrupt ab.

### R02 · P2 · Laufende Vorgänge können beim Beenden auf freigegebene Semaphore zugreifen

Beim Beenden schließt `Dispose` den aktiven Turn ab, setzt den Server zurück und gibt beide Semaphore sofort frei. `ExecuteAsync` und `EnsureServerReadyAsync` geben ihre Semaphore jeweils im `finally` zurück. Läuft eine dieser Fortsetzungen erst nach `Dispose`, kann `Release` eine `ObjectDisposedException` auslösen. Wartende und laufende Vorgänge brauchen einen koordinierten Abbau. [Ausführung und Dispose, Zeile 195](CodexVsix/Services/CodexProcessService.cs#L195) · [Serverinitialisierung, Zeile 912](CodexVsix/Services/CodexProcessService.cs#L912) · [Beenden des ViewModels, Zeile 233](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L233)

- [x] ✅ Neue Vorgänge beim Beenden ablehnen und aktive sowie wartende Vorgänge kontrolliert abschließen, bevor die Semaphore freigegeben werden. Initialisierung und wartende Ausführung sind automatisiert geprüft.
- [x] ✅ Das Beenden während der Initialisierung, eines laufenden Turns und eines wartenden Aufrufs geprüft. Der simulierte Prozess endete und die laufenden sowie wartenden Aufrufe wurden abgebrochen.

## Phase 2 · WebView-Verhalten und gespeicherter Zustand

### R03 · P2 · Chat und Einstellungen können dieselbe automatische Komprimierung anfordern

Das Chatfenster und das Einstellungsfenster erstellen eigene WebView-Bridges zum gemeinsam genutzten Prozessdienst. Jede Bridge legt einen eigenen `CodexWebViewAutoCompactionCoordinator` an und liefert ihm dieselben Servermeldungen. Beide Koordinatoren können für denselben Turn jeweils einen `thread/compact/start` senden. Die Sperre und die Wartefrist gelten nur innerhalb des einzelnen Koordinators. [Chatfenster, Zeile 83](CodexVsix/CodexToolWindow.cs#L83) · [Einstellungsfenster, Zeile 95](CodexVsix/CodexSettingsToolWindow.cs#L95) · [Erzeugung und Registrierung, Zeile 86](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L86) · [Benachrichtigung, Zeile 1776](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L1776)

- [x] ✅ Die Entscheidung über automatische Komprimierung am gemeinsamen Prozessdienst oder einem gemeinsam genutzten Koordinator bündeln. Der Test bestätigt dieselbe Instanz für beide Aufrufe.
- [x] ✅ Im experimentellen Visual Studio 2026 waren Chat und Einstellungen gleichzeitig geladen. Bei einem simulierten Turn mit 95 % Kontextnutzung erhielt der App-Server genau einen Aufruf an `thread/compact/start`.

### R04 · P2 · Komprimierungsstatus eines Gesprächs erscheint in einem anderen Gespräch

Der Host sendet die Gesprächs-ID mit jeder Statusmeldung. Das Verlaufsskript speichert den letzten Komprimierungsstatus global und prüft beim Anzeigen nicht, zu welchem Gespräch er gehört. Im JavaScript-Test mit simulierten Host-Nachrichten war die Schaltfläche für Gespräch B durch die laufende Komprimierung von A deaktiviert. Anschließend erschien in B die Erfolgsmeldung für A. [Statusmeldung des Hosts, Zeile 1081](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L1081) · [Anzeige und Nachrichtenverarbeitung, Zeile 225](CodexVsix/UI/CodexWebview/codex-visual-studio-history-guard.js#L225)

- [x] ✅ Den Status pro Gespräch speichern und beim Anzeigen ausschließlich den Status der angezeigten Gesprächs-ID verwenden.
- [x] ✅ Einen Gesprächswechsel während einer laufenden Komprimierung und eine verspätete Erfolgsmeldung als Regressionstest abdecken.

### R05 · P2 · Mehrere Visual-Studio-Instanzen können WebView-Einstellungen überschreiben

Der Store liest den Benutzerzustand einmal pro Prozess ein und schreibt bei jeder Änderung das vollständige zwischengespeicherte JSON zurück. Zwei Instanzen mit demselben Ausgangsstand können dadurch auch Änderungen an unterschiedlichen Schlüsseln überschreiben, etwa angeheftete Gespräche und das bevorzugte Öffnungsziel. Beide Instanzen verwenden zudem denselben temporären Dateinamen. Das prozesslokale `lock` koordiniert diese Schreibvorgänge nicht. [Laden und Schreiben, Zeile 43](CodexVsix/Services/CodexWebViewStateStore.cs#L43) · [Beispiel angeheftete Gespräche, Zeile 523](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L523)

- [x] ✅ Änderungen prozessübergreifend koordinieren. Unter derselben Sperre den aktuellen Stand laden, die jeweilige Änderung anwenden und die Datei atomar ersetzen.
- [x] ✅ Prüfen, dass unabhängige Änderungen aus zwei Instanzen erhalten bleiben und ein fehlgeschlagener Schreibversuch den zuletzt gültigen Zustand lesbar lässt. Geprüft mit zwei Store-Instanzen und einer für den Austausch gesperrten Datei.

## Phase 3 · Git-Review und Dateisuche

### R06 · P2 · Der Einzeldiff einer Umbenennung zeigt die Datei als neu an

Die Review-Übersicht erkennt Umbenennungen und liefert `previousPath`. Für den Einzeldiff verwendet der Dienst nur den neuen `path`. Damit ist der alte Pfad vor der Rename-Erkennung aus dem Diff ausgeschlossen. In einem temporären Repository lieferte Git für denselben unveränderten Inhalt `R100` in der Übersicht, `new file mode` mit nur dem neuen Pfad und `rename from` sowie `rename to` mit beiden Pfaden. [Pfadauswahl, Zeile 569](CodexVsix/Services/CodexGitService.cs#L569) · [Einzeldiff, Zeile 773](CodexVsix/Services/CodexGitService.cs#L773) · [Rename-Metadaten, Zeile 864](CodexVsix/Services/CodexGitService.cs#L864)

- [x] ✅ Für Einzeldiffs bei Umbenennungen beide Pfade verwenden und das Ergebnis weiterhin dem aktuellen Pfad zuordnen.
- [x] ✅ Eine reine Umbenennung und eine Umbenennung mit Inhaltsänderung durch die Review-Übersicht und den Einzeldiff testen.

### R07 · P2 · Überlappende Dateisuchen können Treffer aus dem vorherigen Arbeitsordner liefern

Wenn ein neuer Index startet, setzt der Dienst `_fileIndexRoot` sofort auf den neuen Ordner. Der bisherige Index und sein Zeitstempel bleiben bis zum Abschluss erhalten. Eine zweite Suche nach dem neuen Ordner kann deshalb den alten Index als frisch zurückerhalten. Das klassische Einstellungsfeld schreibt direkt in `Settings.WorkingDirectory` und umgeht dabei die Invalidierung in `ApplyWorkingDirectory`. Die Dateivorschläge können nach dieser Eingabe Pfade aus dem vorigen Ordner zeigen. [Indexaufbau, Zeile 412](CodexVsix/Services/SolutionContextService.cs#L412) · [Direkte WPF-Bindung, Zeile 1092](CodexVsix/CodexToolWindowControl.xaml#L1092) · [Invalidierung im ViewModel, Zeile 2061](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L2061)

- [x] ✅ Den veröffentlichten Index immer zusammen mit seinem Ordner speichern und den Zielordner eines laufenden Aufbaus separat führen.
- [x] ✅ Mit zwei temporären Ordnern den ersten Index vorwärmen und zwei parallele Anfragen für den zweiten Ordner prüfen, während dessen Index noch aufgebaut wird.

## Phase 4 · Testlücken schließen und Freigabe prüfen

### R08 · P3 · Quelltextprüfungen decken den UI-Lebenszyklus nur teilweise ab

Mehrere Tests für Renderer-Wechsel, Docking und Wiederherstellung suchen nach Textfragmenten in Implementierungsdateien. Ein passender Aufruf kann im Quelltext stehen, auch wenn ihn der aktuelle Kontrollfluss nicht erreicht. Die Tests hängen zudem davon ab, dass sich die Quelldateien oberhalb des Testausgabeverzeichnisses finden lassen. Strukturprüfungen wie die XAML-Prüfung auf explizite `OneWay`-Bindings haben ein direkt überprüfbares Ziel. Für Renderer-Wechsel und Host-Verhalten fehlt in diesen Tests eine vergleichbare Verhaltensprüfung. [Renderer-Wechsel, Zeile 73](CodexVsix.Tests/CodexToolWindowXamlTests.cs#L73) · [Quelltextsuche, Zeile 238](CodexVsix.Tests/CodexToolWindowXamlTests.cs#L238) · [Bridge-Tests, Zeile 125](CodexVsix.Tests/CodexOfficialWebViewBridgeTests.cs#L125)

- [x] ✅ Für Wechsel, Fallback und Wiederherstellung jeweils beobachtbare Zustandsübergänge und Ereignisse prüfen. Die bestehende Strukturprüfung für XAML-Bindings als solche beibehalten.
- [x] ✅ Die automatisierten Regressionstests aus den Phasen 1 bis 3 zusammen mit der vollständigen Release-Testsuite ausgeführt. 204 Tests bestanden. Das WebView-Skript wurde zusätzlich mit Node.js geprüft.
- [x] ✅ Das Release-VSIX 1.3.8 neu erstellt und die Paketprüfung erfolgreich wiederholt.
- [x] ✅ Im experimentellen Visual Studio 2026 geprüft. Ein laufender Turn blieb bis zur Abbruchbestätigung des simulierten Servers aktiv. Ein simulierter WebView-Ausfall schaltete beide Fenster auf WPF um. Beim Gesprächswechsel blieb der Komprimierungsstatus im tatsächlichen WebView dem richtigen Gespräch zugeordnet.

## Phase 5 · Ergänzungen für Visual Studio und Codex

- [x] ✅ Modellkatalog ergänzt. Der lokale Codex-App-Server lieferte `gpt-6.3-astra`, `gpt-6.2-sol`, `gpt-6.2-astra` und `gpt-6.1-terra` über `model/list`. Bei einer Live-Abfrage gelten die jeweils gemeldeten Modelle und Reasoning-Optionen. [Codex App Server](https://learn.chatgpt.com/docs/app-server#list-models-modellist)
- [x] ✅ Unified Diffs pro Datei in den nativen Visual-Studio-Inline-Vergleich leiten. Geprüft sind die Erzeugung der beiden Ansichten, hinzugefügte und gelöschte Dateien sowie Aktualisierungen ohne Fokuswechsel am Controller. Die Ansicht zeigt die im Patch enthaltenen Codeausschnitte.
- [x] ✅ Rot-grünen Inline-Vergleich mit **Keep** und **Undo** im experimentellen Visual Studio 2026 gesichtet. Die Test-VSIX leitete einen synthetischen Unified Diff durch die reguläre WebView-Bridge. Keep ließ die Beispieldatei unverändert. Undo nahm die gezeigte Änderung zurück. Für bestehende lokale Dateien ist Undo verfügbar, wenn die Datei gespeichert ist und der Rückwärts-Patch noch passt. Hinzugefügte, gelöschte oder umbenannte Dateien lassen sich in der Ansicht prüfen.

**Abschlussprüfung für 1.3.9** · 210 Release-Tests bestanden. Der Node.js-Verlaufstest und die VSIX-Paketprüfung waren erfolgreich. Die bereitgestellte Release-VSIX enthält das reguläre Produkt ohne den temporären Host-Testaufbau.

## Phase 6 · Performance-Review für 1.3.9

Geprüft wurden der native Inline-Vergleich, die Git-Review-Suche, die WebView-Nachrichten und der Dateikontext. Die Befunde beschreiben den Ausgangsstand. Die Prüfergebnisse enthalten die Messwerte für den nativen Vergleich und die WebView-Persistierung im experimentellen Visual Studio.

### R09 · P2 · Große Patches belasten beim Öffnen den UI-Thread

Der Host wechselt vor dem Parsen in den UI-Thread. `show-diff` verarbeitet dort den gesamten Patch und erstellt pro Datei einen nativen Vergleichstab. `update-diff-if-open` parst denselben Patchumfang auch bei nur einem offenen Tab und ersetzt anschließend beide vollständigen Textpuffer. Je 15 synthetische, aufgewärmte Parserläufe ergaben im Median 0,15 ms für 10 Dateien, 1,17 ms für 100 Dateien und 17,71 ms für 500 Dateien mit je 100 hinzugefügten Zeilen. Bei 500 Dateien wurden dabei rund 21,8 MiB allokiert. Das Erstellen von Editor-Tabs, die WPF-Darstellung und der WebView-Transport sind darin nicht enthalten. [Bridge, Zeile 270](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L270) · [Tab-Erzeugung und Parser, Zeile 19](CodexVsix/Services/CodexDiffArtifactController.cs#L19) · [Pufferaktualisierung, Zeile 121](CodexVsix/UI/CodexInlineDiffWindow.cs#L121)

- [x] ✅ Patch-Index und gewählten Dateiausschnitt außerhalb des UI-Threads erstellen. Pro Gespräch gibt es einen Vergleich mit Dateiauswahl. Aktualisierungen werden zusammengefasst und unveränderte Puffer bleiben unangetastet.
- [x] ✅ Im experimentellen Visual Studio 2026 nach einem Warmlauf gemessen. Bei 10, 100 und 500 Dateien war die erste Änderung nach 244, 309 und 145 ms sichtbar. Je zwölf aufeinanderfolgende Aktualisierungen erschienen nach 94, 77 und 73 ms im Endzustand. Die größten gemessenen Abstände des 16-ms-UI-Timers beim Öffnen lagen bei 169, 273 und 129 ms, beim Aktualisieren bei 70, 36 und 38 ms. Einzelmessungen mit synthetischen Patches, keine Vorher-Nachher-Messung im Host.

### R10 · P2 · Geschlossene Vergleichsfenster bleiben im Controller referenziert

Beim Schließen beendet das Toolfenster den nativen Viewer. Der Controller behält seinen Eintrag und das Toolfenster bis zu einem passenden Folgeaufruf. Ein späteres Update ohne denselben Dateipfad überspringt sogar die Prüfung. Dadurch kann eine lange Sitzung frühere Fenster samt Dateiausschnitten und WPF-Elementen behalten. [Fensterregistrierung und Aktualisierung, Zeile 11](CodexVsix/Services/CodexDiffArtifactController.cs#L11) · [Schließen des Viewers, Zeile 147](CodexVsix/UI/CodexInlineDiffWindow.cs#L147)

- [x] ✅ Das Schließereignis entfernt den Tab sofort aus der Registry. Der Tab löst den Viewer, die Auswahl, die Patch-Daten und die UI-Referenzen. Der Controller-Test prüft nach jedem von 100 Öffnen-/Schließen-Zyklen den Ausgangsstand von null Einträgen.

### R11 · P2 · Die Review-Suche startet pro Datei einen Git-Prozess

Für die Suche werden zuerst Dateimetadaten ermittelt. Danach lädt `GetReviewSearchAsync` für jede Datei sequenziell einen Einzeldiff. Auch die Anfrage für mehrere Einzeldiffs macht pro Pfad einen Aufruf und kann davor einen zusätzlichen Rename-Scan starten. Bei Branch-Diffs kann zusätzlich die Basis wiederholt aufgelöst werden. Damit wächst die Zahl der Prozessstarts mit den Dateien, auch wenn am Ende nur wenige Zeilen relevant sind. [Einzeldiffs und Suche, Zeile 569](CodexVsix/Services/CodexGitService.cs#L569) · [Diff-Argumente, Zeile 823](CodexVsix/Services/CodexGitService.cs#L823)

- [x] ✅ Die Git-Basis wird einmal pro Anfrage ermittelt. Ein Sammelaufruf liefert Patches und exakte Dateipfade. Bei fehlenden Rename-Metadaten kommt ein separater Rename-Scan hinzu. Elf Git-Tests bestanden. Der Git-Trace bestätigt einen Patch-Aufruf je Mehrdateien-Anfrage und Suche. Geprüft sind Umbenennungen, Binärdateien, Pfade mit Leerzeichen und Umlauten sowie die Zuordnung der Suchtreffer.

### R12 · P2 · Einzelne WebView-Einstellungen lösen vollständige Dateioperationen aus

Ein Schlüsselzugriff nimmt einen prozessübergreifenden Mutex und liest das gesamte Zustands-JSON. Jeder Schreibzugriff lädt und serialisiert den gesamten Zustand und ersetzt ihn atomar. Bei häufigen Zustandsmeldungen oder gleichzeitig geöffneten Fenstern fällt dieser Aufwand mehrfach an. Der Lock hat ein Wartebudget von fünf Sekunden. [Lesen, Schreiben und Mutex, Zeile 26](CodexVsix/Services/CodexWebViewStateStore.cs#L26) · [Bridge-Zugriffe, Zeile 502](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L502)

- [x] ✅ WebView-Einstellungen werden im Hintergrund gebündelt. Identische Werte überspringen die Dateiersetzung. 31 gezielte Tests bestanden. Zwei experimentelle Visual-Studio-Prozesse schrieben gleichzeitig jeweils 100 Werte und lasen anschließend alle 200 zurück. Die ersten Schreibserien dauerten 51 ms und 3.082 ms, die Wiederholung mit identischen Werten dauerte 42 ms und 37 ms und ließ den Datei-Zeitstempel unverändert. Die längste gemessene Unterbrechung der Eingabeverarbeitung lag beim ersten Lauf bei 30 ms beziehungsweise 1.183 ms. Synthetischer Lauf während des VS-Starts ohne Vergleichsmessung.

### R13 · P3 · Dateisuche und klassische Bildanhänge erzeugen vermeidbare Arbeit

Die `@`-Suche filtert einen Index von bis zu 100.000 Dateien und sortiert alle Treffer, bevor sie 30 anzeigt. Die klassische Bildauswahl liest und verarbeitet ein Bild synchron, verwirft das erzeugte Inline-Objekt und speichert zunächst nur den Pfad. Beim Senden wird das Bild erneut verarbeitet. Besonders große Ordner und mehrere große Bilder sind geeignete Messfälle. [Indexgrenze und Suche, Zeile 142](CodexVsix/Services/SolutionContextService.cs#L142) · [Picker, Zeile 1946](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L1946) · [Bildverarbeitung beim Turn](CodexVsix/Services/CodexImageInputInliner.cs#L36)

- [x] ✅ Die Dateisuche hält beim abbrechbaren Scan im Hintergrund nur die jeweils besten 30 Treffer vor. Ein Test mit 100.000 Pfaden bestätigt die bisherige Ergebnisreihenfolge. Der klassische Bildpicker prüft die Datei und berechnet die Vorschau im Hintergrund. Beim Versand wird die Datei erneut geöffnet. Bei unveränderten Dateimetadaten werden die vorbereiteten Bilddaten wiederverwendet. Tests prüfen zwei PNGs von jeweils über 10 MiB, die Wiederverwendung und die erneute Prüfung bei geänderten oder fehlenden Dateien. 220 Release-Tests, der WebView-Verlaufstest und die VSIX-Paketprüfung bestanden.

## Dateien zum Chat und Funktionslücken

- **Schon verfügbar** · Im Projektmappen-Explorer fügt **Add File to Codex Thread** den Pfad der ausgewählten Datei ein. Das klassische „Datei hinzufügen“ setzt für Nicht-Bilder eine `@`-Referenz in die Eingabe. Über **Add to Codex Thread** kann markierter Quelltext als Inhalt mitgeschickt werden. Unterstützte Bilder werden als Bildinhalt übertragen. [Dateikontext](CodexVsix/CodexIdeCommands.cs#L196) · [Auswahl als Code](CodexVsix/CodexIdeCommands.cs#L168) · [Anhänge im klassischen Chat](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L1946)
- **Textdateien mit Vorschau** · TXT, LOG, Markdown, JSON und CSV lassen sich als Inhalt oder Auswahl in den Chatentwurf übernehmen. PDF und DOCX bleiben Dateireferenzen. [Textanhang](CodexVsix/Services/CodexTextAttachment.cs)
- **Gezieltes Undo** · Für mehrere Änderungsblöcke in einer bearbeiteten Datei gibt es eine Blockauswahl mit Keep, Undo und Redo. Hinzugefügte, gelöschte oder umbenannte Dateien werden angezeigt, für sie ist Undo im Vergleich deaktiviert. [Patch-Auswahl](CodexVsix/Services/CodexDiffArtifactController.cs#L110) · [Keep/Undo im Editor](CodexVsix/UI/CodexInlineDiffWindow.cs#L65)
- **Git-Live-Aktualisierung und Worktree-Zuordnung** · Die Worker-Aufrufe `watch-repo` und `set-worktree-owner-thread` liefern Erfolgsantworten, ohne einen Watcher oder eine dauerhafte Zuordnung zu verwalten. [Git-Worker, Zeile 341](CodexVsix/Services/CodexGitService.cs#L341)
- **Cloud-Aufgaben** · Die Erweiterung zeigt den lokalen Verlauf. Eine vollständige Cloud-Aufgabenansicht ist nicht integriert. [Funktionsübersicht](README.md#codex-inside-visual-studio)

## Prüfung der regulären Visual-Studio-Installation

- [x] ✅ VSIX 1.3.9 im regulären Visual Studio Professional 2026 installiert. Die installierte DLL stimmt per SHA-256 mit dem geprüften Release überein. Das Aktivitätsprotokoll des regulären Profils bestätigt das Laden des Codex-Pakets.
- [x] ✅ Mit der installierten DLL wurden fünf Diff-/Undo-Tests und elf Tests zu Dateireferenzen und Bildanhängen bestanden.
- [ ] Rot und Grün sowie Keep und Undo im regulären Visual-Studio-Fenster prüfen. Im Test mit `KeepUndoProbe` wechselten beide Beispieldateien von `before` zu `after`. Der native Inline-Diff öffnete sich dabei nicht. Das Testprotokoll erfasste Befehlsausführungen, aber kein strukturiertes Dateiänderungsereignis. Die Farben und die beiden Aktionen wurden weiterhin nur im experimentellen Profil bestätigt.
- [x] ✅ VSIX 1.3.10 mit Shell-Diff und Redo im regulären Visual Studio Professional 2026 installiert. Installierte DLL und Self-contained-Git-Worker stimmen per SHA-256 mit dem geprüften Paket überein.

## Phase 7 · Inline-Diff nach Stop

- [x] ✅ Der Shell-Diff verwendet auch den vom App-Server bestätigten Abbruch. Fünf Regressionstests mit dem Self-contained-Git-Worker prüfen gestartete und abgeschlossene Shell-Befehle, unveränderte Dateien, den erfolgreichen Turn und doppelte Abschlussmeldungen. Alle 225 Release-Tests und beide Worker-Paketprüfungen für VSIX 1.3.14 bestanden.
- [ ] Im regulären Visual Studio einen laufenden Shell-Befehl nach zwei Dateiänderungen stoppen. Automatisch geöffneten Vergleich, rote Löschungen, grüne Ergänzungen sowie Keep, Undo und Redo am gespeicherten Dateistand prüfen.

## Phase 8 · Aktionen pro Änderungsblock

- [x] ✅ Keep, Undo und Redo für einzelne Blöcke in einer bearbeiteten Datei ergänzt. Git-Tests mit LF und CRLF prüfen unabhängige Aktionen, verschobene Zeilen nach einem früheren Undo und den Schutz einer manuellen Änderung bei doppeltem Kontext. Im Release-Testlauf waren 227 Tests erfolgreich.

## Phase 9 · Textdateien mit Vorschau

- [x] ✅ Textauswahl vor der Übernahme in den Chatentwurf ergänzt. Sechs Regressionstests prüfen unterstützte Formate, Unicode und Einrückung, die Begrenzung großer Vorschauen und die Ablehnung von Binärdaten. Im Release-Testlauf waren 233 Tests erfolgreich.

## Phase 10 · Worker-Diagnose

- [x] ✅ **View → Codex Runtime Diagnostics** zeigt App-Server-Status, Prozess-ID, VSIX-/Worker-Version, CLI-Pfad und Startfehler. Der Protokolltest prüft den Worker als eigenen Prozess, einen fehlgeschlagenen Start mit geschwärztem Schlüssel und den anschließenden erfolgreichen Start. VSIX 1.3.16 gebaut und geprüft. 234 .NET-Tests, acht WebView-Tests, der Verlaufstest und beide Worker-Pakettests waren erfolgreich.

---

<a id="review-1335"></a>

## Phase 11 · Undo und Redo

Der Review für 1.3.35 konzentriert sich auf die [Änderungen seit 1.3.16](CHANGELOG.md#1335---2026-12-19) und ihr Zusammenspiel mit den bestehenden Git- und Chatfunktionen. Die .NET-Proben verwendeten die Release-DLL und temporäre Dateien. Die WebView-Proben führten Funktionen aus dem ausgelieferten JavaScript mit simulierten Zustandsänderungen und Host-Antworten aus. Bei den minifizierten Dateien helfen die genannten Funktionsnamen beim Auffinden der Stellen.

<a id="r14"></a>

### ✅ R14 · P1 · Undo und Redo können einen anderen Abschnitt der Datei ändern

**Reproduktion.** In einer Datei stehen zweimal die Zeilen `a, b, c, new, d, e, f`, jeweils eine pro Zeile. Der Patch ab Zeile 3 betrifft nur das erste Vorkommen und ersetzt dort `old` durch `new`. Nach dem Öffnen des Vergleichs wird Zeile 6 manuell auf `manual` geändert und gespeichert. Undo für die gesamte Datei meldete Erfolg. Zeile 6 blieb auf `manual`, das unbeteiligte `new` in Zeile 15 wurde zu `old`. Redo im spiegelbildlichen Versuch änderte ebenfalls Zeile 15. Alle vier Versuche mit LF und CRLF zeigten denselben Fehler.

**Ursache.** Nur die Blockauswahl setzt `ExpectedLine`. Bei „All changes“ und bei nur einem Block fehlt diese Angabe. Damit entfällt die Positionsprüfung. Git akzeptiert einen passenden Kontext an einer anderen Stelle sowohl bei `apply --check` als auch beim Anwenden. [Auswahl](CodexVsix/UI/CodexInlineDiffWindow.cs#L143) · [Dateipatch](CodexVsix/Services/CodexDiffArtifactController.cs#L167) · [Blockpatch](CodexVsix/Services/CodexDiffArtifactController.cs#L237) · [Prüfung](CodexVsix/Services/CodexGitService.cs#L1312) · [Git-Aufruf](CodexVsix/Services/CodexGitService.cs#L1265)

- [x] ✅ Vor einer Dateiaktion jeden betroffenen Abschnitt an seiner erwarteten Position prüfen. Für Undo die neue Seite, für Redo die alte Seite des Patches verwenden. Bei einer Abweichung die gesamte Aktion ohne Schreibzugriff abbrechen.
- [x] ✅ Den [bestehenden Test für doppelten Kontext](CodexVsix.Tests/CodexGitServiceTests.cs#L379) auf Dateiaktionen erweitern. Ein und mehrere Blöcke, beide Zeilenenden und beide Richtungen prüfen. Bei einem Konflikt muss die Datei bytegleich bleiben.

**Umgesetzt und geprüft.** Dateiaktionen prüfen jeden Hunk an der erwarteten Position. Acht gezielte Tests bestanden, einschließlich LF und CRLF. Die abschließende Regression bestätigt zusätzlich Undo und Redo bei einer leeren Datei sowie die Ablehnung eines inzwischen veränderten Dateizustands.


## Phase 12 · Automatischer Versand und gespeicherte Warteschlangen

<a id="r15"></a>

### ✅ R15 · P1 · Eine während der Freigabe gelöschte Nachricht wird trotzdem gesendet

**Reproduktion.** In `Sj` mit der Warteschlange `[A, B]` die Antwort auf `queued-follow-up-send-lock-acquire` verzögern. Die Warteschlange aktualisieren, anschließend die Sperre gewähren und den Aufruf von `start-turn-for-host` aufzeichnen.

| Änderung vor der Freigabe | Beobachtung im ersten Versandversuch |
| --- | --- |
| Keine | A gesendet, B wartet |
| A gelöscht | A trotzdem gesendet |
| B vor A verschoben | A zuerst gesendet, Warteschlange bleibt zunächst bei `[B, A]` |
| A pausiert | A trotzdem gesendet |
| Gespräch wieder aktiv | Kein Versand, Sperre mit `sent=false` freigegeben |

**Ursache.** Der Sender speichert die erste Nachricht vor dem Warten. Nach der Freigabe liest er den Turn-Status erneut, übergibt an `xj` aber weiterhin das alte Nachrichtenobjekt. Erst nach dem Versand prüft die Entnahme, ob die ID noch an erster Stelle steht. Der [bisherige Test](scripts/tests/webview-compatibility.test.mjs#L15) prüft den Filter isoliert. [Versand in `Sj`](CodexVsix/UI/CodexWebview/webview/assets/app-main-CV7KqdWX.js#L2) · [Bearbeiten, Löschen und Sortieren](CodexVsix/UI/CodexWebview/webview/assets/composer-B3BCMq_W.js#L37)

- [x] ✅ Direkt vor dem Versand die aktuelle erste Nachricht einschließlich ID, Inhalt und Pausenstatus prüfen. Bei geänderter Auswahl die Sperre ohne Versand freigeben und die Warteschlange erneut auswerten.
- [x] ✅ Alle fünf Fälle mit verzögertem RPC automatisieren. Auch beim Bearbeiten darf die WebView den früheren Entwurf nicht mehr versenden.

**Umgesetzt und geprüft.** Der Sender prüft nach der Freigabe den aktuellen Kopf samt Inhalt und wartet auf die Freigabe der Sperre vor der erneuten Auswertung. 21 WebView-Tests bestanden.


<a id="r16"></a>

### ✅ R16 · P2 · Zwei Fenster können wartende Nachrichten anderer Gespräche überschreiben

Die WebView schreibt die Warteschlangen aller Gespräche als Gesamtwert unter `queued-follow-ups`. Der Mutex schützt den Dateizugriff. Innerhalb desselben Schlüssels ersetzt jedoch jeder Schreibvorgang die vollständige Gesprächsliste. [Warteschlange in `T_`](CodexVsix/UI/CodexWebview/webview/assets/composer-B3BCMq_W.js#L35) · [Speichern des Gesamtwerts](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L646) · [Ersetzung im Store](CodexVsix/Services/CodexWebViewStateStore.cs#L80)

**Reproduktion.** Zwei Store-Instanzen mit derselben leeren Testdatei speicherten parallel je eine Warteschlange, eine für Gespräch A und eine für B. Beide Tasks meldeten `RanToCompletion`. In der Datei blieb nur A. Nach einem Neustart fehlt damit die Nachricht aus B. Der [bisherige Test](CodexVsix.Tests/CodexWebViewStateStoreTests.cs#L12) verwendet zwei verschiedene Schlüssel.

- [x] ✅ Änderungen pro Gespräch unter derselben Sperre auf den aktuellen Dateistand anwenden. Gleichzeitiges Hinzufügen in A und B sowie das Leeren von A bei einer neuen Nachricht in B nach erneutem Laden prüfen.

**Umgesetzt und geprüft.** Die WebView übermittelt betroffene Gesprächs-IDs. Der Store aktualisiert nur diese Einträge unter dem Mutex. 33 .NET- und 21 WebView-Tests bestanden.


<a id="r17"></a>

### ✅ R17 · P2 · Zwei Visual-Studio-Prozesse können dieselbe Sendefreigabe erhalten

Die [gemeinsame Sperre](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L38) und die [Liste gesendeter IDs](CodexVsix/Services/CodexQueuedFollowUpSendLocks.cs#L9) leben im jeweiligen Prozess. Beide Prozesse haben Zugriff auf [dieselbe Zustandsdatei](CodexVsix/Services/CodexWebViewStateStore.cs#L21).

**Reproduktion auf Ebene der Sperre.** Zwei gleichzeitig laufende .NET-Framework-Prozesse forderten mit verschiedenen Besitzern und Sperr-IDs dasselbe Paar aus Gesprächs- und Nachrichten-ID an. Beide erhielten `Acquired=true` und gaben die Sperre mit `sent=true` frei. Der erneute Versuch im jeweiligen Prozess ergab korrekt `AlreadySent=true`. Wenn beide Instanzen dieselbe Nachricht zum Versand auswählen, ist doppelter Versand möglich. Ein realer Doppelversand aus zwei IDEs bleibt zu prüfen.

- [x] ✅ Sendefreigabe und Versandbestätigung pro Nachrichten-ID prozessübergreifend koordinieren. Im Test mit zwei Prozessen genau einen Start zulassen und einen Abbruch vor dem Versand mit anschließendem Wiederholungsversuch abdecken.

**Umgesetzt und geprüft.** Exklusive Dateisperren koordinieren Prozesse. Bestätigte IDs werden atomar gespeichert. Drei .NET-Tests bestanden. Drei separate .NET-Framework-Prozesse erhielten nacheinander Freigabe, Sperrkonflikt und AlreadySent. Ein Prozessabbruch zwischen Annahme durch den App-Server und Empfang der Versandbestätigung bleibt ein nicht eindeutig auflösbarer Zustand.


## Phase 13 · Shell-Vergleich nach automatischen Folgeaufträgen

<a id="r18"></a>

### ✅ R18 · P2 · Direkt aufeinanderfolgende Turns können beide Vergleiche verlieren

Die Bridge startet beim Abschluss den [Git-Vergleich im Hintergrund](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L1949) und meldet das Ende sofort an die WebView. Diese kann bereits die nächste Nachricht senden. Beim [Start des nächsten Turns](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L1207) zählt der Dienst auch den bereits abgeschlossenen Turn als aktiv, solange der Worker noch vergleicht. Er setzt für beide Turns `Skip`. Damit entfällt der zweite Snapshot und das Ergebnis des ersten wird verworfen. [Erkennung der Überschneidung](CodexVsix/Services/CodexShellTurnDiffs.cs#L41) · [Vergleich und Ergebnisprüfung](CodexVsix/Services/CodexShellTurnDiffs.cs#L105)

**Reproduktion.** In einem temporären Git-Repository mit dem Worker 1.3.35 zwei Shell-Turns für dasselbe Gespräch simulieren. Der erste ändert `a.txt` von `a` auf `b`, der zweite von `b` auf `c`. Der zweite Turn beginnt jeweils erst nach dem Ereignis `turn/completed` des ersten.

| Start des zweiten Turns | Zweiter Snapshot | Aufrufe der Vergleichsanzeige |
| --- | --- | --- |
| Nach Abschluss von `ObserveAsync` | Ja | 2 |
| Sofort nach Übergabe von `turn/completed` | Nein | 0 in beiden Wiederholungen |

- [x] ✅ Pro Worktree die Erfassung des Endzustands abschließen, bevor der Folgeauftrag Dateien ändern kann. Weiterhin echte parallele Bearbeitungen ausnehmen. Den [Einzelturn-Test](CodexVsix.Tests/CodexGitServiceTests.cs#L330) um zwei aufeinanderfolgende Turns mit verzögertem Vergleich erweitern. Jeder Patch darf nur die eigene Änderung enthalten.

**Umgesetzt und geprüft.** Folgeaufträge warten auf die Endzustandserfassung desselben Worktrees, ohne auf die Anzeige zu warten. Sechs Shell-Turn-Tests mit verpflichtendem Worker bestanden.


## Phase 14 · Dateilinks, Bildanhänge und KI-Vorschläge

<a id="r19"></a>

### ✅ R19 · P2 · Ein kodiertes Rautezeichen kann einen Dateilink umleiten

**Reproduktion.** Im Gesprächsordner die Dateien `Data` und `Data#1.cs` anlegen. Die Release-DLL löste `Data#1.cs` korrekt auf. Bei `Data%231.cs#L12C4` lieferte sie dagegen `Data`, Zeile 1, ohne Spaltenangabe. Erwartet war `Data#1.cs`, Zeile 12, Spalte 4.

Die [Pfadauflösung](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L2665) dekodiert `%23`, bevor sie das Positionsfragment abtrennt. Anschließend trennt der [Parser](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L2809) am ersten `#` und akzeptiert die führende Ziffer aus `1.cs#L12C4`. Die [Bridge](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L1606) kann dadurch ein anderes vorhandenes Dokument öffnen.

- [x] ✅ Das gültige Positionssuffix vom kodierten Pfad trennen und erst danach den Pfad dekodieren. Bei `file:`-URIs Fragment und lokalen Pfad getrennt verarbeiten. Den [Linktest](CodexVsix.Tests/CodexOfficialWebViewBridgeTests.cs#L14) mit beiden Dateien, einem relativen Link und einer absoluten URI ergänzen.

**Umgesetzt und geprüft.** Positionssuffixe werden vor dem Dekodieren abgetrennt und nur bei vollständiger Übereinstimmung erkannt. Der Linktest mit Rautezeichen, relativem Pfad und file-URI bestand.


<a id="r20"></a>

### ✅ R20 · P2 · Ein Bild aus dem Projektmappen-Explorer landet als Dateipfad im Chat

Die [native Drop-Erkennung](CodexVsix/UI/CodexFileDrop.cs#L29) übernimmt Projektmappen-Elemente unabhängig vom Dateityp. Bei normalen Explorer-Drops lässt sie Bilder von der WebView verarbeiten. Der [native Host](CodexVsix/UI/CodexOfficialWebViewHost.cs#L558) sendet für jede Datei `add-context-file`. Der [Composer](CodexVsix/UI/CodexWebview/webview/assets/composer-B3BCMq_W.js#L36) übernimmt sie in `addedFiles`. Die [Bildeingabe](CodexVsix/UI/CodexWebview/webview/assets/composer-B3BCMq_W.js#L35) und der [Host beim Versand](CodexVsix/Services/CodexImageInputInliner.cs#L44) benötigen einen strukturierten Bildeintrag.

**Nachweis ab der Host-Nachricht.** Für `demo.png` erzeugte die [Versandfunktion `bj`](CodexVsix/UI/CodexWebview/webview/assets/app-main-CV7KqdWX.js#L2) nach `add-context-file` einen Texteintrag und einen Dateiverweis. Im Kontrollversuch mit einem Bildanhang enthielt `input` zusätzlich einen Eintrag vom Typ `image`. Die Probe verwendete synthetische Bilddaten. Ein echter Drag-and-drop-Vorgang im Projektmappen-Explorer steht aus.

- [x] ✅ Unterstützte Bilder aus beiden Quellen über denselben Bildpfad verarbeiten.
- [ ] Einen gemischten Drop aus PNG und Quelltext in der IDE prüfen. Es müssen eine Bildvorschau und ein einzeln entfernbarer Dateiverweis erscheinen. Beim Senden die Eingabetypen und die Anzahl der Anhänge kontrollieren.

**Umgesetzt und geprüft.** Bilder in nativen Drops nutzen nach validierter Hintergrund-Leseoperation den Bildcomposer. 16 .NET- und 22 WebView-Tests bestanden.


<a id="r21"></a>

### ✅ R21 · P2 · Auch ein unsichtbarer Vorschlag löst eine KI-Anfrage aus

**Leistungsbefund.** Im [Composer](CodexVsix/UI/CodexWebview/webview/assets/composer-B3BCMq_W.js#L37) berücksichtigt `workbenchShowSuggestion` den Entwurf, Anhänge und die Warteschlange. Der Effekt für `generate-follow-up-suggestion` hängt allein von `workbenchAiKey` ab. So kann beim Öffnen eines Gesprächs mit vorhandenem Entwurf oder vor dem automatischen Folgeauftrag ein zusätzlicher [CLI-Prozess](CodexVsix/Services/CodexProcessService.cs#L173) starten.

**Reproduktion.** Den Effekt mit abgeschlossenem Turn, leerem Cache und simuliertem RPC ausführen. Für einen vorhandenen Entwurf, einen Anhang und eine wartende Nachricht ergab sich jeweils `workbenchShowSuggestion=false` bei einer RPC-Anfrage. Mit deaktivierter KI-Option gab es keine Anfrage. Gemessen wurden RPC-Aufrufe, der tatsächliche Modellverbrauch blieb ungeprüft.

- [x] ✅ Die Anfrage erst starten, wenn der Vorschlag angezeigt werden kann. Beim Wechsel in einen ausgeblendeten Zustand laufende Anfragen abbrechen. Den [Effekttest](scripts/tests/webview-compatibility.test.mjs#L483) um die drei Fälle und das anschließende Leeren des Entwurfs erweitern.

**Umgesetzt und geprüft.** Sichtbarkeit steuert den Anfrageschlüssel. Bei ausgeblendeten Vorschlägen wird der Effekt abgebrochen, der Cache bleibt nutzbar. 23 WebView-Tests bestanden.


## Phase 15 · Testabdeckung und Freigabe

<a id="r22"></a>

### ✅ R22 · P3 · Der Standardlauf kann fünf Worker-Fälle ohne Verhaltensprüfung als bestanden zählen

Der [Worker-Pfad](CodexVsix/Services/CodexWorkerProcess.cs#L12) ist relativ zur geladenen Assembly. Bei aktivierter xUnit-Schattenkopie fehlte dort die EXE, obwohl sie im Release-Testordner lag. Dann verlassen die [fünf Shell-Diff-Fälle](CodexVsix.Tests/CodexGitServiceTests.cs#L334) den Test vor dem ersten Snapshot. Zwei Protokolltests prüfen die tatsächliche Prozessaufsicht nur bei gesetzter Umgebungsvariable. [Beenden](CodexVsix.Tests/CodexProcessServiceProtocolTests.cs#L137) · [Laufzeitstatus](CodexVsix.Tests/CodexProcessServiceProtocolTests.cs#L208)

| Release-Testlauf | Bestanden | Fehlgeschlagen |
| --- | ---: | ---: |
| Standardlauf des Testprojekts | 258 | 0 |
| Solution mit `CODEX_VSIX_REQUIRE_TEST_WORKER=1` | 251 | 7 |
| Zusätzlich `xUnit.ShadowCopy=false` | 258 | 0 |

- [x] ✅ Den aktuellen Worker im [Testprojekt](CodexVsix.Tests/CodexVsix.Tests.csproj) bereitstellen und den Speicherort im Testlauf absichern. Eine fehlende EXE muss im verpflichtenden Lauf sichtbar fehlschlagen. Auf einem frischen Checkout die fünf Git-Fälle und beide Protokolltests mit Prozessaufsicht nachweisen.

**Umgesetzt und geprüft.** Das Testprojekt veröffentlicht den Worker beim Build und deaktiviert die Schattenkopie per xUnit-Konfiguration. Fehlender Worker oder fehlende Prozessaufsicht führen immer zu Testfehlern. In einer frischen Quellkopie mit gesperrtem Restore bestanden alle 265 damaligen Tests. Der abschließende Solution-Testlauf einschließlich zusätzlicher Leerdatei-Regression bestand mit 266 Tests.


<a id="prueflauf-1335"></a>

### Ausgangsprüfung für 1.3.35

| Prüfung | Ergebnis |
| --- | --- |
| Release-Build der drei Solution-Projekte | Erfolgreich, 0 Fehler und 0 Warnungen |
| .NET mit verpflichtendem Worker, ohne Schattenkopie | 258 bestanden, 0 fehlgeschlagen, 0 übersprungen |
| WebView-Kompatibilität und Verlauf | 20 Node-Tests bestanden, separater Verlaufstest erfolgreich |
| Vorhandene unsignierte VSIX 1.3.35 | Paketprüfung, Git-Worker, App-Server, Vorschläge und deren Abbruch bestanden |
| Dateivergleich mit dem Paket | Alle 1.308 WebView-Dateien im Arbeitsverzeichnis und die Worker-EXE im Testordner stimmen per SHA-256 mit den Paketeinträgen überein |

Für die Wiederholung mit lokal wiederhergestellten Abhängigkeiten wurde das .NET-SDK 11.0.101 verwendet. Die zum Paket gehörende EXE lag bereits unter `CodexVsix.Tests/bin/Release/net472/git-worker/CodexGitWorker.exe`. Der Release-Build allein stellt sie dort nicht bereit.

```powershell
dotnet build .\CodexVs2026Extension.sln -c Release --no-restore
$env:CODEX_VSIX_REQUIRE_TEST_WORKER = '1'
dotnet test .\CodexVs2026Extension.sln -c Release --no-restore -- xUnit.ShadowCopy=false
node --test scripts/tests/webview-compatibility.test.mjs
node scripts/Test-WebViewHistoryGuard.cjs
.\scripts\Test-VsixPackage.ps1 -VsixPath .\artifacts\CodexVsix.vsix -ExpectedVersion 1.3.35 -TestGitWorker -TestAppServerWorker
```

Die gezielten Reproduktionen zu R14 bis R21 waren separate lokale Versuche. Die obigen Standardprüfungen decken diese Fälle noch nicht vollständig ab. Für diesen Review wurde keine VSIX neu gepackt oder installiert. Die sichtbaren Abläufe in Visual Studio und ein echter Modellaufruf blieben ungeprüft.

### Abschlussprüfung nach Umsetzung von R14 bis R22

| Prüfung | Ergebnis |
| --- | --- |
| Release-Build der Solution | ✅ 0 Fehler, 0 Warnungen |
| Release-Tests der Solution mit automatisch bereitgestelltem Worker | ✅ 266 bestanden, 0 fehlgeschlagen, 0 übersprungen |
| Frische Quellkopie mit gesperrtem Restore und ohne vorherigen Worker | ✅ 265 Tests vor der zusätzlichen Leerdatei-Regression bestanden |
| WebView-Kompatibilität | ✅ 23 Tests bestanden |
| Verlaufstest und JavaScript-Syntax | ✅ Erfolgreich |
| Neu gebautes VSIX 1.3.35 | ✅ Paketstruktur, Version, Git-Worker, App-Server, Vorschlags- und Abbruchtests erfolgreich |
| Manueller gemischter Drop im Visual Studio (R20) | ⏳ Offen |

Das damals erzeugte VSIX 1.3.35 hatte den SHA-256-Wert `9E2C8CD80DB85993E5500CC31EB1798A614E45FB9D0FEADCDFD7719264D6E657`. Die Tests für den KI-Vorschlag verwendeten einen simulierten Modellaufruf. Dieses Paket wurde nicht installiert.

Der Standardaufruf `dotnet test CodexVs2026Extension.sln -c Release` führt jetzt die Worker-Prüfungen ohne zusätzliche Umgebungsvariable oder Runner-Option aus.

<a id="freigabe-1336"></a>

### Freigabe 1.3.36

- [x] ✅ Versionsnummer und beide VSIX-Manifeste auf 1.3.36 aktualisiert. Der [Changelog](CHANGELOG.md#1336---2026-12-19) enthält die Änderungen aus R14 bis R22.
- [x] ✅ Gesperrter Restore und Release-Build der Solution erfolgreich, 0 Fehler und 0 Warnungen.
- [x] ✅ 266 .NET-Tests, 23 WebView-Tests und der separate Verlaufstest bestanden.
- [x] ✅ VSIX neu gebaut und geprüft. Git-Worker, App-Server, KI-Vorschläge und Anfragenabbruch bestanden. 1.308 WebView-Dateien und 64 Sprachpakete enthalten.
- [x] ✅ Unter `artifacts/Codex-Workbench-for-Visual-Studio-1.3.36.vsix` und `artifacts/CodexVsix.vsix` abgelegt. Beide Kopien sind bytegleich mit dem Build-Paket. SHA-256 `8C1358C374B6994023CD861DB2B728C4400F1CC51E80DFFBDDBC4C53E92AE126`.
- [ ] Installation im regulären Visual Studio Professional 2026 durch den Anwender. Die zuletzt ermittelte installierte Version war 1.3.35. Die Installation und die Prüfung der installierten 1.3.36 stehen noch aus.
