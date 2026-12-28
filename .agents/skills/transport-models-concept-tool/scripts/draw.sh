#!/usr/bin/env bash
# Draws a concept from six sides into a PNG file: draw.sh my.concept.json my.png
# Build the client first with: dotnet build src/Transport.Client.Godot
set -euo pipefail
[ $# = 2 ] || { echo "Use: draw.sh my.concept.json my.png" >&2; exit 2; }
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../../.." && pwd)"
concept="$(realpath "$1")"
picture="$(realpath -m "$2")"
rm -f "$picture"
screen=()
# Without a screen, draw on a virtual one.
[ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] || screen=(xvfb-run -a -s "-screen 0 640x360x24")
timeout 120 "${screen[@]}" godot --path "$root/src/Transport.Client.Godot" --audio-driver Dummy res://ModelsConceptTool.tscn -- \
    --design "$concept" --pictures "$picture" 2>&1 | grep -vE "shader cache|^$|^Vulkan|^OpenGL|^Godot Engine" || true
[ -s "$picture" ] || { echo "No picture was made. The message above says why." >&2; exit 1; }
