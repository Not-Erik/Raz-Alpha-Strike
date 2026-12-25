# Codex operating contract
Read this file first. Documentation/Campaign_Rules.md is authoritative for campaign rules and overrides conflicting older decisions. General project design is in Documentation/Game_Design.md; read only relevant numbered sections plus the corresponding specialist file. Do not make gameplay decisions, invent rules or silently resolve conflicts. Ask owner for unresolved design; record evidence and proposed options. Latest explicit owner decision supersedes older proposals. Treat provisional values as configurable and unverified source claims as blocked until checked.
Before changes: inspect repository, git status, exact Unity version, existing tests and relevant source/errata. Use verified native-first workflows; do not assume MCP/plugin availability. Never overwrite unrelated work, commit secrets, upload private references or redistribute unlicensed assets. Make small scoped changes; run targeted tests and build where feasible; report commands, results, failures, changed files and remaining risks. Update CHANGELOG and affected specs only when justified. Do not claim tests passed without execution. Stop at milestone gate for owner review.

Push future validated commits to `origin/main` on the public `Not-Erik/Raz-Alpha-Strike` repository unless the owner directs otherwise. Keep unrelated working changes out of commits. Before pushing, verify the target and review all outgoing commits for PDFs in any casing or location, private assets and data, credentials, Unity caches and builds, and oversized files. Use the shared `.gitignore` and keep restricted source files and asset-inclusive builds local. Stop on audit failures or integration conflicts that cannot be safely resolved. Use fast-forward pushes only, preserve existing history, and verify the remote and local hashes after pushing. See [the development guide](Documentation/Unity_Development_Guide.md#github-publication-workflow).

Write all generated reports to `D:\UnityDev\Reports`. Create the directory when needed. Use this location for new reports and updates across sessions and compactions. The desktop shortcut remains on the Desktop.

After every successful Windows standalone build, automatically update the existing Desktop `AlphaStrike.lnk` to the new executable and its containing directory. Preserve the shortcut name, icon and launch arguments. Keep the Unity `DesktopShortcut` build hook and `Tools/Update-DesktopShortcut.ps1` in sync. Verify the saved target and working directory during build validation. Leave the shortcut untouched on failed or cancelled builds.

For tactical alpha Phases 5G through 6G, validate each milestone before continuing and keep separate local commits and reports. Publication for this series requires a verified private origin as well as the existing exclusions audit.

Use [the tactical alpha gate](Documentation/Tactical_Alpha.md) to reproduce the tactical regression, seeded battles, and
Windows rendering measurements. Read the individual and consolidated reports before starting Phase 7 work.

For Phase 7 strategic development, use [Strategic Map](Documentation/Strategic_Map.md) for the offline converter, source provenance and rules. Read MekHQ archives without launching MekHQ. Keep source and derived strategic data, override exports and asset-inclusive builds external and local. Require a private origin before publishing Phase 7A code and audit outgoing history against the existing exclusions. The atlas is a historical browser. Campaign progression and travel execution require their own milestones.

The approved political atlas uses Terra-centered flat-top 10 LY display cells. Preserve deterministic named-system relocation and keep astronomical coordinates authoritative for navigation. Use the standalone strategic benchmark in Documentation/Strategic_Map.md for atlas rendering changes. Keep its captures and datasets local.

Campaign work follows [Campaign Rules](Documentation/Campaign_Rules.md) and the [monthly transaction boundary](Documentation/Campaign_Calendar.md). Preserve external campaign saves, integer C-Bill amounts and deterministic previews. Require confirmation and a persisted revision check for campaign transactions. Keep campaign snapshots and trade, travel or contract exports out of Git.

Phase 7 validation uses the campaign Edit/Play Mode suites and the standalone atlas benchmark. Keep military service, salvage, battleground settlement and pending battle saves independently idempotent. A milestone report lists which manual flows and long-running fixtures were exercised and which campaign systems remain partial.

Phase 8 follows [Strategic Simulation](Documentation/Strategic_Simulation.md). Keep military PV separate from
company cash and equipment, use the monthly transaction boundary, and preserve astronomical routing and
restricted external data. Keep the checklist and separate validated local commits current through compaction.
Compare seeded baselines before tuning strategic defaults. Keep Phase 8 local.
