#!/usr/bin/env bash
# Installs everything needed to build, test and draw the game on 64-bit Ubuntu, such as a Claude Code cloud machine.
# Run as root. What is already installed is skipped, so it is safe to run again.
set -euo pipefail

dotnet_version=11.0.101
dotnet_sha512=295c0ef8402bc44557afca3ec502aae5cff0fd3b0311e3aa617b15b04d5346bec039012c109fc27f116ab4db2b96f3af0846d72b38dfc5fd7d1aa2c0fc2d6c06
godot_version=4.8
godot_sha512=1f1c74707951bb597000bdeaabf5b2ce3df30db558abb5c6a8acd626893bd2cce17b53bca544e1f5ef7431e24670195220e77c236cf4c6eb84e07b0dd337ca6c

root=$(cd "$(dirname "$0")/.." && pwd)
temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

download() { # url, sha512, file
    curl -fsSL --retry 3 -o "$3" "$1"
    echo "$2  $3" | sha512sum --check --quiet
}

# A virtual screen and a graphics driver that runs on the processor, for pictures without a graphics card.
if ! dpkg -s mesa-vulkan-drivers xvfb unzip >/dev/null 2>&1; then
    apt-get update -qq
    DEBIAN_FRONTEND=noninteractive apt-get install -y -qq --no-install-recommends mesa-vulkan-drivers xvfb unzip >/dev/null
fi

if [ ! -d "/opt/dotnet/sdk/$dotnet_version" ]; then
    download "https://builds.dotnet.microsoft.com/dotnet/Sdk/$dotnet_version/dotnet-sdk-$dotnet_version-linux-x64.tar.gz" "$dotnet_sha512" "$temp/dotnet.tar.gz"
    mkdir -p /opt/dotnet
    tar -xzf "$temp/dotnet.tar.gz" -C /opt/dotnet
fi
ln -sf /opt/dotnet/dotnet /usr/local/bin/dotnet

godot="Godot_v$godot_version-stable_mono_linux"
if [ ! -d "/opt/${godot}_x86_64" ]; then
    download "https://github.com/godotengine/godot/releases/download/$godot_version-stable/${godot}_x86_64.zip" "$godot_sha512" "$temp/godot.zip"
    unzip -q "$temp/godot.zip" -d /opt
fi
ln -sf "/opt/${godot}_x86_64/$godot.x86_64" /usr/local/bin/godot

# Fill the package cache in the home directory, so that later builds need no downloads.
dotnet restore "$root/Transport.slnx" --verbosity quiet
dotnet restore "$root/src/Transport.Client.Godot" --verbosity quiet

echo "Ready: .NET $(dotnet --version), Godot $(godot --headless --version)"
