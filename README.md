# Üstte

Üstte is a portable Windows x64 utility for keeping windows on top, adjusting opacity, passing clicks through and keeping a screenshot visible as a reference.

[Download Üstte for Windows](https://github.com/Dogup/Ustte/releases/latest)

Extract the ZIP and run Ustte.exe. Installation and administrator privileges are not required. The executable is unsigned and Windows may display a warning.

## Getting started

Choose Select window, then click a window or drag the button onto it. Adjust its opacity and enable Click-through if you want mouse clicks to reach the application underneath.

Press Ctrl+Alt+F6 to capture the screen under the pointer. The reference image appears above other windows without taking focus. Use Capture settings to change the shortcut, opacity and source, or move and resize the image.

| Shortcut | Action |
| --- | --- |
| Ctrl+Alt+Space | Select a window |
| Ctrl+Alt+F6 | Capture a reference image, by default |
| Ctrl+Alt+F7 | Show the panel |
| Ctrl+Alt+F8 | Pin or unpin the foreground window |
| Ctrl+Alt+F9 | Toggle click-through for the selected pinned window |
| Ctrl+Alt+F10 | Unpin all and show the panel |
| Ctrl+Alt+F11 | Unpin the window under the pointer |

Captures remain in memory and are not saved to disk or sent over a network. Capture settings are stored in %LOCALAPPDATA%\Ustte\capture-v1.txt. A reference image can appear in screen sharing. Protected content and exclusive fullscreen games may prevent capture or overlays. Borderless windowed mode may work better.

## Build

Build on Windows x64 with the .NET Framework 4.x C# compiler and PowerShell. Run ./build.ps1 to create Ustte.exe. Use -Unbranded to build with the Windows application icon when the original assets are unavailable. Use -Tests to build the separate test executable.

## License

[MIT](LICENSE).
