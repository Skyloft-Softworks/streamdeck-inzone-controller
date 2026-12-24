# INZONE Hub Controls for Stream Deck

An unofficial Stream Deck plugin for Sony INZONE headphones on Windows. 15 actions cover the Sound
Profile, Volume, Spatial Sound, Microphone, Noise Cancelling and Device Settings sections of INZONE
Hub, plus the batteries.

## Where each setting lives

| Settings | Place | Code |
|---|---|---|
| Master volume, game/chat balance, noise cancelling, ambient level, voice focus, power off, voice guide, call switching, battery | In the headset, over the USB transceiver | `src/Protocol`, `src/Win/HidTransport.cs`, `src/Win/SerialTransport.cs` |
| Sound Profile, equalizer, dynamic range, spatial sound, auto gain | `%APPDATA%\Sony\INZONE Hub\SoundProfile.json` and `APO\{device}.yaml`, which Sony's audio driver reads | `src/Hub` |
| Microphone volume | Windows' own recording volume | `src/Win/CoreAudio.cs` |

Before the plugin first changes one of INZONE Hub's files, it keeps a copy in `%LOCALAPPDATA%\InzoneDeck\Backup`.

The packet format is described in the public notes of the OpenInzone and inzone-linux projects. No code
was taken from either.

## Building and testing

    ./build.sh                                   # makes dist/com.inzonedeck.hub.streamDeckPlugin
    dotnet test tests                            # packets, sound files, key pictures
    dotnet build src -p:Simulator=true           # then, with mono and the npm package "ws":
    NODE_PATH=<node_modules> node sim/run.mjs    # the whole plugin against a pretend Stream Deck and headset

Edit icons in `design/build.py`, and the action list in `design/manifest.py`.
