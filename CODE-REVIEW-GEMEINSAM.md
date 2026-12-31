# Gemeinsames Code-Review · Codex Workbench und Claude Workbench

30. Dezember 2026 · Codex Workbench 1.3.68 (`6d68a0a`) · Claude Workbench 1.1.73 (`8a180f3`)

**Stand 30. Dezember 2026: Alle 15 Befunde sind umgesetzt** (1 × P1, 7 × P2, 7 × P3), je Befund und Add-in ein Commit. Enthalten in Codex Workbench 1.3.69 und Claude Workbench 1.1.85. Offene Kästchen sind Prüfungen unter Windows und Entscheidungen.

**So wird abgehakt:** `- [ ]` durch `- [x] ✅` ersetzen. In der Übersicht steht ✅, sobald ein Befund umgesetzt und committet ist.

## Übersicht

| Erledigt | Phase | Priorität | Projekt | Befund |
| :---: | ---: | --- | --- | --- |
| ✅ [**R23**](#r23) | 1 | 🔴 **P1** | Codex | **Abbruch und Schließen beenden den geteilten App-Server nicht.** |
| ✅ [**R24**](#r24) | 1 | 🟠 P2 | Claude | Die Fehlermeldung der CLI geht im geteilten Modus verloren. |
| ✅ [**R25**](#r25) | 1 | 🟠 P2 | Claude | Stop wartet auf laufende Konto- und Modellabfragen. |
| ✅ [**R26**](#r26) | 1 | 🟡 P3 | beide | Der geteilte Worker übernimmt fremde Umgebungsvariablen. |
| ✅ [**R27**](#r27) | 2 | 🟠 P2 | Claude | Zwei Fenster überschreiben sich gegenseitig den Chatverlauf. |
| ✅ [**R28**](#r28) | 2 | 🟠 P2 | Claude | Eine beschädigte `threads.json` legt die Erweiterung lahm. |
| ✅ [**R29**](#r29) | 2 | 🟠 P2 | Claude | Bilder landen vollständig in der Verlaufsdatei. |
| ✅ [**R30**](#r30) | 2 | 🟠 P2 | Claude | Archivieren meldet Erfolg und speichert nichts. |
| ✅ [**R31**](#r31) | 2 | 🟡 P3 | Claude | Endet der Worker im ersten Turn, ist das Gespräch verloren. |
| ✅ [**R32**](#r32) | 3 | 🟠 P2 | Codex | Temporäre Git-Ordner bleiben liegen. |
| ✅ [**R33**](#r33) | 3 | 🟡 P3 | beide | Erzeugte Shell-HTML-Dateien werden nie gelöscht. |
| ✅ [**R34**](#r34) | 4 | 🟡 P3 | Codex | Inline-Edit nennt bei Zeitablauf die falsche Ursache. |
| ✅ [**R35**](#r35) | 4 | 🟡 P3 | Codex | Das Vergleichsfenster ist nur auf Englisch. |
| ✅ [**R36**](#r36) | 5 | 🟡 P3 | beide | Der geteilte Modus ist Standard und läuft in keiner CI. |
| ✅ [**R37**](#r37) | 5 | 🟡 P3 | beide | Kopierte Dateien laufen auseinander. |
| ✅ [**R38**](#r38) | 7 | 🟠 P2 | beide | Vor jeder Anfrage mit Schreibrecht liest Git das ganze Projekt neu ein. |
| ✅ [**R39**](#r39) | 7 | 🟠 P2 | Claude | Jedes Fenster lädt alle Chats vollständig. |
| ✅ [**R40**](#r40) | 7 | 🟡 P3 | beide | Antworten gehen doppelt an die Chat-Ansicht. |
| ✅ [**R41**](#r41) | 7 | 🟡 P3 | beide | Beim Start warten unabhängige Schritte aufeinander. |
| ✅ [**R42**](#r42) | 7 | 🟡 P3 | Codex | Jede Statusmeldung lädt die Threadliste neu. |
| ✅ [**R43**](#r43) | 7 | 🔴 **P1** | beide | **Die Build-Begrenzung bremst Builds stark und lässt sie nach Fehlern hängen.** |

P1 betrifft den Kernablauf, P2 konkrete Fehlfunktionen oder Datenverlust, P3 Randfälle, Wartung und Tests. Die Nummern setzen das [bisherige Codex-Review](CODE-REVIEW.md) fort (R01 bis R22).

**Umfang.** Codex: Änderungen seit 1.3.36. Claude: Worker, Host-Dienste und eigene Skripte, bisher ohne Review. Das eingebundene OpenAI-WebView-Bundle wurde nur an den Stellen gelesen, die ein Befund berührt.

**Fundstellen.** Zeilenangaben und Beschreibungen beziehen sich auf den geprüften Stand `6d68a0a` und `8a180f3`.

**Nachweise.** *Nachgestellt* heißt: Der echte Worker-Quellcode lief mit .NET 11.0.101 unter Linux gegen eine simulierte CLI. *Aus dem Code* heißt: gelesen, nicht ausgeführt.

## Phase 0 · Ausgangsstand

- [x] ✅ Beide Arbeitsverzeichnisse sind sauber und stehen auf dem lokal bekannten Stand von `origin/main`.
- [x] ✅ Codex: 37 WebView-Tests und der separate Verlaufstest bestanden.
- [x] ✅ Claude: `Test-Composer.mjs` bestanden.
- [x] ✅ JavaScript-Syntax aller 16 projekteigenen WebView-Skripte geprüft.
- [x] ✅ Quellcode beider Worker fehlerfrei gebaut, 0 Warnungen. `WorkerJob` war dabei durch einen leeren Ersatz ausgetauscht, weil er Windows-APIs nutzt.
- [x] ✅ Codex 1.3.69 unter Windows: .NET-Tests, 6 Worker-Tests, VSIX-Build und Paketprüfung bestanden.
- [x] ✅ Claude 1.1.85 unter Windows: VSIX-Build und 12 Worker-Tests bestanden.
- [ ] Claude 1.1.85: Ausgabe von `Test-VsixPackage.ps1` und `Test-Worker.ps1` bestätigen.

## Phase 1 · Geteilter Hintergrundprozess

<a id="r23"></a>

### R23 · P1 · Codex · Abbruch und Schließen beenden den geteilten App-Server nicht

Bestätigt der Server ein `turn/interrupt` nicht innerhalb von fünf Sekunden, ruft Codex `RestartServer` auf. Dasselbe passiert sofort, wenn Stop vor der Antwort auf `turn/start` kommt und noch keine Turn-ID vorliegt. Im eigenen Modus beendet das den Server samt laufendem Turn. Im geteilten Modus schließt `StopServerProcess` nur die Pipe. Die Oberfläche zeigt den Turn trotzdem als beendet. Beim Schließen von Visual Studio gilt dasselbe. Damit ist die Absicherung aus R01 im Standardmodus wirkungslos.

**Nachgestellt** mit einem simulierten Server, der `turn/interrupt` ignoriert und fortlaufend in eine Datei schreibt:

| Modus | Server lebt nach der Trennung | Datei wächst weiter |
| --- | :---: | :---: |
| Geteilt (Standard) | Ja | Ja |
| Eigener Worker | Nein | Nein |

**Offen:** ob die echte Codex-CLI einen laufenden Turn beim Trennen selbst beendet. Die [App-Server-Dokumentation](https://learn.chatgpt.com/docs/app-server.md) beschreibt nur das Entladen untätiger Threads.

[Abbruch](CodexVsix/Services/CodexProcessService.cs#L420) · [Beenden im geteilten Modus](CodexVsix/Services/CodexProcessService.cs#L5088) · [Dispose](CodexVsix/Services/CodexProcessService.cs#L362) · [Worker trennt nur den Socket](CodexGitWorker/SharedAppServer.cs#L90)

- [ ] Mit der echten CLI nachstellen: langen Shell-Befehl starten, Visual Studio schließen, zweite Instanz offen lassen. Prüfen, ob der Befehl weiterläuft.
- [x] ✅ Im Worker aktive Turns pro Verbindung führen und beim Trennen `turn/interrupt` senden, bevor der Socket geschlossen wird.
- [x] ✅ Stop ohne Turn-ID: auf die Antwort von `turn/start` warten und dann gezielt abbrechen.
- [x] ✅ Bleibt die Bestätigung aus, in der Oberfläche melden, dass der Turn eventuell noch läuft.
- [x] ✅ Tests für Abbruch, späte Turn-ID, nicht reagierenden Server und fremde Fenster im geteilten Modus.

**Umgesetzt** in Codex `fe9a7f9`. Der Worker führt die Turns jeder Verbindung. Schließt ein Fenster, sendet er `turn/interrupt`, auch wenn die Turn-ID erst danach eintrifft. Bestätigt der Server nicht innerhalb von fünf Sekunden, wird er beendet, sofern kein anderes Fenster ihn nutzt.

<a id="r24"></a>

### R24 · P2 · Claude · Die Fehlermeldung der CLI geht im geteilten Modus verloren

`ClaudeSessionPool` verwirft die Standardfehlerausgabe der CLI. Endet sie ohne Ergebnis, erscheint nur eine allgemeine Meldung. Der eigene Modus zeigt die Ursache.

**Nachgestellt** mit einer CLI, die mit Code 1 endet:

| Modus | Meldung im Chat |
| --- | --- |
| Geteilt (Standard) | „Claude Code hat ein unvollständiges Ergebnis geliefert.“ |
| Eigener Worker | „Error: OAuth token revoked. Run claude auth login“ |

[Verworfene Ausgabe](../claude-visual-studio-extension/ClaudeWorker/ClaudeSessionPool.cs#L68) · [Allgemeine Meldung](../claude-visual-studio-extension/ClaudeWorker/ClaudeSessionPool.cs#L80) · [Verhalten im eigenen Modus](../claude-visual-studio-extension/ClaudeWorker/ClaudeClient.cs#L112)

- [x] ✅ Das Ende der Fehlerausgabe begrenzt puffern und bei fehlendem Ergebnis anzeigen. Ohne Fehlerausgabe erscheint der Exit-Code.
- [x] ✅ Test: Eine abgelaufene Anmeldung liefert in beiden Modi dieselbe Meldung.

**Umgesetzt** in Claude `06f471d`.

<a id="r25"></a>

### R25 · P2 · Claude · Stop wartet auf laufende Konto- und Modellabfragen

Der Worker arbeitet Anfragen einer Verbindung nacheinander ab. `account/read` und `model/list` starten dabei die CLI und haben Zeitlimits von je acht Sekunden. Eine Modellabfrage kann beide nacheinander brauchen. So lange bleibt `turn/interrupt` liegen. Für `account/usage` ist das bereits gelöst.

**Nachgestellt:** Bei einer Kontoabfrage von 6 Sekunden wurde Stop nach 6,1 Sekunden beantwortet.

[Anfrageschleife](../claude-visual-studio-extension/ClaudeWorker/AppServerProcess.cs#L36) · [Blockierende Aufrufe](../claude-visual-studio-extension/ClaudeWorker/AppServerProcess.cs#L55) · [Modellabfrage](../claude-visual-studio-extension/ClaudeWorker/ClaudeModels.cs#L30)

- [x] ✅ `turn/interrupt` vor allen wartenden Anfragen behandeln oder Konto- und Modellabfragen aus der Schleife herauslösen.
- [x] ✅ Gleichzeitige Abfragen zusammenfassen, damit nicht mehrere CLI-Prozesse parallel starten.
- [x] ✅ Test ergänzen: Stop antwortet bei verzögerter Kontoabfrage in unter 500 ms.

**Umgesetzt** in Claude `7500b21`.

<a id="r26"></a>

### R26 · P3 · beide · Der geteilte Worker übernimmt fremde Umgebungsvariablen

Der Worker erbt die Umgebung der Instanz, die ihn startet. Der Schlüssel zur Trennung berücksichtigt nur elf Variablen. `HTTPS_PROXY`, `ANTHROPIC_MODEL`, `CLAUDE_CODE_USE_BEDROCK` und `AWS_PROFILE` gehören nicht dazu. Eine zweite Instanz mit anderem Proxy oder Anbieter arbeitet dann mit den Werten der ersten. **Aus dem Code.**

[Codex](CodexVsix/Services/SharedWorkerConnection.cs#L57) · [Claude](../claude-visual-studio-extension/ClaudeVsix/Services/SharedWorkerConnection.cs#L57)

- [x] ✅ Alle Variablen mit `ANTHROPIC_`, `CLAUDE_`, `OPENAI_`, `CODEX_`, `AWS_` sowie die Proxy-Variablen in den Schlüssel aufnehmen.
- [x] ✅ Test: Unterschiedlicher `HTTPS_PROXY` ergibt einen anderen Worker-Schlüssel.

**Umgesetzt** in Codex `fa50f61` · Claude `2a22e47`.

## Phase 2 · Chatverlauf in Claude Workbench

<a id="r27"></a>

### R27 · P2 · Claude · Zwei Fenster überschreiben sich gegenseitig den Chatverlauf

Jede Verbindung liest `threads.json` einmal beim Start und schreibt danach das ganze Gespräch aus ihrem eigenen Speicherstand zurück. Der Mutex schützt nur die Datei, nicht den Inhalt des Gesprächs.

**Nachgestellt:** A und B haben dasselbe Gespräch offen. A sendet „zwei aus A“, danach sendet B „drei aus B“. Gespeichert sind nur „eins“ und „drei aus B“. Neue Gespräche aus A erscheinen im Verlauf von B erst nach einer neuen Verbindung.

Umgekehrt verwirft `Save` einen Turn ohne Meldung, wenn der gespeicherte Stand einen neueren Zeitstempel hat. Auch ein Schreibfehler am Ende eines Turns wird nirgends gemeldet. **Beides aus dem Code.**

[Einmaliges Laden](../claude-visual-studio-extension/ClaudeWorker/ClaudeEngine.cs#L25) · [Speichern](../claude-visual-studio-extension/ClaudeWorker/ClaudeEngine.cs#L310) · [Aufruf am Turn-Ende](../claude-visual-studio-extension/ClaudeWorker/ClaudeEngine.cs#L305)

- [x] ✅ Unter dem Mutex den gespeicherten Stand laden und nur den eigenen Turn anhand seiner ID ergänzen.
- [x] ✅ Vor `thread/list`, `thread/read` und `thread/resume` Änderungen aus der Datei übernehmen.
- [x] ✅ Fehler beim Speichern an die Oberfläche melden.
- [x] ✅ Test ergänzen: Zwei Verbindungen senden abwechselnd im selben Gespräch, alle Turns bleiben erhalten.

**Umgesetzt** in Claude `c694aae`. Jedes Gespräch hat eine eigene Datei im Ordner `threads`. Die alte `threads.json` wird einmalig übernommen und bleibt als `threads.json.migrated` erhalten.

<a id="r28"></a>

### R28 · P2 · Claude · Eine beschädigte `threads.json` legt die Erweiterung lahm

Der Konstruktor von `ClaudeEngine` liest die Datei ohne Fehlerbehandlung. Ist sie unlesbar, endet jede Verbindung sofort.

**Nachgestellt** mit einer abgeschnittenen Datei: `history/list` und `config/read` scheitern beide am Verbindungsabbruch, ebenso jede neue Verbindung.

Das Chatfenster zeigt dann nur eine Fehlermeldung. Weil `_initializing` gesetzt bleibt, versucht es keinen neuen Start. Auch die Einstellungen sind nicht erreichbar, da sie in derselben WebView liegen. Das gilt für jeden Fehler beim Start, etwa ein nicht mehr vorhandenes Arbeitsverzeichnis ohne geöffnete Projektmappe. **Aus dem Code.**

[Laden](../claude-visual-studio-extension/ClaudeWorker/ClaudeEngine.cs#L25) · [Kein neuer Versuch](../claude-visual-studio-extension/ClaudeVsix/ChatControl.xaml.cs#L82) · [Fehleranzeige](../claude-visual-studio-extension/ClaudeVsix/ChatControl.xaml.cs#L150)

- [x] ✅ Unlesbare Datei umbenennen (`*.damaged-<Zeit>`), mit den übrigen Chats starten und einen Hinweis zeigen.
- [x] ✅ Nach einem Startfehler `_initializing` zurücksetzen und eine Schaltfläche „Erneut versuchen“ anbieten.
- [x] ✅ Ein Fehler beim Wiederherstellen des letzten Chats darf die WebView nicht verhindern.
- [x] ✅ Test: leere, abgeschnittene und mit Nullbytes gefüllte Datei.
- [ ] Schaltfläche „Erneut versuchen“ und eine gesperrte Datei unter Windows prüfen.

**Umgesetzt** in Claude `48cd21b`.

<a id="r29"></a>

### R29 · P2 · Claude · Bilder landen vollständig in der Verlaufsdatei

Der Kommentar in `ClaudeFilePicker` sagt, dass nur die Anfrage an den Worker die Dateidaten trägt. Für PDF stimmt das. Bilder vom Typ `image` stehen aber zusätzlich als Data-URL in `input`, und `StartTurn` speichert `input` unverändert. Die gesamte Datei wird bei jedem Turn neu gelesen und geschrieben.

**Nachgestellt:** Ein Bild mit 2 MB ließ `threads.json` von 1,9 KB auf 2,7 MB wachsen.

[Vorbereitung](../claude-visual-studio-extension/ClaudeVsix/Services/ClaudeFilePicker.cs#L56) · [Kommentar](../claude-visual-studio-extension/ClaudeVsix/Services/ClaudeFilePicker.cs#L88) · [Speichern der Eingabe](../claude-visual-studio-extension/ClaudeWorker/ClaudeEngine.cs#L219)

- [x] ✅ Bilddaten vor dem Speichern durch einen Verweis oder eine kleine Vorschau ersetzen.
- [x] ✅ Gespräche einzeln ablegen, damit ein Turn nicht den ganzen Verlauf neu schreibt.
- [x] ✅ Vorhandene große Dateien beim ersten Start umwandeln.

**Umgesetzt** in Claude `b519dda`. Bilder liegen einmalig im Ordner `images`. Der Chat enthält nur einen Verweis, die Anzeige bleibt gleich.

<a id="r30"></a>

### R30 · P2 · Claude · Archivieren meldet Erfolg und speichert nichts

Die WebView entfernt ein archiviertes Gespräch aus ihrer Liste und sendet `thread/archive`. Der Worker kennt die Methode nicht und antwortet wie bei jeder unbekannten Methode mit `{}`.

**Nachgestellt** auf Worker-Ebene: Die Antwort ist `{}`, nach einer neuen Verbindung steht das Gespräch wieder im Verlauf. An welchen Stellen die Oberfläche das Archivieren anbietet, ist in der IDE zu prüfen.

[Standardantwort](../claude-visual-studio-extension/ClaudeWorker/ClaudeEngine.cs#L165) · [Host leitet weiter](../claude-visual-studio-extension/ClaudeVsix/Services/WebViewBridge.cs#L414)

- [x] ✅ `thread/archive` und `thread/unarchive` umsetzen, dauerhaft speichern und archivierte Gespräche aus der Liste filtern.
- [x] ✅ Unbekannte Methoden mit einem JSON-RPC-Fehler beantworten. Bewusst leere Antworten einzeln aufführen.
- [ ] Archivieren und Neustart in der IDE prüfen.

**Umgesetzt** in Claude `f66f23f`.

<a id="r31"></a>

### R31 · P3 · Claude · Endet der Worker im ersten Turn, ist das Gespräch verloren

Ein Gespräch wird erst am Ende eines Turns gespeichert. Stürzt der Worker vorher ab, fehlt es nach der neuen Verbindung.

**Nachgestellt:** Nach dem Beenden des Workers im ersten Turn wird die nächste Nachricht mit „Claude-Sitzung nicht gefunden.“ abgelehnt.

[Speichern nur im `finally`](../claude-visual-studio-extension/ClaudeWorker/ClaudeEngine.cs#L293)

- [x] ✅ Beim Start eines Turns und beim Eintreffen der Sitzungs-ID speichern.
- [x] ✅ Beim Laden Turns mit `inProgress` als unterbrochen kennzeichnen.

**Umgesetzt** in Claude `f83e0a0`. Läuft ein Turn noch in einem anderen Fenster, erscheint er erst nach seinem Ende.

## Phase 3 · Aufräumen

<a id="r32"></a>

### R32 · P2 · Codex · Temporäre Git-Ordner bleiben liegen

Bei Turns mit geänderten Dateien legt der Worker Git-Objekte unter `%TEMP%\CodexVsix-turn-*` ab. Git schreibt sie schreibgeschützt. `Directory.Delete` scheitert daran unter Windows, und der Fehler wird verschluckt. Die Ordner enthalten Kopien geänderter und neuer Quelldateien.

Claude hat denselben Fehler am 25. Dezember mit `6e87a38` behoben. In Codex fehlt die Korrektur. **Aus dem Code und dem Vergleich beider Projekte.**

[Codex](CodexGitWorker/WorktreeDiff.cs#L109) · [Korrektur in Claude](../claude-visual-studio-extension/ClaudeWorker/WorktreeDiff.cs#L105)

- [x] ✅ Korrektur aus Claude übernehmen: Schreibschutz vor dem Löschen entfernen.
- [x] ✅ Nach jedem Vergleich alte Ordner mit diesem Namen entfernen, die älter als ein Tag sind.
- [x] ✅ Test ergänzen: Nach Vergleich und Abbruch bleibt kein Ordner zurück.
- [ ] Unter `%TEMP%` nachsehen, ob alte Ordner nach den nächsten Turns verschwunden sind.

**Umgesetzt** in Codex `a11a627`.

<a id="r33"></a>

### R33 · P3 · beide · Erzeugte Shell-HTML-Dateien werden nie gelöscht

Jedes Chatfenster schreibt eine HTML-Datei mit neuer ID in den Ordner `shell`. In beiden Projekten gibt es dafür keinen Löschaufruf. **Aus dem Code.**

[Codex](CodexVsix/UI/CodexOfficialWebViewHost.cs#L367) · [Claude](../claude-visual-studio-extension/ClaudeVsix/ChatControl.xaml.cs#L111)

- [x] ✅ Eigene Datei beim Schließen des Fensters löschen.
- [x] ✅ Beim Start verwaiste Dateien entfernen, die älter als sieben Tage sind.

**Umgesetzt** in Codex `9bb9903` · Claude `69231c1`.

## Phase 4 · Bedienung in Codex Workbench

<a id="r34"></a>

### R34 · P3 · Codex · Inline-Edit nennt bei Zeitablauf die falsche Ursache

Inline-Edit nutzt dasselbe Zeitlimit wie die Folgevorschläge: 25 Sekunden, einschließlich Serverstart. Claude gibt dafür 120 Sekunden. Zeitablauf, CLI-Fehler und ein aktives Profil führen alle zu `null` und zur Meldung „Prüfe Modell und Anmeldung“. **Aus dem Code.**

[Zeitlimit](CodexVsix/Services/CodexProcessService.cs#L194) · [Profilprüfung](CodexVsix/Services/CodexProcessService.cs#L203) · [Meldung](CodexVsix/UI/CodexInlineEdit.cs#L174)

- [x] ✅ Eigenes, längeres Zeitlimit für Inline-Edit.
- [x] ✅ Zeitablauf, nicht unterstütztes Profil und CLI-Fehler getrennt melden.

**Umgesetzt** in Codex `fec340b`. Inline-Edit hat jetzt zwei Minuten.

<a id="r35"></a>

### R35 · P3 · Codex · Das Vergleichsfenster ist nur auf Englisch

Schaltflächen, Hinweise und Statusmeldungen im Inline-Vergleich sind fest auf Englisch, ebenso mehrere Meldungen der Kontextbefehle. In Claude sind dieselben Texte übersetzt.

[Vergleichsfenster](CodexVsix/UI/CodexInlineDiffWindow.cs#L79) · [Kontextbefehle](CodexVsix/CodexIdeCommands.cs#L126) · [Umsetzung in Claude](../claude-visual-studio-extension/ClaudeVsix/UI/ClaudeInlineDiffWindow.cs#L80)

- [x] ✅ Texte in den `LocalizationService` übernehmen. Die Übersetzungen aus Claude können als Vorlage dienen.

**Umgesetzt** in Codex `cb5c14b`. Der Bericht unter **Codex Runtime Diagnostics** bleibt englisch.

## Phase 5 · Tests und gemeinsamer Code

<a id="r36"></a>

### R36 · P3 · beide · Der geteilte Modus ist Standard und läuft in keiner CI

`Test-SharedWorker.ps1` existiert in beiden Projekten, aber kein Workflow ruft es auf. Der Codex-Protokolltest schaltet den geteilten Modus ausdrücklich ab. Die Skripte prüfen keinen laufenden Turn. Die Fälle aus R23, R24 und R27 deckt daher kein Test ab.

Codex nutzt im geteilten Modus außerdem den WebSocket-Transport der CLI. OpenAI stuft ihn als experimentell und nicht unterstützt ein. [App-Server-Dokumentation](https://learn.chatgpt.com/docs/app-server.md)

[Protokolltest](CodexVsix.Tests/CodexProcessServiceProtocolTests.cs#L278) · [Codex-CI](.github/workflows/ci.yml#L46) · [Claude-CI](../claude-visual-studio-extension/.github/workflows/build.yml#L43)

- [x] ✅ Simulierte CLI für beide Projekte anlegen und die Fälle aus R23, R24, R25, R27, R28 und R31 in der CI prüfen.
- [ ] Entscheiden, ob der geteilte Modus in Codex Standard bleibt. Zum Testen bleibt er vorerst eingeschaltet.
- [x] ✅ Prüfung des Rückfalls auf den eigenen Server nach einem CLI-Update im README beschreiben.

**Umgesetzt** in Codex `b9f21f2` · Claude `c511566`.

<a id="r37"></a>

### R37 · P3 · beide · Kopierte Dateien laufen auseinander

Neun geprüfte Dateien sind nach Ersetzen des Produktnamens identisch, darunter `SharedWorkerConnection`, `DiffArtifactController`, `QueuedFollowUpSendLocks` und vier WebView-Skripte. Der Git-Dienst mit rund 2.000 Zeilen unterscheidet sich fast nur in den Meldungstexten und einer zusätzlichen Methode. Korrekturen müssen von Hand übertragen werden. Bei R32 und R35 ist das unterblieben.

- [ ] Gemeinsame Quellen in ein Shared Project oder Git-Submodul verschieben und nur Namen und Texte je Produkt setzen.
- [x] ✅ Bis dahin: Vergleichsskript in die CI aufnehmen, das bei Abweichungen fehlschlägt.

**Umgesetzt** in Codex `24c623a` · Claude `888be22`. `Test-SharedSources.mjs` überwacht 15 Dateien in beiden Repositorys. `WorktreeDiff` ist wieder gleich. Eine gemeinsame Quelle braucht ein drittes Repository und ist nicht angelegt.

## Phase 6 · Abnahme und Freigabe

**Prüfung der Umsetzung unter Linux.** Die Worker liefen als echte Programme mit simulierter CLI, die Host-Klassen ohne Visual-Studio-Abhängigkeit unter Mono.

| Prüfung | Ergebnis |
| --- | --- |
| Codex, geteilter Worker | ✅ 6 Tests bestanden |
| Codex, Git-Dienst und neue Host-Tests | ✅ bestanden |
| Codex, Git-Worker mit `Test-GitWorker.ps1` | ✅ bestanden |
| Claude, Worker | ✅ 12 Tests bestanden, mehrfach wiederholt |
| Claude, `Test-Account.cs` und `Test-Quota.cs` | ✅ bestanden |
| WebView-Tests beider Projekte | ✅ bestanden |
| Code mit WPF- und Visual-Studio-Typen | ✅ beide VSIX-Pakete unter Windows gebaut |

Befehle für Developer PowerShell, PowerShell 7.4 oder neuer:

```powershell
dotnet test D:\Application-Development\codex-visual-studio-extension\CodexVs2026Extension.sln -c Release
node --test D:\Application-Development\codex-visual-studio-extension\scripts\tests\shared-worker.test.mjs
D:\Application-Development\codex-visual-studio-extension\scripts\Test-SharedWorker.ps1 -Configuration Release

msbuild D:\Application-Development\claude-visual-studio-extension\ClaudeWorkbench.sln /restore /p:Configuration=Release /p:RestoreLockedMode=true
D:\Application-Development\claude-visual-studio-extension\scripts\Test-VsixPackage.ps1
D:\Application-Development\claude-visual-studio-extension\scripts\Test-Worker.ps1
node --test D:\Application-Development\claude-visual-studio-extension\scripts\tests\worker.test.mjs
D:\Application-Development\claude-visual-studio-extension\scripts\Test-SharedWorker.ps1 -Configuration Release
```

- [ ] Alle Befehle fehlerfrei durchgelaufen.
- [ ] Zwei Visual-Studio-Instanzen mit derselben Projektmappe: Senden, Stop und Schließen in beiden Erweiterungen geprüft.
- [ ] Offene manuelle Punkte aus dem [bisherigen Review](CODE-REVIEW.md) erledigt: Keep, Undo und Redo im regulären Visual Studio, Vergleich nach Stop, gemischter Drop aus Bild und Quelltext.
- [x] ✅ Changelog von Codex ergänzt und Version erhöht.
- [x] ✅ Beide VSIX-Pakete gebaut und in den jeweiligen `artifacts`-Ordner gelegt.
- [ ] Beide VSIX-Pakete installiert und in Visual Studio geprüft.

## Phase 7 · Performance

Stand 31. Dezember 2026, geprüft an Codex Workbench 1.3.76 (`49398df`) und Claude Workbench 1.1.94 (`b129856`). Gemessen unter Linux mit 2 Kernen, Median aus mehreren Läufen. Unter Windows weichen die absoluten Werte ab.

| Messung | Vorher | Nachher |
| --- | ---: | ---: |
| Git-Snapshot vor der Anfrage, 20.000 Dateien (324 MB), einige geändert | 944 ms | 177 ms |
| Vergleich nach der Anfrage, dasselbe Projekt | 914 ms | 162 ms |
| Claude-Worker bis zur Chatliste, 300 Chats (34 MB) | 575 ms | 169 ms |
| Speicher des Claude-Workers mit einem Fenster, 300 Chats | 187 MB | 55 MB |
| Öffnen eines Chats mit 20 Anfragen | 9 ms | 19 ms |
| Codex: Umwandlung einer langen Unterhaltung im UI-Thread | 29 ms | entfällt |

<a id="r38"></a>

### R38 · P2 · beide · Vor jeder Anfrage mit Schreibrecht liest Git das ganze Projekt neu ein

`WorktreeDiff` legte einen leeren Index an. Git musste deshalb jede Datei lesen und prüfen, sobald eine Datei geändert war. Die Anfrage wartet darauf. Nach vier Sekunden fällt der Vergleich ganz aus.

- [x] ✅ Mit einer Kopie des vorhandenen Index arbeiten und unabhängige Git-Abfragen gleichzeitig starten.
- [x] ✅ Alten und neuen Worker in 20 Git-Zuständen verglichen, darunter Konflikt, Sparse Checkout, Worktree und Projekt ohne Commit: gleiche Diffs.

**Umgesetzt** in Codex `db66299` · Claude `898eb31`. Dateien mit `skip-worktree` oder `assume-unchanged` gelten jetzt wie bei `git status` als unverändert.

<a id="r39"></a>

### R39 · P2 · Claude · Jedes Fenster lädt alle Chats vollständig

Für die Liste reichen Titel, Ordner und Zeit. Geladen wurde der gesamte Inhalt aller Chats, im geteilten Worker einmal je Fenster.

- [x] ✅ Beim Auflisten nur die Kopfdaten lesen und den Inhalt erst beim Öffnen laden.

**Umgesetzt** in Claude `1a60e18`, mit neuem Test für Änderungen aus einem zweiten Fenster. Eine beschädigte Datei kann nur noch ein Fenster ersetzen, das den Chat geöffnet hat. Die beschädigte Datei bleibt als Kopie erhalten.

<a id="r40"></a>

### R40 · P3 · beide · Antworten gehen doppelt an die Chat-Ansicht

Jede Antwort enthielt den Inhalt in `message` und noch einmal in `response`. Die Oberfläche liest nur `message`. Codex wandelte die Nachrichten außerdem im UI-Thread in Text um.

- [x] ✅ Zweite Kopie entfernen und in Codex im aufrufenden Hintergrund-Thread umwandeln.

**Umgesetzt** in Codex `a536f13` · Claude `f0d4729`.

<a id="r41"></a>

### R41 · P3 · beide · Beim Start warten unabhängige Schritte aufeinander

Claude startete den Browser erst nach Worker und Chatliste. Codex fragte die Modelle vor den Threads ab. Dauerte das länger als drei Sekunden, öffnete sich ein leerer Chat statt des letzten.

- [x] ✅ Schritte gleichzeitig starten.
- [ ] Start in Visual Studio prüfen: letzter Chat erscheint, auch nach Wechsel der Projektmappe während des Ladens.

**Umgesetzt** in Codex `42b135b` · Claude `828448a`. Nicht gemessen, weil dafür Visual Studio nötig ist.

<a id="r42"></a>

### R42 · P3 · Codex · Jede Statusmeldung lädt die Threadliste neu

Jede Anfrage ändert den Status ihres Threads mehrmals. Jedes Mal wurden bis zu 200 Threads abgefragt und deren Sitzungsdateien gelesen.

- [x] ✅ Meldungen innerhalb von 0,4 Sekunden zusammenfassen und gelesene Titel merken.

**Umgesetzt** in Codex `48ab9a0`. Das Lesen selbst ist mit 12 ms für 200 Dateien günstig. Gespart werden vor allem Abfragen und Aktualisierungen der Oberfläche.

<a id="r43"></a>

### R43 · P1 · beide · Die Build-Begrenzung bremst Builds stark und lässt sie nach Fehlern hängen

Betrifft Builds, die Codex oder Claude starten. Geprüft an Codex 1.3.80 (`afb8aea`) und Claude (`38d54c2`) mit .NET SDK 11.0.101.

1. Der Compiler startete für jedes Projekt neu, und jeder Build kompilierte die Aufgaben für Warteschlange und Slots selbst.
2. Schlug eine Kompilierung oder ein UI-Testprojekt fehl, blieb der Slot belegt. Weitere Projekte warteten dann fünf Minuten und schlugen ebenfalls fehl. Bei UI-Tests genügte dafür ein rotes Projekt.
3. Sind die Ordner für Warteschlange oder Slots nicht beschreibbar, zum Beispiel in einer Sandbox, brach der Build ab.
4. Projekte ohne Änderung warteten ebenfalls auf einen Slot.

Gemessen mit 12 Projekten auf 2 Kernen unter Linux, mit Warteschlange und Slots, ohne CPU-Limit:

| Build | Ohne Begrenzung | Vorher | Nachher |
| --- | ---: | ---: | ---: |
| Voll, erster Aufruf | 5,4 s | 16,3 s | 4,9 s |
| Voll, zweiter Aufruf | 3,3 s | 16,0 s | 3,6 s |
| Ohne Änderung | 1,4 s | 3,6 s | 1,9 s |
| Eine Änderung | 1,4 s | 5,1 s | 2,1 s |

- [x] ✅ Eigener Compiler-Server je Worker, getrennt von Visual Studio und Terminal. Build-Knoten bleiben ohne Wiederverwendung, weil die Warteschlange einen Build am Startprozess erkennt.
- [x] ✅ Aufgaben beim Erstellen des VSIX einmal als `Workbench.Tasks.dll` kompilieren.
- [x] ✅ Slots nach Fehlern sofort freigeben. Weder Slots noch Warteschlange lassen einen Build scheitern.
- [x] ✅ Kein Slot für Projekte ohne Änderung.
- [ ] Unter Windows `Test-ResourceSlots.ps1`, `Test-BuildQueue.ps1`, `Test-QueuedSolutions.ps1` und `Test-ResourceLimits.ps1` ausführen.
- [ ] Entscheiden, ob `dotnet test` seinen Platz in der Warteschlange während der Tests behalten soll. Mit einem Platz wartet jeder andere Build so lange.

**Umgesetzt** in Codex `60275b0` · Claude `cf76729`.

### Offen

- [ ] Beide Projekte unter Windows bauen und die Befehle aus Phase 6 ausführen. Dabei laufen auch die neuen Tests für R42.
- [ ] Entscheiden, ob das CPU-Limit von 30 % Standard bleibt. Es gilt hart, auch auf einem sonst unbeschäftigten Rechner. Die niedrige Priorität lässt Visual Studio bereits den Vortritt.
