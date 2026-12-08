# unity-webplayer-port

A clean-room, cross-platform player for the dead Unity Web Player (2010–2015 era),
booting old `.unity3d` browser games from files you own. No bundled Unity
binaries, no emulator-as-proxy — the container is parsed, the game's own
managed assemblies are hosted on a modern .NET runtime, and the old
UnityEngine API surface is reimplemented.

Status: M0 (container parser + CLI). See `docs/roadmap.md`.

## Why

Browsers dropped NPAPI in 2015–2016 and Unity ended Web Player support with
Unity 5.4, stranding thousands of browser games as `.unity3d` files. The only
working player today (UFunPlayer) is Windows-only and hooks Unity's original
proprietary DLL. This project aims to be the Ruffle-shaped piece that is
missing: an independent runtime for old Unity web content.

## Rules

- **Clean-room only.** Nothing from Unity's binaries is copied, bundled, or
  hooked.
- **No game data.** `.unity3d` files you supply stay on your machine and are
  never committed (`testdata/` is gitignored).
- Built with AI assistance under human direction and play-testing; format
  knowledge credits the community: AssetStudio, AssetRipper, UnityPackFF,
  OpenFusion, the quickbms `unity3d_webplayer.bms` script.

## Building

Requires the **.NET 10 SDK** (`net10.0`). On macOS with Homebrew (`brew install dotnet@10`):

```bash
export DOTNET_ROOT=/opt/homebrew/opt/dotnet@10/libexec
export PATH="/opt/homebrew/opt/dotnet@10/bin:$PATH"

dotnet build UnityWebPlayerPort.sln
dotnet test UnityWebPlayerPort.sln
```

### CLI Usage (`uwp`)

```bash
# List contained files in a bundle
dotnet run --project src/Uwp.Cli -- list path/to/game.unity3d

# Inspect header, flags, storage blocks, and entry table
dotnet run --project src/Uwp.Cli -- inspect path/to/game.unity3d

# Extract contained files safely into an output directory
dotnet run --project src/Uwp.Cli -- extract path/to/game.unity3d -o extracted/
```

## License

AGPL-3.0 — see `LICENSE`.
