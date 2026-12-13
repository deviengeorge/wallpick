<div align="center">

<img src="assets/wallpick.svg" width="80" alt="wallpick icon">

# wallpick

**A full screen wallpaper carousel for Linux.** Scroll, search, apply.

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

## Controls

| Action | Input |
|---|---|
| Browse | Mouse wheel, touchpad swipe, `←` `→`, `Tab` |
| All / Light / Dark | `↑` `↓` or click a tab |
| Search | Just type |
| Apply | `Enter` or click the selected card |
| Close | `Esc` or click outside |

## Wallpapers

1. Put images (`jpg`, `png`, `webp`) in `~/Pictures/wallpapers`, or set `WALL_DIR`.
2. Thumbnails are cached in `~/.cache/wallpick`.
3. Light or dark is detected from brightness. A folder named `light/` or `dark/` overrides it.

## Blurred background (optional)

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
rm -rf ~/.local/share/wallpick ~/.local/bin/wallpick ~/.config/quickshell/wallpick ~/.cache/wallpick
```

## Credits

Screenshot photos from [Unsplash](https://unsplash.com): Tobias Keller, simon, Intricate Explorer, Sven Pieren, Simon Lohmann, Gantavya Bhatt, Henry Chen, Zac Ong, Kevin Grieve.

## License

MIT
