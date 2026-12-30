# Claude Island

A Dynamic Island style pill for Windows that shows what your Claude Code sessions are doing. It starts in the bottom-right corner, expands on hover, and you can drag it anywhere. The interface text is in Malay.

## Features

- Every local session with its status, current action, elapsed time, plan progress and subagent count.
- Click a session card to open it in the Claude desktop app.
- A "TUNGGU KAU" (waiting for you) list: sessions whose last turn asked a question or is ready for review, including ones no longer running, with the question, sidebar section and age. The pill shows how many.
- Drag the pill to any spot or monitor. It remembers the position, and the list opens downwards when the pill is in the top half of the screen.
- Reopens itself if Windows display errors crash it.
- A finished session you `/compact` by hand leaves the list, and comes back when you send a new prompt. Automatic compaction does not hide anything.
- Render indicator for render commands and for `ffmpeg`, `aerender`, `blender` and `Adobe Media Encoder` processes.
- Optional notification cards from [Claude Notifier](https://github.com/yuix-ai/claude-notifier).
- Expand and collapse animation with directional motion blur, at your monitor's refresh rate (up to 120 fps).

| Colour | Meaning |
| --- | --- |
| Blue | Working |
| Purple | Rendering |
| Yellow | Waiting for your answer or approval |
| Green | Finished in the last 10 minutes |
| Grey | Idle |

## Install

Windows 10 or 11. The build uses the C# compiler that ships with Windows, so there is nothing to download.

```powershell
git clone https://github.com/yuix-ai/claude-island.git
cd claude-island
powershell -ExecutionPolicy Bypass -File build.ps1
.\ClaudeIsland.exe
```

Start with Windows: `.\autostart.ps1` (remove with `.\autostart.ps1 -Buang`). Install again if you move the folder.

## Use

- Hover to expand. Click the pill to keep it open, drag it to move it.
- Right-click to return to the bottom-right corner, toggle always on top and idle sessions, or close.
- `ClaudeIsland.exe --shot out.png` renders the interface to an image.
- `ClaudeIsland.exe --bench fps.txt` measures the animation frame rate.
- To count your own scripts as renders, list their names in `render-words.txt` next to the exe, one per line, then restart.

## Claude Notifier

Add this to `config.local.json` in Claude Notifier, pointing at the `inbox` folder next to `ClaudeIsland.exe`:

```json
{ "islandInbox": "C:/path/to/claude-island/inbox" }
```

While Island is running, notifications show up as cards inside it with the same sounds. When it is closed, the normal popup appears.

## How it reads data

Read-only, local files: `~/.claude/sessions/*.json` and `~/.claude/projects/*/<sessionId>.jsonl`. No hooks and no network. These formats are internal to Claude Code, so an update can change them; `src/Data.cs` is the place to adjust.

The waiting list also reads the Claude desktop app's `%APPDATA%\Claude\claude-code-sessions` files and the sidebar sections in `claude_desktop_config.json` (nothing else from that file is kept or shown). See `src/Asks.cs`.

## Limits

- Local sessions only. Cloud sessions are not listed.
- No render percentage, only elapsed time. Exports started inside the Premiere or After Effects interface are not detected.

This is a personal project and is not affiliated with Anthropic.

## License

MIT
