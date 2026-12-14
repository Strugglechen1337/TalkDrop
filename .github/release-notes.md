Portable Diktier-App für Windows – jetzt als **einzelne, direkt ausführbare `.exe`** ohne Entpacken und ohne Admin-Rechte.

## Download (direkt ausführbar)
- **`TalkDrop-win-arm64.exe`** – Windows on ARM / Snapdragon X & X2 (lokale NPU-Unterstützung + Cloud)
- **`TalkDrop-win-x64.exe`** – Windows Intel / AMD (OpenAI & Gemini Cloud + CPU)
- **`SHA256SUMS.txt`** – SHA-256-Prüfsummen beider Binaries

Einfach die passende `.exe` herunterladen (z. B. nach `%LOCALAPPDATA%\TalkDrop\`) und starten. Alle benötigten Bibliotheken (inkl. ONNX Runtime & Qualcomm QNN) sind direkt in der EXE enthalten. NPU-Modelle lädt TalkDrop beim ersten Start auf Wunsch automatisch herunter.

## Highlights
- **Single-File-EXE:** keine losen DLLs, kein ZIP-Entpacken, portabler Modus weiterhin per `config.json` neben der EXE
- **Lokal auf der NPU** (Snapdragon X / X2 via ONNX Runtime QNN) mit Whisper base / small / large-v3-turbo
- **Cloud-Engines:** OpenAI (`gpt-transcribe` mit Keyword- und Sprach-Hints) und Gemini, eigene API-Keys (DPAPI-verschlüsselt)
- **Hotkeys für alles:** Push-to-Talk, Toggle, offener Modus (Dauerzuhören mit Silero VAD), Abbrechen, Letztes einfügen, Engine/Stil wechseln
- **Stile:** Normal, Korrigiert, Ticket-Eintrag, E-Mail, Stichpunkte, eigener Prompt
- **Citrix/RDP-tauglich:** automatisches Unicode-Tippen statt Einfügen in wfica32, mstsc, msrdc u. a.
- Sprachbefehle, Fachbegriff-Vokabular, Verlauf im RAM, Overlay mit Pegelanzeige, Hell-/Dunkel-Theme, Update-Check
