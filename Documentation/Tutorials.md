# Tutorials

Open **Tutorials** from the Main Menu. Start with Getting Started and Basic Combat, or pick any category and lesson directly. A check mark records a completed lesson. Resume reopens the saved step. Next unlocks after the requested action succeeds. Previous and Retry rebuild the relevant exercise from its seed. Skip advances without credit for that step. Exit returns to the lesson library and keeps progress.

Exercises use real legal actions and authoritative state. Battlefield practice uses two purpose-built training units or the existing Battlefield Support and mission fixtures. Every available mission template automatically gets a lesson with its turn limit, deployment and public objective information. The practice Army Builder uses the production roster, pilot editor and drag/drop with a small original training catalog.

Reading cards cover campaign transactions, strategic systems, specialized rules and content editors. F1 opens context help in tactical play, Army Builder, campaign setup, the atlas, and the map, scenario and database editors. Help leaves the current screen in place and does not award lesson credit. Naval units, unsupported ammunition and abilities, deferred mechanics and locked campaign starts remain unavailable.

## Isolation and data

Lesson text and metadata live in Assets/Battlefield/Presentation/Resources/Tutorials. Add an original lesson with an immutable ID, category, feature list and one or more steps. Read steps can use a pipe-delimited diagram. Interactive steps name a training fixture, a goal and an optional focus target for a control, unit or hex. The lesson panel observes completed gameplay actions and its outlines leave the controls and board clickable.

Tutorials/Lessons-v1.json under the Unity player data directory stores completion, the most recent pending lesson and its acknowledged steps. The file is written atomically. A damaged progress file stays intact. Resuming a step starts that exercise anew. Campaign saves, tactical checkpoints and their autosaves, normal army libraries and player preferences use their existing separate locations. The practice army library is under Tutorials/Practice/Armies. Exiting restores temporary battle options. Campaign, strategic and editor references do not run transactions or write edited content.

## Verification

TutorialTests walks the complete library, checks persistence, retries and options restoration, and exercises the production controls or simulation paths behind live goals. The explicit CaptureTutorialsAt1080p test records the stages at 1920 × 1080. Generated coverage, test outcomes and captures are kept in the shared Reports directory.
