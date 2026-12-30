#!/usr/bin/env bash
# Called by build.sh with an empty temporary directory. These assemblies
# are compile-time references only. They must stay out of the plugin ZIP.
set -euo pipefail
api=$(cd "$(dirname "$0")" && pwd)
cd "$1"
curl -fsSL --retry 3 -o bep.zip https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_linux_x64_5.4.23.6.zip
curl -fsSL --retry 3 -o unity.zip https://nuget.bepinex.dev/v3/package/unityengine.modules/6000.5.4/unityengine.modules.6000.5.4.nupkg
sha256sum -c <<'SUMS'
f8ac87a97fb1ef85451c04ace1fddb7dd7eb0b079c179b989d6bc462c98bd365  bep.zip
5c091a4125bc0cec0f04ce7ba79c90c184cf03a263ac2bd599c5d27718302539  unity.zip
SUMS

managed=BalloonPumpSimulator_Data/Managed
mkdir -p "$managed"
unzip -q bep.zip BepInEx/core/BepInEx.dll BepInEx/core/0Harmony.dll
unzip -qj unity.zip 'lib/netstandard2.0/*.dll' -d "$managed"
ln -s /usr/lib/mono/4.5/{mscorlib,System,System.Core,Facades/netstandard}.dll "$managed/"
mcs -target:library -r:"$managed/netstandard.dll" -r:"$managed/UnityEngine.CoreModule.dll" \
    -r:"$managed/UnityEngine.PhysicsModule.dll" -out:"$managed/Assembly-CSharp.dll" \
    "$api/Assembly-CSharp.cs"
