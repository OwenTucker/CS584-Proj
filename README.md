# T1D CGM Trainer (VR)

Mixed-reality trainer for type 1 diabetes: putting a CGM sensor on your own arm as a pre-meal habit, then carb counting
at true scale while that CGM shows what each meal does to your glucose.

## What has been made

Build the scene with menu **T1D CGM > Build Demo Scenes** (regenerates the scene and the build list). The generated
scene, meshes, materials, textures and font asset are not in git (see `.gitignore`), so run it after every pull.

One scene, a cafeteria (`Assets/T1DCGM/Scenes/Lunch.unity`):

- **Before you eat: put on your CGM.** You start at a small CGM table by the cafeteria wall.
  - Intro: what a CGM is (a glucose reading every 5 minutes) and why you put it on before lunch.
  - For the arm steps the cafeteria fades to **passthrough**, so you see your real room and arm; it fades back to the
    cafeteria for the result. Without passthrough you stay in the cafeteria and your arm is shown as a blue sleeve.
  - Squeeze the right **GRIP**, the side button under your middle finger, to start calibration. Keep your left elbow
    slightly bent and your upper arm at your side. Touch the top of your left shoulder, the crease inside your elbow,
    and the front at the middle point of the upper arm. Squeeze and release **GRIP** at each point. The last touch
    estimates sleeve diameter and locates the green target at the same height, around the outer side toward the
    back. Quest body tracking moves the sleeve and target with your arm.
  - Point at the wheel on the calibration figure or left-side mirror, hold **GRIP**, and drag sideways to turn the view.
  - Clean the site with the alcohol wipe, then hold the applicator flat on the outer side of your upper arm, toward
    the back. In Guided and Haptics Only, a steady vibration in the hand carrying the applicator means it is ready.
    Pull that hand's trigger, then pull away. Scored on site, flatness and site rotation.
  - Guidance tiers: Guided (virtual sleeve, green zone, first-person forearm and left-side mirror with the held tool, haptics),
    Haptics only, No help. Teleporting is locked until the CGM is on (moving would move the calibrated arm).
  - **BACK TO LOBBY** below the board exits the current CGM trial and returns to the cafeteria welcome screen.
  - Select **GO EAT LUNCH** on the result or press **A** to start lunch. The warm-up hour is skipped: the CGM reads
    straight away.
- **Lunch at the buffet**, with your CGM: its reading is on your **left wrist** (top of the left controller) and every
  meal's CGM trace starts from it.
  - A tablet floating in front of you gives short illustrated pages (poke NEXT / BACK, or press A / B). When the
    rounds start it glides to each station and hovers above the food.
  - Part 1, guess: a bowl of rice and a bowl of penne, built grain by grain and piece by piece at real size; pick
    them up to look. The serving size is picked at random each run (rice 1, 1 1/2 or 2 cups; penne 1 1/2, 2 or
    2 1/2 cups), so answers can't be remembered. Dial in a carb estimate on the tablet (-10 / -5 / +5 / +10,
    LOCK IN). The answer gives the carbs per cup and the number of cups, and shows the same amount in measuring cups.
  - Part 2, build: put bread (sandwich, thick-cut, bagel), then fruit (banana, apple, orange, watermelon), on a
    plate until it holds a random carb target (25 to 100 g, in 5 g steps), then DONE. Taking a piece leaves a fresh
    one. The blue RESTART button at every station starts that activity again.
  - Every answer shows bars for what you counted and what you ate, whether glucose goes high or low, and the CGM
    trace over 4 hours (REPLAY); the wrist reader follows the trace. The end screen charts every meal with a star
    score. No insulin doses are shown. **PLAY AGAIN** starts lunch over with the CGM on. **RESTART DEMO** starts a
    new run at the CGM welcome screen and saves subsequent results in a new study log.
- **User-study logging.** Set the participant ID on the **Study Settings** object before pressing Play. Every event
  (CGM attempts with the placement, each guess and plate, timings, the random servings and targets) is written to
  `Application.persistentDataPath/StudyLogs/<participant>_VR_<time>.csv`; the path is printed in the Console.
  Saved CGM sites are cleared at the start of each session (toggle on Study Settings).
- **2D study version** (`UserStudy2D/index.html`): the same experience with mouse and keyboard, for the VR vs 2D
  comparison. Same rules, numbers and log columns; see `UserStudy2D/README.md`.
- **Passthrough prototype** (`Assets/T1DCGM/Scenes/PassthroughPrototype.unity`): passthrough status and a touch test.
- Food models for the side table: low-poly food pack in `Assets/Food Pack-Demo`.
- Font: Atkinson Hyperlegible (Braille Institute, SIL Open Font License) in `Assets/T1DCGM/FontSources`; Inter is
  the fallback for symbols.

Use either **GRIP** near the wipe or applicator to hold it where you picked it up. Grip with the other hand too to
turn it or pass it between hands. When you let go with both hands, the tool returns to the desk. **A** operates the
buffet tablet.
**B** starts or restarts three-touch calibration during the CGM lesson, or goes back at lunch.
Use left **Y** to switch passthrough during the arm steps, the thumbstick to teleport once lunch starts,
and the controller to poke 3D buttons.
Tilt the right thumbstick left or right to turn smoothly.

## Requirements

- Unity **6000.3.23f1** (packages restore from `Packages/manifest.json`)
- Meta **Quest 3** (Quest 1/2 have no colour passthrough)
- Windows PC with the **Meta Quest Link** app, set as the active OpenXR runtime, with
  **Developer Runtime Features** and **Passthrough over Meta Quest Link** turned on
