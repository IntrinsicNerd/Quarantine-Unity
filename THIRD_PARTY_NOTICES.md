# Third-party notices

Reference repos are cloned into `reference/` (gitignored, read-only). Nothing from them is committed here unless listed below with its license.

## mattseabrook/Quarantine
- URL: https://github.com/mattseabrook/Quarantine (cloned at commit 54833ca, 2026-11-23)
- License: **MIT**, Copyright (c) 2026 Matt Seabrook. (Project CLAUDE.md says Apache-2.0; the repo's LICENSE file says MIT.)
- Use: format research; logic may be ported with this notice kept. Any ported file names its source file in a comment.
- Logic ported or adapted, mainly from `Qwebgpu/district-worker.js`, `map-view.js`, `dos-assets.js` and `indexed-screen.js`, into `src/Quarantine.Formats/`: `Blk.cs`, `Bsp.cs`, `DatTables.cs`, `Enc.cs`, `Fli.cs`, `Lzss.cs`, `Map.cs`, `Spr.cs`, `Textures.cs`, `Voc.cs`, `Zzz.cs`.
- Roof fill (`roofPatches`, `enclosedRoofCells` in `Qwebgpu/district-mesh.js`) ported to `src/Quarantine.Formats/DistrictMesh.cs` (`BuildRoofs`).
- Depth-shade table offsets and band formula (`Qwebgpu/dos-assets.js`, `district-worker.js` `streetPalette`, `cab-view.js`) in `src/Quarantine.Formats/DistrictRender.cs` and the district/vehicle shaders; wall animation clock (`cab-view.js` `tickMaterials`) in `UnityProject/Assets/Quarantine/Runtime/WallAnimator.cs`; sky panorama mapping (`cab-view.js`) in `Shaders/SkyPanorama.shader`.
- Engine-sound pitch formula from `Qwebgpu/driving-audio.js` (SKIPIT 0x4ACA6) in `UnityProject/Assets/Quarantine/Runtime/Audio/QuarantineAudio.cs` (`EnginePitch`).

  MIT License, Copyright (c) 2026 Matt Seabrook. Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## colinbourassa/quarantine-decode
- URL: https://github.com/colinbourassa/quarantine-decode (cloned at commit 0d1f203, 2023-01-31)
- License: **GPL-3.0** (copyleft).
- Use: read for understanding only. **No code is copied or ported.** SPR decoding is reimplemented from the documented format.
- `tools/make_golden.ps1` compiles and runs it locally (into gitignored `tools/golden/`) to produce one reference hash. Neither the tool nor its output is distributed.

## Real-ESRGAN ncnn-vulkan (downloaded by tools/upscale_textures.ps1, not redistributed)
- https://github.com/xinntao/Real-ESRGAN (BSD-3-Clause) and its ncnn-vulkan build (ncnn: BSD-3-Clause). The script downloads the
  release zip to `tools\` on the user's machine; nothing from it is committed or shipped in the build.
