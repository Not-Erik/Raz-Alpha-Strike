# Unity 6000.7.0f1 on Windows

Reviewed 2026-12-15. Use the installed Editor for unattended work. For interactive scene changes, start with the Editor UI or a small C# Editor method tracked in Git. Add Unity CLI and Pipeline later only if Codex needs live Editor access.

Local checks confirmed Unity.exe product version 6000.7.0f1_ea2b73bb28cf, the WindowsStandaloneSupport directory and Git on PATH. This PowerShell session could not resolve codex, unity or unity-cli. A different terminal may have its own PATH. The commands below were checked against official documentation. No Editor, project, license, MCP connection, tests or build were exercised.

## GitHub publication workflow

Publish validated project commits to `origin/main` at `https://github.com/Not-Erik/Raz-Alpha-Strike` unless the owner directs a local-only workflow. Retain milestone gates and existing Pipeline validation. Stage only the validated scope and preserve unrelated changes.

Fetch `origin/main` before publishing and verify authentication, the target and its owner-approved public visibility. Review the staged paths and every outgoing commit. Exclude all PDFs, installed private portraits and models, private terrain and catalogs, restricted source archives, Unity caches and player builds, and credentials. The shared `.gitignore` protects known paths. Inspect content and blob sizes as well, since renamed files and historical blobs can bypass path rules. Use the documented local importers to restore private assets. Keep builds that include those assets local.

Use a normal fast-forward push and confirm the remote `main` SHA matches local `main`. If the audit fails or the remote diverges, preserve both histories and resolve only safe conflicts before verifying again. A force push or history rewrite is outside this workflow.

```powershell
git remote get-url origin
git fetch origin main
git diff --cached --name-status
git log --oneline origin/main..main
# After validation and outgoing-content review pass
git push origin main
git rev-parse main
git ls-remote origin refs/heads/main
```

## PowerShell workflow with the installed Editor

Use an activated Editor. Close any Editor holding the same project before batch runs. Replace Example with the intended folder. Logs go outside Assets. In PowerShell, piping the GUI executable to Out-Host waits for it to finish.

```powershell
$u = 'C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe'
$p = 'D:\UnityDev\Example'
$out = 'D:\UnityDev\Example-Artifacts'
New-Item -ItemType Directory -Force -Path $out | Out-Null
function Invoke-UnityBatch([string]$step, [string[]]$flags) {
    $log = "$out\$step.log"
    & $u -batchmode -logFile $log @flags | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Unity failed ($LASTEXITCODE). See $log" }
}
```

### 1. Create once or open an existing project

Run creation only for an unused path. For a specific render pipeline, choose a template in Hub or supply -cloneFromTemplate with a compatible local template archive.

```powershell
if (Test-Path $p) { throw "Choose a new project path" }
Invoke-UnityBatch create @('-createProject',$p,'-quit')
```

For an interactive session use `& $u -projectPath $p`. Save and close before resuming batch work.

### 2. Edit scenes safely

For repeatable changes, put a public static parameterless method such as SceneTasks.UpdateScene in Assets/Editor/SceneTasks.cs. Use EditorSceneManager.OpenScene on a known Assets/...unity path, find or create objects by stable identifiers, update components, mark the scene dirty and check EditorSceneManager.SaveScene returns true. Throw on failure. Run twice and review git diff for duplicates or unintended serialized changes. Keep .meta files with assets.

```powershell
# Requires the project-defined method above
Invoke-UnityBatch scene @('-projectPath',$p,'-executeMethod','SceneTasks.UpdateScene','-quit')
```

### 3. Import, compile and test

```powershell
Invoke-UnityBatch compile @('-projectPath',$p,'-quit')
foreach ($mode in 'EditMode','PlayMode') {
    $xml = "$out\$mode-$([guid]::NewGuid()).xml"
    Invoke-UnityBatch $mode @('-projectPath',$p,'-runTests','-testPlatform',$mode,'-testResults',$xml)
    if (!(Test-Path $xml)) { throw "Missing results for $mode" }
    ([xml](Get-Content -Raw $xml)).DocumentElement | Select-Object total,passed,failed,skipped,result
}
```

Opening in batch imports changes and compiles affected scripts. Check compile.log for compiler and package errors. This checks Editor assemblies only. Tests require Unity Test Framework and discoverable test assemblies. Let the runner exit on completion, omitting -quit. Inspect the NUnit XML and reject failures, unexpected skips or zero tests. Preserve logs and XML even on nonzero exit.

### 4. Capture a screenshot

In a graphics-enabled Play Mode session, set the Game view resolution, wait for the target scene and camera to settle, then call this once from a runtime script with the output directory already present.

```csharp
UnityEngine.ScreenCapture.CaptureScreenshot(@"D:\UnityDev\Example-Artifacts\game.png");
```

Allow rendering to continue and verify the PNG before stopping. Avoid -nographics and immediate -quit. For unattended capture, run a graphics-enabled player with a capture script that waits for the file before exiting. This captures game output, excluding Editor panels.

### 5. Build Windows x64

Select the Windows profile and enabled scenes in File > Build Profiles first. Use a fresh output directory for each build.

```powershell
$dir = New-Item -ItemType Directory -Path "$out\Win-$([guid]::NewGuid())"
$exe = Join-Path $dir.FullName 'Example.exe'
Invoke-UnityBatch build @('-projectPath',$p,'-buildWindows64Player',$exe,'-quit')
if (!(Test-Path $exe)) { throw 'Missing player executable' }
```

Check build.log and smoke-test the player. Distribute the entire output folder when the build is cleared for sharing. For custom scene lists or CI validation use -executeMethod with BuildPipeline.BuildPlayer and fail on an unsuccessful BuildReport.

## Optional live Codex integration

Unity's standalone CLI is free, works without a Unity AI subscription and supports live control through Unity Pipeline on Unity 6.0 LTS or later. Editor licensing and Codex usage remain separate. Unity recommends CLI-based MCP in place of the older in-Editor AI Assistant MCP server. Unity's official Codex plugin provides Unity skills for Unity 6.0+, while the CLI supplies the live connection.

In a terminal where both tools resolve, use the following sequence from the project root after the standalone CLI is available. The install line changes the project. Skip it if Pipeline is present. Open the project and wait for compilation before discovery.

```powershell
Set-Location $p
unity pipeline install
unity pipeline editors
unity command --project-path="$p"
unity mcp configure --list
```

Use the discovered commands for that Editor. Available scene, evaluation and capture tools depend on the package version. For direct CLI use, no MCP registration is required. For Codex, choose one registration route only.

```powershell
# If configure --list includes codex
unity mcp configure codex
# Alternative manual stdio registration
codex mcp add unity -- unity mcp
```

Restart Codex in the project and check /mcp. Start with a read-only scene hierarchy query. Keep only the intended Editor open when targeting is ambiguous. The Pipeline connection is local, but agent requests may send context to the model provider. Review code execution and scene saves before approving them.

## Official references

- [Unity 6000.7 Editor arguments](https://docs.unity.com/en-us/engine/6000.7/manual/unity-editor/command-line-arguments/editor)
- [Unity Test Framework command line](https://docs.unity3d.com/Packages/com.unity.test-framework@1.4/manual/reference-command-line.html) — match the project's package version.
- [ScreenCapture](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ScreenCapture.CaptureScreenshot.html) and [EditorSceneManager](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/SceneManagement.EditorSceneManager.html)
- [Unity CLI migration and licensing](https://docs.unity.com/en-us/unity-cli/replace-mcp-server-unity-cli), [Pipeline setup](https://docs.unity.com/en-us/unity-cli/unity-pipeline/unity-pipeline-package) and [CLI commands](https://docs.unity.com/en-us/unity-cli/reference/editor-project-commands)
- [Unity agent plugins](https://docs.unity.com/en-us/ai/unity-plugin/about-unity-plugin) and [OpenAI MCP configuration](https://developers.openai.com/codex/mcp/)
## Verified Windows baseline through the open Editor

From D:\UnityDev\AlphaStrike, use the existing main Editor. On 2026-12-15 these commands produced a successful 6000.7.0f1 Windows x64 player with zero warnings and errors. Choose a fresh output folder for a new baseline.

```powershell
unity command editor status
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase0/AlphaStrike.exe --confirm true
# Substitute the buildId returned above. Repeat until completed and check result.
unity command build status --id build_dbba6cc4e25c
```

## Phase 1A battlefield

Open Assets/Scenes/Battlefield.unity. This is the Windows build entry scene. The SampleScene asset remains available.

- Use the map buttons for 16 x 17, 32 x 17 and 48 x 17 fixtures. Hover a hex to inspect it. Left-click or tap to select it.
- Pan with WASD, arrow keys or middle drag. Scroll to zoom. Right-drag horizontally to rotate and vertically to tilt. Q/E also rotate. F frames the map.
- Run the following from the project root with the main Editor open and out of Play Mode. Poll recompilation before tests and poll the build using the returned ID. Use a fresh output directory or deliberately replace the previous output.

```powershell
unity command script recompile
unity command script recompile_status
unity command test run --mode editor --filter AlphaStrike.Battlefield.BattlefieldTests
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase1A/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

## Phase 1B private miniatures

Restore the supplied Atlas ZIP using Tools > AlphaStrike > Restore private Atlas meshes. Select %USERPROFILE%\Downloads\Atlas_low_poly_versions.zip. The Editor importer reads the four binary STL entries directly, leaving the ZIP and all original files untouched. Generated meshes go to Assets/PrivateUnitAssets/Resources/Units/atlas and are ignored by Git. Keep this ZIP and any build that includes these unverified assets private. A fresh checkout renders a generic proxy until restored.

The importer converts the STL axes to Unity Y-up, reverses triangle winding for the handedness change, and applies a 180-degree Atlas yaw correction so the face aligns with the base marker. All four levels share the LOD0 bottom-center pivot and fit scale. Shared material uses object-space-compatible geometry, with no required UVs. Use the ordered-entry importer with explicit axis and yaw parameters for other authorized models.

A single GLB can carry the mesh buffers for all four levels. Unity's glTFast package can export binary GLB. Portable LOD semantics would still need an agreed convention or extension and mapping to Unity's LODGroup. Use native Mesh assets for this phase. No GLB exporter was installed or tested. [Unity glTFast export](https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.14/manual/ExportRuntime.html)

Run in the project root with the main Editor open and out of Play Mode.

```powershell
unity command test run --mode editor --filter AlphaStrike.Battlefield
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase1B/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

Click or tap a unit to select it and show the bottom-left info panel. Double-click or double-tap to focus. Use Escape or a stationary right-click to clear selection. Right-drag still orbits and tilts. F frames the map.

## Phase 1C movement planner

Select a friendly unit with a remaining activation. Amber pluses mark reachable hexes. Hover to preview the cheapest path. Click a tile to lock a waypoint and click other reachable tiles to extend the route. Press and hold the last waypoint, move the pointer beyond the dead zone to snap the ghost to a world-space hexside, then release on the board to commit position and facing. For stationary facing, hold at the origin after the double-click focus interval.

A stationary right-click backs out of facing selection or undoes the last waypoint. Escape cancels the movement plan. A press that starts on UI cannot confirm movement. Releasing a board hold over UI or losing focus returns to planning with the route intact. The existing camera controls are unchanged, including double-click focus at the start of a plan. Selecting a different unit during planning requires cancellation first. Each friendly fixture gets one activation per map load. The directional input path accepts a pointer position. Directional touch gestures and device testing are pending.

```powershell
unity command test run --mode editor --filter AlphaStrike.Battlefield
unity command test run --mode playmode --async-tests true --filter AlphaStrike.Battlefield.MovementPlayModeTests
unity command test status --id 'REPLACE_WITH_TEST_ID'
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase1C/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

## Phase 1D tactical HUD

Click or tap a unit for its compact card. Click the unit name for the full readout. Hover or tap a critical icon or ability tag for its explanation. The Roster drawer selects a unit or selects and focuses it. Log records confirmed movement. Menu contains the test-map buttons, level-1 and level-2 elevation test starts, and persistent UI scale controls. The action strip displays the remaining movement allowance. The top bar displays the fixed prototype turn, Movement phase and objectives drawer. Abilities and combat statistics in the Atlas test configuration are explicitly marked prototype.

After previewing or locking waypoints, the ghost faces the final travel segment. A route with no steps keeps its starting facing. Tap or click the last waypoint and release to accept that facing. Hold and drag to override, then release on the board. Existing cancel, undo, amber overlays and camera controls remain available.

```powershell
unity command test run --mode editor --filter AlphaStrike.Battlefield
unity command test run --mode playmode --async-tests true --filter AlphaStrike.Battlefield
unity command test status --id 'REPLACE_WITH_TEST_ID'
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase1D/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

## Phase 2A turn controls

Initiative is seeded and now rolls automatically. The top bar shows the acting side and remaining activations. Select a unit from that side and use the existing planner, or select Hold to spend its activation while preserving facing. Both teams use the same mouse/touch controls. Combat uses Pass side to exercise the ordered phase handoff. Effects, Heat and Next turn advance the End steps. No attacks are executed by the prototype. Menu still resets the fixture, and Log records roll totals and phase events.

```powershell
unity command test run --mode editor --filter AlphaStrike.Battlefield
unity command test run --mode playmode --async-tests true --filter AlphaStrike.Battlefield
unity command test status --id 'REPLACE_WITH_TEST_ID'
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase2A/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

## Phase 2B attack preview

After automatic initiative, finish both sides' movement. During the acting side's Combat slot, select its BattleMech, then click an opposing miniature. The right-side panel shows range, modifier breakdown, target number and exact success fraction. Amber marks a legal shot and red marks a rejected one. Pass side advances combat without executing any attack.

```powershell
unity command test run --mode editor --filter AlphaStrike.Battlefield
unity command test run --mode playmode --async-tests true --filter AlphaStrike.Battlefield
unity command test status --id 'REPLACE_WITH_TEST_ID'
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase2B/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

### Phase 2B acceptance revision

Initiative rolls automatically on load and when the next turn starts. In Movement or Combat, Shift+Space spends the selected eligible unit's action. During Combat, select an acting unit and use Ctrl+Tab or click an enemy to preview, including illegal targets. Space or Declare commits a legal declaration only. Click Skip to forgo that unit's attack and Pass side to hand off combat. The line is solid green for a clear legal shot, solid purple for a covered legal shot, and dashed grey for any illegal shot. A red rim identifies the target. No attack rolls or damage occur.

Small has four Atlas fixtures. The original pair has clear LOS at setup. The east-side allied Atlas at (14,8) has a covered four-hex lane to the original enemy at (10,9). The east-side enemy at (14,7) is blocked from the original ally. From Menu > Start on level 2, the level-3 rough at (12,6) is reachable during the allied activation.

## Phase 2B.1 movement actions

Select an eligible unit, then use 1 Ground, 2 Sprint, 3 Jump or 4 Hold. The numbered icon bar also accepts clicks and taps. Ground and Sprint keep the existing waypoints. Jump selects a single landing, shows a trajectory and still uses hold-to-face and release-to-confirm. All four Small-map test Atlases can jump their full 12-inch MV (6 hexes) in fixture data. Movement 5 selects Charge/Ground and 6 selects DFA/Jump. V selects DFA in Jump, otherwise Charge/Ground. Jump and DFA hide on non-jump units. Combat 5 or V selects Melee when an enemy is in legal contact and arc. Attack switches back to weapons. In Charge/DFA mode, hover a highlighted enemy that has moved, click to lock the approach, then press Space to commit movement and queue the attack. Space also declares a selected legal Melee attack. Rolls and effects are deferred. Sprint is enabled in the test battle. Menu cycles animation through Instant, 1×, 2× and 4×. In Combat, the bar offers Attack, Next Target and Skip. Ctrl+Tab cycles targets. Space and Shift+Space retain their combat actions.

```powershell
unity command test run --mode editor --filter AlphaStrike.Battlefield
unity command test run --mode playmode --async-tests true --filter AlphaStrike.Battlefield
unity command test status --id 'REPLACE_WITH_TEST_ID'
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase2B1/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

### Phase 2B.1 controls revision

The next eligible acting unit is selected at phase and side handoffs or after its action. Click eligible units or use Tab to change acting units. During combat use Ctrl+Tab or Next Target for enemies. Space confirms the locked movement route and facing, including an active aim, or the current legal attack. Hover alone cannot confirm movement. Shift+Space skips the current action. Objectives, Roster and Log are under Menu. The card displays movement allowances in hex equivalents. The simulation continues to calculate movement in inches.

## Phase 2C attack resolution

The fixture starts in Standard. In Menu, cycle **New battle** through Standard, MAR and Dual-Factor, then select a test map to start a battle with that method. Finish movement for both sides. Click or Ctrl+Tab to choose an opponent. The shot panel shows TN, the probability of at least one hit and potential damage. Space declares an attack. V or 5 selects an eligible Melee attack. Charge and DFA remain Movement declarations and use their existing second-click or Space confirmation. **Pass side** resolves the acting side's declarations. Menu > Log shows the method, dice, hits, damage, self-damage and critical checks. Readouts intentionally remain unchanged until the damage-application milestone.

From the repository root with the main Editor open and out of Play Mode:

```powershell
unity command script recompile
unity command script recompile_status
unity command test run --mode editor --filter AlphaStrike.Battlefield
unity command test run --mode playmode --async-tests true --filter AlphaStrike.Battlefield
unity command test status --id 'REPLACE_WITH_TEST_ID'
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase2C/AlphaStrike.exe --confirm true
unity command build status --id 'REPLACE_WITH_BUILD_ID'
```

## Phase 2C.1 combat flow

The upper-right overlay shows the latest five battle events. Menu > Log retains the full entries. The floating attack preview follows hovered or selected targets. Weapon odds use the battle's selected resolution method. MAR and Dual-Factor show the chance of one or more damage, the hit chance for each point and the damage range. Standard and physical attacks show hit odds and damage on a hit. Charge/DFA also show self-damage.

For Charge or DFA select the action, then a moved opponent. Ctrl+Tab also selects an eligible contact target. Yellow borders identify legal destination hexes. Hover a hex to preview its route and facing. Click a destination, then click it again or press Space to commit. Undo returns to destination picking and Escape cancels. The actor faces the target across their shared hexside. Verified against AS:CE pp. 45–46 and 68 and errata v7.02 pp. 8–9.

Combat hands off automatically after the acting side exhausts its legal actions. It checks weapons, buildings and Melee before skipping a unit. Queued Charge/DFA resolve at handoff. Hold remains available in Movement. The handoff stops at End so the existing End controls still apply. See Phase 2C above for Pipeline commands, using the Phase2C1 artifact path for this milestone.

Phase 2C.1 refinement: The floating preview shows only probability and damage. The detailed attack panel stays available for every attack type, with Lucide check and X controls for Declare and Skip. Before confirming Charge or DFA, activate it again to return to normal Ground or Jump and retain a compatible route. Other movement modes revalidate the destination. Confirmed declarations remain binding.

Phase 2C.1 HUD refinement: The compact detail panel displays the target's model designation and retains the check/X controls. Selecting a target centers the camera at the current zoom and angle. Hover leaves the camera alone. Combat keys are 1 Attack, 2 Next Target, 3 Melee and 4 Skip. Space, Shift+Space, V and Ctrl+Tab retain their roles. The prototype Atlas designation is ATLAS-TST-1.

Phase 2C.1 responsive HUD: Unity text measurement sets the minimum detail width from the longer reference line. Layout expands for longer attack details and scales down only if needed to fit the viewport. The yellow check declares. The white X clears the selected target while keeping the acting unit and attack mode. Skip remains combat key 4 or Shift+Space.

## Phase 2D damage, critical hits and heat

Select a legal Short or Medium weapon target. Use the attack panel minus/plus controls to declare OV before confirming. The four fixture units have OV 2. View the recorded armor/structure damage and critical dice in Log. Continue through Effects and Heat to apply critical penalties, remove destroyed units and update heat. An elimination result offers Return to inspect the battlefield or Restart. Destruction playback follows the existing animation speed, including Instant. Use the verified Pipeline commands above with the Phase2D artifact directory.

## Phase 2D.1 selection and battlefield HUD

The four Atlas fixtures use 4 armor, 4 structure and OV 2 as placement overrides. The canonical profile stays intact. In Combat an eligible unit starts in Attack mode. Tab cycles legal targets for Attack, Melee, Charge or DFA. Outside those modes it cycles acting units. Ctrl+Tab retains the broader combat target inspection cycle. Alt+click or use Roster to inspect a unit while targeting. Inspection and clearing selection hide the action bar. Valid waypoint clicks still plan movement and an invalid second waypoint leaves the locked route intact.

Ground and Jump use board overlays without a movement instruction window. Charge and DFA share the detailed check/X panel and floating odds preview, with self-damage displayed in the detailed panel. Blue bases use #305B91 and red bases use #802E35. Ghosts inherit the same team colors. Amber selection and bright red target outlines remain.

Phase 2D.1 combat feedback: Resolved damage staggers small flashes, sparks and smoke across each model, including physical self-damage. Misses tilt the mobile model only. Effects use shared particle emitters and finish independently of combat progression. Instant suppresses feedback; 1x, 2x and 4x scale it.

Phase 2D.1 feedback refinement: Larger, brighter model-scaled impacts stagger around 0.12 seconds apart on short volleys. A clean hit clears residual miss wobble, and mixed results can show both. Ground and Sprint emit dust. Jump emits exhaust during flight and dust on landing. Heat adds model-only emission using the card palette. Instant skips transient effects and updates the heat glow immediately. Click or cycle to another eligible Charge/DFA target before confirming to recalculate approaches. An ineligible switch preserves the old locked destination.

Phase 2D.1 Charge/DFA destination-first controls (supersedes earlier contact workflow): select Charge or DFA, then click a yellow approach hex. Charge uses the normal terrain-costed Ground allowance. DFA uses Jump allowance and legal landings. The approach animates immediately. Once it finishes, eligible enemies in contact are highlighted. Hover shows the floating odds, damage and self-damage preview. One enemy click completes the move and declares the attack. The staged approach cannot be redirected, skipped or confirmed with Space. The attack still resolves in Combat.

Phase 2D.1 heat visibility: The Lit unit body keeps its existing emissive tint. A model-centered, unshadowed point light now adds local spill on hot units, with model-scaled range, the heat card palette and immediate stage updates. At heat 0 the light is off. The Windows PC URP profile already supports per-pixel additional lights in Forward+, so it required no settings changes. Windows verification used the actual gameplay camera and native render requests, comparing the cold, emissive-only, lit and cooled frames.

Phase 2D.1 unit sheets and targeting camera: The compact card and expanded information show effective S/M/L ratings, including 0*. Changed ratings use #F08080. The displays compare authoritative effective values with the printed profile. Distinct jump allowance is shown when applicable, and the expanded sheet shows effective ground and jump TMM. The detailed attack panel is anchored at the top center. Long previews scroll within the panel while confirmation controls stay visible. Clicking or cycling targets eases toward the target over 0.28 seconds at up to 15% magnification, preserving the prior zoom for return. Hover leaves the camera alone. Manual pan and zoom take precedence over the corresponding transition.


## Phase 2E.1 mixed ground fixture

Start the same Battlefield scene and use Menu > Scenarios > Mixed ground scenario. This starts a fresh battle with two Atlas fixtures, an IndustrialMech, a tracked tank, a hover scout and a wheeled support vehicle. Use Menu > Scenarios > 16 × 17 to return to the separate Atlas regression fixture. Compare the pond at columns 6–9, woods at columns 6–8 and rough with one- and two-level approaches at the east bank. End-phase logs report vehicle criticals and motive checks. Select a vehicle to verify the movement suffix and the absence of heat and jump controls.

With the main Editor open, run the existing Pipeline recompile and Edit/Play Mode suite for `AlphaStrike.Battlefield`, then build `StandaloneWindows64` to `D:/UnityDev/AlphaStrike-Artifacts/Phase2E1/AlphaStrike.exe`.

## Phase 2E.2 VTOL testing

Open Menu > Scenarios > Mixed ground scenario and select an eligible VTOL. Use −/+ to set absolute altitude. Selecting a destination's terrain level requests landing. Amber cells mark legal destinations. Red outlines mark reachable crash landings. Choose Hold (4) to restrict movement to the current hex, then adjust altitude. Space confirms directly, or click the current hex to lock followed by a second click to confirm. Shift+Space spends the activation with the existing position and altitude. For horizontal flight, use Ground or Sprint, then lock destinations and confirm as usual. A short right-click closes a drawer, cancels a combat target, undoes a movement step or clears selection. Right-drag orbits the camera.

Run the same Pipeline recompile and Edit/Play Mode suites with the `AlphaStrike.Battlefield` filter, then build `StandaloneWindows64` to `D:/UnityDev/AlphaStrike-Artifacts/Phase2E2/AlphaStrike.exe`.

### FLK testing

In the mixed ground scenario, select the Allied tracked tank in Combat and target an opposing airborne or newly landed VTOL. The detailed shot panel shows the range-specific FLK damage or assigned point rolls, damage chance and average damage. The log identifies FLK near misses separately. Change the next battle's attack method in Menu, then start a new mixed battle to compare Standard, MAR and Dual-Factor.

## Phase 2E.3 infantry testing

Open Menu > Scenarios > Mixed ground scenario. The Allied rifle platoon can move through woods and select Anti-Mech in Combat when a ground target is in contact. The opposing jump-capable battle armor shows Jump and Hold and receives the STL range modifier. Use the standard movement controls and the existing V/3 physical action. Infantry ignore facing when confirming movement. Build Windows x64 to `D:/UnityDev/AlphaStrike-Artifacts/Phase2E3/AlphaStrike.exe` through Pipeline.

## Phase 2E.4 transport testing

Open Menu > Scenarios > Mixed ground scenario. Select the Allied rifle platoon, then Load (7) and click the adjacent Test Bay Carrier. If approaching from farther away, lock a waypoint in contact and reserve 2 inches before loading. The carrier can move afterward but cannot unload until a later turn. After the carrier moves next turn, choose a highlighted legal dismount hex. Unload (8) cycles available passengers and Finish (9) closes the window. A landed passenger can use its available half movement or Shift+Space to stay on the deployment hex. The opposing battle armor can use the Omni carrier's IT or exterior mount. Repeat Load to cycle available bays. The roster and carrier details show embarked units.

With the main Editor open, run Pipeline recompile and the Edit/Play Mode tests filtered to AlphaStrike.Battlefield. Build StandaloneWindows64 to D:/UnityDev/AlphaStrike-Artifacts/Phase2E4/AlphaStrike.exe.

## Phase 2E.5 weapon and armor testing

Open Menu > Scenarios > Mixed ground scenario and finish Movement. Select the tracked tank, industrial Mech, hover scout or Bay Carrier and click a target. Use the weapon button in the existing attack panel to cycle legal profiles. Check the spotter label and line for Indirect Fire. The tracked tank has HT and FLK, and the Omni proxy has AMS and BRA. Change the next battle's attack method in Menu, start a new mixed scenario and use HT/FLK buttons to change the point allocation on an eligible shot. Space or the check confirms and the existing Log records resolution. Optional ammunition is pre-equipped on fixtures and available in Standard/MAR.

Run Pipeline recompile and Edit/Play Mode tests filtered to AlphaStrike.Battlefield. Build StandaloneWindows64 to D:/UnityDev/AlphaStrike-Artifacts/Phase2E5/AlphaStrike.exe.

### Phase 2E.5 VTOL Hold and airlift check

In the mixed scenario, select a VTOL and press 4 for Hold. Adjust altitude with −/+ or leave it unchanged. Press 4 again or Space to confirm in the current hex. For airlift testing, select either passenger beside VTL-LFT and use Load (7) before the carrier moves. Fly, then move or hold the carrier on a later turn. The battle armor can exit from a hover. Land to unload the rifle team. Click a highlighted hex and use Unload (8) to cycle passengers when applicable.

### Phase 2E.5 elevated airlift and log

The VTL-LFT starts landed on level 2. Use Load (7) with the rifle team and battle armor before moving the carrier. Click the highlighted aircraft or its hex. The first compatible bay is internal. When both bays are available, repeat Load to choose the external mount, which prevents flight. Confirm landed unloads at the local surface, regardless of its absolute level. The square movement symbol is a display change.

Roll the mouse wheel over the bottom-right combat log or Menu > Log to browse entries. The wheel stays with the log in those regions. New events follow the bottom if already there and preserve the reading position otherwise. Each battle starts with the recent log collapsed. The bottom-right turn header opens it upward while the header and phase button stay in place. The expanded log and its header together match the unit sheet height. The recent and full logs use fixed white typography. Resolved battle attacks display roll values separately from action and result icons. The current-phase icon holds in Movement, passes the acting side in Combat, or finishes End. Steps that require no input advance automatically. Available choices such as ECM modes and contested Arrow IV guidance still wait for input. The full log remains available in the upper-right Menu.

## Phase 2E.6 electronics and artillery

Open Menu > Scenarios > Mixed ground scenario. Select the Allied IndustrialMech or the opposing wheeled support vehicle to inspect the cyan perimeter, then select its mode in the final End step. The Allied scout has a probe, TAG and C3 slave. The Bay Carrier has Sniper artillery and semi-guided ammunition. In Combat, use the chevron at the end of the combat action bar and choose a support icon. Hover an icon for its explanation. Click a hex or opposing unit to preview. Click again or use Space to confirm. For artillery, a click on terrain chooses a point of impact. Read the spotter and damage information before confirming. Check the combat log for the actual impact and scatter.

Run Pipeline recompile and both AlphaStrike.Battlefield suites. Build StandaloneWindows64 to D:/UnityDev/AlphaStrike-Artifacts/Phase2E6/AlphaStrike.exe.

### Phase 2E.6 artillery range and terrain check

Open Menu > Scenarios > Mixed ground scenario. The 32×17 board includes the Long Tom Artillery Test, Arrow IV Artillery Test, Forward TAG Observer and three Artillery Range Targets. In Combat, select a gun and choose Aim artillery. Aim at or near (16,12) to test the blast rings against targets at (16,12) and (17,13). Confirm with Space or a second click. The log records the dice, final impact or scatter and affected units.

Aim at (27,12) to test a delayed shot. The preview shows its impact turn. For Arrow IV Homing, choose Aim Arrow IV homing and use the Forward TAG Observer to paint a target near the reference point during the impact turn. If several eligible targets are painted, choose one with Guide Arrow IV. Check the launch, TAG and impact entries in the log. The water at (8,5) and (8,6) provides a depth −2 visual check beside the shallow bank.

### Attack preview controls

In the top-center preview, read the target designation and range above seven modifier columns. The roll, probability and damage share the next row. Click the centered firing mode name or the right arrow to cycle forward through legal modes. Use the left arrow to cycle backward. The arrows appear only when multiple modes are legal. Use the Atlas fixture to check overheat and the mixed fixture's tracked test tank to verify mode cycling without overheat. Rule-specific details and HT/FLK roll allocation appear below the main controls when applicable.

### Windows native rendering and HUD scale

Windows starts borderless at the current display's native resolution. The validation shortcut opens on display 1, the Full HD primary monitor on this workstation. The desktop settings use 1920×1080, and the PC URP asset renders at 1.0 with 4× MSAA. The battlefield camera uses the display backbuffer with dynamic resolution and camera post-processing disabled. The HUD renders directly through the pixel-perfect overlay canvas. The former 80% UI dimensions now display as 100%. Saved values migrate once, preserving the old physical range from 80–130% as the new 100–162.5%.

The overlay HUD uses TextMeshPro and a shared Roboto Regular 400 distance-field font. The baked 2048×2048 SDF16 atlas samples the face at 90 points with 9 texels of padding. Text draws directly into the native backbuffer. The default 100% HUD uses a 1.2 canvas scale at 1920×1080, with unit local text transforms. Inline HUD icons and the hollow movement hex use the shared TMP sprite atlas built from the existing vector shapes.

After editing those vector shapes, use Tools > AlphaStrike > Rebuild HUD typography assets to refresh the inline atlas. The Roboto source font and its license are in `Assets/Battlefield/Presentation/Typography`. [Roboto Regular source](https://github.com/googlefonts/roboto/blob/main/src/hinted/Roboto-Regular.ttf)

Validate Windows rendering with a graphics-enabled player and a framebuffer screenshot. Check the capture dimensions, camera target dimensions and DPI context. A windowed screenshot follows the actual client size.

### Phase 2E.7 mixed-unit acceptance

Use Menu > Scenarios > Mixed ground scenario or Mixed air support scenario. Follow the [mixed-unit checklist](Testing.md#phase-2e7-mixed-unit-checklist) at 1920×1080 and 80% UI scale. Run full Edit and asynchronous Play Mode Pipeline tests, then build Windows x64 to D:/UnityDev/AlphaStrike-Artifacts/Phase2E7/AlphaStrike.exe.

### Phase 2F.1 ammunition testing

Open Menu, verify **Next battle ammo** is on, select the next battle's resolution method and start **Ammunition test scenario**. Use Shift+Space to finish movement. Select a named launcher, choose an enemy and cycle the firing mode. The target line includes a warm Atlas at (10,7), an airborne VTOL at (10,5), infantry at (10,9) and ground targets near (10,11). Move a TMM 2 target for the Precision near-hit test. Use the forward observer for TAG. In the existing special action menu, use Aim artillery and switch the fitted payload in its preview. Confirm with Space and check the combat log for the selected ammunition and result.

### Phase 2F.2 pilot ability testing

Open Menu and verify both next-battle toggles start on. Open Pilot ability test scenario. Use the unit card and expanded information to inspect ability text and point costs. Jump Kite to check Jumping Jack, or compare its normal and Sprint allowances. In Combat, use Keel to arm Human TRO in the attack preview. Cancel once and verify it is still available, then confirm one attack and check the critical log. Use Edge next to Aegis to compare the two Swordsman options. Repeat with the SPA toggle off and start a new fixture to check the baseline.

### Phase 2F.3 BSP and SPA testing

Open **Menu > Scenarios > BSP and pilot test scenario**. BSP and SPA default on. The default budget is Objective Raid at 12 BSP per side. **BSP test budget** cycles the four AS:CE tiers. Buy support for each side and aim/click to place any purchased minefields before pressing **Ready**. Keep each side's purchases private during local handoff.

In Combat, cycle the current side's purchased support. Aim at a unit, an impact hex, or both ends of a straight five-hex lane. Select the preview, then use Confirm, the same target click, or Space. Air Cover offers Light, Heavy or Decline as applicable. Use the existing phase button when finished. To compare effects, use a unit SPA attack in the same turn, then open **Menu > Log**. **Detailed combat log** persists and starts enabled with fresh preferences.

### Phase 2F.4 environment testing

Open **Menu > Scenarios > Storm and corrosion scenario** for night, rain, cold, force 4 wind, local EMI, solid ice and corrosive pools. Inspect outlined hexes and compare the tracked vehicle, hovercraft, infantry and BattleMech. In Combat the attack panel displays the environment TN contribution. In the final End step inspect a BattleMech and toggle Searchlight to illuminate its current hex and neighboring hexes.

Open **Menu > Scenarios > Low gravity and fire scenario** to compare ground and jump allowance, thin-air VTOL movement, extreme heat, smoke LOS and wind-driven fire. Enter a burning hex with a heat-tracking unit and check the End-phase log. Toggle **Environmental rules** for the next scenario. The **Fire and smoke** switch controls the fire fixture independently. Ordinary fixtures remain at normal conditions.

### Phase 2F.5 urban fixtures

Open **Menu > Scenarios > Urban combat scenario** or **Urban fire scenario**. Hover a structure to see type, height and CF. During Ground movement, use contextual **Load (7)** to choose a building interior or **Unload (8)** to choose an exit from an interior. Pick a highlighted destination and confirm with Space or the existing facing controls. These choices use building movement and CF rules. For a rooftop, select the building hex normally in Ground or Jump mode. Legal exterior climbs and infantry stair movement apply automatically.

In Combat, click a building or click its protected interior infantry to target the structure. The existing Melee mode can attack a structure in contact. Compare CF loss and occupant damage in the Detailed combat log. Inspect artillery impacts and End-phase fire in the fire variant.

### Phase 2F.5 bridge fixtures

Open **Menu > Scenarios > River crossing scenario** or **Urban overpass scenario**. When the selected unit can reach more than one legal elevation at any destination, use the movement bar’s apostrophe button or the physical key immediately left of 1. Before locking a waypoint, cycle the preferred ordinal from low to high. A hex with fewer legal surfaces uses its highest available option. A locked waypoint instead cycles its own elevations. Confirm with the usual facing controls or Space. Inspect connected water for elevation and depth and inspect an intact deck for its current CF and load limit. In Combat, click the deck to target the whole span. Review the CF change, collapse and fall calculations in the detailed log.

See [bridge and water acceptance](Testing.md#phase-2f5-bridge-and-water-acceptance) for fixture coordinates. Run the Edit and Play Mode suites through Pipeline, then build Windows x64 to `D:/UnityDev/AlphaStrike-Artifacts/Phase2F5-HudRefinements/AlphaStrike.exe`. All fixture and map-size entries are under **Menu > Scenarios**. Back, Escape or short right-click returns to the main menu.

### Private street kit import

Choose **Tools > AlphaStrike > Import private Razgriz streets** and select the complete binary STL. The available source used for this pass was `Downloads/Razgriz - Complete Streets.stl` (SHA-256 `B9620E74ABE89A1A4A70080E272B4E563B1378813883C8991A85EAC21AC9F14A`). An exact copy named `Razgriz - Complete Streets(1).stl` was absent. The importer reads the complete file directly, identifies its 13 shells, accepts metre or millimetre coordinates, and normalizes their orientation, surface, pivot and six hex ports. It discards the printing bases and filler and preserves the visible road, curb and markings. Rerunning the import updates the Unity mesh subassets in place. Keep the untouched STL outside the repository and `Assets/PrivateStreetAssets` Git-ignored pending license confirmation. A clean checkout uses native connector meshes until the private library is restored.

The future editor can store a six-bit connection mask and the existing integer hex elevation. Bit zero is North and rotation advances clockwise in 60-degree steps. `StreetTiles.Resolve` maps any nonzero mask to one canonical variant and rotation. The library shares a coplanar surface mesh and a deck mesh for each variant, with one reusable paint material per rendering role. Streets are visual overlays. Bridge CF and movement remain in the simulation.

### Phase 2F.6 optional rules

Open **Menu > Scenarios > Optional rules scenario**. The main menu offers seven independent next-battle toggles, all on by default. During Movement, use the Hull Down button with an eligible ground unit. Each press adds one reserved attempt until the available count wraps to zero, and confirmation resolves the rolls. Use Hit the deck or Dig in on eligible infantry before locking a waypoint. Inspect the fieldwork hex or the card after End. The far line includes ground targets in Extreme and Horizon range with friendly sensor observers. Use River crossing to compare deck travel against travel by an eligible unit on the deep bed. Inspect detailed logs for terrain, posture, range and pressure calculations.

Run both Pipeline test suites with AlphaStrike.Battlefield, then build Windows x64 to D:/UnityDev/AlphaStrike-Artifacts/Phase2F6/AlphaStrike.exe.

## Phase 2G tactical UI fixtures

Use Menu → Scenarios → **MAR split-fire scenario**. This scenario uses MAR without changing the new-battle setting. Hold through Movement, select the MAR test mech, and open the special action row. Select Multi-target and click two enemies. The allocation panel edits points and opens each weapon preview. Remove a target to add another. Confirm with Space, Attack (1) or the amber check. Use Menu → Log to see both target results. **Mixed HUD review scenario** combines existing unit types with BSP setup, electronics, artillery, transport and a REAR/SPA test profile.

Build with the open Editor Pipeline after Edit and Play Mode tests. Phase 2G output is `D:/UnityDev/AlphaStrike-Artifacts/Phase2G/AlphaStrike.exe`. Standard remains the default outside the MAR scenario.

## Phase 2H validation

Run the full AlphaStrike.Battlefield Edit and Play suites from the live Editor through Pipeline. Build StandaloneWindows64 to `D:/UnityDev/AlphaStrike-Artifacts/Phase2H/AlphaStrike.exe`. For manual review use [the Phase 2H acceptance checklist](Testing.md#phase-2h-manual-acceptance).

## Reports

Write all generated reports under `D:/UnityDev/Reports`. For local Windows x64 builds, use a separate output directory and name the executable `AlphaStrike.exe`. After Unity reports a successful build with no errors, the Windows Editor updates the existing Desktop `AlphaStrike.lnk` target and working directory through `Tools/Update-DesktopShortcut.ps1`. It preserves the icon and launch arguments. Check the shortcut during the startup smoke test. For separately validated artifacts, pass the executable path to the script with `-Executable`.

## Phase 2H.2 validation

From the open project, run `unity command script recompile` and both `unity command test run` suites with the AlphaStrike.Battlefield filter. Build StandaloneWindows64 with Pipeline to `D:/UnityDev/AlphaStrike-Artifacts/Phase2H2/AlphaStrike.exe`. Use the Combat reactions scenario and the [manual checklist](Testing.md#phase-2h2-manual-checks).

## Phase 2H.3 validation

Run the complete Edit and Play Mode AlphaStrike.Battlefield suites using the open Editor Pipeline. Build StandaloneWindows64 to `D:/UnityDev/AlphaStrike-Artifacts/Phase2H3/AlphaStrike.exe`. Open Menu → Scenarios → Terrain, retreat and command for the [manual checklist](Testing.md#phase-2h3-manual-acceptance).

## Editor history conventions

Use Ctrl+Z for undo and Ctrl+Y for redo in authoring views. The active editor owns its history. Focused text fields, camera drags and modal navigation retain their input. Keep continuous strokes and committed multi-field changes together as one history step. The Scenario Editor retains separate terrain and scenario histories. Replacing the map is one scenario history step. Use the convention in future Campaign interfaces. The miniature editors also bind Mouse 4 and Mouse 5. Explicit file exports remain separate from editing history.
