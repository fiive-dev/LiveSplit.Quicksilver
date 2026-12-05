# LiveSplit.Quicksilver

A [LiveSplit](https://livesplit.org) component for Path of Exile runners. It sends your
`Client.txt` campaign lines to [quicksilver](https://quicksilver.exiile.dev) at each split, reset
and finish, so your run is ready to look at when you finish.

> **Testing version.** A few runners are trying it before Path of Exile 2's 1.0 launch.

## What it sends

At each split, reset and finish, the new lines of the `Client.txt` your game is writing to, to
`quicksilver.exiile.dev` only. You list one `Client.txt` per install you play (PoE1, PoE2, Steam,
standalone); between splits nothing is read, and at a split only a file that grew is read.
Before anything leaves your PC, the component removes the same lines the quicksilver upload page
removes (the code is in `src/LiveSplit.Quicksilver/Privacy/` and is tested against the page's own output):

- Chat of every kind, whispers, guild lines, and lines naming other players (ignore and friends lists,
  the ladder, failed whispers, coin flips, server messages).
- Lines holding a Windows user path. IP addresses are blanked, and AFK autoreply text is cut.
- Other players' names become `player-1`, `player-2`, … Party members' real names are sent beside the
  lines so you can see who you played with; only you see them.

Every other line is kept, so new kinds of game lines still reach the site. The site can send extra rules
that remove more lines; it can never make the component send a line it removes. Nothing else leaves
your PC: no other files, no screenshots, no system details. When the settings tab opens, the component
asks quicksilver whether your key works (only the key is sent).

## Your key

On quicksilver, open Account → LiveSplit key, press **Make a LiveSplit key**, and paste it into
**quicksilver key** in the component's settings (Edit Layout → Layout Settings → Quicksilver). The key can only add lines to your
account. It is kept encrypted for your Windows user, not in the layout file, so sharing a layout never
shares it. The list of `Client.txt` files is kept for your Windows user too.

**Add a Client.txt...** offers the files it finds in your other components' settings (the PoE
autosplitters save theirs) and in the usual Steam and standalone install folders, each with when the
game last wrote to it. It looks only there, and only when you open it. **Reset key** on the Account page cancels it.

## Install

1. Download `LiveSplit.Quicksilver.dll` and `SHA256SUMS.txt` from the latest
   [release](../../releases).
2. Check the file (optional, recommended). In PowerShell:
   `Get-FileHash LiveSplit.Quicksilver.dll` should print the same value as `SHA256SUMS.txt`.
3. Close LiveSplit and put the DLL in LiveSplit's `Components` folder.
4. Open LiveSplit, right-click → Edit Layout → + → Other → Quicksilver.

## Why the DLL isn't signed

LiveSplit and its components are not code-signed, and Windows may warn you about the file.
Every release is built by GitHub Actions from the code in this repo, and the release page lists
its SHA-256 checksum, so you can check that the file you have is the one that was built.

The component has no automatic updates. You get a new version only by downloading it yourself.

## Building

Needs the .NET SDK (8 or later) on Windows. LiveSplit's own DLLs are not in this repo:
download a LiveSplit release and copy `LiveSplit.Core.dll` and `UpdateManager.dll` into `lib/`.

```
dotnet build -c Release
dotnet test -c Release
```

## Licence

MIT, see [LICENSE](LICENSE).
