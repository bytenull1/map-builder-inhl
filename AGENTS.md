# AGENTS.md - rules for AI agents in this repository

**Map Builder** is a BepInEx 5 editor for assembling and playtesting station prefabs from stock
Isolated Inhale modules. Build and release instructions live in [CONTRIBUTING.md](CONTRIBUTING.md).

---

## 1. Where knowledge lives

**Docs for where and why, code for what.**

- To find code, start from the [documentation index](docs/README.md) or the
  [architecture map](docs/architecture.md). Use targeted searches to find the relevant methods.
- Before changing behavior, read the topic doc and the invariants it links.
- Use code to establish current behavior and topic docs to establish intended behavior. Correct
  stale documentation alongside the change. Treat violations of documented rules as bugs.
- Keep `LAST_SESSION.md` as an uncommitted local handoff with the latest work, relevant commits,
  pending verification, and what the next session needs to read or check.
- Use [stock assets](docs/stock-assets.md) for locators and measurements, [station prefabs](docs/station-prefabs.md)
  for draft data and file behavior, and [playtest lifecycle](docs/playtest.md) for scene and room state.
- **Evidence in the game folder:** the BepInEx log `BepInEx/LogOutput.log`, saved stations in
  `BepInEx/config/MapBuilder/Prefabs/`, and the draft recovery file
  `BepInEx/config/MapBuilder/Recovery.station.json` when present.
- Keep [asset exports](assetripper/README.md), [decompiled code](decompiled/README.md), reference
  DLLs, game binaries, saves, logs, and test evidence local.

**One fact, one home.** State each invariant in its owning topic. Other docs and code link to it.

---

## 2. Debugging

1. **Evidence first.** Read the relevant code, saved prefab or recovery data, scene, and logs
   before proposing a mechanism. Cite station IDs, doorway sides, dimensions, log lines, or `file:line`.
2. **Cross-check** a load-bearing measurement two independent ways. Verify stock asset locators,
   measurements for snapping or placement, and room lifecycle against the installed build and
   available scene evidence. Recheck earlier claims that affect the diagnosis.
3. **Trace the failure.** Distinguish the symptom, mechanism, root cause, and contributing defects.
   Check whether the proposed cause accounts for all the evidence and note any uncertainty.
4. **Prefer one invariant to many exceptions.** State the broken rule in one sentence. If you add a
   special case, say why the general rule can't cover it.
5. **Narrow changes.** Identify the affected file or method and explain why it is the narrowest
   safe place. Check how it interacts with other changes in the batch.
6. **Verification is separate from implementation.** Confirm a fix with a test or capture.
   When logs are the verification signal, name the expected line and the line that would disprove
   the fix. Report which checks were offline and which ran in the game.
7. **Observability.** Any state machine that can stall must log why. Throttle repeated messages.
8. **Trace conclusions to evidence.** Cite the code path, measurement, cause-and-effect chain, and
   a test that could disprove the conclusion. If the trace is incomplete, call it a hypothesis.

For non-trivial investigations, lead with the verdict. Give the evidence, root causes, fixes,
expected and falsifying validation signals, and docs to update. For a small edit or short question,
give the answer and the evidence it rests on.

---

## 3. Code conventions

- Keep comments short. Link to the owning topic when the reason needs context. Use plain
  capitalization in comments and documentation.
- Use braces for nested control flow and for all branches when any branch in the chain uses braces.
  A single simple guard can fit on one line within 120 columns.
- Reuse preallocated buffers and use NonAlloc overloads for repeated physics queries.
- For null-forgiving operators, document the guard the compiler cannot see. Use explicit checks
  for nullable Unity objects so destroyed objects are handled correctly.
- Keep one-off tools local. Commit tools contributors will run again.
- Use assemblies from the installed game. Prefer direct calls, typed HarmonyX injection, and
  startup-bound typed accessors. Keep HarmonyX hooks and game-member binding in
  `Game/GameInternals*.cs`. Log missing members once with the affected feature.
- Keep in-memory models and copies typed. Keep Newtonsoft.Json and JSON tokens at format
  boundaries that need them. Preserve existing saves, prefab schemas, and public APIs.
- Keep nullable analysis and warnings as errors. Keep the plugin surface internal where BepInEx
  permits it. Log failures at Unity boundaries and restore game state on exit, scene change, or error.
- Keep draft data independent of Unity object lifetimes. Preserve station IDs, room ownership,
  and doorway sides through edits and file round trips. Keep editor and playtest state isolated
  from the campaign.
- Use UTF-8 without BOM and LF for tracked text.

**Match verification to the change.** Run `python tools/doccheck.py` for documentation changes.
Build Debug and Release for code or build changes. For a small, isolated change, run the affected
tests or harnesses. Run the full suite when the change spans several areas, a targeted run cannot
cover the regression risk, or the release procedure or user calls for it. In your reply, report
what you ran and any relevant checks still pending.

**Run Stryker only when mutation results are needed** to change or evaluate the checks, or when
the user requests it. Limit the run to the relevant harnesses unless broader results are needed.

**Map Builder checks.**

- Build the [solution](MapBuilder/MapBuilder.slnx) using the [build instructions](CONTRIBUTING.md#build).
- Use [StationChecks](docs/testing.md#xunit-and-stryker) for station behavior and
  [EntrypointChecks](docs/testing.md#preloader-patcher-checks) for the preloader patcher.
  StationChecks needs game references and runs locally. CI runs doccheck and EntrypointChecks
  and builds GameCompat.
- Run [GameCompat](tools/GameCompat/README.md) after game updates or changes to reflection or Harmony hooks.

Agents may launch or operate the game only on explicit user request.
Follow the [development install steps](CONTRIBUTING.md#build) for an authorized run.

---

## 4. Documentation rules

Docs describe current behavior for players and contributors. Explain why a rule exists and what
breaks if it is violated. Use short sentences and remove stale text when editing a topic.

Keep verification status, dates and session markers, play diaries, capture references, and
future test plans in the local handoff or task reply. Describe known limitations in the topic
that owns them.

When you change behavior:

1. Update the topic doc that owns the subject. Edit a changed invariant where it is already stated.
2. Keep setup and release commands in [CONTRIBUTING.md](CONTRIBUTING.md).
3. Keep anchors stable. If a heading moves or changes, update its incoming links.
4. Update `LAST_SESSION.md` with what changed, relevant commits, pending verification, and what to
   read or check next. Put the newest section first and condense older entries when their pending
   work is resolved.
5. Run `python tools/doccheck.py`.
