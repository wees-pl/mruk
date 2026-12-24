# MRUK

**Mildly Rude, Unfailingly Kind.** A small robot that sits on your windows and tells you what Claude Code is doing.

[![Kasztan, Ognik, Zjawa and Piksel, waving](docs/img/readme.webp)](https://apps.wees.pl/mruk/)

**[Try him in your browser](https://apps.wees.pl/mruk/)**

- **Shows the mood of your sessions:** idle, working, needs you, finished or failed
- **Lets you answer from his bubble.** Risky commands get no **Allow**, and he says why
- **Shows what is left** of your context, 5-hour and weekly limits
- **Takes you to the right terminal**, or starts Claude Code on a task you type
- **Looks at a window when you ask**, with Claude or a local model
- **Does small things without AI:** click him for the weather, the time, how your Mac is doing, or a yes or no

In Polish, a *mruk* is someone who grumbles and says little.

## Install

You need a Mac, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Claude Code.

```bash
git clone https://github.com/wees-pl/mruk.git
cd mruk
./scripts/install-app.sh --login
dotnet run --project src/Mruk.App -- --install-hooks
```

Then start a new Claude Code session. `--uninstall-hooks` removes the hooks. Everything else is in the [guide](GUIDE.md).

## How it works

```mermaid
flowchart LR
  C[Claude Code] -->|hook, JSON| S[HookServer<br/>127.0.0.1]
  S --> T[SessionTracker<br/>most urgent mood wins]
  S --> R[Approvals and Risk<br/>may it be allowed here?]
  T --> P[SkinPlayer<br/>next picture]
  P --> B[Robot and bubble]
  R --> B
  B -->|Allow or Deny| S
  S -->|decision| C
```

| Folder | What is in it |
|---|---|
| `src/Mruk.Core` | Hooks, sessions, risk rules, sounds and the animation player. No packages |
| `src/Mruk.App` | The windows, in Avalonia |
| `art` | The characters, as Python scripts for Blender |
| `tests/Mruk.Checks` | `dotnet run --project tests/Mruk.Checks` |
| `docs` | The web page |

## Privacy

Hook data is read in memory on `127.0.0.1` and never leaves your computer. He takes a picture only when you ask, and says where it goes before you send it.

## Licence

Made by&nbsp; <a href="https://www.linkedin.com/in/micha%C5%82-weso%C5%82owski-wees-pl"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/hum4n-on-dark.svg"><img src="docs/hum4n-on-light.svg" width="164" height="32" align="center" alt="hum4n.ai.lab"></picture></a>

[MIT](LICENSE) licence. The exception is Voice 1: its files in `src/Mruk.Core/Voices`, and their copies in `docs/sounds`
(`*-talk-*.mp3`), were made with [ElevenLabs](https://elevenlabs.io) and stay subject to [its terms](https://elevenlabs.io/terms-of-use-eu), not to MIT.
