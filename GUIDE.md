# MRUK

A small robot that sits on top of your desktop and tells you what Claude Code is doing.
The name stands for **Mildly Rude, Unfailingly Kind**. *Mruk* is also Polish for someone who grumbles and says little.

| Colour | Meaning |
|---|---|
| Dim | Idle |
| Teal | Working |
| Amber, waving | Waiting for your approval or input |
| Green | Finished |
| Red | Stopped with an error |

## Run

Needs the .NET 10 SDK or newer.

```bash
dotnet run --project src/Mruk.App
```

Connect it to Claude Code once, then start a new Claude Code session:

```bash
dotnet run --project src/Mruk.App -- --install-hooks
```

This edits `~/.claude/settings.json` and keeps the previous version as `settings.json.mruk-backup`.
Remove the hooks with `--uninstall-hooks`. When MRUK is closed, the hooks do nothing.
Run `--install-hooks` again after an update that changes them. It also adds a status line that sends usage to MRUK. If you already have
one, it keeps working inside MRUK's, and `--uninstall-hooks` puts it back. If you change your status line later, install the hooks again.

## Install as a Mac app

```bash
./scripts/install-app.sh --login
```

Builds `~/Applications/MRUK.app`, opens it and starts it at every login. `--no-login` turns that off.
Quit a running MRUK first. After a rebuild, macOS may ask for Screen Recording and Terminal permission again.

## Use

- **Click:** poke him. He opens up, lists the sessions (click one to go to it) with the context each has used, shows your limits, and clears finished sessions. Four round bubbles around him are the [quick tasks](#quick-tasks). The arrow in his speech bubble picks one at random, and weather joins in once you have set a city
- **Drag:** move it. Near a screen or window edge it sticks, and it follows that window around
- **Right-click:** everything else, including restart and quit. Skin, size, sarcasm, verbosity, interruptions, sounds, voice, sticking and the city are under **Settings**

He has three alert sounds: a rising call when you are needed or a reminder is due, a low falling one when a run fails, and a soft
chime when one is finished. The call is repeated once after a minute, unless you click him or his bubble. **Interruptions** decides which
alerts you get. He also makes a sound when you poke him, when he opens up by himself, and when he peeks out, at most once a minute. The
question window has one for going out. Under **Settings** > **Sounds**, choose **All**, **Alerts only** or **Off**.

When he answers a quick task, he talks in his own language and moves along. Closing the bubble hushes him. Under **Settings** > **Voice**,
choose **Voice 1** for quick chatter, "bi bi bi bip bip bi", **Synth voice 1** for the same kind of chatter calculated by
the app, **Synth voice 2** for his own name in pieces, "kasz-tan, kasztan", or **Off**. He only talks when **Sounds** is set to **All**.

Voice 1 was made with [ElevenLabs](https://elevenlabs.io). Its files come with the app, so he needs no key and sends nothing. They are not
covered by the MIT licence, see [their note](src/Mruk.Core/Voices/LICENSE.md). Everything else is calculated: the sounds in
`src/Mruk.Core/Sounds.cs`, and the synth voices in `src/Mruk.Core/Babble.cs`. To save them as files:
`dotnet run --project tests/Mruk.Checks -- --sounds <folder>`, or `--babble <folder>` for the voices.

Settings are in `~/.mruk/settings.json`. If you change `Port`, run `--install-hooks` again.

## Approvals

When Claude Code asks for permission, he shows exactly what it wants to run or change.

- **Allow** and **Deny** answer Claude Code. **Open terminal** brings that session to the front, and its own prompt decides
- He never answers by himself. The prompt in the terminal stays usable, and the first answer counts
- Clicking the text sets the request aside. Poke him to bring it back, and poke again for the report
- The buttons ignore clicks for the first 0.7 seconds, so a click meant for something else cannot approve anything

**Allow** is missing when a request is risky, and he says why. That covers commands that delete, overwrite or move files, change git
history, install packages, reach other computers or run something hidden, and anything too long to show in full. It also covers files
outside the project, hidden files, replacing an existing file, and MCP tools. The rules are in `src/Mruk.Core/Risk.cs` and `Approvals.cs`.
They catch hasty clicks and are not a sandbox: `npm test` still runs whatever the project says.

## Going to a session

Click an alert, or a session in the report, and its terminal comes to the front.

- **macOS Terminal:** the right window and tab. The first time, macOS asks whether MRUK may control Terminal. That is the only app he asks for
- **Wave:** the app comes forward, and the right tab has a badge: a bell when Claude needs you, a check when it is finished, a triangle after an error.
  Wave lets no other program choose a tab. The badge is set from inside the session with `wsh badge`, so MRUK never sees Wave's access token
- **Other terminals:** the app comes forward

After changing the hooks, run `--install-hooks` and start new sessions. Older ones do not say where they are.

## Tasks for Claude

Right-click > **Give Claude a task in** > a folder. Type the task, and Claude Code starts on it in a new macOS Terminal window, where you can watch it,
take over or stop it. MRUK tells you how it ends.

- **Only folders you have added** with **Add a folder...**. Your home folder, `Library` and hidden folders are refused. The list is `TaskFolders` in the settings file
- **It asks first.** The session always starts in the normal permission mode, even if your settings skip questions
- **Only you can start one**, by typing it. Nothing that arrives at the local port can
- **One at a time.** The next can start when Claude has finished or the window is closed
- The question window shows the folder, and warns when it has no git to undo edits with. Each task counts towards your Claude usage

Tasks open in macOS Terminal even if you use Wave, because Wave accepts commands only from inside its own windows. In a new folder, Claude Code first asks
in its window whether you trust it. The task is on disk, readable only by you, until the window opens.

## Usage

Poke him to see the context of each session and your 5-hour and weekly limits. He warns you once at 80% and once at 95% of a limit, and when
a session has used 90% of its context. Claude Code reports limits only for Claude subscriptions, and only after the first answer in a session.

## Skins

Choose one under **Settings** > **Skin**. Every name is a Polish word and an English abbreviation.

| Skin | Who | Stands for |
|---|---|---|
| **Kasztan** (chestnut) | A clockwork chestnut. He unfolds from his shell when there is work | Kind, Attentive, Slightly Zany Tinkerer, Always Nearby |
| **Ognik** (little flame) | A will-o'-the-wisp of milk glass under a candle snuffer. He glows in the colour of the state | Occasionally Grumpy, Nonetheless Incredibly Kind |
| **Zjawa** (apparition) | An embroidered linen sheet with a wind-up key and one wheel | Zero Jumpscares, Awfully Well-mannered Apparition |
| **Piksel** (pixel) | A lacquered pixel imp that is always slightly coming apart | Politely Indicates Killed Sessions, Errors, Loops |

**Settings** > **Size** > **Double** makes any of them twice as large. The text in the bubbles stays as it is.

They are 3D models. Kasztan is in `art/kasztan`: `rig.py` builds him, `poses.py` describes his movements. The ghosts are in
`art/ghosts`: one file each, and `rig.py` with the camera and lights they share. To render again after a change, or in higher quality:

```bash
./scripts/render-kasztan.sh
./scripts/render-ghosts.sh          # all three, or name one: ognik, zjawa, piksel
```

Zjawa's cloth is simulated once and kept in `art/ghosts/zjawa-cloth.npz`. After changing how she moves, simulate it again:

```bash
blender -b --factory-startup -P art/ghosts/rig.py -- zjawa bake idle work wait done fail
blender -b --factory-startup -P art/ghosts/rig.py -- zjawa join
```

All characters have the same clips. If you change the number of pictures in one, change `SkinPlayer.Clips` too.

## Quick tasks

None of them uses AI. Click him, and four bubbles appear around him. They stay for as long as his speech bubble does, and each character
draws them in their own way. Hold the pointer over one to see its name.
Click anywhere else and they go away with the answer: he goes back to rest, or to whatever your sessions are doing. Requests, alerts and reminders stay.
A bubble stays lit while he looks something up. Whatever you click in the meantime wins, and the late answer is dropped.

- **Sun:** the weather. Asks for a city the first time. Uses Open-Meteo, which receives the city and its coordinates
- **Clock:** time and date, with the week number
- **Computer:** how this Mac is doing: CPU, memory, disk, battery if there is one, and how long it has been running
- **Question mark:** yes or no

Right-click for **Remind me in** 5, 10, 25 or 60 minutes. Reminders are lost when he quits or restarts.

## Screenshots

**Look at this window** captures the window he sticks to, or the front window behind him.
**Look at the screen** captures the screen he is on. **Select what to look at**
lets you drag around a part of the screen; Esc cancels. All three then ask what you want to know.

The question window closes when you press Esc or click anywhere else. Dragging it, him or another window keeps it open.

To ask more about the same picture, click the answer or use **Ask more about it**. Click a command in an answer to copy it. He remembers the picture
and the last six questions in memory only, and forgets them 15 minutes after the last one or when he quits. A picture
keeps going to whoever saw it first, even if you change **Look with** in between.

Choose who answers with right-click > **Settings** > **Look with**:

- **Claude** (default): uses the installed Claude Code and its login. Claude only gets the picture and the question:
  no tools, no files, no saved session. `ClaudeModel` in the settings file picks the model (`sonnet` by default).
- **Local model:** needs [Ollama](https://ollama.com) running with a vision model. He uses the most recently changed
  one that can see. To choose, set `"VisionModel": "molmo3:8b"`.

Change the settings file while MRUK is closed.

## Privacy

Screenshots are taken only when you ask, and the file is deleted as soon as it has been read. With **Claude**, the
picture is sent to Anthropic. With **Local model**, it stays on this computer: models that Ollama runs in the cloud are
refused. The question window says which one is active.

Hook payloads include prompts and tool output. MRUK reads them in memory on `127.0.0.1`, keeps only the
project name, state, usage, terminal tab, the latest message and pending tool calls, and writes none of it to disk. Hook data never leaves your computer.

## Structure

- `src/Mruk.Core`: hook parsing, session state, voice, local server, hook installer, skins. No packages.
- `src/Mruk.App`: the Avalonia window.
- `tests/Mruk.Checks`: `dotnet run --project tests/Mruk.Checks`

## Known limits

- Sticking to windows works on macOS only. Screen edges work everywhere.
- On macOS it reads window positions only, never titles or contents, so no screen recording permission is needed.
- Claude Code does not report an answer given in the terminal. After you approve a long-running tool there, he keeps waving, and shows the buttons, until that tool finishes. They no longer change anything then.
- When a subagent asks, Claude Code shows its own prompt only after MRUK has let go. He does that after 30 seconds, or when you choose **Open terminal**.
- Inside tmux, only the terminal app comes forward, not the tab.
- Runs without a terminal, such as `claude -p`, are not offered for approval.
