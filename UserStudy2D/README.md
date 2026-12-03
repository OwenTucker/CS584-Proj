# T1D CGM Trainer: 2D study version

A desktop (mouse and keyboard) copy of the VR experience, for the within-subjects comparison (VR vs 2D). It follows the
same flow, rules, numbers and wording as the Unity version:

1. **Before you eat: put on your CGM.** Clean the back of the left upper arm with the alcohol wipe, pick up the
   applicator, click it on flat, pull away. Scored on the same three checks: back of the upper arm (same zone),
   flat (within 20°), new spot (2.5 cm from old sites). Guided / Haptics only / No help tiers.
2. **Lunch.** Your CGM reading shows top right. Guess the carbs in a served bowl of rice and of penne (random serving
   size each run), then build a bread plate and a fruit plate to random targets. Each answer shows counted vs eaten,
   which way glucose goes and the 4-hour CGM trace (same teaching model as VR). Summary with stars at the end.

## Running it

Double-click `index.html` (works offline, no install). Use a desktop browser at full screen.

## Session procedure (researcher)

1. Enter the participant ID (e.g. `P07`) and keep **Clear saved CGM sites** ticked, then **Start session**.
2. At the end, click **Save log** (results page) or **Save log (CSV)** (bottom bar) and keep the file. The log is also
   kept in the browser as the session runs; earlier ones can be downloaded from the start screen.

## How the 2D placement maps to VR

The arm is a cylinder you turn with ◀ ▶ (or the arrow keys). A click gives the same `(t, angle)` the VR arm model
records: `t` runs 0 at the shoulder to 1 at the elbow, `angle` is degrees around the arm from the back (positive toward
the outside). The applicator is pushed straight into the screen, so the tilt is the angle between the skin under the
cursor and your line of sight: to press it on flat you turn the arm until that spot faces you. Haptic buzzes become a
short shake of the arm view.

Not in 2D: the three-touch arm calibration (there is no body to calibrate), two-handed turning, and real-size viewing.
The bowls are drawn to scale next to a 19 cm dinner fork, and plate items are drawn at a common scale on a 27 cm plate.

## Log format

One CSV row per event, with the same columns as the VR log (`Assets/T1DCGM/Scripts/Shared/StudyLog.cs`, written to
`Application.persistentDataPath/StudyLogs`), so both conditions can be stacked into one table:

`time_iso, participant, condition, elapsed_s, event, item, served, actual_g, answer_g, error_g, abs_error_g, duration_s,
arm_t, arm_angle_deg, in_zone, flat, tilt_deg, new_spot, tier, attempt, notes`

Events: `session_start`, `cgm_attempt`, `lunch_plan` (the random servings and targets), `lunch_start`
(starting glucose), `guess`, `build`, `restart`, `summary`, `play_again`, `log_saved`, `session_end`.
`error_g = answer_g - actual_g` (positive: counted too high, glucose can drop low). For `build` rows, `answer_g` is the
target that was counted and `actual_g` the carbs actually on the plate.

## Suggested measures

In-game numbers (carb error, CGM placement) are logged identically in both conditions, but each medium shapes how the
task is done, so treat them as process measures. For the main outcome, give the same short test **outside** both
versions after each condition (for example: estimate the carbs in real or photographed meals that were not in the game,
and mark where a CGM goes on a body diagram), plus confidence ratings. Counterbalance which condition comes first.
