# Guided learner flow — 0.11.0 (in development)

This round replaces the lab-only interaction (cycle 一 十 大 木 永 with X/Y, read a
text panel) with a guided, picture-led lesson. The teaching engine, evaluator,
calibration maths and honesty rules are unchanged. The flow sits on top of them.

> **Status.** All three runtime assemblies and the new test file compile against
> Unity engine DLLs (outside the editor). The pure logic has been executed
> headlessly: **429 checks passed** (stroke data, lessons, coach wording, session
> transitions, scoring and pivot calibration). Nothing here has been run in Unity
> 6000.6 or on a Quest yet. Run the M4 suite (it now includes group **M. guided
> flow**) and the headset script below before claiming any of it as working.

## The learner's journey

| Step | What the learner sees | How they act |
| --- | --- | --- |
| **1. Choose a picture** | A floating board titled *What would you like to write today?*, with 11 picture cards (Tree & Forest, Mountain, Sun & Moon, Water, Fire, People, Dog, Cat, Fish, Bird, Brush Basics) and a *Surprise me* card. Each card shows hand-drawn line art, the characters it teaches and the stars earned. | Point the ray and pull the trigger, or tap the card with the pen or controller tip. |
| **2. Anchor the paper** | The board turns into an illustrated guide. A sketch of the sheet pulses the corner to touch next, with a single instruction ("Touch the TOP-LEFT corner") and a progress bar. | Pen: hold the tip on the corner until it buzzes. Controller: touch the tip to the corner and pull the trigger (or aim the ray). |
| **2b. Optional accuracy check** | *Paper anchored! 21.0 x 29.7 cm.* Choose *Start learning* or *Check accuracy (mm)*. The check asks for all four corners, then reports per-corner offsets in mm against the 5 mm target. | Same touches as above. |
| **3. Learn** | Two world-locked cards on the paper. A **picture card** stands at the far edge like a propped copybook model: the picture slowly morphs into the character, which fills in stroke by stroke, with pinyin, meaning and a one-line story. A small **coach card** sits beside the sheet on the non-writing side: phase pill (WATCH / TRACE / WRITE), stroke dots, the stroke's name in pinyin and English, and one instruction. | Write on the paper. B retries, stick-click replays, X/Y move within the lesson. |
| **Feedback** | After each attempt the coach card shows a coloured verdict with one specific fix, phrased in the colours of the guide: *Start on the green dot*, *Other way round: follow the arrow*, *A little short: keep going until the red dot*. After three misses it also suggests *Replay the demo*. | — |
| **4. Celebrate** | Confetti over the paper, 1–3 stars popping in one at a time, *You wrote mù - tree*, and buttons *Next: lín (woods)*, *Again*, *Pictures*. | Point and trigger, or tap. |

Lessons go **pictograph first, everyday word second**. For example: 木 → 林 → 森 (one
tree, two trees, three trees), 犬 → 狗, 人 → 大. Harder characters (森, 狗, 猫, 永)
are marked *+challenge*, so a short session still ends with something finished.

## Professor's recommendations → what changed

| Recommendation | Implementation | Where |
| --- | --- | --- |
| 1. Report corner offset in mm right after calibration and after five minutes; try touching the controller tip instead of ray-casting. | The mm check now works for **controllers as well as the pen**, and is offered on the *Paper anchored* screen. After five minutes the coach card shows a *5-min accuracy check* button. CSV rows gain a `method` column (`pen_tip`, `controller_tip`, `controller_ray`). **Controller tip-touch** capture uses a measured tip: a pivot calibration (rest the tip on one spot, hold the trigger and tilt for about 3 s) solves the tip offset by least squares and reports RMS in mm. It is saved, and the guide lets the learner switch between tip and ray. | `XR/PivotCalibration.cs`, `XR/PaperCalibrator.cs`, `XR/PaperRegistrationCheck.cs`, `App/LessonBoard.cs` |
| 2. Try MX Ink. | Already integrated. The flow treats the pen as first-class: tip poke selects cards, haptic ticks on hover/click, pen hints on the coach card. With the flow active, connecting a pen no longer starts calibration by itself. Anchoring now happens after a picture is chosen. | `XR/XrUiPointer.cs`, `XR/MxInkPointer.cs` |
| 3. Quest depth / hand occlusion. | Unchanged opt-in depth occlusion (left stick or both pen buttons held). Not yet default-on: measure in the writing posture first (see `LAB_VALIDATION.md`). | `XR/PaperDepthOcclusion.cs` |
| 4. Replace the head-locked debug panel with a small world-locked panel beside the paper showing only phase, stroke and verdict. | The **coach card** does exactly that, plus one action line. The detailed lab view is still available (left grip + left stick, or F1). In guided mode it appears on the other side of the sheet. | `App/PaperCards.cs` (CoachCard), `App/LabStatusPanel.cs` |

## Design principles applied (for the Design Principle Evidence table)

- **Recognition over recall / progressive disclosure:** one instruction at a time,
  a pulsing corner on a sketch of the sheet, a stepper (Choose → Anchor → Learn).
- **Spatial contiguity:** instructions live on the work surface, beside the paper
  rather than head-locked. The coach card sits on the non-writing side so the
  hand does not cover it. The model character stands where a copybook would.
- **Immediate, specific, multimodal feedback:** a coloured verdict that names one
  fix, audio contours (rising = pass, falling = retry), ticks for corner capture
  and UI clicks, and pen haptics. Stars reward accuracy, not speed.
- **Meaningful learning / dual coding:** picture → pictograph → word, with a
  one-sentence story per character. Stroke names are shown in pinyin plus English.
- **Error recovery and user control:** *Replay*, *Again*, *Pictures*, *Cancel
  check*, *Use ray*, the menu button back to the gallery, and an auto-continue on
  the *Anchored* screen so nobody gets stuck.
- **Legibility in passthrough:** light rice-paper cards with ink text. Every hanzi
  the learner must see is **drawn from stroke data** rather than typed, because the
  headset font may not contain CJK glyphs.

## Controls

| Input | Action |
| --- | --- |
| Trigger on a card / tap a card with the tip | Select (gallery, anchoring guide, celebration, coach card buttons) |
| Left **menu** button, or **Esc** on PC | Back to the picture gallery |
| Right **A** | Re-anchor the paper (opens the anchoring guide) |
| Right **B**, right **stick click**, left **X/Y** | Retry, replay, previous/next character in the current lesson |
| MX Ink rear hold 1 s / both buttons tap | Re-anchor / accuracy check (unchanged) |
| PC: mouse | Click cards; write on the desk paper. Enter = primary action |

`LessonFlow.AutoInstall = false` restores the previous lab-only behaviour.

## Headset test script (internal testing round)

1. Launch. Expect the picture gallery about 0.5 m ahead, slightly low. Hover a card
   with the ray: it grows, bobs and ticks. Select **Tree & Forest**.
2. Anchoring guide: for the controller, choose **Use controller tip**. Do the tip
   measurement (expect *Tip found! Consistency x.x mm*). Then touch three corners.
   Note any corner you could not reach comfortably.
3. Choose **Check accuracy (mm)**. Touch all four corners and record the four
   offsets and the maximum. Repeat once with **Use ray** for comparison.
4. Practise 木. Make one deliberate mistake per phase (start away from the green
   dot, draw backwards). Check that the coach card names the right fix.
5. Finish 木. Expect confetti, stars and *Next: lín (woods)*. Continue to 林.
6. After five minutes of normal head motion, press **5-min accuracy check** on the
   coach card and repeat the four touches. Record drift (`change_3d_mm`).
7. Press the left menu button. Expect the gallery with 木's stars shown. Pick **Dog**
   and confirm practice starts without re-anchoring.
8. Repeat steps 4–5 with the MX Ink (tap cards with the tip).

Record for each step: confusion points ("what do I do now?"), readability of each
card at the writing posture, whether the hand covered any card, and timings.
