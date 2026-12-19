# Static terrain showcase

Open **Menu → Scenarios → Static terrain showcase**. The 48×17 map shows grass, a variable-depth river, rough and sand. The sand zone uses Clear rules. All scenario geometry and map data are shared with the previous showcase.

## Local Razgriz Minimal Parallax Terrain pack

Keep the source zip. Extract and copy its `Assets/RazgrizParallaxTerrain` folder into the project. In Unity run **Tools → Razgriz Terrain → Create Minimal Parallax Materials**, then **Tools → AlphaStrike → Register Minimal Parallax Terrain**. The package and generated library remain local. Without the library the game uses its native terrain colors. The old Static Terrain Pack and grass renderer can remain installed, with no battlefield references instantiating the scatter.

The manifest defines 39 materials. All 28 terrain IDs map to supplied visuals. Base Woods maps to WoodsLight, depth-free Water to Water, Crater to UltraRough, and normal gameplay Snow to DeepSnow. Water uses Shallow at depth 1–2, Water at 3–5, Deep at 6–10 and Extreme at 11+. Tiles with configured rapid flow use Rapids at the preserved depth color. These are visual thresholds only. Earth, Rock, Sand and Snow risers use the original vertical hex faces. Paved maps are used by native and catalog roads, approaches and decks. RailGround supplies ballast color beneath existing geometry. DirtRoad, GravelRoad, ordinary Snow, HazardousLiquid and HeavyIndustrial remain in the library for terrain types the map does not distinguish.

Albedo is sRGB, height is linear, and normal textures use Unity's Normal Map import. All maps repeat with mipmaps. Horizontal projection repeats every 4.5 center pitches and risers use face direction and world height. The URP shaders share a bounded single-sample parallax offset. Albedo, height and normals affect shading only. Hex-border and overlay UVs, the existing water palette and depth, terrain collisions, structures and model LODs remain in their existing systems.

Launch the Windows player with `--static-terrain-showcase` to open the scenario directly. Use `--benchmark-static-terrain` to log the resolution, adapter, FPS, frame time and renderer counters for the fixed 816-hex view.

Render checks include the water bridge showcase and board boundaries. Bridge reachability is drawn on the deck itself. Bridge decks keep their authored elevation and painted geometry. Height changes use a straight, constant-width ramp at the lower entrance with matching sidewalks and markings. Stationary units rest at the maximum ramp height on that layer. Their logical elevation and clearance still use the map. Water edge faces close the exposed column down to the bed while the picking surface remains flat.
