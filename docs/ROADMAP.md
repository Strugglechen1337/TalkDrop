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
- [ ] Praxistest auf dem X2 Elite (Latenz, Qualität Deutsch)
- [ ] Optional: Silero-VAD, Stille am Anfang/Ende abschneiden

**Gate:** `whisper_small` auf der NPU liefert < 3 s Latenz für 15 s Sprache.

## Phase 3 – NPU und Komfort

- [ ] Whisper Large-V3-Turbo auf der NPU (128 Mel-Bänder, neue Token-IDs)
- [ ] `TalkDrop.PostProcess`: LLM-Cleanup (Stil „ticket“, „mail“)
- [ ] Verlauf der letzten 20 Diktate
- [ ] Datei-Transkription
