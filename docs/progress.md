# Progress — unity-webplayer-port

- **Updated:** 2026-12-07
- **Current stage:** M2 implemented (tracked in GitHub issues): all 4 real bundles boot headless and run 60 frames (exit 0); shim binds 100% of game TypeRefs/MemberRefs
- **Build & tests:** `dotnet build UnityWebPlayerPort.sln --no-restore` (0 warnings, 0 errors); `dotnet test` **416/416 passing** (237 Uwp.Formats.Tests + 179 UnityEngine.Tests; real-bundle tests opt-in over `testdata/`)

---

## Pre-M0 — Bootstrap & Toolchain

- [x] Install `.NET 10` SDK (`10.0.404` via Homebrew `dotnet@10` at `/opt/homebrew/opt/dotnet@10/bin/dotnet`)
- [x] Initialize repo with AGPL-3.0 `LICENSE`, `.gitignore` (`testdata/`, `*.unity3d`, `extracted/`), `README.md`, `docs/roadmap.md`
- [x] Create solution skeleton (`UnityWebPlayerPort.sln`, `Directory.Build.props`, `Uwp.Formats`, `Uwp.Cli`, `Uwp.Formats.Tests`) with NuGet restore (`K4os.Compression.LZ4` `1.3.8`, `SharpCompress` `0.40.0`, `xunit` `2.9.3`)
- [x] Drop user-owned `.unity3d` bundles into local gitignored `testdata/` — angry-bots (3.4.1f5) `97f752da…e7781c`, lego-star-wars-yoda-chronicles (4.1.2f1) `15d31b2c…f0dd8108`, slender-eight-pages (4.3.4f1) `57bb6277…8b4726`, tropical-skiing (2.6.1f3) `aeb15393…4d485d` (full: `shasum -a 256 testdata/*.unity3d`)

## M0 — Container Parser (`UnityWeb` / `UnityRaw` / `UnityFS`)

- [x] Document clean-room binary layouts in `docs/format-notes.md` (Legacy v1–v5, UnityFS v6/v7+, flags, LZMA 5+8 vs 5-byte headers, LZ4/LZ4HC, community credits)
- [x] Implement `EndianBinaryReader` (`src/Uwp.Formats/IO/EndianBinaryReader.cs`)
- [x] Implement `BundleDecompressor` for None, LZMA (legacy 5+8 & UnityFS 5-byte), LZ4, LZ4HC (`src/Uwp.Formats/Compression/BundleDecompressor.cs`)
- [x] Implement `BundleTypes`, `LegacyBundleReader`, `UnityFsBundleReader`, and `BundleReader` (`src/Uwp.Formats/Bundle/`)
- [x] Implement `uwp` CLI: `list`, `inspect`, `extract` with path-traversal protection (`src/Uwp.Cli/`)
- [x] Implement synthetic binary fixture builder & unit tests (`tests/Uwp.Formats.Tests/`, 51/51 passing) + live CLI smoke verification
- [x] Validate `uwp list` / `uwp inspect` / `uwp extract` against 3+ real user-supplied `.unity3d` bundles of different Unity versions in `testdata/`
- [x] Bump `SharpCompress` past `0.40.0` to clear NuGet advisory `NU1902` (`GHSA-6c8g-7p36-r338`) — now `0.50.12`; `LzmaStream.Create(...)` API migration; `dotnet list package --vulnerable` clean
- [x] Document per-version runtime routing notes (UFunPlayer reference) — `docs/format-notes.md` §9a

## M1 — SerializedFile, TypeTree & Core Asset Decoders

- [x] Implement `SerializedFile` parser covering format versions 6–15 (headers, endianness, `m_Externals`, `int32`/`int64` `pathID`) — `src/Uwp.Formats/Serialized/SerializedFile.cs` (accepts v6–22)
- [x] Implement TypeTree reader (legacy recursive `v6–v11` + blob/string-table `v12+`) and generic `TypeTreeValue` interpreter
- [x] Implement core built-in asset decoders (`GameObject`, `Transform`, `Camera`, `Light`, `MonoScript`, `MonoBehaviour`, `Texture2D`, `Mesh`, `Material`, `Shader`, `MeshFilter`, `MeshRenderer`, `GUITexture`, `GUIText`, `Font`, `AudioClip`, `TextAsset`)
- [x] Add `uwp dump-scene <bundle.unity3d>` CLI command
- [x] Add `uwp api-audit <bundle.unity3d>` using `System.Reflection.Metadata` to scan embedded managed DLLs and populate `docs/api-coverage.md`
- [x] Add unit tests for TypeTree parsing and primitive/array/align4 deserialization
- [x] Validate M1 against real bundles (v6/v8/v9): fixed pre-v13 object `typeId` = class id (not table index); empty childless struct nodes; dump-scene class names from type-tree roots + PE entries skipped cleanly. v<9 metadata-at-end layout confirmed.
- [ ] Still unverified (no samples): SerializedFile v10–22 (blob type trees, common-string table order, v14+ typeId semantics, v20+ ref types, v22 header); UnityFS bundles; Unity 5.x web player builds
- [ ] Known minor: `inspect` labels decompressed-stream offsets as "Offset" and prints `FileInfoHeaderSize` for v2; `api-audit --markdown` duplicates rows on re-run; `Texture2D` decode at EOF in angry-bots sharedassets1 unconfirmed

## M2 — Managed Assembly Hosting & Clean-Room `UnityEngine` Shim

- [x] Implement `GameAssemblyLoadContext` (`Uwp.Runtime.Hosting`) loading game/era DLLs from memory and mapping legacy `mscorlib`/`System.*` references
- [x] Build clean-room `UnityEngine` shim assembly (`UnityEngine.Object` null semantics, `GameObject`, `Component`, `Transform`, `MonoBehaviour`, math/value types, `Time`, `Input`, `Screen`, `Application`, `Debug`, `PlayerPrefs`, sandboxed `WWW`, `Resources`, `Coroutine`/`YieldInstruction`, IMGUI, rendering/asset stubs)
- [x] Implement TypeTree → CLR hydration (`PPtr<T>` binding, fields/`List<T>`/nested `[Serializable]`) and deterministic lifecycle (`Awake` → `OnEnable` → `Start` → `FixedUpdate`/`Update`/Coroutines/`LateUpdate`/`OnGUI`, `SendMessage`/`Invoke`)
- [x] Add `uwp run-headless <bundle.unity3d> --frames 60` verification command (+ `uwp shim-check`)

- [x] Fix tropical-skiing `FPSWalker.FixedUpdate` NRE ×50 — loader now builds `CharacterController` (class 143) and `GUILayer` (92); 0 exceptions in 60 frames
- [x] Fix lego `DeepThoughtRef.Awake` `Instantiate(null)` — `Resources.Load` now backed by mainData `ResourceManager` (class 147) `m_Container` path→asset table
- [ ] Fix angry-bots game exceptions in 60-frame run (`LaserScope.Update` NRE ×59, `PlayerAnimation.Awake` / `MaterialImpactManager.Awake` NREs)
- [ ] Fix lego exceptions exposed after prefab loading (`GUIEd_Screen.Update` NRE ×1380, `DeepThoughtBehaviour.LoadPrefabs` coroutine NRE, `FlowLoader.Initialise` NRE)
- [ ] Loader gaps: modern Mesh `VertexData`/`IndexBuffer`, compressed/streamed textures (format 10 etc.), built-in shaders, external `unity default resources`, unsupported classes 124/137/120/134/154/167/220/205/95
- [ ] Non-shim binding gaps (shim-check PrepareMethod): Boo delegate BeginInvoke/EndInvoke, lego `__Internal` P/Invokes, `AppDomainSetup.set_ApplicationBase`

## M3 — OpenGL Renderer & Window/Input Backend (`Silk.NET`)

- [ ] Implement `Uwp.Rendering.Abstractions` (`IRenderer`, `IInput`, `IAudio`) and `Uwp.Backend.SilkGL` (OpenGL 3.3 Core windowing + keyboard/mouse input + virtual axes)
- [ ] Bundle clean-room fallback assets (open-license font via `StbTrueTypeSharp`, default textures, primitives)
- [ ] Implement 2D/GUI pass (`Camera` clear, `GUITexture`, `GUIText`, `OnGUI`/`GUILayout`)
- [ ] Implement texture upload (`RGBA32`, `RGB24`, `ARGB32`, `Alpha8`, `DXT1`/`DXT5`)
- [ ] Implement 3D mesh pass (left-handed → right-handed projection, `Transform` hierarchy, opaque/transparent sorting) and Tier 1 built-in GLSL 330 shader mapping

## M4 — First Playable End-to-End Game

- [ ] Select target `.unity3d` bundle in `testdata/` and run `uwp api-audit`
- [ ] Implement multi-level loading (`Application.LoadLevel` for `level0..N` + `DontDestroyOnLoad`)
- [ ] Implement basic collision/raycast layer (`BoxCollider`, `SphereCollider`, `MeshCollider`, `Physics.Raycast`, `OnMouse*` picking)
- [ ] Implement prefab `Instantiate` deep-cloning with internal `PPtr` remapping
- [ ] Verify end-to-end launch → title screen → gameplay → restart and add headless smoke check

## M5 — Audio, Physics, Streaming & Browser/WASM

- [ ] Implement `Silk.NET.OpenAL` audio playback (`NVorbis`/WAV/MP3 `AudioClip`, `AudioSource`, `AudioListener`)
- [ ] Integrate `BepuPhysics` v2 for `Rigidbody`, triggers/collisions, `CharacterController`, `Physics` queries
- [ ] Implement legacy `Animation` clip evaluation and `SkinnedMeshRenderer` bone matrices
- [ ] Implement streaming levels (`GetStreamProgressForLevel`, `LoadLevelAsync`) and `AssetBundle.CreateFromMemory` / `WWW.assetBundle`
- [ ] Implement Shader Tier 2 (ShaderLab subshaders / legacy ARB translation)
- [ ] Add WASM/WebGL2 + WebAudio browser backend
