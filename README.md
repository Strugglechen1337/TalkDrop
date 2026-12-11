# TalkDrop

Portable Push-to-Talk-Diktier-App für **Windows on ARM** (Snapdragon X2 Elite).
Hotkey halten, sprechen, loslassen – der Text landet im aktiven Fenster.

- **Ohne Admin-Rechte:** ein Ordner, keine Installation, nichts außerhalb des Benutzerprofils
- **Austauschbare Engines:** whisper.cpp lokal (Standard), OpenAI, Gemini, später NPU (QNN)
- **Nativ ARM64:** .NET 10, self-contained, eine EXE

> Status: Grundgerüst. Noch nicht lauffähig. Siehe [docs/KONZEPT.md](docs/KONZEPT.md) und [docs/ROADMAP.md](docs/ROADMAP.md).

## Build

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
