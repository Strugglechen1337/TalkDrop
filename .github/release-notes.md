Feinschliff-Release für TalkDrop – dunkle/thematische Windows-Titelleiste, Cloud-Indikator im Overlay, Engine-Umschalter auf der Startseite und Rohtext-Backup im Verlauf!

## Neu in v0.9.0
- **Dunkle & thematisch gefärbte Windows-Titelleiste:** Bei *Dunkel*, *Cyberpunk*, *Matrix* und *Synthwave* passt sich die native Windows-11-Titelleiste jetzt farblich an das gewählte Theme an – kein weißer Balken mehr ganz oben.
- **Wabernde Wolke im Overlay bei Cloud-Arbeit:** Sobald eine Cloud-API aktiv arbeitet (z. B. beim Korrigieren/Umformulieren via OpenAI/Gemini/Claude oder bei Cloud-Transkription), schwebt und pulsiert eine kleine leuchtende Wolke links im Overlay – so siehst du jederzeit sofort, wann lokal (Punkt) und wann die Cloud (Wolke) arbeitet.
- **Schutz vor versehentlichem Cloud-Diktieren:** Sobald statt der lokalen NPU eine Cloud-Engine aktiv ist, zeigt das Aufnahme-Overlay deutlich `Aufnahme (OpenAI)` bzw. `Aufnahme (Gemini)`. Außerdem lässt sich die **Engine** jetzt direkt auf der Startseite („Übersicht“) neben dem Stil umschalten.
- **Verlauf mit Originaltext-Backup:** Der Verlauf zeigt `Engine · Stil` (z. B. `NPU · Korrigiert`) und bietet per Button & Rechtsklick **„Originaltext (ohne Stil) kopieren“**, falls du den unkorrigierten NPU-Rohtext brauchst.
- **CI modernisiert:** GitHub Actions auf aktuelle Node-24-Versionen aktualisiert.

## Update & Download
- **Per eingebautem Updater:** In TalkDrop auf **Info → „Nach Updates suchen“ → „Jetzt aktualisieren“** (oder im Tray-Menü) klicken.
- **Direkt-Downloads:**
  - **`TalkDrop-win-arm64.exe`** – Windows on ARM / Snapdragon X & X2 (NPU + Cloud)
  - **`TalkDrop-win-x64.exe`** – Windows Intel / AMD (Cloud + CPU)
  - **`SHA256SUMS.txt`** – SHA-256-Prüfsummen beider Binaries
