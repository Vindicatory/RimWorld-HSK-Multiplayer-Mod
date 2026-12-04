# RimWorld HSK Multiplayer Lab

- Add an automated regression test with every fix. See [Run and add regression tests](README.md#run-and-add-regression-tests) for test locations and commands.
- Store new Multiplayer source and test files under `overrides/multiplayer/files/`. Generate patches for edits to existing upstream files with `lab.ps1 -Action ExportPatch`.
- Keep Markdown and code comments in English.
- Read [PROGRESS.md](PROGRESS.md) before continuing desync work. Update it when a finding, verification result, or next step changes.
- Treat `/fix`, `/check`, `fix desyncs`, and equivalent requests to check or fix desyncs as the full desync workflow. Review the latest archives and both peers' logs, identify the earliest evidenced divergence, and check related features and active mods for the same mechanism. Implement the widest fixes supported by the evidence, add automated regressions, and run the relevant checks. Improve diagnostics or the static audit where they can catch the same class of failure. Record findings, verification, and unresolved evidence gaps in `PROGRESS.md`. Deploy the verified build to Quicktest when the profile is available and RimWorld is closed. The user runs RimWorld and in-game checks.
