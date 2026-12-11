# Mitmachen bei TalkDrop

Danke, dass du helfen willst! 🎉

## Schnell loslegen

1. Repo forken und klonen
2. .NET 10 SDK installieren
3. `dotnet test tests/TalkDrop.Tests` muss grün sein
4. Branch anlegen (`feature/…` oder `fix/…`), ändern, Pull Request öffnen

Ohne Snapdragon-Laptop kannst du mit `./build.ps1 -Runtime win-x64` alles außer der NPU-Engine testen (OpenAI/Gemini funktionieren).

## Regeln

- **Kein Admin:** Nichts darf Admin-Rechte brauchen (keine Dienste, kein HKLM, kein Program Files).
- **Datenschutz:** Kein Audio und keine Transkripte auf die Platte oder ins Log. API-Keys nur über `SecretStore`.
- **Abhängigkeiten:** Möglichst keine neuen NuGet-Pakete. Die NPU nutzt `Microsoft.ML.OnnxRuntime.QNN` (ARM64), x64 das CPU-Paket `Microsoft.ML.OnnxRuntime`.
- **Sprache:** UI-Texte Deutsch, Code und Kommentare Englisch.
- **Tests:** Neue Logik bekommt Unit-Tests. Keine Compiler-Warnungen.
- **Engines:** Neue Engines implementieren `ITranscriber` und werden in `TranscriberFactory` registriert.

## Ideen für Beiträge

Siehe [docs/ROADMAP.md](docs/ROADMAP.md), z. B.:

- Weitere Cloud-Engines (Groq, Azure Speech, Deepgram)
- Streaming-Erkennung während des Sprechens
- Weitere Diktat-Stile und Sprachbefehle
- Teams-Call-Erkennung, Code-Signatur

## Fehler melden

Bitte [Issue anlegen](https://github.com/Strugglechen1337/TalkDrop/issues/new/choose) mit Gerät (CPU/NPU), Windows-Version, Engine und den passenden Zeilen aus dem Log (`%LOCALAPPDATA%\TalkDrop\logs`). Logs enthalten keine Transkripte oder Keys.
