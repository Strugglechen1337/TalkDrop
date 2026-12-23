<p align="center">
  <img src="assets/banner.png" alt="TalkDrop – Sprechen. Loslassen. Fertig." width="100%">
</p>

<p align="center">
  <a href="https://github.com/Strugglechen1337/TalkDrop/actions/workflows/build.yml"><img src="https://github.com/Strugglechen1337/TalkDrop/actions/workflows/build.yml/badge.svg" alt="Build"></a>
  <img src="https://img.shields.io/badge/Windows-ARM64%20%7C%20x64-0078D4?logo=windows" alt="Windows ARM64 | x64">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet" alt=".NET 10">
  <img src="https://img.shields.io/badge/NPU-Snapdragon%20X2%20Elite-3253DC?logo=qualcomm" alt="Snapdragon NPU">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lizenz-MIT-22C55E" alt="MIT"></a>
</p>

**TalkDrop** ist eine portable Diktier-App für Windows. Hotkey drücken, sprechen, loslassen – der Text landet dort, wo der Cursor steht: in Outlook, Teams, im Ticketsystem, im Browser.
Die Spracherkennung (OpenAI Whisper) läuft **lokal auf der NPU** von Laptops mit Snapdragon X2 Elite. Wer keine NPU hat oder lieber die Cloud nutzt, schaltet auf **OpenAI** oder **Google Gemini** um.

> *English:* Portable push-to-talk dictation for Windows on ARM. Whisper runs locally on the Snapdragon Hexagon NPU (ONNX Runtime + QNN), with OpenAI/Gemini as cloud fallback. No admin rights needed.

<p align="center">
  <img src="docs/screenshots/home.png" alt="TalkDrop Übersicht" width="85%">
</p>

## Highlights

- 🎙 **Push-to-Talk oder Toggle** – global per Hotkey, in jeder Anwendung, mit Live-Vorschau im Overlay
- 👂 **Offener Modus** – einmal drücken, TalkDrop hört zu und fügt nach jeder Sprechpause den Satz ein; bei Anrufen (Teams, Zoom, Webex) pausiert er von selbst
- 🎵 **Audiodateien** – Sprachmemos, Mitschnitte und Videos (MP3, M4A, WAV, WMA, MP4) in Text umwandeln
- ⚡ **Whisper auf der Snapdragon-NPU** (X2 Elite) – lokal, schnell, kein Audio verlässt das Gerät
- ☁ **OpenAI & Gemini** als Alternative – eigene API-Keys, verschlüsselt mit Windows-DPAPI
- ✍ **Diktat-Stile & Auswahl umformulieren** – per Hotkey (`Strg + Alt + M`, mit kurzem Overlay-Aufleuchten), Tray-Menü oder Startseite zwischen Normal, Korrigiert, Ticket-Eintrag, E-Mail, Stichpunkten oder eigenem Prompt wechseln (OpenAI, Gemini oder **Claude**) – und mit `Strg + Alt + R` beliebigen markierten Text direkt umformulieren
- 🎯 **Stil je Programm** – z. B. in Outlook automatisch als E-Mail
- 🗣 **Sprachbefehle, Ersetzungen & Textbausteine** – „neue Zeile“, „Netz Skaler“ → „NetScaler“, „Baustein Gruß“ → ganzer Absatz
- 🖥 **Citrix & RDP** – tippt den Text automatisch Zeichen für Zeichen, wenn die Zwischenablage-Umleitung gesperrt ist
- ⌨ **Alles per Hotkey** – Diktat, offener Modus, Abbrechen, letzten Text einfügen, Auswahl umformulieren, Engine und Stil wechseln, Fenster öffnen
- 🧳 **Einzelne `.exe`, ohne Admin-Rechte** – kein Entpacken, keine Installation, läuft auf verwalteten Firmen-Laptops, inkl. eingebautem **SHA-256-Selbst-Updater**
- 🧹 **Kein Phantom-Text** – Silero-VAD und Stille-Erkennung, typische Whisper-Halluzinationen werden gefiltert
- 🌓 **Themes (Hell, Dunkel, Cyberpunk, Matrix, Synthwave)** mit Neon-Glow-Overlay, Mikrofonauswahl mit Pegeltest, eingebauter **Selbst-Updater mit SHA-256-Prüfung** (ohne Admin-Rechte)
- 🔒 **Datenschutz** – Audio nur im Arbeitsspeicher, Verlauf nie auf der Platte, Diktate nicht im Windows-Zwischenablageverlauf
- 🛟 **Nichts geht verloren** – schlägt die Erkennung fehl, lässt sich die Aufnahme auf der Übersicht oder im Tray-Menü erneut senden; wechselst du das Fenster, bleibt der Text im Verlauf

## Screenshots

| Hotkeys | Stile & Befehle |
|---|---|
| <img src="docs/screenshots/hotkeys.png" alt="Hotkeys"> | <img src="docs/screenshots/styles.png" alt="Stile"> |
| **NPU (Snapdragon)** | **Allgemein: Mikrofon & Einfügen** |
| <img src="docs/screenshots/npu.png" alt="NPU"> | <img src="docs/screenshots/general.png" alt="Allgemein"> |
| **Engines & API-Keys** | **Offener Modus** |
| <img src="docs/screenshots/engines.png" alt="Engines"> | <img src="docs/screenshots/open.png" alt="Offener Modus"> |

<p align="center">
  <img src="docs/screenshots/overlay.png" alt="Status-Overlay" width="300"><br>
  <sub>Status-Overlay während der Aufnahme – nimmt nie den Fokus weg.</sub>
</p>

<sub>Die Screenshots erzeugt der CI-Build automatisch aus der echten Oberfläche (mit Beispieldaten).</sub>

## Schnellstart

1. **Download:** [Releases](https://github.com/Strugglechen1337/TalkDrop/releases/latest) → `TalkDrop-win-arm64.exe` (Snapdragon) oder `TalkDrop-win-x64.exe` (Intel/AMD)
2. Datei an einen beliebigen Ort legen (z. B. `%LOCALAPPDATA%\TalkDrop\`) und direkt starten – kein Entpacken, keine Installation, keine Admin-Rechte
3. Beim ersten Start öffnet sich das Fenster:
   - **NPU** → „Modell herunterladen“ (einmalig, Whisper Small für Snapdragon X2 Elite)
   - oder **Engines & API-Keys** → OpenAI- bzw. Gemini-Key eintragen und „Testen“
4. In ein Textfeld klicken, **Strg + Alt + Leertaste halten**, sprechen, loslassen ✨

> Kein Zugriff auf Qualcomms Download-Server (Firmen-Proxy)? ZIP im Browser laden und nach `%LOCALAPPDATA%\TalkDrop\models\npu\` legen – TalkDrop entpackt es selbst.

## Hotkeys

| Aktion | Standard | Hinweis |
|---|---|---|
| Diktat | `Strg + Alt + Leertaste` | halten (Push-to-Talk) oder drücken/drücken (Toggle) |
| Offener Modus | `Strg + Alt + L` | an/aus – fügt nach jeder Pause ein |
| Abbrechen | `Esc` | nur während Aufnahme/Transkription aktiv |
| Letzten Text einfügen | `Strg + Alt + V` | |
| Engine wechseln | `Strg + Alt + E` | NPU → OpenAI → Gemini |
| Stil wechseln | `Strg + Alt + M` | Normal → Korrigiert → Ticket → E-Mail → Stichpunkte → Eigener Prompt |
| Auswahl umformulieren | `Strg + Alt + R` | markierten Text direkt per aktivem Stil (bei Normal: Korrigiert) ersetzen |
| Fenster öffnen | `Strg + Alt + T` | |

Alle Kombinationen lassen sich im Fenster unter **Hotkeys** per Tastendruck neu belegen. Konflikte mit anderen Programmen werden angezeigt.

## Engines

| Engine | Läuft | Daten verlassen das Gerät | Voraussetzung |
|---|---|---|---|
| **NPU** (Standard) | lokal, Hexagon-NPU | nein | Snapdragon X2 Elite, Modell-Download |
| **OpenAI** | Cloud | ja | API-Key (`gpt-transcribe`, konfigurierbar) |
| **Gemini** | Cloud | ja | API-Key (`gemini-flash-latest`, konfigurierbar) |

Die **Vokabelliste** (z. B. Citrix, NetScaler, FSLogix) geht an alle Engines, damit Fachbegriffe richtig geschrieben werden.

**NPU-Modelle** (Qualcomm AI Hub, vorkompiliert für Snapdragon X2 Elite):

| Variante | Größe | Wofür |
|---|---|---|
| Whisper Base | ≈ 300 MB | am schnellsten, kurze Diktate |
| Whisper Small | ≈ 950 MB | Standard – guter Kompromiss |
| Whisper Large-V3-Turbo | ≈ 1,6–3 GB | beste Qualität für Deutsch und Fachbegriffe |

## Stile & Sprachbefehle

Ein **Stil** formt das Diktat nach der Erkennung per Sprachmodell um (OpenAI `gpt-5.4-mini`, Gemini `gemini-flash-latest` oder **Anthropic Claude** `claude-haiku-5-5`, konfigurierbar). Es wird nur der **Text** gesendet, nie das Audio. Mit der NPU-Engine bleibt die Spracherkennung lokal.

| Stil | Ergebnis |
|---|---|
| Normal | Text wie gesprochen (keine KI-Nachbearbeitung) |
| **Korrigiert** | nur Rechtschreibung, Grammatik, Füllwörter („äh“, „halt“), Selbstkorrekturen und falsch erkannte Fachbegriffe – deine Formulierung und Aufzählungen bleiben |
| **Fließtext** | verwandelt Stichpunkte oder kurze Notizen in zusammenhängenden Fließtext ohne Spiegelstriche |
| Ticket-Eintrag | sachlich, gegliedert in Problem / Durchgeführte Schritte / Ergebnis |
| E-Mail | Anrede, Text, Grußformel |
| Stichpunkte | knappe Liste |
| Eigener Prompt | frei definierbar |

**Sprachbefehle** funktionieren immer lokal: „neue Zeile“, „neuer Absatz“, „Aufzählungspunkt“ – optional auch gesprochene Satzzeichen („Komma“, „Fragezeichen“).

**Stil je Programm** (Seite „Stile & Befehle“): eine Zeile pro Programm, z. B. `outlook = E-Mail`. Wechselst du den Stil von Hand, gilt deine Wahl für das nächste Diktat.

**Ersetzungen & Textbausteine:** eine Zeile pro Eintrag, `gesprochen = geschrieben`, mit `\n` für eine neue Zeile. Groß-/Kleinschreibung und Bindestriche spielen keine Rolle, die Ersetzung passiert lokal und in allen Engines.

## Audiodateien

Unter **Audiodatei** eine Datei auswählen – TalkDrop teilt sie an Sprechpausen und zeigt den Text zum Kopieren oder Speichern an (bis 4 Stunden). Mit der NPU bleibt die Datei auf dem Gerät, mit OpenAI oder Gemini wird der Ton dorthin hochgeladen. Diktieren geht währenddessen weiter, wartet aber auf den gerade laufenden Abschnitt.

## Einfügen in Citrix, RDP & Co.

Standardmäßig fügt TalkDrop per Zwischenablage ein (Texte, Formatierung, Bilder und Dateien in deiner Zwischenablage werden danach wiederhergestellt). Eingefügt wird nur in das Fenster, in dem du beim Loslassen warst – hast du inzwischen gewechselt, bleibt der Text im Verlauf und `Strg + Alt + V` fügt ihn ein. In Remote-Sitzungen (Citrix Workspace, mstsc, Windows App/AVD, Hyper-V, VMware Horizon) **tippt** TalkDrop den Text stattdessen als Unicode-Tastenanschläge – das funktioniert auch, wenn die Zwischenablage-Umleitung per Policy gesperrt ist. Zeilenumbrüche werden als Umschalt+Enter gesendet, damit Chats nicht vorzeitig abschicken. Methode und App-Liste sind unter **Allgemein** einstellbar.

## So funktioniert's

```mermaid
flowchart LR
    H[Hotkey] --> R[Recorder<br/>16 kHz, nur RAM]
    R --> V{Sprache?<br/>VAD}
    V -- nein --> X[verwerfen]
    V -- ja --> E{Engine}
    E -->|lokal| N[Whisper auf NPU<br/>ONNX Runtime + QNN]
    E -->|Cloud| C[OpenAI / Gemini]
    N --> T[Bereinigen]
    C --> T
    T --> P[Einfügen<br/>Clipboard + Strg+V]
```

**NPU-Pipeline:** Log-Mel-Spektrogramm (parallel, SIMD) → Whisper-Encoder auf der NPU schreibt die Cross-Attention-Caches direkt in die Decoder-Puffer → Greedy-Decoding mit wiederverwendeten Puffern (Ping-Pong-KV-Cache, optional Zero-Copy über HTP Shared Memory) → Tokenizer. Modelle: [Qualcomm AI Hub](https://huggingface.co/qualcomm) `whisper_small` / `whisper_base`, vorkompiliert für Snapdragon X2 Elite.

## Entwicklung

```powershell
git clone https://github.com/Strugglechen1337/TalkDrop.git
cd TalkDrop
dotnet test tests/TalkDrop.Tests      # Unit-Tests
./build.ps1                           # win-arm64, self-contained
./build.ps1 -Runtime win-x64          # x64 zum Testen ohne Snapdragon
```

| Ordner | Inhalt |
|---|---|
| `src/TalkDrop.App` | WinForms-Tray-App, Hauptfenster, Hotkeys, Overlay |
| `src/TalkDrop.Core` | Recorder, VAD/Segmentierung, Konfiguration, DPAPI, Logging |
| `src/TalkDrop.Engines` | OpenAI, Gemini, NPU-Whisper (Mel, Tokenizer, QNN), Silero VAD |
| `src/TalkDrop.PostProcess` | Diktat-Stile per LLM (OpenAI/Gemini) |
| `tests/TalkDrop.Tests` | xUnit – Tokenizer und Mel gegen Referenzwerte, VAD, Hotkeys |
| `docs/` | Konzept, Roadmap, Screenshots |

CI (GitHub Actions) baut ARM64 und x64, führt die Tests aus und rendert die Screenshots.
Hinweise für Coding-Agents stehen in [AGENTS.md](AGENTS.md).

## Mitmachen

Beiträge sind willkommen – Bugs, Ideen, Pull Requests. Lies kurz [CONTRIBUTING.md](CONTRIBUTING.md) und schau in die [Roadmap](docs/ROADMAP.md).

## Lizenz & Credits

MIT – siehe [LICENSE](LICENSE). Enthält Assets aus [OpenAI Whisper](https://github.com/openai/whisper) (MIT) und [Silero VAD](https://github.com/snakers4/silero-vad) (MIT) und nutzt [ONNX Runtime](https://github.com/microsoft/onnxruntime) mit dem QNN Execution Provider. Details: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
