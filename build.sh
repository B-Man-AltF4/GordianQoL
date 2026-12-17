#!/usr/bin/env bash
# Build GordianQoL.dll with Mono's C# compiler against the installed game.
#   ./build.sh            build only
#   ./build.sh check      build, then test-apply every feature to each game copy found (see below)
#   ./build.sh install    build and copy into BepInEx/plugins of each game copy found that has BepInEx
#   ./build.sh release    build, then package the ready-to-copy download zips (with BepInEx)
#                         into release/<version>/ (needs python3; downloads BepInEx once)
#
# One DLL serves every PC version of the game (GOG and Steam builds; Windows, and Linux through
# Proton/Wine). It compiles against GQ_DIR (default: two folders up, i.e. the game folder this
# repository sits in). "check" and "install" work on every copy of the game they find: GQ_DIR,
# the Steam copy in each Steam library, and any extra folders listed in GQ_DIRS (':'-separated).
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
  -r:"$managed/UnityEngine.UI.dll" -r:"$managed/UnityEngine.UIModule.dll" -r:"$managed/Unity.TextMeshPro.dll" \
  -r:"$managed/UnityEngine.IMGUIModule.dll" -r:"$managed/UnityEngine.TextRenderingModule.dll" -r:"$managed/UnityEngine.InputLegacyModule.dll" \
  "$here"/*.cs
echo "built $out/GordianQoL.dll"

# Every Gordian Quest folder on this machine, one per line, without duplicates.
find_games() {
  local -a dirs=("$game")
  local extra steam lib
  if [[ -n "${GQ_DIRS:-}" ]]; then
    IFS=':' read -r -a extra <<< "$GQ_DIRS"
    dirs+=("${extra[@]}")
  fi
  for steam in "$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam"; do
    [[ -f "$steam/steamapps/libraryfolders.vdf" ]] || continue
    while IFS= read -r lib; do
      dirs+=("$lib/steamapps/common/GordianQuest")
    done < <(sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$steam/steamapps/libraryfolders.vdf")
  done
  local d
  for d in "${dirs[@]}"; do
    [[ -f "$d/GordianQuest.exe" && -f "$d/GordianQuest_Data/Managed/Assembly-CSharp.dll" ]] && realpath "$d"
  done | awk '!seen[$0]++'
}

# The game's version line, read from its data files (e.g. "Build 1.4.3 (2023-09-15 | Steam/default) 2030").
game_version() {
  local v
  v="$(cat "$1/GordianQuest_Data/"*.assets 2>/dev/null | grep -a -m1 -oE 'Build [0-9]+\.[0-9]+\.[0-9]+ \([^)]*\)' || true)"
  echo "${v:-unknown version}"
}

case "${1:-}" in
  check)
    # Plain Mono can't use the game's own mscorlib/System* (Unity's Windows builds), so give it
    # only the game's and Unity's DLLs, linked into a scratch folder.
    tmp="$(mktemp -d)"
    trap 'rm -rf "$tmp"' EXIT
    csc -nologo -out:"$tmp/PatchCheck.exe" -r:"$core/BepInEx.dll" -r:"$core/0Harmony.dll" "$here/tools/PatchCheck.cs"
    failed=0
    while IFS= read -r g; do
      echo
      echo "== $g"
      echo "   $(game_version "$g")"
      refs="$tmp/refs"; rm -rf "$refs"; mkdir -p "$refs" "$tmp/cfg"
      for f in "$g/GordianQuest_Data/Managed/"*.dll; do
        case "$(basename "$f")" in
          mscorlib.dll|System.dll|System.*.dll|netstandard.dll|Mono.*.dll|Microsoft.*.dll) ;;
          *) ln -s "$f" "$refs/" ;;
        esac
      done
      gcore="$g/BepInEx/core"; [[ -f "$gcore/0Harmony.dll" ]] || gcore="$core"
      set +e
      MONO_PATH="$refs:$gcore" mono "$tmp/PatchCheck.exe" "$out/GordianQoL.dll" "$tmp/cfg" > "$tmp/log" 2>&1
      rc=$?
      set -e
      # Plain Mono prints noise about Unity's engine calls; keep only the results.
      if grep -qE '^(ALL OK|[0-9]+ FAILED)' "$tmp/log"; then
        grep -E '^(OK|FAIL|ALL OK|[0-9]+ FAILED)' "$tmp/log" | sed 's/^/   /'
      else
        echo "   PatchCheck didn't finish:"; tail -n 20 "$tmp/log" | sed 's/^/   /'
        rc=1
      fi
      [[ $rc -eq 0 ]] || failed=1
    done < <(find_games)
    exit $failed
    ;;
  install)
    # Never overwrite the DLL in place: a running game reads it straight from the file,
    # and changing those bytes under it crashes the game. Write a new file and rename it
    # over the old one instead. A running game keeps the old copy; the next launch uses
    # the new one.
    while IFS= read -r g; do
      if [[ ! -d "$g/BepInEx/core" ]]; then
        echo "skipped $g (BepInEx isn't installed there)"
        continue
      fi
      mkdir -p "$g/BepInEx/plugins"
      dest="$g/BepInEx/plugins/GordianQoL.dll"
      cp "$out/GordianQoL.dll" "$dest.new"
      mv -f "$dest.new" "$dest"
      echo "installed to $g/BepInEx/plugins/  ($(game_version "$g"))"
    done < <(find_games)
    if pgrep -f '[G]ordianQuest\.exe' >/dev/null 2>&1; then
      echo "note: the game is running; it keeps the old version until you restart it."
    fi
    ;;
  release)
    version="$(grep -oP 'public const string Version = "\K[^"]+' "$here/GordianQoL.cs")"
    python3 -I "$here/package.py" "$out/GordianQoL.dll" "$version" "$here/release/$version" "$here/release/cache"
    ;;
  "") ;;
  *)
    echo "unknown command: $1 (use check, install or release)" >&2
    exit 2
    ;;
esac
