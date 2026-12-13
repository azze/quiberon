#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
temporary="$(mktemp -d)"
trap 'rm -rf "$temporary"' EXIT
archive="${1:-$temporary/Terrain3D.zip}"
if [[ $# -eq 0 ]]; then
    curl -fL 'https://github.com/TokisanGames/Terrain3D/releases/download/v1.1.0-stable/Terrain3D_v1.1.0-stable.zip' -o "$archive"
fi
printf '%s  %s\n' '51b78bc758f5759cbc8eaaab14e5cf4e8661717e265fdd760f5abf945f15b243' "$archive" | sha256sum -c -
unzip -o "$archive" 'addons/terrain_3d/terrain.gdextension*' 'addons/terrain_3d/bin/libterrain.linux.*.x86_64.so' 'addons/terrain_3d/icons/terrain3d.svg' 'addons/terrain_3d/LICENSE.txt' -d "$root/godot"
