Feature-Release für TalkDrop – jetzt mit eingebautem **Selbst-Updater mit SHA-256-Prüfung** (ohne Admin-Rechte, ohne Skripte).

## Neu in v0.4.0
- **Eingebauter Updater:** unter **Info → Nach Updates suchen / Jetzt aktualisieren** oder direkt im **Tray-Menü** (*„Update auf v… installieren“*) lädt TalkDrop die passende `.exe` (`win-arm64` oder `win-x64`) herunter, prüft die **SHA-256-Prüfsumme** gegen `SHA256SUMS.txt`, tauscht sich atomar per NTFS-Rename aus und startet neu – komplett ohne Admin-Rechte und ohne PowerShell-/Batch-Skripte.
- **Klickbare Update-Benachrichtigung:** Ein Klick auf den Update-Hinweis im Infobereich öffnet direkt die Info-Seite zum Aktualisieren.

## Download (direkt ausführbar)
- **`TalkDrop-win-arm64.exe`** – Windows on ARM / Snapdragon X & X2 (lokale NPU-Unterstützung + Cloud)
- **`TalkDrop-win-x64.exe`** – Windows Intel / AMD (OpenAI & Gemini Cloud + CPU)
- **`SHA256SUMS.txt`** – SHA-256-Prüfsummen beider Binaries

Einfach die passende `.exe` herunterladen (z. B. nach `%LOCALAPPDATA%\TalkDrop\`) und starten. Ab v0.4.0 aktualisiert sich TalkDrop auf Wunsch direkt aus der App heraus.
