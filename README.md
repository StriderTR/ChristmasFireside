# Christmas Fireside

A cozy, animated pixel-art Christmas scene for Windows.

The fire roars, candles flicker, the tree lights blink, snow falls outside the window and music box carols play. The mantel clock shows your PC's time. It was inspired by the Christmas demos of years past, including the 1988 Sierra Christmas card and our own [XMAS 99 Demo](https://github.com/StriderTR/XMAS99) for the TI-99/4A.

<p align="center"><img src="screenshot.png" alt="Christmas Fireside on Christmas Eve"></p>

## Download

**[Get the latest release](https://github.com/StriderTR/ChristmasFireside/releases/latest)**

Please see the PDF manual for detailed instructions.

## Requirements

- Windows 10 (it should also run on Windows 11, which has not been tested)
- .NET Framework 4, which is already part of Windows 10

## Build

No Visual Studio or other tools are needed. Windows includes the C# compiler.

1. Download `ChristmasFireside-Source.zip` and extract everything, keeping the `art` folder.
2. Double-click `Build.bat` and wait for **Success**.
3. Double-click `ChristmasFireside.exe`.

## Keys

| Key | Action |
|---|---|
| F11 or double-click | Full screen on / off |
| Esc | Close help or leave full screen |
| M | Music on / off |
| N | Next carol |
| C | Clock tick and chime on / off |
| F | Fire crackle on / off |
| B | Hear the clock chime |
| S | Send Santa past the window |
| P | Call the mouse out |
| E / D | Preview Christmas Eve / Christmas Day |
| 0 | Return to today |
| H or F1 | Help |

Right-click for a menu.

## Watch the calendar

- **Christmas Eve:** milk and cookies, full stockings, and Santa flies past.
- **Christmas Day:** the presents are opened, the mouse enjoys his cheese and the cat chases a ball of yarn around the room.
- **Other days:** steaming hot cocoa, and a mouse who visits now and then.

## Files

| File | Contents |
|---|---|
| `Program.cs` | Window, keys, menu, calendar and settings |
| `Scene.cs` | Drawing and animation |
| `Audio.cs` | Sound effects, music box and mixer |
| `Songs.cs` | The notes of the five carols |
| `art/`, `app.ico` | Pictures and icon |
| `Build.bat` | Builds the program |

## Credits

Created by **The Classic Geek** using Claude (Claude Sonnet 5.5), 2026.

The carols are traditional tunes: Silent Night, Jingle Bells, Deck the Halls, O Christmas Tree and Joy to the World.

Visit [The Classic Geek blog](https://theclassicgeek.blogspot.com) and the [Software Repository](https://stridertr.github.io/ClassicGeekSoftware/).

## License

100% free and open source, released into the public domain under the Unlicense (see `LICENSE`). Credit is appreciated but not required.
