# Main menu and contextual navigation

The Windows player starts at the fullscreen Main Menu. The Battlefield scene still starts directly in the test fixture in Editor Play Mode. Existing standalone benchmark and terrain showcase command lines still open their fixtures directly.

| Screen | Commands and return |
| --- | --- |
| Main Menu | Continue, Campaign, Battle saves, Skirmish, Sandbox, Scenarios, Strategic Map, Army Builder, Unit Browser, Editors, Settings, Credits and Exit |
| Tactical battlefield | Checkpoints, objectives, roster, log, battle settings and applicable automation. Confirm leaving a standalone battle. A campaign battle uses its existing save-and-return-to-contracts action. |
| Campaign HQ and historical atlas | HQ offers company, military and strategic news views, plus Return to Main Menu. The historical atlas has a direct Return. |
| Army Builder and Unit Browser | Force, pilot and saved-army controls stay with the force. Return goes to the originating menu or editor. |
| Map and Scenario editors | The compact command grid contains file operations, validation, playtest, the related editor and Return. Existing save/discard checks apply. |
| Database Editor and the miniature editors | Database changes use its existing validation and save controls. The Model Editor and both unit painting entry points retain their originating screen and unsaved-change prompt. |

Continue considers tactical slots and campaign saves together by modification time. It tries each newest-first through the normal loaders and skips unusable entries. Campaign creation and explicit campaign selection remain under Campaign. Battle saves on the Main Menu can load or remove slots. Creating a checkpoint requires a supported active battle at a safe boundary.

For a local art-inclusive build, copy the supplied illustration to `Assets/Battlefield/Presentation/Resources/MainMenuArtwork.png`. Use a default 2D texture with no NPOT scaling, mipmaps or compression, and Clamp wrapping. Unity fits the image to the viewport without stretching or cropping. The artwork and its import metadata are ignored by Git. A build without the local image uses the graphite background.
