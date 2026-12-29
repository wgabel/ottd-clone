#!/usr/bin/env bash
# Turns a concept into one combined model for Blender: export.sh my.concept.json my.glb [--smoothing METRES] [--underside]
# Build the client first with: dotnet build src/Transport.Client.Godot
set -euo pipefail
[ $# -ge 2 ] || { echo "Use: export.sh my.concept.json my.glb [--smoothing METRES] [--underside]" >&2; exit 2; }
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../../.." && pwd)"
concept="$(realpath "$1")"
model="$(realpath -m "$2")"
shift 2
rm -f "$model"
timeout 120 godot --headless --path "$root/src/Transport.Client.Godot" res://ModelsConceptTool.tscn -- \
    --design "$concept" --export "$model" "$@" 2>&1 | grep -vE "^$|^Godot Engine" || true
[ -s "$model" ] || { echo "No model was made. The message above says why." >&2; exit 1; }
