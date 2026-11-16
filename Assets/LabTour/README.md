# Waypoint: XR Makerspace Lab Tour (iPad AR)

A wayfinding tour of the GT XR Makerspace. Visitors scan a printed **START** sign and the iPad lines up a virtual copy of the lab with the real room. They then take a **guided tour** of all 8 stations or **build their own tour**. A gold arrow and a trail of floor arrows lead them to each stop. On arrival there's a chime and a vibration, and an opaque info card opens with safety information first and a small looping animation of what the machine does.

---

## 1. First time in Unity (about 2 minutes)

1. Open the project in Unity Hub and wait for it to finish importing.
2. In the top menu bar, click **Lab Tour ▸ Build Lab Tour Scene**.
   This creates `Assets/LabTour/LabTour.unity`, the sign library and the materials, and sets the iPad to landscape. You can run it again any time.
3. Press **Play**. On the first screen, click **Simulate START scan**.
   - Move with **W A S D** (Q/E down/up) and hold the **right mouse button** to look around.
   - If XR Simulation is on, use its controls instead.

## 2. Print and hang the signs

Open **Lab Tour ▸ Open Printable Signs Folder** and print `LabTour_Signs_Print.pdf` at **100% / Actual size**. Each black square must measure **15.0 cm**; check with a ruler, because a wrong size makes everything line up wrong. Each page says where that sign goes. Keep the signs flat, matte and out of window glare.

## 3. Build to the iPad

1. **File ▸ Build Profiles ▸ iOS ▸ Switch Platform**, then **Build**. Pick a folder outside the project, such as `~/Builds/LabTour`.
2. Open the generated `.xcodeproj` in Xcode, choose your Apple ID under **Signing & Capabilities ▸ Team**, plug in the iPad and press **Run** (▶).
3. On the iPad, turn the silent switch / Focus mode off, or you won't hear the chime.

## 4. Walk the lab once in setup mode (do this before the demo)

Station positions start as placeholders. Recording the real ones takes about 10 minutes:

1. On the first screen, tap **Setup mode**, then scan the **START** sign.
2. Walk to each station and point the iPad at its sign until "Recorded …" appears.
3. As you walk the aisles, tap **Drop waypoint here** at every corner, so routes bend around tables and pillars. Waypoints connect in the order you drop them.
   - To start a new branch from an earlier point, stand near it and tap **Branch from nearest point**.
4. Tap **Save layout on this iPad**.
5. To share the layout with the team, tap **Copy layout**, paste the text somewhere you can reach from your laptop (Notes, Messages), and replace the contents of `Assets/LabTour/Resources/LabTour/lab_layout.json` with it. Then commit.

> If a station has never been recorded, the app records it the first time a visitor scans its sign during a tour.

## 5. Editing content

Everything people read is in **`Assets/LabTour/Resources/LabTour/tour_data.json`** (also under **Lab Tour ▸ Edit Tour Content**):

- `stations[]`: title, safety text (shown first), sections, quick facts, arrival radius, which animation to play.
- `guidedOrder`: the order of the guided tour.
- `cabinet.lockers[]`: **which headset is in which locker.** Columns are A–F left to right as you face the cabinet; rows are 1–5 top to bottom. The current assignments are **placeholders**. Fix them, then set `"lockerAssignmentsVerified": true` to hide the warning.
- `cabinet.headsets[]`: the comparison cards.
- Cabinet measurements are already filled in: 16.5 × 10 in lockers, ¾ in small gaps, 3.5 in large gaps.

## How this answers the Round 2 feedback

| Feedback | What the app does now |
|---|---|
| Alignment depends on one start X and the user's heading | Signs give both position and heading. Every station has its own sign that re-snaps alignment locally, so far stops don't drift. **Realign** button. |
| Routes point straight through tables | Waypoint graph from setup mode, with shortest-path routing and a floor-arrow trail along it |
| Label/arrow/distance overlap the card | Arrow, trail and labels hide while the card is open, and distance lives in the screen HUD |
| Small, dense, see-through card | Full-screen opaque card, large type, **safety first** |
| Have to watch the arrow constantly | Arrival chime + vibration, plus a spatial sound ping coming from the next stop |

## File map

```
Assets/LabTour/
  Scripts/Runtime/  LabTourApp (flow), LabAnchoring (signs → alignment), NavGraph (routes),
                    Wayfinder (arrow + trail), WorldVisuals (beacons, labels, locker overlay),
                    TourUI + UIKit (screens), DemoStage (animations), AudioFx (chime/haptic/beacon)
  Scripts/Editor/   LabTourSceneBuilder (the Lab Tour menu)
  Resources/LabTour/tour_data.json   all text + cabinet data
  Resources/LabTour/lab_layout.json  measured sign positions + waypoints (from setup mode)
  Markers/          sign images + printable PDF
```
