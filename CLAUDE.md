# Project: Quarantine (1994) Unity Port

## Goal
Recreate the city of KEMO from the 1994 DOS game *Quarantine* (Imagexcel/GameTek) in Unity, with modern resolution and unlimited draw distance, and with ambient traffic and pedestrians moving around. Full gameplay (fares, missions, shops, combat) is **out of scope** unless a prompt says otherwise.

## Hard rules
1. **No game assets in the repo, ever.** The original data is copyrighted. All tools read from `%QUARANTINE_DOS_DIR%` at runtime or import time. Extracted/converted output goes to gitignored folders (`extracted/`, `UnityProject/Assets/_Imported/`). Never commit `.MAP/.BLK/.BSP/.SPR/.IMG/.VOC/.FLI/.ENC` files or anything derived from them (PNGs, WAVs, meshes). Check `git status` before every commit.
2. **Verify against real data, don't guess.** When a format doc (ours or a reference repo's) disagrees with what the bytes show, trust the bytes, write the discrepancy into `docs/FORMATS.md` under "Open questions", and tell the user. Never invent a structure to make a parser "work".
3. **Reference repos are read-only.** `reference/` holds cloned third-party repos. Read them, cite them in docs, and port logic only where the license allows (mattseabrook/Quarantine is Apache-2.0: keep attribution in `THIRD_PARTY_NOTICES.md`). Check quarantine-decode's license before porting its code. If it has none, reimplement from the documented format instead of copying.
4. **Every tool gets a GUI.** The user wants a GUI for any utility, not just a CLI. A CLI is welcome *in addition* (for batch/automation).
5. **Minimal setup.** Prefer self-contained tools. If a heavy dependency saves real work, use it, but install it yourself (winget/dotnet tool/direct download) and note it in `docs/SETUP.md`.

## Environment
- Windows 10/11, Visual Studio 2022, Git Bash available. The user is newer to Git, so write clear commit messages and don't do anything history-rewriting.
- Language: **C#** everywhere. Python only if a reference tool requires it (and isolate it in a venv; the user's global Python environment is flaky).
- Game data path: env var `QUARANTINE_DOS_DIR`. Fail with a clear message (and in GUIs, a folder picker) if it's unset or missing expected files.

## Repo layout
```
/CLAUDE.md
/docs/                 FORMATS.md, SETUP.md, PROGRESS.md, ARCHITECTURE.md, screenshots/ (gitignored if they contain game imagery)
/reference/            cloned third-party repos (gitignored or submodules; never modified)
/src/Quarantine.Formats/        netstandard2.1 class library: all parsers, no Unity/WinForms deps
/src/Quarantine.Formats.Tests/  xUnit tests (skip gracefully when game data is absent)
/src/Quarantine.Explorer/       WinForms (.NET 8) asset explorer GUI
/src/Quarantine.Cli/            CLI exporter
/UnityProject/                  Unity project
/tools/                         third-party binaries fetched by scripts (gitignored), plus the fetch scripts themselves
/extracted/                     export output (gitignored)
```
`Quarantine.Formats` must stay **netstandard2.1** so Unity can consume the exact same DLL.

## Working conventions
- At the end of every step, update `docs/PROGRESS.md` with what was done, what's verified, what's unverified, and open questions. Then commit.
- Debug utilities are encouraged: hex views, overlays, toggles, and "dump this to JSON" buttons speed up testing.
- When you finish a step, give the user a short summary and a checklist of what they should eyeball to confirm it works.

## Session start (automation)
At the start of EVERY session, before doing anything else, read `Prompts/RUNNER.md` and follow section 0.
If the user's message is just "continue", "go", or similar, that means: resume the runner.
