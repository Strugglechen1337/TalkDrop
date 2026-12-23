# Roadmap

Jede Phase endet mit einem Test auf dem echten Firmen-Laptop (Gate).

## Phase 0 – Machbarkeit

- [x] Beliebige portable EXE aus `%LOCALAPPDATA%` starten (AppLocker/WDAC)
- [ ] Erreichbarkeit `api.openai.com` / `generativelanguage.googleapis.com` über Proxy
- [ ] Vergleich: Handy (ARM64) und OpenWhispr Portable testen

**Gate:** Startet keine EXE → IT fragen, Projekt pausieren.

## Phase 1 – MVP Cloud

- [x] `TalkDrop.App`: Tray-Icon, Kontextmenü (Einstellungen, Beenden), Status-Icons
- [x] `HotkeyService`: Toggle via `RegisterHotKey`, Push-to-Talk via LL-Hook
- [x] `AudioRecorder`: winmm waveIn (ohne NuGet), 16 kHz mono, In-Memory-WAV
- [x] `OpenAiTranscriber`: Multipart-Upload, Modell + Vokabular aus Config
- [x] `TextInserter`: Clipboard sichern/setzen/wiederherstellen, `SendInput` Ctrl+V
- [x] `ConfigStore`: `config.json` (Portable-Modus neben EXE, sonst `%LOCALAPPDATA%`)
- [x] `SecretStore`: DPAPI für API-Keys, Eingabe im Settings-Dialog
- [x] Logging (eigener File-Logger, 14 Tage)

**Gate:** Diktierter Satz landet in Outlook und Teams.

## Phase 2 – Lokal auf der NPU

- [x] `QnnWhisperTranscriber` (ONNX Runtime QNN EP, Qualcomm-AI-Hub-Modelle, X2 Elite / v81)
- [x] Log-Mel-Spektrogramm + Whisper-Tokenizer in C# (verifiziert gegen transformers/tiktoken)
- [x] Modellverwaltung (`models\npu`, Download über Proxy oder ZIP manuell ablegen)
- [x] Preload beim Start, Sessions gecacht
- [x] `GeminiTranscriber`
- [x] Engine-Auswahl im Tray-Menü
- [x] Praxistest auf dem X2 Elite (Latenz < 1 s für 20 s Sprache mit Zero-Copy, Qualität Deutsch)
- [x] Stille am Anfang/Ende abschneiden (Energie-VAD)
- [x] Optional: Silero-VAD für laute Umgebungen

**Gate:** `whisper_small` auf der NPU liefert < 3 s Latenz für 15 s Sprache.

## Phase 2.5 – Bedienung & Performance

- [x] Hauptfenster mit Navigation (Übersicht, Hotkeys, Engines, NPU, Offener Modus, Allgemein, Verlauf, Info)
- [x] Hotkeys per Tastendruck aufnehmen, Konflikterkennung, globale Aktionen (Diktat, Offener Modus, Abbrechen, Letzten Text, Engine wechseln, Fenster)
- [x] Offener Modus (Freisprechen mit Pausenerkennung, Auto-Stopp)
- [x] Status-Overlay mit Pegelanzeige, Verlauf im Arbeitsspeicher
- [x] Stille erkennen und überspringen, Whisper-Halluzinationen filtern
- [x] API-Key-Test für OpenAI/Gemini
- [x] NPU: wiederverwendete OrtValue-Puffer, Zero-Copy (HTP Shared Memory), Warm-up, Mel parallel + SIMD
- [x] Unit-Tests im CI, automatische Screenshots
- [ ] Praxistest offener Modus (Schwellwerte im Büro / Homeoffice)

## Phase 2.6 – Praxis-Features

- [x] Tipp-Modus (Unicode) für Citrix/RDP/VDI, automatische App-Erkennung, Umschalt+Enter
- [x] Mikrofonauswahl mit Pegeltest
- [x] Diktat-Stile per LLM (Ticket, E-Mail, Stichpunkte, eigener Prompt) + Stil-Hotkey
- [x] Sprachbefehle (neue Zeile, neuer Absatz, Aufzählungspunkt, optional Satzzeichen)
- [x] Live-Vorschau im Overlay (NPU)
- [x] NPU-Modellwahl Base/Small/Large-V3-Turbo (128 Mel-Bänder, v3-Token-IDs)
- [x] Silero VAD im offenen Modus, Auto-Stopp beim Sperren
- [x] Dark Mode, eingebauter Selbst-Updater mit SHA-256-Prüfung über GitHub-Releases
- [x] Echte Single-File-EXE (`win-arm64` & `win-x64`) ohne lose DLLs
- [x] Anthropic Claude als Anbieter für Diktat-Stile (neben OpenAI `gpt-5.4-mini` & Gemini)
- [x] Overlay-Aufleuchten bei Stil-/Engine-Wechsel, Tray-Stil-Menü & Startseiten-Umschalter
- [x] Markierten Text per Hotkey (`Strg + Alt + R`) direkt umformulieren
- [x] Praxistest: Whisper Large-V3-Turbo mit Zero-Copy auf Snapdragon X2 Elite
- [ ] Praxistest: Tipp-Modus in Citrix-Sitzung

## Phase 3 – NPU und Komfort

- [x] Teams-Call-Erkennung (offenen Modus pausieren)
- [ ] Praxistest: Call-Erkennung mit Teams auf dem Firmen-Laptop
- [ ] Code-Signatur und Releases
- [x] Datei-Transkription (MP3, M4A, WAV, WMA, MP4 über Media Foundation)
- [x] Ersetzungen & Textbausteine, Stil je Programm
