# One-click setup for Windows

For Linux, see [linux/](linux/README.md): `ArtOfWarOnline-Setup.sh`, one script for every glibc distribution.

`ArtOfWarOnline-Setup.exe` (Kenshi: Art Of War Online): one static .exe (about 1.5 MB, nothing to install to run it, no administrator rights) that checks what the
war table needs and installs it all. Ink-and-vermilion window, "powered by Meitou" seal; English, or Spanish on a Spanish Windows.

![before](assets/screenshot-start.png) ![after](assets/screenshot-done.png)

*(Screenshots from Wine with stand-in fonts; Windows draws Palatino Linotype and KaiTi, or SimSun where KaiTi is missing.)*

| Step | What it does |
|---|---|
| Windows | Windows 10 or 11, 64-bit; warns under 3 GB free |
| Kenshi | Steam (every library in `libraryfolders.vdf`, any disk), GOG (registry), any uninstall entry named Kenshi, usual folders; otherwise asks for the folder. `kenshi_x64.exe` or `kenshi_GOG_x64.exe` |
| Graphics | Loads `vulkan-1.dll` and asks for a Vulkan 1.2 GPU (Meitou draws with Vulkan). A driver can't be installed for the player, so it only warns |
| Meitou | Newest full release of `VlcekM/MeitouClient` (`v<version>`, never nightlies or `launcher-v*`) with `Meitou-<version>-win-x64.zip`; checks GitHub's sha256 digest; unpacks the top folder to `meitou\<version>\`, writes `meitou\current.json` and `meitou.local.json` (`kenshiPath`) |
| .NET | Reads the build's `*.runtimeconfig.json`: today's Meitou is self-contained, so nothing to install. If a build ever needs a shared runtime, downloads it from Microsoft (`aka.ms/dotnet/<x.y>/…-win-x64.exe`) and installs it quietly (one UAC prompt) |
| War table client | Newest `client-v<version>` release of voxgabrieli42/AOW_2.0 with `ArtOfWarOnline-<version>-win-x64.zip` (one top folder with `ArtOfWarOnline.exe`) into `client\`; if there is none yet, a copy bundled in the .exe (build.sh's second argument); else installs Meitou only and says so. `client-settings.json` is kept |
| Shortcuts | Start menu folder "Kenshi - Art Of War Online" (play, uninstall), desktop, and an entry in Windows' Installed apps |

Everything goes in `%LOCALAPPDATA%\ArtOfWarOnline\` (same layout as client/desktop's updater, which takes over Meitou updates
after this). Kenshi's own folder is never written to. Running it again updates what is out of date and changes nothing else.
The client later keeps the server's mods beside it, in `%LOCALAPPDATA%\ArtOfWarOnline-Game\`, which holds links to Kenshi's own folders. Uninstalling removes
both without going through those links.
From version 0.2.0 on the client also updates itself ([docs/platform/CLIENT.md](../../docs/platform/CLIENT.md#updates-of-the-client-itself)).

Command line: `--silent [--kenshi <folder>] [--no-launch]`, `--uninstall [--silent]`.

## Build and test (Linux)

```bash
sudo apt install g++-mingw-w64-x86-64 wine64 imagemagick zip   # use the posix thread model:
sudo update-alternatives --set x86_64-w64-mingw32-g++ /usr/bin/x86_64-w64-mingw32-g++-posix
sudo update-alternatives --set x86_64-w64-mingw32-gcc /usr/bin/x86_64-w64-mingw32-gcc-posix
client/setup/build.sh [out.exe] [client zip to bundle]
client/setup/test.sh [out.exe]   # 18 checks under Wine against a local imitation of GitHub and Steam
```

Not signed: SmartScreen will show "Windows protected your PC" (More info → Run anyway) until the .exe is signed with a code-signing
certificate. Third party: miniz 3.0.2 (MIT, `third_party/miniz/LICENSE`).

Published as `ArtOfWarOnline-Setup.exe` (no version in the name) on the client release, so `/releases/latest/download/ArtOfWarOnline-Setup.exe` is the download link.
