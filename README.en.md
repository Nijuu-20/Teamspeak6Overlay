# Teamspeak6Overlay

**Voice activity and channel chat for TeamSpeak 6 on Windows** · [简体中文](README.md) · [Download installer](https://github.com/Nijuu-20/Teamspeak6Overlay/releases/latest/download/Teamspeak6Overlay-Setup.exe) · [Releases and checksums](https://github.com/Nijuu-20/Teamspeak6Overlay/releases/latest)

See who is talking, who just joined or left, and what your channel is saying. The desktop overlay passes clicks through to the game and leaves keyboard focus alone.

![Overlay settings with fictional names and messages](docs/overlay-en.png)

## Getting started

1. Use Windows 11 x64 with [TeamSpeak 6](https://www.teamspeak.com/en/downloads/) and the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). The SDK is only needed to build the project.
2. Run `Teamspeak6Overlay-Setup.exe`. Select **Start with TeamSpeak 6** to launch the overlay automatically. Releases are unsigned. Verify the SHA-256 digest on the release page.
3. Enable **Settings → Remote Apps** in TeamSpeak and approve **Teamspeak6Overlay**. The default endpoint is `127.0.0.1:5899`. Match any custom port under **Connection**.
4. Join a voice channel. Press **Ctrl + Shift + F7** to show an eight-second example, even if nobody is talking. Click the purple tray icon or press **Ctrl + Shift + F11** to open settings.

The installer and the language menu at the bottom right of settings offer Simplified Chinese, Traditional Chinese, English, German, Spanish, French, Brazilian Portuguese, Russian and Korean. The system option falls back to English for other locales.

## What appears

| Mode | Voice panel |
| --- | --- |
| **1 · Speakers** | Current speakers, including simultaneous speech, and five-second join and leave notices. The panel hides when quiet. |
| **2 · Everyone** | The roster stays visible. Quiet members default to 37% opacity, adjustable from 15% to 80%. Active speakers turn bright green. |

The roster wraps into columns. Speakers have priority when space runs out. Channel messages and join/leave notices have their own switches.

## Exclusive full screen

Choose an output under **Advanced**. Test it while the game has focus with **Ctrl + Shift + F7**. Compatibility depends on the game's rendering path, rules and support for other overlays.

| Output | How to use it |
| --- | --- |
| **Desktop** | Default. Works with windowed games, borderless full screen and modes that allow desktop composition. True exclusive full screen may hide ordinary topmost windows. |
| **RTSS** | For games that permit [RivaTuner Statistics Server](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/). Run RTSS, enable its OSD and use Raster 3D with the top-left origin. Choose RTSS, focus the game and preview. The host draws the voice and chat panels. |
| **Steam** | Choose Steam, copy the private local link and press **Shift + Tab** in a supported game. Paste the link in the Steam web browser, adjust its size, pin it and set opacity. Close the Steam overlay to return to play. |

**Start RTSS with the overlay** is optional and only active in RTSS mode. It starts the standard installation if needed. The app leaves RTSS running on exit and does not modify its profiles. RTSS is distributed separately.

For recognized games the app uses a free OSD slot, accounts for zoom and draws both panels with Windows fonts. If the host is missing, busy with other providers or does not recognize the foreground process, desktop output remains available. Older interfaces or unavailable image files fall back to text with limited character support. Check the result in your game, especially with other custom RTSS layouts.

**Full-screen verification** used RTSS 7.3.7, example data and a Direct3D 9 test scene. The swap chain reported [`Windowed = FALSE`](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent-parameters), 2560 × 1440 at 300 Hz. The rendered frames show [Everyone](docs/fullscreen-everyone.png) and [Speakers](docs/fullscreen-speakers.png) with a join notice, Chinese text and independent positions. Windows Fullscreen Optimizations may affect presentation. This result applies to the test scene.

Steam requires a client and game that permit local pages and [pinning the in-game browser](https://store.steampowered.com/news/posts/?enddate=1687195871&feed=mygames). The browser shows graphical panels. The host may draw a solid background. Closing the page restores desktop output after about three seconds. Resetting the link or switching to another output invalidates the old link. **Keep the link private.**

![Fine positioning and the optional pinned browser](docs/advanced-en.png)

An [older DirectDraw example](https://blog.csdn.net/pizi0475/article/details/6269884) requires control of the application's surfaces. [FlipToGDISurface](https://learn.microsoft.com/en-us/windows/win32/api/ddraw/nf-ddraw-idirectdraw7-fliptogdisurface) and clipping or a copy into the application's back buffer cannot give a separate WPF window control of another game's swap chain. [Microsoft explains the difference between exclusive full screen and Fullscreen Optimizations](https://devblogs.microsoft.com/directx/demystifying-full-screen-optimizations/).

Use only hosts permitted by your game. This app does not inject code, change game files or adjust anti-cheat settings. Each optional host has its own rendering mechanism.

## Fine positioning

Choose a monitor, scale, margin and separate corners for voice and chat under **Overlay**. Turn on **Advanced → Fine positioning** to drag the dashed boxes or edit signed offsets. X increases to the right and Y downwards. Press Enter to commit or Esc to cancel an edit. Up/down or the +/− buttons change the value by one unit. Hold Shift for ten. Limits are ±16384.

Desktop uses Windows logical pixels, RTSS uses render pixels with a fallback to the game client area, and Steam uses CSS pixels within the pinned browser. Move the pinned window using Steam. The app keeps panels in bounds and favors the voice position when resolving overlaps. Turning fine positioning off keeps your values. Reset offsets clears only the four offsets.

**Full screen only** checks whether the foreground window covers the selected display. Borderless games also qualify. This setting cannot identify the game's swap-chain mode.

## Controls

| Shortcut | Action |
| --- | --- |
| Ctrl + Shift + F7 | Preview with synthetic data for 8 seconds |
| Ctrl + Shift + F8 | Toggle visibility |
| Ctrl + Shift + F9 | Switch voice modes |
| Ctrl + Shift + F10 | Show up to 8 recent messages for 25 seconds or collapse them. This enables chat and the overlay. |
| Ctrl + Shift + F11 | Toggle settings |

Right-click the tray icon for common controls. Connection settings show hotkey conflicts and let you turn off global shortcuts.

## Chat and privacy

- Only messages from the joined server voice channel are shown. Private, server-wide, global and ambiguous messages are excluded. Select a connection manually when connected to multiple servers.
- Up to four recent messages stay visible for 4–60 seconds, 14 by default. The settings page holds up to 100 messages in memory, roughly 2048 characters each. Leaving a channel, disconnecting or disabling chat clears the history.
- The client documentation for TeamSpeak 6.0.0-beta5.3 does not specify a send-chat command. **Copy and open TS6** replaces your clipboard with the draft. Check the channel, paste and send in TeamSpeak yourself.
- The app checks the local TeamSpeak endpoint process before sending its key. TeamSpeak authorization and display credentials are independent and protected with Windows DPAPI for the current user. Only Steam mode opens a read-only HTTP listener on `127.0.0.1:58993`. Browser history may retain the link. Other local applications can read shared RTSS output.
- RTSS graphics temporarily store the current panels as a PNG under `%LOCALAPPDATA%\Teamspeak6Overlay\rtss`. It can include names and messages. The app deletes the file on replacement, hide or exit and cleans up leftovers on startup or uninstall. The shared slot may be visible in other RTSS-enabled applications. For sensitive channels, use Desktop or turn off chat.
- The overlay does not use your microphone or write chat logs. Settings live in `%LOCALAPPDATA%\Teamspeak6Overlay\settings.json`. Error diagnostics contain a timestamp, exception type and call stack.

## Installation and development

The per-user helper starts at Windows sign-in and waits for TeamSpeak 6. Quitting the client closes the overlay. Minimizing TeamSpeak to the tray keeps it running. Exiting the overlay for the session keeps it closed until the client restarts or you open it from the Start menu.

Run the installer again to update or uninstall. Upgrades from Channel HUD migrate saved settings and the encrypted key, retire matching shortcuts and keep the old program files. Uninstalling lets you keep or remove the app data.

Build on Windows x64 with PowerShell and a .NET 10 SDK. Use `-FetchSdk` to download a pinned, SHA-512-verified Microsoft SDK into the per-user build cache.

```powershell
.\build.ps1
.\build.ps1 -Live -Windows
.\build.ps1 -Install
```

The default build tests protocol parsing, a simulated RTSS memory map, HTTP access controls, translations, layouts and rendered windows. It produces an installer and ZIP under `dist`. The optional `-Live` flag uses a running, authorized TeamSpeak client. The optional `-Windows` flag briefly shows click-through windows on each display. `-Install` installs and verifies the payload. Screenshots use synthetic data. These tests do not certify any particular game's exclusive mode.

To test actual output, run RTSS and the installed overlay in RTSS mode. Choose one of the following opt-in commands. A separate Direct3D 9 process requests the eight-second demo and renders for about five seconds. Esc exits early. It counts colors in its own back buffer without recording the desktop or saving images. Drivers that discard the buffer after presentation may yield an inconclusive result.

```powershell
dotnet run --project tests -c Release -- --game-window
dotnet run --project tests -c Release -- --game-fullscreen
```

Independent community project. No affiliation with TeamSpeak, Valve or RTSS.
