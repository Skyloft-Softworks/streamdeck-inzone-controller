# INZONE Controller for Stream Deck

A Stream Deck plugin for Sony INZONE headphones. It puts the settings of the INZONE Hub desktop application on your Stream Deck keys
and shows their current values.

> [!IMPORTANT]
> Sony's [INZONE Hub](https://www.sony.net/inzonehub-support) must be installed on your PC for this plugin to function. It does not
> need to stay open. INZONE Hub is only available for Windows, so the plugin can't be used on macOS.

> [!NOTE]
> INZONE Buds report their battery level only while they are in use. This is how the hardware works, not a limit of the plugin.
> At other times, the key shows the last known level, dimmed, with its age.

<p align="center"><img src="docs/keys.png" width="820" alt="Example keys: sound profile, equalizer, volume, balance, noise cancelling, spatial sound, microphone and battery"></p>

## Installation

1. Install [INZONE Hub](https://www.sony.net/inzonehub-support) and open it once with your headset connected.
2. Download the plugin from the [latest release](https://github.com/Skyloft-Softworks/streamdeck-inzone-controller/releases/latest)
   and double-click it.
3. Drag an action from **INZONE Controller** onto a key, then choose your headset and what the key does.

To update, download and double-click the newer file. Your keys are kept.

## Compatibility

Requires Windows 11 and Stream Deck 7.1 or later. Tested with Stream Deck 8.0.0 and INZONE Hub 1.0.21.0.

| Headset | Status | Available settings |
|---|---|---|
| INZONE Buds | Tested | All |
| INZONE H9 II | Untested | All except Call Connection Switching |
| INZONE H9 | Untested | All except Voice Guide and Call Connection Switching |
| INZONE H7, H5 | Untested | Sound, volume, balance, microphone, Automatic Power Off, battery |
| INZONE H3, H6 Air, E9 | Untested | Sound and microphone |

"Sound" means Sound Profile, Equalizer, Dynamic Range Control and Spatial Sound.

## Actions

| | Action | What the key does |
|---|---|---|
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/profile.svg" width="40" alt=""> | **Sound Profile** | Select a profile, or step through them. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/equalizer.svg" width="40" alt=""> | **Equalizer** | Select a preset, or step through them. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/drc.svg" width="40" alt=""> | **Dynamic Range Control** | Set High, Low or OFF, or cycle through them. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/spatial.svg" width="40" alt=""> | **Spatial Sound** | Turn on or off. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/volume.svg" width="40" alt=""> | **Master Volume** | Turn up or down, or show the level. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/balance.svg" width="40" alt=""> | **Game/Chat Balance** | Shift towards game or chat, center it, or show it. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/micvolume.svg" width="40" alt=""> | **Microphone Volume** | Turn up or down, or show the level. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/autogain.svg" width="40" alt=""> | **Auto Gain Control** | Turn on or off. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/noise.svg" width="40" alt=""> | **Noise Cancelling / Ambient Sound** | Switch between the two, or set one of them or OFF. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/ambientlevel.svg" width="40" alt=""> | **Ambient Sound Level** | Turn up or down, or show the level. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/focus.svg" width="40" alt=""> | **Focus on Voice** | Turn on or off. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/poweroff.svg" width="40" alt=""> | **Automatic Power Off** | Turn on or off. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/guide.svg" width="40" alt=""> | **Notification & Voice Guide** | Turn on or off. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/calls.svg" width="40" alt=""> | **Call Connection Switching** | Turn on or off. |
| <img src="plugin/com.skyloftsoftworks.inzone-controller.sdPlugin/images/keys/battery.svg" width="40" alt=""> | **Battery** | Show the level of an earbud, the case or the headset. Press to refresh. |

## Key messages

| Message | Meaning |
|---|---|
| USB only | Not available over Bluetooth. |
| Headset off | The transceiver is connected, but the headset does not respond. |
| Unplugged | The headset was not found. |
| Open Hub once | Open INZONE Hub once with the headset connected. |
| Close Hub | Close INZONE Hub to use this key (H9 and H7 only). |
| Not on ... | This headset does not have the setting. |
| No reading | The headset did not report a value. |
| Yellow warning triangle | The key press had no effect. |

## Known limitations

- **INZONE Hub does not show changes made from Stream Deck while it is running.** The changes still take effect. To update its
  window, quit INZONE Hub from the Windows notification area and open it again. If the headset reconnects before then, INZONE Hub
  may restore its earlier sound settings.
- **Over Bluetooth, only volume, microphone volume and one overall battery level are available.** The other settings need the USB
  transceiver.
- **The case battery level can be out of date.** It is updated when you put one earbud in the case while the other stays
  connected.
- **The H9 and H7 can only be controlled while INZONE Hub is closed.**

## Troubleshooting

In any key's settings, expand **Something not working?** and select **Open diagnostic report**. The report contains no serial numbers.

The plugin saves a copy of each INZONE Hub file before changing it for the first time, in `%LOCALAPPDATA%\InzoneDeck\Backup`.

## Development

Building needs the .NET SDK, Python with Pillow, Google Chrome and the npm package `@elgato/cli`.

```sh
./build.sh                                   # creates the installer in dist/
dotnet test tests                            # unit tests
dotnet build src -p:Simulator=true           # simulator build, for the next command
NODE_PATH=<node_modules> node sim/run.mjs    # end-to-end test; needs mono and the npm package ws
```

The packet format is described in the public notes of [OpenInzone](https://github.com/penguinwokrs/openinzone) and
[inzone-linux](https://github.com/TomoriLab/inzone-linux). This plugin contains no code from them.

## Disclaimer

This is an unofficial project. It is not affiliated with, endorsed by or supported by Sony or Elgato.
INZONE is a trademark of Sony Group Corporation. Stream Deck is a trademark of Elgato.
