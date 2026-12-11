# Konzept TalkDrop

Ausführliche Fassung: Claude-Doc „Konzept: Portable Diktier-App (Whisper) für Windows on ARM“.

## Zielplattform

- Microsoft Surface Laptop, **Snapdragon X2 Elite**, Windows 11 ARM64, Hexagon-NPU (80–85 TOPS)
- Keine lokalen Admin-Rechte; AppLocker/WDAC-Status unbekannt → vor Entwicklung testen

## MVP-Anforderungen

**Muss**
1. Globaler Hotkey, Push-to-Talk (halten) und Toggle
2. Aufnahme Standard-Mikrofon, 16 kHz mono PCM, VAD gegen Stille
3. Austauschbare Engines: lokal (whisper.cpp, CPU), Cloud (OpenAI, Gemini)
4. Einfügen ins aktive Fenster (Clipboard + Ctrl+V, Clipboard wiederherstellen)
5. Deutsch mit englischen Fachbegriffen, Vokabelliste als Prompt
6. Komplett portable, Konfig + Modelle relativ, keine Registry (außer optional HKCU Run)
7. Tray-Icon mit Status (bereit, nimmt auf, transkribiert, Fehler)

**Soll:** LLM-Post-Processing (Ticket/Mail), NPU-Engine, Verlauf der letzten 20 Diktate
**Kann:** Datei-Transkription, Streaming-Vorschau

## Pipeline

```
Hotkey → Recorder (NAudio/WASAPI, 16 kHz) → VAD (Silero ONNX) → Engine-Router
   → [OpenAI | Gemini | whisper.cpp CPU | Whisper ONNX + QNN NPU]
   → PostProcess (optional) → Inserter (Clipboard + SendInput) → aktives Fenster
```

## Engines

| Engine | Wo | Hinweise |
| --- | --- | --- |
| OpenAI | Cloud | `POST /v1/audio/transcriptions`, Modell konfigurierbar (`gpt-transcribe`, `gpt-4o-mini-transcribe`), `prompt`/`keywords` für Vokabular |
| Gemini | Cloud | `generateContent`, Audio inline (< 20 MB), strikter Transkriptions-Prompt |
| whisper.cpp | lokal CPU | Nicht umgesetzt (NPU ersetzt es). Whisper.net oder `whisper-cli.exe` (ARM64-Build) als Subprozess; Modell `small`/`medium` quantisiert |
| Whisper ONNX + QNN | lokal NPU | **Standard (Phase 2).** `Microsoft.ML.OnnxRuntime.QNN` 1.24 (QNN 2.42, v81), Qualcomm-AI-Hub-Modelle v0.48.0 |

## Tech-Stack

| Baustein | Lösung |
| --- | --- |
| UI | WinForms `NotifyIcon` |
| Hotkey | `RegisterHotKey` / `SetWindowsHookEx` |
| Audio | NAudio (WASAPI) |
| VAD | Silero VAD (ONNX Runtime) |
| Lokale STT | Whisper.net bzw. whisper.cpp CLI |
| Cloud | `HttpClient` (System-Proxy) |
| Secrets | `ProtectedData` (DPAPI, CurrentUser) |
| Logging | Serilog File-Sink |

## Risiken

- AppLocker/WDAC blockiert EXE in `%LOCALAPPDATA%` → Phase 0 klärt das
- Cloud-Nutzung braucht Datenschutz-Freigabe (AVV, Firmen-Account)
- Globaler Hook + SendInput kann EDR auslösen → RegisterHotKey bevorzugen
- UIPI: kein Einfügen in Fenster mit höherer Integritätsstufe (z. B. Admin-Konsole)
- NPU: QNN-/Modell-Support für X2 Elite ungeklärt
