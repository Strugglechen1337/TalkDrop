Feature-Release für TalkDrop – jetzt zusätzlich mit **Anthropic Claude** als Anbieter für Diktat-Stile.

## Neu in v0.5.0
- **Anthropic Claude für Diktat-Stile:** Unter **Engines & API-Keys** lässt sich jetzt ein Anthropic-API-Key (DPAPI-verschlüsselt, inkl. **„Testen“**-Button) hinterlegen und unter **Stile & Befehle** als Anbieter **Claude** (Standard: `claude-haiku-5-5`, konfigurierbar) auswählen.
- **Lokal + Claude:** Audio wird weiterhin lokal auf deiner Snapdragon-NPU transkribiert – nur der Text geht zur Korrektur/Umformung (*Korrigiert*, *Ticket-Eintrag*, *E-Mail*, *Stichpunkte*, *Eigener Prompt*) an Claude.

## Update & Download
- **Wenn du schon v0.4.0 hast:** Einfach in TalkDrop auf **Info → „Nach Updates suchen“ → „Jetzt aktualisieren“** (oder im Tray-Menü) klicken – der eingebaute Updater erledigt alles automatisch inkl. SHA-256-Prüfung.
- **Direkt-Downloads:**
  - **`TalkDrop-win-arm64.exe`** – Windows on ARM / Snapdragon X & X2 (NPU + Cloud)
  - **`TalkDrop-win-x64.exe`** – Windows Intel / AMD (Cloud + CPU)
  - **`SHA256SUMS.txt`** – SHA-256-Prüfsummen beider Binaries
