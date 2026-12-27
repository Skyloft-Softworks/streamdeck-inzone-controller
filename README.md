# INZONE Controller for Stream Deck

A Stream Deck plugin for Sony INZONE headphones. It puts the settings of the INZONE Hub desktop application on your Stream Deck keys
and shows their current values.

> [!IMPORTANT]
> Sony's [INZONE Hub](https://www.sony.net/inzonehub-support) application must be installed on your PC for this plugin to function. Open it once with your INZONE headset/earbuds
> connected before using the plugin. INZONE Hub does not need to stay open for this plugin to function.
> Because Sony INZONE Hub is released exclusively on Windows, this plugin unfortunately can't be used on macOS.

> [!NOTE]
> INZONE Buds report their battery level only while they are in use, meaning out of the case, turned on and
> connected. They turn off in the case, and the case has no wireless connection of its own. This is how the
> hardware works, not a limit of the plugin or INZONE Hub. While a level cannot be read, its key shows the
> last known value, dimmed, with its age. The other wireless INZONE headsets are expected to behave the same
> way, but this has not been confirmed. See [Battery levels](#battery-levels).

<p align="center"><img src="docs/keys.png" width="820" alt="Example keys: sound profile, equalizer, volume, balance, noise cancelling, spatial sound, microphone and battery"></p>

- [Compatibility](#compatibility)
- [Installation](#installation)
- [Actions](#actions)
- [Key messages](#key-messages)
- [Battery levels](#battery-levels)
- [Using INZONE Hub at the same time](#using-inzone-hub-at-the-same-time)
- [Known limitations](#known-limitations)
- [Troubleshooting](#troubleshooting)
- [Development](#development)

## Compatibility

### Software

| | Tested version | Minimum version |
|---|---|---|
| Stream Deck | 8.0.0 | 7.1 |
| INZONE Hub | 1.0.21.0 | Not known |
| Windows | 11 | 11 |

Versions other than the tested ones have not been tried. macOS is not supported.

### Headsets

| Headset | Connection | Status | Available settings |
|---|---|---|---|
| INZONE Buds | USB transceiver | Tested | All |
| INZONE H9 II | USB transceiver | Untested | All except Call Connection Switching |
| INZONE H9 | USB transceiver | Untested | All except Voice Guide and Call Connection Switching |
| INZONE H7 | USB transceiver | Untested | Sound, volume, balance, microphone, Automatic Power Off, battery |
| INZONE H5 | USB transceiver | Untested | Sound, volume, balance, microphone, Automatic Power Off, battery |
| INZONE H3, H6 Air, E9 | USB cable | Untested | Sound and microphone |

"Sound" means Sound Profile, Equalizer, Dynamic Range Control and Spatial Sound. Untested headsets are
supported from published protocol information and have not been confirmed on real hardware.

The H9 and H7 can only be controlled while INZONE Hub is closed, because their transceiver accepts one
program at a time.

### Bluetooth

Over Bluetooth, only Master Volume, Microphone Volume and a single overall battery level are available.
On INZONE Buds, the left and right earbud keys then both show that level.
The other settings need the USB transceiver, as they do in INZONE Hub.

## Installation

1. Install [INZONE Hub](https://www.sony.net/inzonehub-support) from Sony's website, if it is not installed yet.
2. Connect the headset through its USB transceiver or cable, and open INZONE Hub once.
3. Download `com.skyloftsoftworks.inzone-controller.streamDeckPlugin` from the
   [latest release](https://github.com/Skyloft-Softworks/streamdeck-inzone-controller/releases/latest), double-click it and
   confirm the installation in Stream Deck.
4. Drag an action from **INZONE Controller** onto a key.
5. Choose the headset and what the key does in the settings below the keys.

To update, download and double-click the newer file. Existing keys and their settings are kept.

## Actions

Each key has its own headset setting. Keys that change a value in steps repeat while held.

### Sound

| | Action | What the key does |
|---|---|---|
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/profile.svg" width="56" alt=""> | **Sound Profile** | Selects one Sound Profile, or moves to the next one on each press. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/equalizer.svg" width="56" alt=""> | **Equalizer** | Selects a preset (Flat, FPS-1, FPS-2, FPS-3, RPG/Adventure, Bass Boost, Music/Video or Custom), or moves to the next one on each press. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/drc.svg" width="56" alt=""> | **Dynamic Range Control** | Cycles through High, Low and OFF, or sets one of them. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/spatial.svg" width="56" alt=""> | **Spatial Sound** | Toggles Spatial Sound, or always turns it on or off. |

### Volume

| | Action | What the key does |
|---|---|---|
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/volume.svg" width="56" alt=""> | **Master Volume** | Raises or lowers the headset volume by a chosen step, or only shows the level. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/balance.svg" width="56" alt=""> | **Game/Chat Balance** | Moves the balance towards game or chat by a chosen step, returns it to the center, or only shows it. |

### Microphone

| | Action | What the key does |
|---|---|---|
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/micvolume.svg" width="56" alt=""> | **Microphone Volume** | Raises or lowers the microphone volume by a chosen step, or only shows the level. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/autogain.svg" width="56" alt=""> | **Auto Gain Control** | Toggles Auto Gain Control, or always turns it on or off. |

### Noise Cancelling

| | Action | What the key does |
|---|---|---|
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/noise.svg" width="56" alt=""> | **Noise Cancelling / Ambient Sound** | Switches between Noise Cancelling and Ambient Sound, or sets Noise Cancelling, Ambient Sound or OFF. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/ambientlevel.svg" width="56" alt=""> | **Ambient Sound Level** | Raises or lowers the level by a chosen step, or only shows it. Can switch to Ambient Sound at the same time. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/focus.svg" width="56" alt=""> | **Focus on Voice** | Toggles Focus on Voice, or always turns it on or off. Can switch to Ambient Sound at the same time. |

### Device settings

| | Action | What the key does |
|---|---|---|
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/poweroff.svg" width="56" alt=""> | **Automatic Power Off** | Toggles Automatic Power Off, or always turns it on or off. The delay can be chosen on headsets that offer several. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/guide.svg" width="56" alt=""> | **Notification & Voice Guide** | Toggles notification sounds and voice guidance, or always turns them on or off. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/calls.svg" width="56" alt=""> | **Call Connection Switching** | Toggles automatic connection switching for outgoing and incoming calls, or always turns it on or off. |

### Status

| | Action | What the key does |
|---|---|---|
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/battery.svg" width="56" alt=""> | **Battery** | Shows the battery level of the left earbud, right earbud, charging case or headset. Press the key to fetch the current level. Shows the last known level when the headset is off. |

### Text on the keys

By default a key shows its name above the icon and its value below it. Either can be hidden in the key's
settings. A title entered in Stream Deck replaces the text in the same position.

## Key messages

| Message | Meaning |
|---|---|
| USB only | The headset is on Bluetooth, where this setting is not available. |
| Headset off | The transceiver is connected, but the headset does not respond. |
| (5m ago), (2h ago), (3d ago) | A Battery key shows the last known level, read that many minutes, hours or days ago. |
| Unplugged | The headset was not found. |
| Open Hub once | INZONE Hub has no sound file for this headset yet. Open INZONE Hub with the headset connected. |
| Close Hub | INZONE Hub is using the transceiver (H9 and H7 only). |
| Not on ... | This headset does not have the setting. |
| No reading | The headset did not report a value. |
| Yellow warning triangle | The key press had no effect. |

## Battery levels

Pressing a Battery key fetches the current level. If the headset does not answer, the key shows a warning
triangle and then the last known level.

For example, a dimmed `62% (2h ago)` on the `LEFT BUD` key means that the left earbud was at 62% when it was last
connected, two hours ago. The real level may be different by now: earbuds charge while they are in the
case, and charging them drains the case.

### INZONE Buds

| Situation | What can be read |
|---|---|
| Both earbuds out of the case and connected | Both earbuds, and the last case level they passed on |
| One earbud in the case, the other connected | The connected earbud and the case |
| Both earbuds in the case, or turned off | Nothing |

The case passes its level on through an earbud, at the moment that earbud is put in. To get a new case
level, put one earbud in the case, keep the other one connected, wait a minute or two and press the key.

This behavior has been measured on INZONE Buds by the independent projects OpenInzone and
[ZoneOut](https://github.com/marcinjakubowski/zoneout).

### Other headsets

| Headset | Battery level while turned off |
|---|---|
| INZONE H9 II, H9, H7, H5 | Expected to be unavailable, as on INZONE Buds. Not confirmed on hardware. |
| INZONE H3, H6 Air, E9 | Not applicable. These are wired and have no battery level to show. |

The wireless headsets also report their own level over the wireless link, so the plugin treats them the
same way. They have one battery and no charging case.

## Using INZONE Hub at the same time

Changes made from Stream Deck take effect immediately, but INZONE Hub does not show them while it is
running. Its window keeps the values it had before the change.

This is a limitation of INZONE Hub. It loads its settings when it starts, and no way has been found
for another program to make it load them again. The keys on the Stream Deck show the current values.

To update INZONE Hub:

1. Right-click the INZONE Hub icon in the Windows notification area and quit the program. Closing the
   window is not enough, because INZONE Hub keeps running in the background.
2. Open INZONE Hub again.

If the headset reconnects while INZONE Hub is running with outdated values, INZONE Hub may restore its
earlier sound settings. Restarting it after making changes, or keeping it closed, avoids this.

## Known limitations

- The charging case level can be out of date. See [Battery levels](#battery-levels).

## Troubleshooting

Open the settings of any key, expand **Something not working?** and select **Open diagnostic report**. The
report lists the detected headsets, their settings and recent errors. It contains no serial numbers.

Before the plugin first changes an INZONE Hub file, it saves a copy in `%LOCALAPPDATA%\InzoneDeck\Backup`.

## Development

The plugin is a C# program for .NET Framework 4.8 with an HTML settings panel.

| Settings | Stored in | Code |
|---|---|---|
| Volume, balance, noise cancelling, ambient sound, power off, voice guide, call switching, battery | The headset, over USB | `src/Protocol`, `src/Win/HidTransport.cs`, `src/Win/SerialTransport.cs` |
| Sound Profile, Equalizer, Dynamic Range Control, Spatial Sound, Auto Gain Control | `%APPDATA%\Sony\INZONE Hub`, read by Sony's audio driver | `src/Hub` |
| Microphone volume | Windows | `src/Win/CoreAudio.cs` |

Building needs the .NET SDK, Python with Pillow, Google Chrome and the npm package `@elgato/cli`.

```sh
./build.sh                                   # creates dist/com.skyloftsoftworks.inzone-controller.streamDeckPlugin
dotnet test tests                            # unit tests
dotnet build src -p:Simulator=true           # simulator build, for the next command
NODE_PATH=<node_modules> node sim/run.mjs    # end-to-end test; needs mono and the npm package ws
```

Icons are generated by `design/build.py` and the action list by `design/manifest.py`. The plugin icon is
`design/plugin-icon.svg`.

The packet format is described in the public notes of the
[OpenInzone](https://github.com/penguinwokrs/openinzone) and
[inzone-linux](https://github.com/TomoriLab/inzone-linux) projects. This plugin contains no code from them.

## Disclaimer

This is an unofficial project. It is not affiliated with, endorsed by or supported by Sony or Elgato.
INZONE is a trademark of Sony Group Corporation. Stream Deck is a trademark of Elgato.
