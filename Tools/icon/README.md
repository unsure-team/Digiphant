# DigiPhant app icon

`DigiPhantIcon.svg` is the source (original artwork, 824 px rounded body on the 1024 px macOS icon grid).
`Assets/StudentWork/Icon/DigiPhantIcon.png` is the 1024 × 1024 render that Unity uses as the default player
icon. `StandaloneMacBuild` assigns it before each macOS build if no icon is set.

Re-render after editing the SVG (Google Chrome, transparent background), from the project root:

```sh
"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless --hide-scrollbars \
  --default-background-color=00000000 --window-size=1024,1024 \
  --screenshot="$PWD/Assets/StudentWork/Icon/DigiPhantIcon.png" "file://$PWD/Tools/icon/DigiPhantIcon.svg"
```
