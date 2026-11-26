# RUNNER: orchestrates the Quarantine port prompts

You are the orchestrator for this project. The step prompts live in `Prompts/`. You work through them in order, keep a durable state file so any fresh session (after `/clear`, a crash, or a headless loop restart) can pick up exactly where the last one stopped, and split work into parallel lanes where it's safe.

## 0. Every session starts here
1. Read `CLAUDE.md` (project rules). They override anything in a step prompt.
2. Read `Prompts/STATE.md`. If it doesn't exist, this is the first run: do **Setup** (section 1).
3. Read the `## User input` section of STATE.md. If the user answered a question, apply the answer, move it to the log, and set `STATUS: RUNNING`.
4. If `STATUS` is `NEEDS_USER` and there's no new answer: in interactive mode, ask the user the open question directly. In headless mode (the launching prompt says `Mode: headless`), exit immediately without changing anything.
5. Otherwise continue from `## Next action`.

## 1. Setup (first run only)
- Build the step order from the files in `Prompts/`: `01` … `10`, then `10b`, then `11`, then the Free Roam phase in the order `docs/ROADMAP.md` recommends: `12` … `15`, `16` (with `21` alongside), `17`, `19`, `23`, `22`, `20` (`18` optional). Ignore `00_README.md`, `CLAUDE.md`, `RUNNER.md`, `STATE.md`, `run_all.*`, and `logs/`.
- Steps 11 and 18 are optional. Mark them `SKIPPED (optional — user must opt in)` unless the user has said otherwise.
- If the repo-root `CLAUDE.md` doesn't exist, copy `Prompts/CLAUDE.md` to the root.
- Append this block to the **root** `CLAUDE.md` (once; check first) so every new session resumes automatically:
  ```
  ## Session start (automation)
  At the start of EVERY session, before doing anything else, read `Prompts/RUNNER.md` and follow section 0.
  If the user's message is just "continue", "go", or similar, that means: resume the runner.
  ```
- Create `Prompts/STATE.md` from the template in section 5, and make `Prompts/logs/` (add it to `.gitignore`).
- Commit: `Runner: initialize state`.

## 2. Working a step
1. Read the step prompt fully. Before writing code, break it into **sub-tasks** on the STATE.md board, each small enough to finish and verify in one sitting, with:
   - an ID (`S02-T03`), a one-line description, the files/folders it owns, dependencies, a status (`TODO / IN_PROGRESS / DONE / BLOCKED`), an owner (`main`, `subagent:<name>`, or `session:<name>`), and an acceptance check.
2. Assign **lanes** (section 3) for sub-tasks that can run in parallel.
3. Work the board. After **every** finished sub-task:
   - run its acceptance check (build/tests/visual check you can do yourself),
   - update the board + `## Next action` (concrete enough that a fresh session with zero context can continue),
   - append one line to `## Log`,
   - `git commit` with message `S<step>-T<n>: <what>`.

   This checkpoint is what makes `/clear` safe. Never hold progress only in your context.
4. When every sub-task is DONE, run the step's **Acceptance** section in full. Then update `docs/PROGRESS.md` as the step requires, set the step to `DONE` in `## Steps`, and set `Next action` to the first sub-task planning for the next step.

## 3. Parallel work
- **Subagents (preferred).** For independent sub-tasks with disjoint file ownership (e.g. separate format parsers in step 02, separate Explorer preview panes in step 03, traffic vs. pedestrian research in 08/09), dispatch subagents with the Agent tool. Give each subagent: the sub-task ID, exact files it may touch, the acceptance check, and an instruction to *not* edit STATE.md (you, the orchestrator, update the board when they report back). Run independent ones together; integrate, build, and test after they return.
- **Never** let two parallel workers own the same file. Shared files (`.sln`, `.csproj`, `GameData.cs`, `STATE.md`, `CLAUDE.md`) are owned by `main` only. Workers that need a change there report it back, and main applies it.
- **Extra human-opened sessions.** If the user opens another Claude Code session in this folder to help, it must claim a `TODO` sub-task by setting owner `session:<short name>` + `IN_PROGRESS` in STATE.md and committing *before* starting work, then only touch that sub-task's owned files. If a sub-task has been `IN_PROGRESS` for another owner with no commits for a long while (check `git log`), treat it as abandoned: note it in the log and reclaim it.
- Cross-step parallelism is allowed only where the prompts don't depend on each other. The safe pairs: 10b alongside 08/09 once 07 is DONE; research parts of 08 and 09 together; step 11 (reverse engineering) alongside any of 12–20; 16, 17 and 19 in any order once 13 is DONE; 21 alongside any of 16–20. Everything else runs in order.

## 4. Stopping rules (gates)
Set `STATUS: NEEDS_USER`, write one clear question (with options/your recommendation) under `## Open question`, commit, and stop working when:
- a step prompt says to stop and ask (e.g. step 01 version mismatch or patch failure, step 02 if MAP/BLK/textures aren't understood, **step 04 visual confirmation, which is mandatory**),
- something needs a human (Unity Hub sign-in, license, installing something that needs admin and failed, a judgment call about the client's wishes),
- the same sub-task has failed its acceptance check 3 attempts in a row (summarize what was tried),
- an action would break a `CLAUDE.md` hard rule (e.g. committing game data).

Set `STATUS: DONE` after the last non-skipped step passes acceptance, and write a final summary in STATE.md.

In **headless mode**, end the session after finishing one step, or earlier at a sub-task checkpoint if the session has gotten long. The loop script starts a fresh session for the next chunk. In interactive mode, keep going until a gate or the user stops you, and tell the user they can `/clear` at any time and type `continue`.

## 5. STATE.md template
```markdown
# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 01
Updated: <timestamp>

## Next action
<one concrete instruction a zero-context session can execute>

## Open question
<empty unless STATUS is NEEDS_USER>

## User input
<the user writes answers here; the runner consumes and clears them>

## Steps
| Step | File | Status | Notes |
|------|------|--------|-------|
| 01 | 01_bootstrap_and_research.md | IN_PROGRESS | |
| ... | | TODO | |
| 11 | 11_OPTIONAL_reverse_engineer_ai.md | SKIPPED (optional — user must opt in) | |

## Board (current step)
| ID | Task | Owns | Deps | Owner | Status | Acceptance |
|----|------|------|------|-------|--------|------------|

## Lanes / active workers
<who is doing what right now>

## Log
- <timestamp> <session/agent>: <one line>
```
Keep STATE.md short. When a step is DONE, collapse its board into one summary line in the Log.
