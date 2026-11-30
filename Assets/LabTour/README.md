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

## 2. Print and hang the QR codes

Print `Assets/LabTour/Markers/Waypoint_QR_Codes_1.25in.pdf` (also under **Lab Tour ▸ Open Printable Signs Folder**) at **100% / Actual size** on matte white paper. The black part of each code must measure exactly **1.25 in**; check with a ruler. Cut on the dashed lines, keep the white border, and tape them flat. On walls, hang them upright.

- **Headsets:** line up the cutout's top-right corner with the cabinet's top-right corner.
- Scan from about a foot away (8–20 in).
- The older `LabTour_Signs_Print.pdf` signs no longer work in the app on a phone or iPad.

Code patterns live in `Resources/LabTour/qr_codes.txt`; the printed size is `markerSizeMeters` in `tour_data.json`.

## 3. Build to the iPad

1. **File ▸ Build Profiles ▸ iOS ▸ Switch Platform**, then **Build**. Pick a folder outside the project, such as `~/Builds/LabTour`.
2. Open the generated `.xcodeproj` in Xcode, choose your Apple ID under **Signing & Capabilities ▸ Team**, plug in the iPad and press **Run** (▶).
3. On the iPad, turn the silent switch / Focus mode off, or you won't hear the chime.

## 4. Map the lab (once, before the demo)

Hang every code in its final place first. Nothing is recorded on its own: the map is exactly what you place. A dot in the middle of the screen shows where you're aiming: **green** = ready, **white** = hold still, **red** = can't place here, **yellow** = table height is a guess.

Tap **Map the lab (staff)** on the first screen, then:

1. **Scan START** from about a foot away. The whole map is measured from here.
2. **Set floor:** dot on bare floor. This also measures how high START hangs.
3. **Signs tab:** hold the phone about a foot from each code until the list says *done*.
   - The headset cabinet's sign goes in the cabinet's **top-right corner**. After scanning it, stand by the sign, step back, put the dot on the cabinet's **top-left corner** and tap **Set cabinet corner**. The locker overlay moves as you aim.
4. **Tables tab:** pick a shape, then put the dot on the table top at each corner, going around in order.
   - **Rectangle:** 3 corners. **L-shape:** 5 corners, including the inside one. The last corner is worked out and everything is squared up.
   - **Round:** one edge, then the edge directly across. The square around it is blocked off.
   - **Other:** every corner, then **Finish table**.
   - To remove a table, put the dot on it and tap **Remove table**.
5. **Path tab:** dot on the floor, **Place marker** at every turn. Each marker joins to the last one, starting at START.
   - **Branch:** dot on an earlier marker, **Start here**. **Close a loop:** dot on an existing marker, **Connect to this marker**.
   - **Stops:** place a marker where visitors should stand at a station, then tap **Stop for …**.
   - A line through a table turns red and can't be placed.
6. **Check tab:** fix anything listed, then **Save and finish**.

The map saves on the device as you go. To ship it with the app, tap **More ▸ Copy map** and replace the contents of `Assets/LabTour/Resources/LabTour/lab_layout.json`. The app uses whichever map is newer, the device's or the project's.

If the cabinet's cutout isn't right in the corner, set `signFromRightIn` and `signFromTopIn` in `tour_data.json` (inches from the cabinet's right and top edges to the QR code's center).

Visitors: the first sign gives a rough heading; scanning a second sign a few meters away makes it precise.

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
| Routes point straight through tables | Markers placed by hand plus marked tables that routes avoid, with shortest-path routing and a floor-arrow trail along it |
| Label/arrow/distance overlap the card | Arrow, trail and labels hide while the card is open, and distance lives in the screen HUD |
| Small, dense, see-through card | Full-screen opaque card, large type, **safety first** |
| Have to watch the arrow constantly | Arrival chime + vibration, plus a spatial sound ping coming from the next stop |

## File map

```
Assets/LabTour/
  Scripts/Runtime/  LabTourApp (flow), LabAnchoring (signs → alignment), NavGraph (routes),
                    LabSetup + LabMapper + SetupAim + SetupScreen + MapGraphic (mapping the lab),
                    Wayfinder (arrow + trail), QrScanner (reads the codes; native part in Plugins/iOS), WorldVisuals (beacons, labels, locker overlay),
                    TourUI + UIKit (screens), DemoStage (animations), AudioFx (chime/haptic/beacon)
  Scripts/Editor/   LabTourSceneBuilder (the Lab Tour menu)
  Resources/LabTour/tour_data.json   all text + cabinet data
  Resources/LabTour/lab_layout.json  measured sign positions, walkways + tables (from mapping)
  Markers/          sign images + printable PDF
```
