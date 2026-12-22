# Main menu and contextual navigation

The Windows player starts at the fullscreen Main Menu. The Battlefield scene still starts directly in the test fixture in Editor Play Mode. Existing standalone benchmark and terrain showcase command lines still open their fixtures directly.

| Screen | Commands and return |
| --- | --- |
| Main Menu | Continue, Campaign, Custom Battle, Scenarios, Tutorials, Load Game, Army Builder, Strategic Map, Editors, Settings, Credits and Exit. Submenus replace the same right-hand panel and use Return. |
| Tactical battlefield | Checkpoints, objectives, roster, log, battle settings and applicable automation. Confirm leaving a standalone battle. A campaign battle uses its existing save-and-return-to-contracts action. |
| Campaign HQ and historical atlas | HQ offers company, military and strategic news views, plus Return to Main Menu. The historical atlas has a direct Return. |
| Army Builder | Force, pilot and saved-army controls stay with the force. Catalog opens the complete unit browser inside Army Builder, including model, statistics and history. Return goes to the originating menu or editor. |
| Map and Scenario editors | The compact command grid contains file operations, validation, playtest, the related editor and Return. Existing save/discard checks apply. |
| Database Editor and the miniature editors | Database changes use its existing validation and save controls. The Model Editor and both unit painting entry points retain their originating screen and unsaved-change prompt. |

Continue considers tactical slots and campaign saves together by modification time. It tries each newest-first through the normal loaders and skips unusable entries. Campaign opens creation. Load Game groups Campaign Saves and Battle Saves. Creating a checkpoint requires a supported active battle at a safe boundary.

Custom Battle opens the existing Army Builder. Its Setup selector switches between Standard rules and the configurable Custom rules. Existing Skirmish and Sandbox draft files retain their names, schema and settings. Standard keeps Quick Battle and historical scale controls. Custom keeps the independent restrictions, asymmetric limits and Scenario Editor entry point.

Scenario metadata assigns each fixture to Missions, Gameplay Tests, AI Tests, Terrain Showcases or Miniature Showcases. AI tests are grouped by Movement, Combat, Heat and Support. Local saved scenarios appear under Custom Scenarios and are validated before deployment. Search works across the entire catalog from Scenarios or within the selected category.

[Tutorials](Tutorials.md) offers independent training exercises and reference lessons. Use F1 for contextual help on supported screens.

The Objectives button on the right opens the existing mission drawer with VP, progress, visible sites and cargo. Terrain, electronic commands and Battlefield Support share a left-hand stack. Scroll through support cards to buy or refund with + and −, hover for effects, and use Ready after placing or refunding purchased minefields. In Combat, available strikes have their own Aim buttons.

For a local art-inclusive build, copy the supplied illustration to `Assets/Battlefield/Presentation/Resources/MainMenuArtwork.png`. Use a default 2D texture with no NPOT scaling, mipmaps or compression, and Clamp wrapping. Unity fits the image to the viewport without stretching or cropping. The artwork and its import metadata are ignored by Git. A build without the local image uses the graphite background.
