# TalkDrop

Portable Push-to-Talk-Diktier-App für **Windows on ARM** (Snapdragon X2 Elite).
Hotkey halten, sprechen, loslassen – der Text landet im aktiven Fenster.

- **Ohne Admin-Rechte:** ein Ordner, keine Installation, nichts außerhalb des Benutzerprofils
- **Austauschbare Engines:** Whisper lokal auf der Hexagon-NPU (Standard), OpenAI, Gemini
- **Nativ ARM64:** .NET 10, self-contained, eine EXE

> Status: **Phase 2** – lokal auf der Snapdragon-NPU (Whisper) plus Cloud-Fallback (OpenAI, Gemini). Siehe [docs/ROADMAP.md](docs/ROADMAP.md).

## Download

Jeder Push auf `main` baut automatisch: **Actions → letzter Lauf „build“ → Artifacts → `TalkDrop-win-arm64`**.
ZIP entpacken, z. B. nach `%LOCALAPPDATA%\TalkDrop\app\`, `TalkDrop.exe` starten.

## Bedienung

1. Tray-Menü → **„NPU-Modell herunterladen“** (einmalig, Whisper Small für Snapdragon X2 Elite)
   - Kein Internetzugriff auf `qaihub-public-assets.s3.us-west-2.amazonaws.com`? ZIP im Browser laden und nach `%LOCALAPPDATA%\TalkDrop\models\npu\` legen – wird beim Start entpackt.
2. In ein Textfeld klicken, **Ctrl+Alt+Space halten**, sprechen, loslassen
3. Text wird eingefügt. Icon: blau = bereit, rot = Aufnahme, orange = transkribiert / lädt

Cloud statt NPU: Tray-Menü → Engine → OpenAI/Gemini, API-Key per Doppelklick aufs Tray-Icon eintragen.

### NPU-Engine – technisch

- ONNX Runtime 1.24 mit QNN Execution Provider (QNN SDK 2.42, Hexagon v73/v81), Bibliotheken liegen neben der EXE
- Modelle: Qualcomm AI Hub `whisper_small` / `whisper_base`, PRECOMPILED_QNN_ONNX, float, Snapdragon X2 Elite (Release v0.48.0, passend zu QAIRT 2.42)
- Log-Mel-Spektrogramm und Whisper-Tokenizer in C# (gegen transformers/tiktoken verifiziert)
- Sprache fest per Prompt (`<|de|><|transcribe|><|notimestamps|>`), Vokabelliste als `<|startofprev|>`-Prompt
- Max. 30 s pro Block, längere Aufnahmen werden gestückelt; Details im Log (`logs\`)

Modus „toggle“: einmal drücken startet, nochmal drücken stoppt.

## Build (lokal)

Voraussetzung: .NET 10 SDK (auf einem Rechner mit SDK bauen, nur die EXE auf den Firmen-Laptop kopieren).

```powershell
./build.ps1            # Release, win-arm64, self-contained single file
./build.ps1 -Runtime win-x64   # optional x64-Build zum Testen
```

Ergebnis: `artifacts/win-arm64/TalkDrop.exe`

## Ablage zur Laufzeit

```
%LOCALAPPDATA%\TalkDrop\
  config.json     (Vorrang hat eine config.json neben der EXE = Portable-Modus)
  models\         whisper.cpp-Modelle (ggml-*.bin)
  logs\
```

API-Keys werden per DPAPI (CurrentUser) verschlüsselt gespeichert, nie im Klartext.

## Projektstruktur

```
src/
  TalkDrop.App/          WinForms-Tray, Hotkey, Settings-UI
  TalkDrop.Core/         Recorder, VAD, Pipeline, Inserter, Config, Secrets
  TalkDrop.Engines/      ITranscriber-Implementierungen (OpenAI, Gemini, whisper.cpp, QNN)
  TalkDrop.PostProcess/  optionales LLM-Cleanup (Ticket, Mail)
docs/
  KONZEPT.md
  ROADMAP.md
```

## Datenschutz

Cloud-Engines senden Audio an OpenAI bzw. Google. Auf Firmengeräten nur mit Freigabe und Firmen-Account nutzen. Standard ist die lokale Engine.

## Lizenz

MIT
