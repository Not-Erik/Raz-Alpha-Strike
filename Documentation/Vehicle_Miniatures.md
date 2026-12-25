# Private vehicle and infantry miniatures

The two supplied ZIPs are local development sources. Keep the encoded Complete Vehicles ZIP and the Corrected Turrets ZIP unmodified. Keep their extracted contents, complete attribution, generated models, paint maps, crosswalk and asset-inclusive builds private. The existing Assets/PrivateUnitAssets exclusion applies to the Unity outputs. The source acknowledgments are the preserved Complete Vehicles ATTRIBUTION.txt and Corrected Turrets README.txt. The latter identifies razorista's CULTS PU collection. Digital adaptation and redistribution rights have yet to be confirmed.

## Prepare and restore

Use the local BattleMech Blender toolchain, including convert_mechs.py, prepare_painting.py and its existing xatlas environment. Run the project's wrapper first with the two ZIP paths, then run the worker shards with the directory containing the two existing scripts. Use a workspace outside Unity Assets. Each worker handles stable, disjoint jobs; start with a small worker count for the densely tessellated assemblies.

```powershell
& $blender --background --factory-startup --python-exit-code 2 --python Tools/Prepare-VehicleCollection.py -- $workspace --archives $vehiclesZip $infantryZip
& $blender --background --factory-startup --threads 4 --python-exit-code 2 --python Tools/Prepare-VehicleCollection.py -- $workspace --pipeline $mechScriptFolder
node Tools/Map-VehicleCollection.cjs $mekBayV3 "$workspace/Prepared" "$workspace/MappingAudit.json"
& $blender --background --factory-startup --python-exit-code 2 --python Tools/Prepare-VehicleCollection.py -- $workspace --pipeline $mechScriptFolder --forward-witnesses
```

Use **Tools → AlphaStrike → Import prepared painting collection** and select Prepared. The same task can be run through Pipeline by calling MechCelPilotImport.ImportCollection with an absolute path. ForwardWitnesses.json is read by the optional Pipeline check VehicleScenarioPropsImport.VerifyForward. Keep the Prepared tree for repeatable restoration. The original STLs and manifests stay outside Unity.

The shared conversion targets 50%, 25% and 10% of the STL facet count. Meshes keep their three native LODs, static components, and bottom-center pivot. The painting stage verifies LOD0 UV overlap and coverage, bakes AO, creates neutral paint and unassigned region maps, transfers painting UVs, and exports a triangle adjacency sidecar. Unity uses the imported LOD0 topology for editing. FBX imports put these STL noses on local −Z, so the shared presentation corrects the art by 180° about Y. Existing model yaw overrides still apply. Vehicle and infantry dimensions are calibrated per sculpt from the local miniature scale and bounded by the gameplay hex. The DropShip models are visual props with separate footprints.

## Use and review

Database, browser, Army Builder, Campaign, Scenario Editor and battlefield use the common model resolver. Individual, variant and chassis overrides retain precedence. The private crosswalk checks chassis, movement, unit type, tonnage, role, armament and mounting. It separates standalone APCs from mechanized infantry and uses distinct formations for foot, jump, motorized, mechanized and VTOL infantry. The deployed gun represents motorized tube artillery in the browser. Remaining vehicles use a comparable hull by mobility, weight, role and mount. Battle Armor uses jump infantry. Locked WiGE and rail previews use hover and wheeled art respectively. Locked units stay locked even when they can be previewed. The audit records each match, substitute and unresolved profile.

For an already installed collection, run `node Tools/Map-VehicleCollection.cjs $mekBayV3 $privateResources "$stage/VehicleAudit.json"` with `$privateResources` pointing to the private MechPaintingPilot folder. Review the staged `VehicleMappings.json` beside the audit before replacing the installed crosswalk. Retain the existing Unity metadata and preserve the player's overrides and paintings. This workflow needs no mesh conversion.

Open **Scenarios → Vehicle and infantry model showcase** to inspect the models. The local player also supports `-vehicle-showcase`. The lineup shows a compatible database profile when one is playable and uses labeled visual fixtures otherwise. The scenario, map and database object editors expose the installed civilian, engineering and scenario props through the existing catalog. Those placeable props define a visual footprint and do not supply a combat profile, CF or LOS rules. Use an existing game objective or structure for any intended gameplay behavior.
