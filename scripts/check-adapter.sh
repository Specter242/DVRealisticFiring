#!/usr/bin/env bash
# Run the sim adapter's compatibility checks against the installed game's
# assemblies under Mono. Unity's native side is not needed.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
dv="${DV_INSTALL_DIR:-$HOME/.local/share/Steam/steamapps/common/Derail Valley}"
project="$repo/tools/RealisticFiring.AdapterCheck"
stack="$repo/tools/RealisticStackEffects.AdapterCheck"
chuffs="$repo/tools/RealisticChuffs.AdapterCheck"

command -v mono >/dev/null || { echo "mono is required" >&2; exit 1; }
# Fail on a failed build or any compiler warning; never run a stale checker.
checks=("$project/RealisticFiring.AdapterCheck.csproj" "$stack/RealisticStackEffects.AdapterCheck.csproj")
# Realistic Firing's public source carries the chuffs' shared code but not
# Realistic Chuffs itself.
[[ -d "$chuffs" ]] && checks+=("$chuffs/RealisticChuffs.AdapterCheck.csproj")
for csproj in "${checks[@]}"; do
    if ! build="$(dotnet build "$csproj" -c Release -p:DvInstallDir="$dv" -nologo 2>&1)"; then
        grep -E "error" <<<"$build" | sort -u >&2
        echo "adapter check build failed" >&2
        exit 1
    fi
    if grep -q -E "warning CS" <<<"$build"; then
        grep -E "warning CS" <<<"$build" | sort -u >&2
        exit 1
    fi
done
# Optional Multiplayer, Skin Manager, DV Seasons, Comms Tablet, and Career Manager API checks load their
# installed assemblies and dependencies in place, never copying third-party
# mod binaries into a package; missing ones are skipped. Further assemblies
# (another copy of Skin Manager, say) can be given as arguments.
status=0
mono "$project/bin/Release/net48/RealisticFiring.AdapterCheck.exe" \
    "$dv/Mods/Multiplayer/Multiplayer.dll" "$dv/Mods/SkinManagerMod/SkinManagerMod.dll" \
    "$dv/Mods/DVSeasons/DVSeasons.dll" "$dv/Mods/CommsTablet/CommsTablet.dll" \
    "$dv/Mods/CareerManagerAPI/CareerManagerAPI.dll" "$@" || status=$?
# Realistic Stack Effects' reading of the stock firebox and exhaust.
mono "$stack/bin/Release/net48/RealisticStackEffects.AdapterCheck.exe" || status=$?
# Realistic Chuffs' reading of the game's chuffs and stock engine, and the
# Multiplayer mod's API in place where it is installed.
if [[ -d "$chuffs" ]]; then
    mono "$chuffs/bin/Release/net48/RealisticChuffs.AdapterCheck.exe" "$dv/Mods/Multiplayer/MultiplayerAPI.dll" || status=$?
fi
exit "$status"
