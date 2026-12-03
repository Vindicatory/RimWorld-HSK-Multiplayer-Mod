# RimWorld HSK Multiplayer Lab

- Add an automated regression test with every fix. See [Run and add regression tests](README.md#run-and-add-regression-tests) for test locations and commands.
- Store new Multiplayer source and test files under `overrides/multiplayer/files/`. Generate patches for edits to existing upstream files with `lab.ps1 -Action ExportPatch`.
- Keep Markdown and code comments in English.
- Read [PROGRESS.md](PROGRESS.md) before continuing desync work. Update it when a finding, verification result, or next step changes.
- For every desync review, identify the earliest evidenced divergence and look for the same failure mechanism across related features and active mods. Propose the widest fix supported by the evidence, name any diagnostic or audit improvements that would catch the class earlier, and record confirmed gaps in `PROGRESS.md`.
