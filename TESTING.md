# Testing INZONE Controller

You need your INZONE Buds, the USB transceiver and Stream Deck. It takes about ten minutes.

## 1. Install

1. Double-click `com.skyloftsoftworks.inzone-controller.streamDeckPlugin`. Stream Deck asks to install it.
2. In the action list on the right, open **INZONE Controller**. There are 15 actions.
3. Plug in the transceiver, take the Buds out of the case and put them in USB transceiver mode.
4. Drag an action onto a key. The settings below the keys show the headset, what the key does and a status line. The status should have a green dot and say "Connected over USB".

## 2. Three keys that prove the most

These three use the three different ways the plugin works. If all three work, the rest most likely will too.

| Key | Do this | It works if |
|---|---|---|
| **Battery**, left earbud | Just place it | It shows the same number as INZONE Hub |
| **Equalizer**, Bass Boost | Play music and press it, then try a Flat key | You **hear** the bass change |
| **Microphone Volume**, down | Press it | Windows' Sound settings show the same percentage |

The equalizer is the one to listen for. I matched the files INZONE Hub writes, but could not check from here that the sound changes the moment they do.

## 3. The rest

- **Master Volume** and **Game/Chat Balance**: up, down, and hold to repeat.
- **Noise Cancelling / Ambient Sound**: the switching key, which moves between the two, then one key for each mode and one for OFF.
- **Ambient Sound Level** and **Focus on Voice**: both also switch to Ambient Sound. You can turn that off in the key's settings.
- **Sound Profile**: make a second profile in INZONE Hub first, so there is something to switch to.
- **Dynamic Range Control**, **Spatial Sound**, **Auto Gain Control**.
- **Automatic Power Off**, **Notification & Voice Guide**, **Call Connection Switching**.
- Type your own title on a key and move it to the top or bottom. The plugin's text there should step aside.

## 4. What the keys tell you

| Text | Meaning |
|---|---|
| USB only | The Buds are on Bluetooth, where this setting cannot be reached |
| Headset off | The transceiver is plugged in, but the Buds do not answer |
| Unplugged | Neither the transceiver nor a Bluetooth connection was found |
| Open Hub once | INZONE Hub has not made its sound file for this USB port yet. Open it with the Buds connected |
| No reading | The headset did not answer for this setting |
| A yellow warning triangle | The press did not work |

## 5. Known limits

- **Bluetooth**: only Master Volume (through Windows), Microphone Volume and one overall battery level work. INZONE Hub itself also needs the transceiver.
- **INZONE Hub open at the same time**: fine, but its window keeps showing the old settings until it restarts. Quit it from the notification area and open it again. If the Buds reconnect while it is open, it may put its own older sound settings back.
- **Charging case**: the headset only passes on the case's battery now and then, so it can be out of date or 0%, as in INZONE Hub.
- **Other INZONE models**: included, but nobody has tried them with this plugin yet. H9 and H7 need INZONE Hub closed.

## 6. If something is wrong

In any key's settings, open **Something not working?** and press **Open diagnostic report**. Send me that text and say which key it was.

To undo everything: remove the plugin in Stream Deck's preferences. INZONE Hub's files as they were before the first change are in `%LOCALAPPDATA%\InzoneDeck\Backup`.