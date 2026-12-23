Zuverlässigkeits-Release für TalkDrop – deine Diktate und deine Zwischenablage sind jetzt besser geschützt.

## Neu in v0.9.4
- **Kein Diktat geht mehr verloren:** Der Text steht schon vor dem Einfügen im Verlauf. Schlägt die Erkennung fehl (z. B. kein Netz), bleibt die Aufnahme im Arbeitsspeicher und lässt sich per Rechtsklick auf das Tray-Symbol **erneut senden** – auch mit einer anderen Engine.
- **Nicht mehr ins falsche Fenster:** Wechselst du während der Verarbeitung das Fenster, fügt TalkDrop nichts ein. Der Text bleibt im Verlauf, `Strg + Alt + V` fügt ihn ein.
- **Keine halben Texte:** Unvollständige Antworten von OpenAI, Gemini oder Claude werden verworfen, statt deinen markierten Text zu ersetzen. Claude hat außerdem deutlich mehr Platz für lange Texte.
- **Zwischenablage bleibt erhalten:** Auch kopierte Bilder, Dateien und formatierter Text sind nach dem Einfügen wieder da.
- **Mehr Datenschutz:** Diktate landen nicht mehr im Windows-Zwischenablageverlauf (Win + V) und nicht in der Cloud-Zwischenablage.
- **Sicherer Updater:** Ohne passende SHA-256-Prüfsumme wird kein Update mehr installiert.
- **Import mit Warnung:** Ändert eine Einstellungsdatei Server-Adressen, fragt TalkDrop vorher nach.

## Update & Download
- **Per eingebautem Updater:** In TalkDrop auf **Info → „Nach Updates suchen“ → „Jetzt aktualisieren“** (oder im Tray-Menü) klicken.
- **Direkt-Downloads:**
  - **`TalkDrop-win-arm64.exe`** – Windows on ARM (Cloud; NPU mit Snapdragon X2 Elite)
  - **`TalkDrop-win-x64.exe`** – Windows Intel / AMD (Cloud + CPU)
  - **`SHA256SUMS.txt`** – SHA-256-Prüfsummen beider Binaries
