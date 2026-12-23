# AGENTS.md – Hinweise für Coding-Agents

Diese Datei richtet sich an KI-Coding-Agents (Claude Code, Codex, Copilot …), die an TalkDrop arbeiten.

## Ziel

Portable Diktier-App für Windows 11 ARM64 (Snapdragon X2 Elite), läuft **ohne Admin-Rechte**.
Details: `docs/KONZEPT.md`. Arbeitsreihenfolge: `docs/ROADMAP.md` (Phase für Phase, Gates beachten).

## Harte Regeln

1. **Kein Admin:** keine Dienste, keine Treiber, keine MSI/HKLM-Schreibzugriffe, kein Schreiben nach `Program Files`. Nur `%LOCALAPPDATA%\TalkDrop\` oder neben der EXE.
2. **Target:** `net10.0-windows`, `RuntimeIdentifier` `win-arm64`, self-contained, `PublishSingleFile`. Kein natives x64-only-Paket einbinden, ohne ARM64-Alternative zu prüfen.
3. **Secrets:** API-Keys nur über `SecretStore` (DPAPI, `DataProtectionScope.CurrentUser`). Nie loggen, nie in `config.sample.json`, nie committen.
4. **Audio:** nur im RAM, nach der Transkription verwerfen (fehlgeschlagene Aufnahmen bleiben im RAM, bis sie erneut gesendet werden). Kein Audio auf Platte, außer Debug-Flag ist explizit gesetzt.
5. **Engines:** jede Engine implementiert `ITranscriber` (`src/TalkDrop.Core/Abstractions`). Pipeline kennt keine konkrete Engine.
6. **Hotkey:** Toggle über `RegisterHotKey`; Low-Level-Hook (`WH_KEYBOARD_LL`) nur für Push-to-Talk und gekapselt.
7. **Einfügen:** Text zuerst in den Verlauf → prüfen, ob das Zielfenster noch vorn ist → Clipboard sichern (`ClipboardSnapshot`) → Text setzen → `SendInput` Ctrl+V → Clipboard wiederherstellen.
8. **Netzwerk:** `HttpClient` mit System-Proxy und `DefaultCredentials` (Firmen-Proxy).
9. **Sprache:** UI-Texte Deutsch, Code und Kommentare Englisch.

## Konventionen

- Nullable aktiviert, keine Compiler-Warnungen einchecken
- Async durchgängig, `CancellationToken` in jeder Engine-Methode
- Logging über `TalkDrop.Core.Log` (eigener File-Logger, keine Secrets/Transkripte loggen)
- Möglichst keine NuGet-Abhängigkeiten; Ausnahme: ONNX Runtime (`.QNN` für win-arm64, CPU-Paket sonst)
- SDK ist per `global.json` auf .NET 10 gepinnt (SDK 11 verwirft beim Single-File-Publish native DLLs)
- NPU-Modelle folgen dem Qualcomm-HfWhisper-I/O-Vertrag (siehe `QnnWhisperTranscriber`); ORT-/QAIRT-Version und Modell-Release müssen zusammenpassen
- Unit-Tests für Pipeline, Config und Engines (HTTP gemockt) in `tests/`

## Build

```powershell
./build.ps1
```
