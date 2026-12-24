#!/usr/bin/env python3
"""Writes the plugin's manifest.json from the list of actions, which all share one shape."""
import json, pathlib

ID = "com.inzonedeck.hub"
ACTIONS = [
    ("profile", "Sound Profile", "Select one of your INZONE Hub Sound Profiles, or step through them."),
    ("equalizer", "Equalizer", "Select an equalizer preset, or step through them."),
    ("drc", "Dynamic Range Control", "Switch between High, Low and OFF, or select one of them."),
    ("volume", "Master Volume", "Turn the headset up or down and see the level."),
    ("balance", "Game/Chat Balance", "Shift the balance towards game or chat."),
    ("spatial", "Spatial Sound", "Turn Spatial Sound on or off."),
    ("micvolume", "Microphone Volume", "Turn the microphone up or down and see the level."),
    ("autogain", "Auto Gain Control", "Turn the microphone's Auto Gain Control on or off."),
    ("noise", "Noise Cancelling / Ambient Sound", "Switch between Noise Cancelling and Ambient Sound, or select one of them or OFF."),
    ("ambientlevel", "Ambient Sound Level", "Turn the Ambient Sound level up or down and see it."),
    ("focus", "Focus on Voice", "Turn Focus on Voice on or off."),
    ("poweroff", "Automatic Power Off", "Turn Automatic Power Off on or off."),
    ("guide", "Notification & Voice Guide", "Turn the notification sounds and the voice guide on or off."),
    ("calls", "Call Connection Switching", "Turn automatic connection switching for outgoing and incoming calls on or off."),
    ("battery", "Battery", "See the battery of the left earbud, right earbud, charging case or headset."),
    ("hub", "Refresh INZONE Hub", "Restart INZONE Hub, so that its window shows the changes made from Stream Deck."),
]

manifest = {
    "$schema": "https://schemas.elgato.com/streamdeck/plugins/manifest.json",
    "UUID": ID,
    "Name": "INZONE Hub Controls",
    "Version": "0.2.0.0",
    "Author": "Mickey",
    "Description": "Control Sony INZONE headphones and see their settings and battery. Unofficial, not made or endorsed by Sony.",
    "Category": "INZONE Hub Controls",
    "CategoryIcon": "images/category",
    "Icon": "images/plugin",
    "CodePath": "inzone-deck.exe",
    "PropertyInspectorPath": "pi/index.html",
    "SDKVersion": 2,
    "Software": {"MinimumVersion": "6.6"},
    "OS": [{"Platform": "windows", "MinimumVersion": "10"}],
    "Actions": [{
        "UUID": f"{ID}.{key}", "Name": name, "Tooltip": tip, "Icon": f"images/actions/{key}",
        "Controllers": ["Keypad"], "DisableAutomaticStates": True, "SupportedInMultiActions": True,
        "States": [{"Image": f"images/keys/{key}", "TitleAlignment": "bottom", "FontSize": 12}],
    } for key, name, tip in ACTIONS],
}
root = pathlib.Path(__file__).resolve().parent.parent
(root / "plugin" / f"{ID}.sdPlugin" / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
