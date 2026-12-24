# Ocean Explorer VR — briefing for Claude

## Who I am and how to help me
- I'm Fatma (Fati), ESPRIT student (4SSA10). This is our 5-member team VR project **Ocean Explorer VR**, course "Projet XRA".
- **My module: beach + sea pollution and awareness** (collect trash, sort it in bins, the reef comes back to life).
- Explain **one small step at a time**, in simple words, with the technical names (I must explain them to the teacher). Too many words make me lost.
- I'm on a **Mac, AZERTY keyboard**. Install software through the **Terminal** (Homebrew).
- Before changing anything in Unity, tell me what you will change. **Never modify my teammate's objects, scripts or folders** unless I say so.

## Project setup
- Unity **6000.6.2f1** (my teammate uses 6000.6.4f1 → her water asset `AssetsItaf/DomeCut/PlaneShape_1_domecut 1.asset` fails to load on mine), URP.
- **XR Interaction Toolkit 3.6.1** on my side (teammate: 3.7.0). XR Interaction **Simulator** (not the old XR Device Simulator).
- Git repo `Fchelbi/OceanExplorerVR`. **My branch: `pollution`**. Teammate's underwater branch: `Environnement-sous-marin` (uses Git LFS for .glb/.fbx/.png).
- When taking teammate work: `git checkout origin/<branch> -- <her folders only>` then `git lfs fetch origin <commit>` + `git lfs checkout <folder>`. Never take her ProjectSettings/TagManager (it removes my tags Plastic/Glass/Metal and my Player layer), Samples, XRI, Packages.

## My work (Assets/Pollution/)
- **Scripts**: `SortingBin` (beach bins: trigger + tag → Destroy + "Bon tri !" / "Mauvaise poubelle !"), `TrashSpawner` (spawns trash around itself, `transform.position + offset`, spawnHeight 6), `ReefHealth` (pollution %, coral colors), `GrabLogger`, `AssemblyStatus` (3 sockets filled → shows success object), `DiveButton` (XR Simple Interactable → `SceneManager.LoadScene`), Chapter 4 scripts.
- **Models made in Blender** (Pollution/Models): PlasticBottle, GlassBottle, MetalCan, BinModel_Plastic/Glass/Metal (yellow/green/blue, ~1 m), Coral_Branch, Coral_Brain, Seaweed (single material each, for grey→color).
- **Prefabs**: Trash_Plastic / Trash_Glass / Trash_Metal (Rigidbody + XR Grab Interactable, Velocity Tracking, Attach = GripPose, interaction layers TrashPlastic / TrashGlass / TrashMetal, tags Plastic/Glass/Metal), Coral_Brain, Coral_Branch, Seaweed.
- **Pollution_Demo scene** (local only, not in Git; uses the ignored "Beach - resort" pack): `Gameplay` group (Bin_Plastic/Glass/Metal with BinModel child + TextMeshPro "Label" PLASTIQUE/VERRE/MÉTAL, TrashSpawner, XR Origin), `ship-wreck` with Boat_Bin_X + Socket_X (XR Socket Interactor, layer per type), `SuccessGroup` (AssemblageOK green ball + DiveButton), `ValidationAssemblage` (AssemblyStatus), ZoneTeleport_Beach / ZoneTeleport_Boat (Teleportation Area, layer Teleport), `OceanLife` groups, `SafetyFloor`.

## Teammate's underwater scene (Assets/itaf.unity → my copy **Assets/Pollution_Underwater.unity**)
- Huge world: environment scaled ×60–70 (`experience_the_tranquility_of_the_seaside` scale 60 at y≈7163, `low_poly_island 1` scale 70), animals ×10–2000.
- Her **XR Origin**: scale 1, starts **underwater** at (0, 1279, -131). Gravity is off (floats). Moves with **arrow keys** through her `KeyboardCameraMove` (speed 300, follows camera pitch = swimming). `DomeBoundary` keeps the player inside a dome (center (-25, 5750, -116), semi-axes ≈ 10054 / 14403 / 9911).
- **Beach sand = `PlaneShape_2`** (no collider by default). Water = `PlaneShape_0` / `PlaneShape_1`. Her animals: sharks, jellyfish, turtles, seahorse, octopus, leviathan, dolphins (DolphinPod), flamingos, alligators (AlligatorWalk on PlaneShape_2).
- Her scripts live in `Assets/Scripts/`, assets in `Assets/AssetsItaf/` — don't edit them.

## Current task: individual validation in Pollution_Demo
I now work in **Pollution_Demo** (local only, not in Git) for my individual validation. Follow the "Next goals" plan below in that scene.

## Integration (paused)
Work in **Pollution_Underwater** is paused (last commit c279e5c on `pollution`). State when paused:
- Fixed: player started in the water because her XR Origin was outside the `DomeBoundary` dome (pulled back to y=0, the sea floor) and the sand's Mesh Collider had no mesh. My editor tool **Tools > Ocean Explorer > Place my work on the beach** (`Assets/Pollution/Editor/PlaceOnBeach.cs`) fixed both: bins on the sand at about (1727, 6923, 3733), water level ≈ 6920.8.
- Added `WalkSwimModes` (`Assets/Pollution/Scripts`): frees the arrow keys from the XR Interaction Simulator (her script only handles the old XR Device Simulator), walk 4 on the beach, swim 300 underwater. Not yet tested in Play mode and not yet added to the scene.
- Still to do when resuming: test walking, her Near-Far Interactors need my interaction layers (TrashPlastic, TrashGlass, TrashMetal + Default) so she can grab my trash.

## Next goals for the final individual validation (S13)
Teacher wants: an immersive **guided** XR experience, no placeholders, audio (ambient + effects + **voice lines**), optimization (her models are ~549 MB), branding (team).
My plan, in order:
1. Integration above (paused; resume later).
2. **Trash detector** in the left hand: hidden trash on the beach and underwater glows + beeps faster when close.
3. **Underwater trash** (bags, cans, nets) collected while swimming.
4. **Reef comes back to life**: corals/seaweed grey → colorful, water murky → clear, as the cleaning % rises (ReefHealth).
5. **Audio**: waves + seagulls on the beach, muffled sound + bubbles underwater, good/wrong sort sounds, guide voice lines.
6. **Guided path**: wrist panel with steps + counter; controller vibration on grab / good sort; final screen.
7. Optimization of heavy models.
