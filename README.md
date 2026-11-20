# LiveSplit.Quicksilver

A [LiveSplit](https://livesplit.org) component for Path of Exile runners. It will send your
`Client.txt` campaign lines to [quicksilver](https://quicksilver.fiive.dev) at each split and
reset, so your run is ready to look at when you finish.

> **Not ready yet.** This version sends nothing. It is the starting point for the component:
> it loads in LiveSplit, remembers where your `Client.txt` is, and that is all.

## What it sends

Today: **nothing.** The component makes no network calls.

When sending is added, this section will list exactly what leaves your PC, and the code will
match it:

- Only lines from your `Client.txt` that are on the keep-list in this repo (zone changes,
  level ups, deaths and the like). Chat, whispers, guild text, other players' names, file paths
  and IP addresses are never sent.
- Only to `quicksilver.fiive.dev`, only while LiveSplit is running, only at a split or a reset.
- Nothing else from your PC: no other files, no screenshots, no system details.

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
