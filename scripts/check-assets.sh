#!/usr/bin/env bash
# Exercise production effects loading through Unity's native scene and asset
# cleanup. Uses an isolated headless editor, never the running game. Checks
# Realistic Firing's loader against its bundle, then Realistic Stack Effects'
# against its bundle when there is one, then the firing manual's: each the
# last built in fx/build unless another is given, so the check covers what
# packaging ships and not whatever an older install holds.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if [[ -f "$repo/scripts/queue-unity.sh" ]]; then source "$repo/scripts/queue-unity.sh"; fi
unity="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/2019.4.40f1/Editor/Unity}"
bundle="${1:-$repo/fx/build/realisticfiring_fx}"
stack="${2:-$repo/fx/build/realisticstackeffects_fx}"
manual="${3:-$repo/fx/build/realisticfiring_manual}"
manual_only=0
if [[ "${1:-}" == --manual-only ]]; then
    manual_only=1
    manual="${2:-$repo/fx/build/realisticfiring_manual}"
    bundle="$repo/fx/build/realisticfiring_fx"
    [[ -f "$manual" ]] || { echo "Manual bundle not found: $manual" >&2; exit 1; }
fi

[[ -x "$unity" ]] || { echo "Unity 2019.4.40f1 not found at $unity" >&2; exit 1; }
[[ -f "$bundle" ]] || { echo "Effects bundle not found at $bundle" >&2; exit 1; }
[[ "$(basename "$bundle")" == realisticfiring_fx ]] || { echo "Expected a realisticfiring_fx bundle" >&2; exit 1; }

# check <loader source> <check source> <check class> <bundle> <log> [more sources...]
check() {
    local loader="$1" source="$2" method="$3" fx log="$5" project
    fx="$(realpath "$4")"
    project="$(mktemp -d /tmp/rf-asset-check-XXXXXX)"
    mkdir -p "$project/Assets" "$project/Packages" "$project/ProjectSettings" "$(dirname "$log")"
    # The oil cab check also exercises disabled grab colliders. Only the
    # temporary check project needs Unity physics.
    python3 -I - "$repo/fx/RealisticFiringFX/Packages/manifest.json" "$project/Packages/manifest.json" <<'PYTHON'
import json, pathlib, sys
manifest = json.loads(pathlib.Path(sys.argv[1]).read_text())
manifest["dependencies"]["com.unity.modules.physics"] = "1.0.0"
pathlib.Path(sys.argv[2]).write_text(json.dumps(manifest))
PYTHON
    cp "$repo/fx/RealisticFiringFX/ProjectSettings/ProjectVersion.txt" "$project/ProjectSettings/ProjectVersion.txt"
    cp "$loader" "$source" "$project/Assets/"
    if [[ $# -gt 5 ]]; then cp "${@:6}" "$project/Assets/"; fi
    if ! DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 timeout 180 "$unity" -batchmode -nographics -projectPath "$project" \
            -executeMethod "$method" -fxBundle "$fx" -logFile "$log"; then
        rm -rf "${project:?}"
        tail -45 "$log" >&2
        exit 1
    fi
    rm -rf "${project:?}"
    rg 'ASSET CHECK PASS:|ALL ASSET LIFETIME CHECKS PASSED' "$log"
    rg -q 'ALL ASSET LIFETIME CHECKS PASSED' "$log"
}

if [[ "$manual_only" == 0 ]]; then
check "$repo/src/RealisticFiring/Visuals/PlumeAssets.cs" "$repo/tools/RealisticFiring.AssetCheck/AssetLifetimeCheck.cs" \
    AssetLifetimeCheck.Run "$bundle" "$repo/fx/build/asset-check.log" "$repo/src/RealisticFiring/Visuals/CoalCabControls.cs"
if [[ -f "$stack" ]]; then
    [[ "$(basename "$stack")" == realisticstackeffects_fx ]] || { echo "Expected a realisticstackeffects_fx bundle" >&2; exit 1; }
    check "$repo/src/RealisticStackEffects/StackAssets.cs" "$repo/tools/RealisticStackEffects.AssetCheck/StackAssetsCheck.cs" \
        StackAssetsCheck.Run "$stack" "$repo/fx/build/stack-asset-check.log"
else
    echo "No Realistic Stack Effects bundle at $stack; its loader was not checked" >&2
fi

fi

if [[ -f "$manual" ]]; then
    check "$repo/src/RealisticFiring/Items/BookletAssets.cs" "$repo/tools/RealisticFiring.AssetCheck/ManualAssetCheck.cs" \
        ManualAssetCheck.Run "$manual" "$repo/fx/build/manual-asset-check.log" "$repo/src/RealisticFiring/Items/FiringManualContents.cs" \
        "$repo/src/RealisticFiring/Items/ChecklistBookletContents.cs"
fi
