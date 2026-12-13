#!/usr/bin/env bash
# bash <(curl -fsSL https://raw.githubusercontent.com/deviengeorge/wallpick/main/install.sh)
set -euo pipefail
DIR="$HOME/.local/share/wallpick"
CONF="$HOME/.config/quickshell/wallpick"

for c in qs noctalia vipsthumbnail; do
  command -v "$c" >/dev/null || echo "Missing: $c (see the README, Needs)"
done

if [ -d "$DIR/.git" ]; then git -C "$DIR" pull -q --ff-only
else git clone -q --depth 1 https://github.com/deviengeorge/wallpick.git "$DIR"; fi

mkdir -p "$HOME/.local/bin" "$CONF"
ln -sf "$DIR/wallpick" "$HOME/.local/bin/wallpick"
ln -sf "$DIR/shell.qml" "$CONF/shell.qml"

command -v vipsthumbnail >/dev/null && "$HOME/.local/bin/wallpick" --index

echo "Installed. Bind a key to: $HOME/.local/bin/wallpick"
echo "Try it now: wallpick"
