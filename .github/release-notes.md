Bugfix-Release für TalkDrop – einzelne, direkt ausführbare `.exe` für Windows ARM64 und x64 ohne Admin-Rechte.

## Änderungen in v0.3.1
- **OpenAI-Stile repariert:** Standardmodell für Diktat-Stile (*Korrigiert*, *Ticket-Eintrag*, *E-Mail*, *Stichpunkte*, *Eigener Prompt*) von dem eingestellten `gpt-5-mini` auf **`gpt-5.4-mini`** umgestellt.
- **Automatische Config-Migration:** Bestehende `config.json`-Dateien mit `gpt-5-mini` werden beim Start automatisch auf `gpt-5.4-mini` aktualisiert – keine manuelle Anpassung nötig.

## Download (direkt ausführbar)
- **`TalkDrop-win-arm64.exe`** – Windows on ARM / Snapdragon X & X2 (lokale NPU-Unterstützung + Cloud)
- **`TalkDrop-win-x64.exe`** – Windows Intel / AMD (OpenAI & Gemini Cloud + CPU)
- **`SHA256SUMS.txt`** – SHA-256-Prüfsummen beider Binaries

Einfach die passende `.exe` herunterladen (z. B. nach `%LOCALAPPDATA%\TalkDrop\`) und starten. Alle benötigten Bibliotheken (inkl. ONNX Runtime & Qualcomm QNN) sind direkt in der EXE enthalten.
