# One-command setup for Linux

`ArtOfWarOnline-Setup.sh`: one POSIX shell script (about 34 KB, the icon inside) that checks what Kenshi: Art Of War Online needs
and installs it. Same layout as the Windows setup and the client's updater, in `~/.local/share/ArtOfWarOnline/`.

```sh
sh -c "$(curl -fsSL https://github.com/voxgabrieli42/AOW_2.0/releases/latest/download/ArtOfWarOnline-Setup.sh)"
# or, downloaded:  sh ArtOfWarOnline-Setup.sh [--yes] [--kenshi <folder>] [--client-zip <zip>] [--no-packages] [--no-launch] [--uninstall]
```

| Step | What it does |
|---|---|
| System | x86-64, glibc 2.34+ (Meitou's own libraries need it: Ubuntu 22.04, Debian 12, Fedora 35, RHEL/Rocky 9, openSUSE Leap 15.6, Arch, Tumbleweed and newer). musl systems (Alpine, Void musl) are refused with a hint (distrobox). Finds curl or wget, sha256sum, and unzip, bsdtar or python3 to unpack |
| Kenshi | Steam native, Flatpak and Snap, every library in `libraryfolders.vdf`; Heroic (GOG); Lutris/`~/Games`; else asks (terminal, zenity or kdialog). Kenshi stays the Windows build Steam installs through Proton: Meitou reads its data, it does not run it |
| Meitou | Newest full `v<version>` release of VlcekM/MeitouClient with `Meitou-<version>-linux-x64.zip` (native Linux, Vulkan), sha256 checked, into `meitou/<version>/`; `meitou/current.json` and `meitou.local.json` (`kenshiPath`); keeps the two newest |
| Client | Newest `client-v<version>` of this repo with `ArtOfWarOnline-<version>-linux-x64.zip` into `client/`, or `--client-zip` |
| Libraries | `ldd` on the client and Meitou's libraries, plus the Vulkan loader and a Vulkan driver (Mesa for AMD/Intel; NVIDIA's own driver is pointed to). Installs what is missing with apt (t64 names on Ubuntu 24.04/Debian 13), dnf/yum, zypper, pacman or xbps after asking, through sudo, doas or pkexec; on NixOS it prints what to add. No ICU: Meitou runs with invariant culture. Restricted user namespaces (Ubuntu 24.04 AppArmor): the client starts with `--no-sandbox` |
| Shortcuts | Menu entry `art-of-war-online.desktop` (also the `artofwar://` handler), desktop icon, `~/.local/bin/artofwar-online`, `uninstall.sh` |

Kenshi's folder is never written to. Running it again updates what is out of date and changes nothing else.
The client later keeps the server's mods beside its own folder, in `ArtOfWarOnline-Game`, which holds links to Kenshi's folders. `uninstall.sh` removes both, and
only the links of those.
From version 0.2.0 on the client also updates itself ([docs/platform/CLIENT.md](../../../docs/platform/CLIENT.md#updates-of-the-client-itself)).

## Build and test

```sh
client/setup/linux/build.sh dist/ArtOfWarOnline-Setup.sh          # setup.sh.in + icon.png -> one file
client/setup/linux/test.sh <Meitou-…-linux-x64.zip> <ArtOfWarOnline-…-linux-x64.zip>          # 14 checks in a throwaway HOME
client/setup/linux/test-distros.sh <Meitou-…-linux-x64.zip> <ArtOfWarOnline-…-linux-x64.zip>  # Docker: Ubuntu 24.04/22.04 (real installs), Debian 12, Fedora 41, Rocky 9, Arch, openSUSE Tumbleweed/Leap 15.6, Alpine
```
