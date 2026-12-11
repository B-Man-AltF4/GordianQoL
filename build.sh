#!/usr/bin/env bash
# Build GordianQoL.dll with Mono's C# compiler against the installed game.
#   ./build.sh            build only
#   ./build.sh install    build and copy into the game's BepInEx/plugins folder
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
game="${GQ_DIR:-$here/../..}"
managed="$game/GordianQuest_Data/Managed"
core="$game/BepInEx/core"
out="$here/bin"
mkdir -p "$out"

# -deterministic: the same source, compiler and game files always give a byte-identical
# DLL, so anyone can rebuild a release and compare its SHA-256 with the published one.
csc -nologo -target:library -optimize+ -deterministic -langversion:7.3 -nostdlib \
  -out:"$out/GordianQoL.dll" \
  -r:"$managed/mscorlib.dll" -r:"$managed/netstandard.dll" -r:"$managed/System.dll" -r:"$managed/System.Core.dll" \
  -r:"$core/BepInEx.dll" -r:"$core/0Harmony.dll" \
  -r:"$managed/Assembly-CSharp.dll" -r:"$managed/UnityEngine.dll" -r:"$managed/UnityEngine.CoreModule.dll" \
  -r:"$managed/UnityEngine.UI.dll" -r:"$managed/Unity.TextMeshPro.dll" \
  -r:"$managed/UnityEngine.IMGUIModule.dll" -r:"$managed/UnityEngine.TextRenderingModule.dll" -r:"$managed/UnityEngine.InputLegacyModule.dll" \
  "$here"/*.cs
echo "built $out/GordianQoL.dll"

if [[ "${1:-}" == "install" ]]; then
  # Never overwrite the DLL in place: a running game reads it straight from the file,
  # and changing those bytes under it crashes the game. Write a new file and rename it
  # over the old one instead. A running game keeps the old copy; the next launch uses
  # the new one.
  dest="$game/BepInEx/plugins/GordianQoL.dll"
  cp "$out/GordianQoL.dll" "$dest.new"
  mv -f "$dest.new" "$dest"
  echo "installed to $game/BepInEx/plugins/"
  if pgrep -f 'GordianQuest\.exe' >/dev/null 2>&1; then
    echo "note: the game is running; it keeps the old version until you restart it."
  fi
fi
