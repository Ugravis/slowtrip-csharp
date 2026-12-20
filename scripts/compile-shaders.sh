#!/usr/bin/env bash
# Compiles HLSL shaders to SPIR-V (Vulkan) and MSL (Metal) for SDL_GPU.
# Outputs are committed so builds and CI need no shader toolchain.
#
# Requires: glslang (glslangValidator) and spirv-cross.
#   macOS: brew install glslang spirv-cross
#
# DXIL (D3D12) is not produced yet: Windows uses the Vulkan backend.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
src="$root/src/Slowtrip.Render/Shaders"
out="$src/Compiled"
mkdir -p "$out"

for file in "$src"/*.hlsl; do
  name="$(basename "$file" .hlsl)"   # e.g. terrain.vert
  stage="${name##*.}"                # vert | frag
  glslangValidator -D -V -S "$stage" -e main --target-env vulkan1.0 --auto-sampled-textures \
    "$file" -o "$out/$name.spv" >/dev/null
  # SDL_GPU Metal: uniform buffers, textures and samplers indexed from 0 per stage.
  spirv-cross "$out/$name.spv" --msl --msl-version 20100 --msl-decoration-binding \
    --output "$out/$name.msl"
  echo "compiled $name"
done
