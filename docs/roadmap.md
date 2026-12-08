# Roadmap

- **M0 — container parser.** `UnityWeb` / `UnityRaw` / `UnityFS` headers,
  LZMA + LZ4 block decompression, file listing CLI
  (`uwp list game.unity3d`). Acceptance: list contents of 3+ real bundles of
  different Unity versions supplied by the maintainer.
- **M1 — serialized files.** Type-tree reader, object tables, load
  `mainData`'s objects into memory. Acceptance: dump object list + a texture
  out of a simple game.
- **M2 — managed hosting.** Load the bundle's C# assemblies on .NET with a
  custom resolver; clean-room `UnityEngine` shim (MonoBehaviour lifecycle,
  GameObject/Component, Mathf, Time, Input, WWW, GUIText/GUITexture,
  PlayerPrefs). Acceptance: a trivial game's `Start()` runs headless.
- **M3 — renderer.** OpenGL via Silk.NET; GUITexture/GUIText 2D path first,
  then meshes. Acceptance: first game frame visible in a window.
- **M4 — full loop.** Boot one real simple web game end-to-end. Acceptance:
  playable from a user-supplied `.unity3d`, keyboard input works.
- **M5 — audio, streaming, WASM.** Basic FMOD-era playback reimplementation,
  streamed level loading, PlayerPrefs persistence, browser/WASM target.
