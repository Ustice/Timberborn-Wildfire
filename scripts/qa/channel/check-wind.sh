#!/bin/bash
# Run the installed particle controller in an isolated editor project.
set -eu
cd "$(dirname "$0")/../../.."
project=src/Wildfire.Unity/UnityBatchmodeProject
version=$(awk '/^m_EditorVersion:/ {print $2}' "$project/ProjectSettings/ProjectVersion.txt")
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
export TIMBERBORN_MANAGED=${TIMBERBORN_MANAGED:-"$HOME/Library/Application Support/Steam/steamapps/common/Timberborn/Timberborn.app/Contents/Resources/Data/Managed"}
export WILDFIRE_CHANNEL_TRACE="$PWD/docs/research/channel.trace"
test -x "$editor" && test -r "$TIMBERBORN_MANAGED/Timberborn.Particles.dll" || {
    echo "Set UNITY_EDITOR and TIMBERBORN_MANAGED to the editor executable and game Managed directory." >&2
    exit 1
}
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
mkdir -p "$scratch/Assets/Editor" "$scratch/Packages" "$scratch/ProjectSettings"
cp "$project/ProjectSettings/ProjectVersion.txt" "$scratch/ProjectSettings/"
cp "$project/Assets/Editor/ChannelReplay.cs" scripts/qa/channel/WindCheck.cs "$scratch/Assets/Editor/"
echo '{"dependencies":{"com.unity.modules.particlesystem":"1.0.0"}}' > "$scratch/Packages/manifest.json"
"$editor" -batchmode -nographics -quit -projectPath "$scratch" \
    -executeMethod Wildfire.Playground.WindCheck.Verify -logFile "$scratch/check.log" || {
    tail -40 "$scratch/check.log" >&2
    exit 1
}
grep 'Particle force matched 65 samples' "$scratch/check.log"
