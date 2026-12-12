Erste Vorabversion von TalkDrop – portable Diktier-App für Windows on ARM (Snapdragon X) und x64, ohne Admin-Rechte.

> ⚠️ **Pre-Release:** noch nicht auf echter Hardware getestet. Feedback und Logs gern als Issue.

## Highlights
- **Lokal auf der NPU** (Snapdragon X2 Elite via ONNX Runtime QNN) mit Whisper base / small / large-v3-turbo
- **Cloud-Engines:** OpenAI (`gpt-transcribe` mit Keyword- und Sprach-Hints) und Gemini, eigene API-Keys (DPAPI-verschlüsselt)
- **Hotkeys für alles:** Push-to-Talk, Toggle, offener Modus (Dauerzuhören mit VAD), Abbrechen, Letztes einfügen, Engine/Stil wechseln
- **Offener Modus** mit Silero VAD, Auto-Stopp und Stopp beim Sperren
- **Stile:** Normal, Korrigiert, Ticket-Eintrag, E-Mail, Stichpunkte, eigener Prompt
- **Citrix/RDP-tauglich:** automatisches Tippen statt Einfügen in wfica32, mstsc, msrdc u. a.
- Sprachbefehle, Fachbegriff-Vokabular, Verlauf, Overlay mit Pegelanzeige, Hell-/Dunkel-Theme, Update-Check

## Download
- `TalkDrop-win-arm64.zip` – Surface/Snapdragon (NPU-Unterstützung)
- `TalkDrop-win-x64.zip` – Intel/AMD (Cloud + CPU)

Entpacken, z. B. nach `%LOCALAPPDATA%\TalkDrop`, `TalkDrop.exe` starten. NPU-Modelle lädt die App beim ersten Start herunter.
