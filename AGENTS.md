# RimWorld HSK Multiplayer Lab

- Publish to GitHub only when the user explicitly requests publication for that release.

- For `/fix`, `/check`, and equivalent requests, read [PROGRESS.md](PROGRESS.md), the latest launcher or full-test report, both peer logs, and the desync archives first. Identify the earliest evidenced divergence and check related features and active mods for the same cause. Apply the widest fix supported by the evidence, including for startup failures, exceptions, and test failures.
- Add an [automated regression](README.md#run-and-add-regression-tests) for every fix and run it. Extend the audit or diagnostics when they can catch the same issue. Deploy verified builds to an available Quicktest profile when RimWorld is closed. The user runs the game and in-game checks.
- Report the evidence, fixes, and verification briefly, including when a run has no new issue. End fix reports with a short imperative English commit subject.
- For each desync, give a brief estimate of how likely players are to encounter it in normal gameplay. Use a qualitative estimate and mention the trigger or uncertainty. Avoid extra investigation just to estimate frequency.
- Keep PROGRESS.md brief and current. Replace superseded entries and retain counts, evidence, verification, open causes, and next checks. After each milestone, report implemented and paired-verified coverage separately, with named denominators and what remains. Retrieve older detail from Git history.
- Search large reports by run, case, or method before reading excerpts. Put scratch files under `.lab/tmp/` and remove them after verification. Preserve the current build, saves, replays, latest desync archives, and paired reports and inventories used for cumulative coverage.
- Store new Multiplayer source and tests under `overrides/multiplayer/files/`. Use `lab/Lab.cmd ExportPatch` for changes to upstream files. Write Markdown and code comments in English.
- For command scenarios, resolve callbacks against the retained runtime inventory and inspect the active profile's pinned `Assembly-CSharp.dll` for version-specific behavior. Use normal incremental `lab/Lab.cmd Build`, then `lab/Test-HSK.cmd multiplayer` and `lab/Lab.cmd Deploy -Profile HSK -Run quicktest` once the batch is ready.
