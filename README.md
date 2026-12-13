<div align="center">

<img src="docs/banner.png" width="100%" alt="wallpick: scroll, search and apply your wallpaper on Linux and Windows">

**A full screen wallpaper carousel for Linux and Windows.** Scroll, search, apply.

Built with [Quickshell](https://quickshell.org). Works with Hyprland, Sway, Niri, river, KDE Plasma and other layer-shell desktops.

<img src="docs/screenshot.png" width="100%" alt="wallpick showing a slanted carousel of wallpapers with search and All, Light and Dark tabs">

</div>

## Install

```bash
curl -fsSL https://raw.githubusercontent.com/deviengeorge/wallpick/main/install.sh | bash
```

The installer adds Quickshell and libvips with your package manager (asks for your password). Set `WALLPICK_NO_DEPS=1` to skip that.

Then bind a key to it:

```ini
# hyprland.conf
bind = ALT, W, exec, ~/.local/bin/wallpick
```

```lua
-- hyprland.lua
hl.bind("ALT + W", hl.dsp.exec_cmd(os.getenv("HOME") .. "/.local/bin/wallpick"))
```

## Windows 10 and 11

A native WinUI 3 version lives in [`windows/`](windows): same carousel, plus a tray icon and a settings window.

<img src="docs/windows.png" width="100%" alt="wallpick on Windows showing the wallpaper carousel">

```powershell
irm https://raw.githubusercontent.com/deviengeorge/wallpick/main/windows/install.ps1 | iex
```

Put images in `Pictures\wallpapers`, then press `Alt` + `W`. Shortcut, folder and look are in the tray icon's **Settings**. Keys are the same as below.
To remove it: exit from the tray, then delete `%LOCALAPPDATA%\Programs\wallpick` and `%APPDATA%\wallpick`.

## Controls

| Action | Input |
|---|---|
| Browse | Mouse wheel, touchpad swipe, `←` `→`, `Tab` |
| All / Light / Dark / Favorites | `↑` `↓` or click a tab |
| Search | Just type |
| Apply to all screens | `Enter` or click the selected card |
| Apply to this screen only | `Shift` + `Enter` or `Shift` + click |
| Favorite | `Ctrl` + `F` |
| Random | `Ctrl` + `R` |
| Close | `Esc` or click outside |

## Wallpapers

1. Put images (`jpg`, `png`, `webp`) in `~/Pictures/wallpapers`, or set `WALL_DIR`.
2. Thumbnails are cached in `~/.cache/wallpick`.
3. Light or dark is detected from brightness. A folder named `light/` or `dark/` overrides it.

## Settings

`~/.config/wallpick/config`, applied as soon as you save:

```ini
# Look
card_width = 620        # selected card, px
strip_width = 140       # other cards, px
height = 0.56           # share of the screen
slant = -0.1            # 0 = straight cards
radius = 14             # corner radius
accent = auto           # auto = from the selected wallpaper, or a color like #cba6f7

# Background
background = wallpaper  # wallpaper = blurred preview, desktop = see-through
blur = 0.8              # 0 to 1
dim = 0.5               # 0 to 1

# Animation
speed = 1.0             # 2 = twice as fast
slide_in = true
zoom = true             # slow zoom on the selected card

# Show or hide
show_tabs = true
show_search = true      # typing still searches when hidden
show_hints = true
```

## Blur your real desktop instead (optional)

Set `background = desktop`, then let your compositor do the blur. On Hyprland:

```lua
hl.layer_rule({ match = { namespace = "wallpick" }, blur = true })
hl.layer_rule({ match = { namespace = "wallpick" }, no_anim = true })
```

## Sets wallpapers with

The first one that is running or installed: Noctalia, awww, swww, hyprpaper, Sway, KDE Plasma, feh (X11), swaybg.

Anything else:

```bash
export WALLPICK_SET="my-wallpaper-command --flag"   # the file path is added at the end
```

## Needs

1. A desktop with layer-shell support, or X11. **GNOME on Wayland is not supported.**
2. `quickshell` ([install guide](https://quickshell.org/docs/guide/install-setup/); Debian and Ubuntu may need to build it)
3. `libvips` or ImageMagick

## Uninstall

```bash
rm -rf ~/.local/share/wallpick ~/.local/bin/wallpick ~/.config/quickshell/wallpick ~/.cache/wallpick ~/.config/wallpick
```

## Credits

Screenshot photos from [Unsplash](https://unsplash.com): Tobias Keller, simon, Intricate Explorer, Sven Pieren, Simon Lohmann, Gantavya Bhatt, Henry Chen, Zac Ong, Kevin Grieve.

## License

MIT
