# Poi Live Text

Type on your VRChat avatar. Poi Live Text sends what you write to an avatar that uses Live Text from the Text section of [Poiyomi Shaders](https://www.poiyomi.com), and it lets the chatbox apps you already use show their text there too.

It runs on Windows and Linux. Download it from the [releases page](https://github.com/poiyomi/PoiLiveText/releases).

## Using it

1. Set up Live Text on your avatar in Unity and upload it.
2. Turn on OSC in VRChat: radial menu, Options, OSC, Enabled.
3. Start Poi Live Text and type.

The app finds VRChat by itself and reads how many lines and letters your avatar has. The grid at the top shows what is on the avatar right now. A message that doesn't fit is shown in pages; Settings can make it scroll or cut it off instead.

A message can hold live values. The buttons under the message box insert them:

| Value | Shows |
|---|---|
| `{time}` `{date}` | The time and today's date |
| `{countdown}` | Time left until the time or date set in Settings |
| `{timer}` `{session}` | The app's timer, and how long the app has been open |
| `{song}` `{artist}` `{player}` | What your media player is playing, and which app it is |
| `{cpu}` `{ram}` `{ramgb}` | Processor and memory use |
| `{gpu}` `{gputemp}` `{vram}` `{vramgb}` | Graphics card use, temperature and memory. NVIDIA cards, and AMD cards on Linux |
| `{window}` | The title of the window in front |
| `{world}` `{players}` | The VRChat world you are in and how many players are there |
| `{bpm}` | Heart rate, from a Pulsoid token or an OSC parameter another app sends, set in Settings |
| `{osc:Name}` | The last value VRChat or another app sent for the avatar parameter `Name` |
| `{weather}` `{temp}` | The weather in the city set in Settings, from open-meteo.com |

## Chatbox apps

Apps that write to the VRChat chatbox send to port 9000. Change the port in the app's OSC settings to 9020 and keep Poi Live Text open. The text then shows on your avatar, and it still reaches the chatbox unless you turn that off. Anything else the app sends is passed on to VRChat untouched.

## For app developers

An avatar with Live Text has one Int parameter per letter: `<name>0`, `<name>1` and so on, where `<name>` is `PoiText` unless the avatar's creator changed it. Send each letter to `/avatar/parameters/<name><n>`.

- The value is the letter's cell in the font texture. English characters 33 to 126 and Western European characters 161 to 255 use their own code. 32 is an empty slot.
- `<name>Line0` to `<name>Line3` hold how many letters each line has. Read them over OSCQuery from `/avatar/parameters`. Letters are numbered across the lines in order, so line two starts at the value of `<name>Line0`.
- `<name>Shown` is a Bool. Set it while there is text, so an avatar can hide a sign or chat bubble that is empty.
- `<name>Used` is an Int: the number of the last letter in use, plus one. An avatar that syncs a few letters at a time only sends that many, so a short text reaches other players sooner. Send it before the letters when the text gets longer and after them when it gets shorter.
- Always write to `<name><n>`. The avatar takes care of syncing the letters to other players. On avatars that sync a few letters at a time, other players see a new text once all of it has arrived, which takes from a quarter of a second to a couple of seconds.

## Building

Needs the .NET 10 SDK.

```
dotnet publish -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained -o publish/win-x64
dotnet publish -c Release -f net10.0 -r linux-x64 --self-contained -o publish/linux-x64
```
