#!/usr/bin/env bash
# curl -fsSL https://raw.githubusercontent.com/deviengeorge/wallpick/main/install.sh | bash
#   WALLPICK_NO_DEPS=1   skip installing packages
set -euo pipefail

root() { if [ "$(id -u)" = 0 ]; then "$@"; else sudo "$@"; fi; }
has() { command -v "$1" >/dev/null; }

# $1 = package name
pkg() {
  if has pacman; then root pacman -S --needed --noconfirm "$1"
  elif has dnf; then
    [ "$1" != quickshell ] || root dnf copr enable -y errornointernet/quickshell
    root dnf install -y "$1"
  elif has apt-get; then root apt-get install -y "$1"
  elif has zypper; then root zypper install -y "$1"
  elif has xbps-install; then root xbps-install -y "$1"
  elif has apk; then root apk add "$1"
  elif has nix; then nix profile install "nixpkgs#$1"
  else return 1; fi
}

main() { # wrapped so `curl | bash` reads the whole script before running it
  local dir="$HOME/.local/share/wallpick" conf="$HOME/.config/quickshell/wallpick"

  if [ -z "${WALLPICK_NO_DEPS:-}" ]; then
    has git || pkg git
    has qs || pkg quickshell ||
      echo "Could not install Quickshell. See https://quickshell.org/docs/guide/install-setup/"
    if ! has vipsthumbnail && ! has magick && ! has convert; then
      local vips=libvips
      if has apt-get; then vips=libvips-tools
      elif has dnf || has zypper; then vips=vips-tools
      elif has xbps-install || has apk || has nix; then vips=vips; fi
      pkg "$vips" || echo "Could not install libvips. Install it or ImageMagick."
    fi
  fi

  if [ -d "$dir/.git" ]; then git -C "$dir" pull -q --ff-only
  else git clone -q --depth 1 https://github.com/deviengeorge/wallpick.git "$dir"; fi

  mkdir -p "$HOME/.local/bin" "$conf"
  ln -sf "$dir/wallpick" "$HOME/.local/bin/wallpick"
  ln -sf "$dir/shell.qml" "$conf/shell.qml"
  mkdir -p "$HOME/.config/wallpick"
  [ -f "$HOME/.config/wallpick/config" ] || cp "$dir/config.example" "$HOME/.config/wallpick/config"

  "$HOME/.local/bin/wallpick" --index || true
  qs -p "$conf" kill >/dev/null 2>&1 || true # an update takes effect on the next open
  echo "Installed. Bind a key to: $HOME/.local/bin/wallpick"
}
main
