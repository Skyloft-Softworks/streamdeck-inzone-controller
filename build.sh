#!/bin/sh
# Builds dist/com.skyloftsoftworks.inzone-controller.streamDeckPlugin, the file to double-click.
# Needs the .NET SDK, Python with Pillow, Google Chrome, and Elgato's "streamdeck" command (npm: @elgato/cli).
set -e
cd "$(dirname "$0")"
plugin=plugin/com.skyloftsoftworks.inzone-controller.sdPlugin
python3 design/build.py dist/icons
python3 design/manifest.py
dotnet build src -c Release -v quiet -nologo
cp src/bin/Release/inzone-deck.exe src/bin/Release/inzone-deck.exe.config src/bin/Release/Newtonsoft.Json.dll "$plugin/"
${STREAMDECK:-streamdeck} pack "$plugin" --output dist --force --no-update-check
