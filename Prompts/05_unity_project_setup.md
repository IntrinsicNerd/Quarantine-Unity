# Step 05 — Unity project setup

Read `CLAUDE.md`, `docs/PROGRESS.md`, `docs/ARCHITECTURE.md` first.

## 1. Editor install
- The user has Unity Hub installed and is signed in. Find the newest **LTS** editor available and install it headless if it isn't already installed:
  `"C:\Program Files\Unity Hub\Unity Hub.exe" -- --headless editors --installed` to check, then `... -- --headless install --version <ver>` (look up the current LTS version string; don't guess). Windows Build Support (IL2CPP) is optional; Mono is fine.
- If headless install fails, give the user exact click-by-click instructions instead of retrying endlessly.

## 2. Project
- Create `UnityProject/` with the **Universal Render Pipeline (URP)** template (via `Unity.exe -createProject UnityProject -batchmode -quit`, then add the URP package and assign the pipeline asset, or use the Hub's template). Use a Unity-appropriate `.gitignore` (merge with the root one).
- Folder layout:
  ```
  Assets/Quarantine/Runtime/        (asmdef: Quarantine.Runtime)
  Assets/Quarantine/Editor/         (asmdef: Quarantine.Editor, editor-only)
  Assets/Quarantine/Plugins/        (Quarantine.Formats.dll copied here by build script)
  Assets/Quarantine/Scenes/
  Assets/Quarantine/Settings/
  Assets/_Imported/                 (gitignored, generated from game data)
  ```
- Add an MSBuild post-build step (or a `tools/sync_formats_to_unity.ps1` script) that copies the `Quarantine.Formats` netstandard2.1 DLL + PDB into `Assets/Quarantine/Plugins/` on every build. Verify Unity compiles against it with zero errors.

## 3. Data path in Unity
- `QuarantineSettings` (a ScriptableObject in `Assets/Quarantine/Settings/`, but store the actual path in `EditorPrefs`/a gitignored user file so the path isn't committed): game data path, defaulting to `QUARANTINE_DOS_DIR`.
- Editor menu `Quarantine ▸ Settings…` opens a small window with a folder picker and a "Validate data" button that runs the same checks as `Quarantine.Cli validate` and shows the results.

## 4. Smoke test
- Editor menu `Quarantine ▸ Debug ▸ Load Palette + One Sprite`: creates a `Texture2D` (point filtering, no mips, no compression) from a sprite frame and shows it on a quad in a test scene. That proves the DLL path, palette, and texture conversion work in Unity.

## Acceptance
- Unity opens the project with no console errors; the smoke test shows a correctly colored sprite.
- Nothing under `Assets/_Imported/` or `Library/` is tracked.
- Commit: `Step 05: Unity project + Formats DLL integration`.
