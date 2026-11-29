using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace LabTour
{
    /// <summary>
    /// All 2D screens, built in code: scan prompt, mode choice, custom-tour picker, tour HUD, stop list,
    /// the opaque info card (overview / locker map / headset comparison), toasts, and the setup panel.
    /// Designed for an iPad in landscape: big type, opaque panels, nothing floating over the info card.
    /// </summary>
    public class TourUI : MonoBehaviour
    {
        /// <summary>Draws a small dot wherever the app sees a finger. Handy for checking touch on a new device.</summary>
        public static bool ShowTouches = true;

        LabTourApp app;
        RectTransform safe;
        Rect lastSafe;
        RectTransform canvasRt;
        CanvasScaler scaler;
        bool portrait;
        bool layoutApplied;
        RectTransform chooseCard, hudTop, hudRight, beaconRt;
        readonly List<RectTransform> touchDots = new List<RectTransform>();

        GameObject scanScr, chooseScr, pickScr, hudScr, stopsScr, cardScr, completeScr, setupScr, lockerPop;

        TextMeshProUGUI scanTitle, scanBody;
        RectTransform reticle;
        GameObject simBtn, setupBtn;

        RectTransform pickList;
        Button pickStart;

        TextMeshProUGUI hudStop, hudTitle, hudStatus, hintText;
        GameObject arrivedBar, hintBox;
        Button beaconBtn, infoBtn, nextBarBtn;

        RectTransform stopsList;

        CanvasGroup cardGroup;
        TextMeshProUGUI cardCat, cardTitle, cardSub;
        GameObject tabsRow;
        readonly List<Button> tabBtns = new List<Button>();
        RectTransform cardBody;
        Button cardNext;
        Station cardStation;
        Texture cardDemo;
        int cardTab;
        bool cardShowNext;
        bool cardIsLast;
        string selLocker;
        float cardFade;

        CanvasGroup toastGroup;
        TextMeshProUGUI toastText;
        Image toastBg;
        float toastUntil;

        TextMeshProUGUI completeText;
        TextMeshProUGUI setupStatus;
        TextMeshProUGUI popTitle, popBody;

        public bool CardOpen => cardScr != null && cardScr.activeSelf;

        static readonly Dictionary<string, string> DemoCaptions = new Dictionary<string, string>
        {
            { "headset", "Inside-out cameras track the room and your hands." },
            { "glove", "Brakes on each finger resist when you grab a virtual object." },
            { "printer", "The print head lays melted plastic down one layer at a time." },
            { "treadmill", "Walk any direction; the low-friction floor slides you back to center." },
            { "racing", "Wheel, pedals and seat let you drive in a simulator." },
            { "robotarm", "Six joints move the gripper to pick and place parts." },
            { "turtlebot", "Spinning LiDAR maps the room so the robots can navigate." },
            { "robotdog", "Four legs in a trotting gait; LiDAR watches the terrain." },
        };

        // ───────────────────────────────── build ─────────────────────────────────

        public void Init(LabTourApp owner)
        {
            app = owner;
            EnsureEventSystem();

            var canvasGO = new GameObject("Lab Tour UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            canvasRt = (RectTransform)canvasGO.transform;
            scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // "Expand" grows the canvas so the whole reference area always fits on screen, so panels laid out
            // for an iPad also fit a wide, short iPhone screen. The reference flips with the orientation (ApplyLayout).
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = new Vector2(1366, 1024);

            safe = UIKit.Rt("Safe Area", canvasGO.transform);
            UIKit.Stretch(safe);
            ApplySafeArea();

            BuildScan();
            BuildChoose();
            BuildPicker();
            BuildHud();
            BuildStops();
            BuildLockerPopup();
            BuildCard();
            BuildComplete();
            BuildSetup();
            BuildToast();
            BuildTouchDots(canvasGO.transform);
            HideScreens();
            ApplyLayout(Screen.height > Screen.width);
        }

        // ──────────────────────────────── orientation ────────────────────────────────

        /// <summary>Landscape is the main layout; portrait re-flows the few pieces that would not fit.</summary>
        void ApplyLayout(bool isPortrait)
        {
            if (layoutApplied && isPortrait == portrait) return;
            layoutApplied = true;
            portrait = isPortrait;
            scaler.referenceResolution = portrait ? new Vector2(1024, 1366) : new Vector2(1366, 1024);

            // Mode choice: docked to the side (landscape) or bottom (portrait) so the middle of the camera view,
            // where the START sign is, stays visible.
            if (portrait)
                UIKit.Place(chooseCard, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 24), new Vector2(960, 620));
            else
                UIKit.Place(chooseCard, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24, 0), new Vector2(620, 680));

            // Tour HUD: in portrait the title panel takes the full width and the side buttons move below it.
            if (portrait)
            {
                UIKit.Place(hudTop, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -20), new Vector2(980, 150));
                UIKit.Place(hudRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20, -190), new Vector2(190, 240));
                UIKit.Place(beaconRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20, -190), new Vector2(190, 70));
            }
            else
            {
                UIKit.Place(hudTop, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -20), new Vector2(720, 150));
                UIKit.Place(hudRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20, -20), new Vector2(190, 240));
                UIKit.Place(beaconRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20, -20), new Vector2(190, 70));
            }

            // Toast sits under the HUD; in portrait that's below the side buttons too.
            toastBg.rectTransform.anchoredPosition = new Vector2(0, portrait ? -450 : -186);

            if (CardOpen && cardStation != null) SetCardTab(cardTab);
        }

        // ──────────────────────────────── touch dots ────────────────────────────────

        void BuildTouchDots(Transform canvas)
        {
            for (int i = 0; i < 5; i++)
            {
                var dot = UIKit.Panel(canvas, new Color(1f, 1f, 1f, 0.45f), "Touch Dot", true, false);
                dot.raycastTarget = false;
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                dot.rectTransform.sizeDelta = new Vector2(56, 56);
                dot.gameObject.SetActive(false);
                touchDots.Add(dot.rectTransform);
            }
        }

        void UpdateTouchDots()
        {
            var ts = UnityEngine.InputSystem.Touchscreen.current;
            int used = 0;
            if (ShowTouches && ts != null)
            {
                foreach (var t in ts.touches)
                {
                    if (used >= touchDots.Count) break;
                    if (!t.press.isPressed) continue;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, t.position.ReadValue(), null, out var local))
                    {
                        var d = touchDots[used++];
                        d.anchoredPosition = local;
                        d.SetAsLastSibling();
                        d.gameObject.SetActive(true);
                    }
                }
            }
            for (int i = used; i < touchDots.Count; i++)
                if (touchDots[i].gameObject.activeSelf) touchDots[i].gameObject.SetActive(false);
        }

        static void EnsureEventSystem()
        {
            var es = FindAnyObjectByType<EventSystem>();
            if (es == null) es = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();

            // Only one input module may drive the EventSystem. On device the stock InputSystemUIInputModule saw the
            // touches but never pressed a button, so swap every other module for the tour's own TapInputModule.
            foreach (var other in es.GetComponents<BaseInputModule>())
            {
                if (other is TapInputModule) continue;
                other.enabled = false;   // takes effect now; Destroy only happens at the end of the frame
                Destroy(other);
            }
            if (es.GetComponent<TapInputModule>() == null) es.gameObject.AddComponent<TapInputModule>();
            es.UpdateModules();
        }

        void ApplySafeArea()
        {
            var r = Screen.safeArea;
            if (r == lastSafe || Screen.width <= 0 || Screen.height <= 0) return;
            lastSafe = r;
            safe.anchorMin = new Vector2(r.xMin / Screen.width, r.yMin / Screen.height);
            safe.anchorMax = new Vector2(r.xMax / Screen.width, r.yMax / Screen.height);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
        }

        GameObject Screen_(string name)
        {
            var rt = UIKit.Rt(name, safe);
            UIKit.Stretch(rt);
            return rt.gameObject;
        }

        Image Scrim(Transform parent)
        {
            var s = UIKit.Panel(parent, UIKit.Scrim, "Scrim", false);
            UIKit.Stretch(s.rectTransform, -200, -200, -200, -200);   // also covers outside the safe area
            s.raycastTarget = true;
            return s;
        }

        void BuildScan()
        {
            scanScr = Screen_("Scan Screen");
            var card = UIKit.Panel(scanScr.transform, UIKit.Card, "Prompt");
            UIKit.Place(card.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -28), new Vector2(900, 190));
            UIKit.VStack(card, 10, 30);
            scanTitle = UIKit.Label(card.transform, "Waypoint · XR Makerspace Tour", 40, UIKit.TextMain, FontStyles.Bold);
            scanBody = UIKit.Label(card.transform, "", 27, UIKit.TextDim);

            reticle = UIKit.Rt("Reticle", scanScr.transform);
            UIKit.Place(reticle, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -40), new Vector2(380, 380));
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? -1 : 1, sy = i < 2 ? 1 : -1;
                var h = UIKit.Panel(reticle, UIKit.Bright, "Corner", true, true);
                UIKit.Place(h.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(sx * 160, sy * 188), new Vector2(76, 12));
                var v = UIKit.Panel(reticle, UIKit.Bright, "Corner", true, true);
                UIKit.Place(v.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(sx * 188, sy * 160), new Vector2(12, 76));
            }
            var tip = UIKit.Label(reticle, "Fit the sign inside the frame", 24, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            UIKit.Place(tip.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0, -24), new Vector2(600, 40));

            var row = UIKit.Rt("Buttons", scanScr.transform);
            UIKit.Place(row, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24, 24), new Vector2(620, 70));
            UIKit.HStack(row, 14, 0, TextAnchor.MiddleRight);
            var sim = UIKit.Btn(row, "Simulate START scan", () => app.SimulateStart(), UIKit.Card3, UIKit.TextMain, 22);
            UIKit.LE(sim, 70, 290);
            simBtn = sim.gameObject;
            var setup = UIKit.Btn(row, "Setup mode", () => app.EnterSetup(), UIKit.Card2, UIKit.TextMain, 22);
            UIKit.LE(setup, 70, 210);
            setupBtn = setup.gameObject;
        }

        void BuildChoose()
        {
            chooseScr = Screen_("Choose Screen");
            // No scrim: the camera view stays clear so the START sign can still be seen and re-scanned.
            var card = UIKit.Panel(chooseScr.transform, UIKit.Card, "Card");
            chooseCard = card.rectTransform;   // positioned by ApplyLayout
            UIKit.VStack(card, 18, 40);
            UIKit.Label(card.transform, "You're lined up with the lab", 40, UIKit.TextMain, FontStyles.Bold);
            UIKit.Label(card.transform, "How would you like to explore?", 27, UIKit.TextDim);
            var g = UIKit.Btn(card.transform, $"Guided tour\n<size=22><color=#3A3320>All {app.Data.guidedOrder.Count} stations, in order</color></size>", () => app.StartGuided(), UIKit.Bright, UIKit.Dark, 34);
            UIKit.LE(g, 130);
            var c = UIKit.Btn(card.transform, "Build my own tour\n<size=22><color=#B2B9C7>Pick only the stations you care about</color></size>", () => app.GoPick(), UIKit.Card3, UIKit.TextMain, 34);
            UIKit.LE(c, 130);
            var r = UIKit.Btn(card.transform, "Re-scan the START sign", () => app.RescanStart(), new Color(0, 0, 0, 0), UIKit.TextDim, 22);
            UIKit.LE(r, 56);
        }

        void BuildPicker()
        {
            pickScr = Screen_("Picker Screen");
            Scrim(pickScr.transform);
            var card = UIKit.Panel(pickScr.transform, UIKit.Card, "Card");
            UIKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, 900));
            UIKit.VStack(card, 14, 36);
            UIKit.Label(card.transform, "Build your tour", 40, UIKit.TextMain, FontStyles.Bold);
            UIKit.Label(card.transform, "Tap the stations you want to visit. We'll put them in the shortest walking order.", 25, UIKit.TextDim);
            pickList = UIKit.Scroll(card.transform, "Stations", 10);
            UIKit.LE(pickList.parent.parent.GetComponent<RectTransform>(), -1, -1, -1, 1);
            var footer = UIKit.Rt("Footer", card.transform);
            UIKit.HStack(footer, 14);
            UIKit.LE(footer, 84);
            UIKit.LE(UIKit.Btn(footer, "Back", () => app.GoChoose(), UIKit.Card3, UIKit.TextMain, 26), 84, 170);
            UIKit.LE(UIKit.Btn(footer, "Select all", () => app.SelectAll(), UIKit.Card3, UIKit.TextMain, 26), 84, 210);
            UIKit.Spacer(footer);
            pickStart = UIKit.Btn(footer, "Start tour", () => app.StartCustom(), UIKit.Bright, UIKit.Dark, 28);
            UIKit.LE(pickStart, 84, 300);
        }

        void BuildHud()
        {
            hudScr = Screen_("Tour HUD");

            var top = UIKit.Panel(hudScr.transform, new Color(UIKit.Card.r, UIKit.Card.g, UIKit.Card.b, 0.94f), "Next Stop");
            hudTop = top.rectTransform;   // positioned by ApplyLayout
            UIKit.VStack(top, 2, 22, TextAnchor.UpperCenter);
            hudStop = UIKit.Label(top.transform, "", 21, UIKit.Bright, FontStyles.Bold, TextAlignmentOptions.Center);
            hudTitle = UIKit.Label(top.transform, "", 38, UIKit.TextMain, FontStyles.Bold, TextAlignmentOptions.Center);
            hudStatus = UIKit.Label(top.transform, "", 24, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.Center);

            var right = UIKit.Rt("Tour Buttons", hudScr.transform);
            hudRight = right;   // positioned by ApplyLayout
            UIKit.VStack(right, 10);
            UIKit.LE(UIKit.Btn(right, "Stops", () => app.ShowStops(), UIKit.Card2, UIKit.TextMain, 23), 70);
            UIKit.LE(UIKit.Btn(right, "Realign", () => app.Realign(), UIKit.Card2, UIKit.TextMain, 23), 70);
            UIKit.LE(UIKit.Btn(right, "End tour", () => app.EndTour(), UIKit.Danger, Color.white, 23), 70);

            beaconBtn = UIKit.Btn(hudScr.transform, "Sound: on", () => app.ToggleBeacon(), UIKit.Card2, UIKit.TextMain, 22);
            beaconRt = (RectTransform)beaconBtn.transform;   // positioned by ApplyLayout

            var hint = UIKit.Panel(hudScr.transform, new Color(UIKit.Card.r, UIKit.Card.g, UIKit.Card.b, 0.9f), "Hint");
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 150), new Vector2(760, 64));
            hintText = UIKit.Label(hint.transform, "", 22, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.Center);
            UIKit.Stretch(hintText.rectTransform, 16, 8, 16, 8);
            hintText.alignment = TextAlignmentOptions.Midline;
            hintBox = hint.gameObject;

            var bar = UIKit.Rt("Arrived Bar", hudScr.transform);
            UIKit.Place(bar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 28), new Vector2(680, 100));
            UIKit.HStack(bar, 18, 0, TextAnchor.MiddleCenter);
            infoBtn = UIKit.Btn(bar, "Show info", () => app.OpenCurrentInfo(), UIKit.Bright, UIKit.Dark, 30);
            UIKit.LE(infoBtn, 100, 320);
            nextBarBtn = UIKit.Btn(bar, "Next stop →", () => app.NextStop(), UIKit.Card2, UIKit.TextMain, 30);
            UIKit.LE(nextBarBtn, 100, 320);
            arrivedBar = bar.gameObject;
        }

        void BuildStops()
        {
            stopsScr = Screen_("Stops Screen");
            Scrim(stopsScr.transform);
            var card = UIKit.Panel(stopsScr.transform, UIKit.Card, "Card");
            UIKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 860));
            UIKit.VStack(card, 14, 34);
            UIKit.Label(card.transform, "Your stops", 38, UIKit.TextMain, FontStyles.Bold);
            UIKit.Label(card.transform, "Tap a stop to go there next.", 24, UIKit.TextDim);
            stopsList = UIKit.Scroll(card.transform, "List", 10);
            UIKit.LE(stopsList.parent.parent.GetComponent<RectTransform>(), -1, -1, -1, 1);
            UIKit.LE(UIKit.Btn(card.transform, "Close", () => stopsScr.SetActive(false), UIKit.Card3, UIKit.TextMain, 26), 80);
        }

        void BuildLockerPopup()
        {
            var pop = UIKit.Panel(safe, UIKit.Card, "Locker Popup");
            UIKit.Place(pop.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24, 150), new Vector2(560, 300));   // above the "Show info / Next stop" bar
            UIKit.VStack(pop, 8, 26);
            popTitle = UIKit.Label(pop.transform, "", 34, UIKit.TextMain, FontStyles.Bold);
            popBody = UIKit.Label(pop.transform, "", 23, UIKit.TextDim);
            UIKit.LE(popBody, -1, -1, -1, 1);
            var row = UIKit.Rt("Buttons", pop.transform);
            UIKit.HStack(row, 12);
            UIKit.LE(row, 64);
            UIKit.LE(UIKit.Btn(row, "Compare headsets", () => app.OpenCabinetCard(2), UIKit.Bright, UIKit.Dark, 22), 64, 280);
            UIKit.LE(UIKit.Btn(row, "Close", () => HideLockerPopup(), UIKit.Card3, UIKit.TextMain, 22), 64, 150);
            lockerPop = pop.gameObject;
            lockerPop.SetActive(false);
        }

        void BuildCard()
        {
            cardScr = Screen_("Info Card");
            Scrim(cardScr.transform);
            cardGroup = cardScr.AddComponent<CanvasGroup>();
            var card = UIKit.Panel(cardScr.transform, UIKit.Bg, "Card");
            UIKit.Stretch(card.rectTransform, 30, 24, 30, 24);
            UIKit.VStack(card, 14, 30);

            var header = UIKit.Rt("Header", card.transform);
            UIKit.HStack(header, 20, 0, TextAnchor.UpperLeft);
            UIKit.LE(header, 120);
            var titles = UIKit.Rt("Titles", header);
            UIKit.VStack(titles, 2);
            UIKit.LE(titles, -1, -1, 1);
            cardCat = UIKit.Label(titles, "", 21, UIKit.Bright, FontStyles.Bold | FontStyles.UpperCase);
            cardTitle = UIKit.Label(titles, "", 46, UIKit.TextMain, FontStyles.Bold);
            cardSub = UIKit.Label(titles, "", 25, UIKit.TextDim);
            UIKit.LE(UIKit.Btn(header, "Close  ×", () => app.CloseCard(), UIKit.Card3, UIKit.TextMain, 25), 72, 170);

            var tabs = UIKit.Rt("Tabs", card.transform);
            UIKit.HStack(tabs, 12);
            UIKit.LE(tabs, 64);
            string[] names = { "Overview", "Which locker?", "Compare headsets" };
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var b = UIKit.Btn(tabs, names[i], () => SetCardTab(idx), UIKit.Card2, UIKit.TextMain, 24);
                UIKit.LE(b, 64, 270);
                tabBtns.Add(b);
            }
            tabsRow = tabs.gameObject;

            cardBody = UIKit.Rt("Body", card.transform);
            UIKit.LE(cardBody, -1, -1, -1, 1);

            var footer = UIKit.Rt("Footer", card.transform);
            UIKit.HStack(footer, 16, 0, TextAnchor.MiddleRight);
            UIKit.LE(footer, 86);
            UIKit.Spacer(footer);
            cardNext = UIKit.Btn(footer, "Next stop →", () => app.NextStop(), UIKit.Bright, UIKit.Dark, 30);
            UIKit.LE(cardNext, 86, 340);
        }

        void BuildComplete()
        {
            completeScr = Screen_("Complete Screen");
            Scrim(completeScr.transform);
            var card = UIKit.Panel(completeScr.transform, UIKit.Card, "Card");
            UIKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(740, 480));
            UIKit.VStack(card, 18, 40);
            UIKit.Label(card.transform, "Tour complete", 46, UIKit.Bright, FontStyles.Bold);
            completeText = UIKit.Label(card.transform, "", 28, UIKit.TextMain);
            UIKit.LE(UIKit.Btn(card.transform, "Start another tour", () => app.GoChoose(), UIKit.Bright, UIKit.Dark, 30), 100);
            UIKit.LE(UIKit.Btn(card.transform, "Explore on my own", () => app.FreeRoam(), UIKit.Card3, UIKit.TextMain, 26), 84);
        }

        void BuildSetup()
        {
            var panel = UIKit.Panel(safe, new Color(UIKit.Card.r, UIKit.Card.g, UIKit.Card.b, 0.96f), "Setup Panel");
            UIKit.Place(panel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(20, -20), new Vector2(440, 900));
            UIKit.VStack(panel, 10, 24);
            UIKit.Label(panel.transform, "Setup mode", 32, UIKit.Bright, FontStyles.Bold);
            setupStatus = UIKit.Label(panel.transform, "", 19, UIKit.TextDim);
            UIKit.LE(setupStatus, -1, -1, -1, 1);
            void B(string label, System.Action a, Color bg, Color fg)
            {
                UIKit.LE(UIKit.Btn(panel.transform, label, a, bg, fg, 21), 58);
            }
            B("Drop waypoint here", () => app.DropWaypoint(), UIKit.Bright, UIKit.Dark);
            B("Branch from nearest point", () => app.BranchFromNearest(), UIKit.Card3, UIKit.TextMain);
            B("Undo last waypoint", () => app.UndoWaypoint(), UIKit.Card3, UIKit.TextMain);
            B("Clear all waypoints", () => app.ClearWaypoints(), UIKit.Card3, UIKit.TextMain);
            B("Save layout on this iPad", () => app.SaveLayout(), UIKit.Good, Color.white);
            B("Copy layout (for the repo)", () => app.CopyLayout(), UIKit.Card3, UIKit.TextMain);
            B("Delete saved layout", () => app.DeleteSavedLayout(), UIKit.Danger, Color.white);
            B("Exit setup", () => app.ExitSetup(), UIKit.Card2, UIKit.TextMain);
            setupScr = panel.gameObject;
            setupScr.SetActive(false);
        }

        void BuildToast()
        {
            toastBg = UIKit.Panel(safe, UIKit.Good, "Toast");
            UIKit.Place(toastBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -186), new Vector2(760, 76));
            toastGroup = toastBg.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            toastGroup.interactable = false;
            toastText = UIKit.Label(toastBg.transform, "", 26, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            UIKit.Stretch(toastText.rectTransform, 18, 6, 18, 6);
            toastText.alignment = TextAlignmentOptions.Midline;
            toastGroup.alpha = 0f;
        }

        // ──────────────────────────────── screens ────────────────────────────────

        void HideScreens()
        {
            scanScr.SetActive(false);
            chooseScr.SetActive(false);
            pickScr.SetActive(false);
            hudScr.SetActive(false);
            stopsScr.SetActive(false);
            cardScr.SetActive(false);
            completeScr.SetActive(false);
            lockerPop.SetActive(false);
        }

        public void ShowScan(bool setupMode)
        {
            HideScreens();
            scanScr.SetActive(true);
            scanTitle.text = setupMode ? "Setup mode · scan START first" : "Waypoint · XR Makerspace Tour";
            scanBody.text = setupMode
                ? "Point the camera at the START sign by the entrance. Once it's found, walk the lab and scan every station sign."
                : "Stand by the entrance and point the camera at the <b>START</b> sign. Already at a station? Scan its sign instead.";
            simBtn.SetActive(Application.isEditor);
            setupBtn.SetActive(!setupMode);
        }

        public void ShowNone() => HideScreens();

        public void ShowChoose()
        {
            HideScreens();
            chooseScr.SetActive(true);
        }

        public void ShowPicker()
        {
            HideScreens();
            pickScr.SetActive(true);
            RefreshPicker();
        }

        public void RefreshPicker()
        {
            UIKit.Clear(pickList);
            foreach (var st in app.Data.stations)
            {
                bool on = app.IsPicked(st.id);
                string id = st.id;
                var row = UIKit.Panel(pickList, on ? UIKit.Card3 : UIKit.Card2, "Row " + st.id);
                var b = row.gameObject.AddComponent<Button>();
                b.targetGraphic = row;
                b.onClick.AddListener(() => app.TogglePick(id));
                UIKit.HStack(row, 18, 18);
                UIKit.LE(row, 96);
                var box = UIKit.Panel(row.transform, on ? UIKit.Bright : UIKit.Card, "Check", true, true);
                UIKit.LE(box, 44, 44);
                var tick = UIKit.Label(box.transform, on ? "X" : "", 30, UIKit.Dark, FontStyles.Bold, TextAlignmentOptions.Center);
                UIKit.Stretch(tick.rectTransform);
                tick.alignment = TextAlignmentOptions.Midline;
                var texts = UIKit.Rt("Texts", row.transform);
                UIKit.VStack(texts, 2);
                UIKit.LE(texts, -1, -1, 1);
                UIKit.Label(texts, st.title, 28, UIKit.TextMain, FontStyles.Bold);
                UIKit.Label(texts, st.subtitle, 20, UIKit.TextDim);
            }
            int n = app.PickedCount;
            pickStart.interactable = n > 0;
            UIKit.LabelOf(pickStart).text = n > 0 ? $"Start tour ({n})" : "Pick a station";
        }

        public void ShowHud()
        {
            HideScreens();
            hudScr.SetActive(true);
        }

        public void UpdateHud(string stopLine, string title, string status, bool arrived, string nextLabel, string hint)
        {
            hudStop.text = stopLine;
            hudTitle.text = title;
            hudStatus.text = status;
            bool showBar = arrived && !CardOpen;
            if (arrivedBar.activeSelf != showBar) arrivedBar.SetActive(showBar);
            UIKit.LabelOf(nextBarBtn).text = nextLabel;
            bool showHint = !string.IsNullOrEmpty(hint) && !showBar;
            if (hintBox.activeSelf != showHint) hintBox.SetActive(showHint);
            if (showHint) hintText.text = hint;
        }

        public void SetBeaconLabel(bool on) => UIKit.LabelOf(beaconBtn).text = on ? "Sound: on" : "Sound: off";

        public void ShowStops(IReadOnlyList<string> ids, int current, System.Func<string, bool> visited)
        {
            stopsScr.SetActive(true);
            UIKit.Clear(stopsList);
            for (int i = 0; i < ids.Count; i++)
            {
                var st = app.Data.Find(ids[i]);
                if (st == null) continue;
                int idx = i;
                string status = i == current ? "  ·  <color=#FFC425>NOW</color>" : visited(ids[i]) ? "  ·  <color=#7CCB93>visited</color>" : "";
                var b = UIKit.Btn(stopsList, $"{i + 1}.  {st.title}{status}", () => { stopsScr.SetActive(false); app.JumpTo(idx); },
                    i == current ? UIKit.Card3 : UIKit.Card2, UIKit.TextMain, 26);
                UIKit.LabelOf(b).alignment = TextAlignmentOptions.MidlineLeft;
                UIKit.LE(b, 80);
            }
        }

        public void ShowComplete(int visited, int total)
        {
            HideScreens();
            completeScr.SetActive(true);
            completeText.text = $"You visited {visited} of {total} stations. Thanks for touring the XR Makerspace!";
        }

        public void ShowSetup(bool on) => setupScr.SetActive(on);
        public void SetSetupStatus(string s) { if (setupStatus) setupStatus.text = s; }

        public void Toast(string msg, float seconds = 2.6f, Color? color = null)
        {
            toastText.text = msg;
            toastBg.color = color ?? UIKit.Good;
            toastUntil = Time.unscaledTime + seconds;
        }

        // ─────────────────────────────── locker popup ───────────────────────────────

        public void ShowLockerPopup(int row, int col)
        {
            var cab = app.Data.cabinet;
            var name = Cabinet.Name(row, col);
            var locker = cab.Find(row, col);
            var hs = locker != null ? cab.FindHeadset(locker.headsetId) : null;
            popTitle.text = $"Locker {name}" + (hs != null ? $"  ·  <color=#FFC425>{hs.name}</color>" : "");
            popBody.text = hs != null
                ? $"{hs.type}\n<color=#F5F6F8>Best for:</color> {hs.bestFor}" + (locker != null && !string.IsNullOrEmpty(locker.note) ? $"\n{locker.note}" : "")
                : "Nothing assigned to this locker yet.";
            if (!cab.lockerAssignmentsVerified) popBody.text += "\n<size=80%><i>Locker contents not confirmed by staff yet.</i></size>";
            selLocker = name;
            lockerPop.SetActive(true);
        }

        public void HideLockerPopup()
        {
            if (lockerPop) lockerPop.SetActive(false);
            app.ClearSelectedLocker();
        }

        public bool LockerPopupOpen => lockerPop != null && lockerPop.activeSelf;

        // ──────────────────────────────── info card ────────────────────────────────

        public void ShowCard(Station st, Texture demo, bool showNext, bool isLast, int tab, string lockerName = null)
        {
            cardStation = st;
            cardDemo = demo;
            cardShowNext = showNext;
            cardIsLast = isLast;
            if (!string.IsNullOrEmpty(lockerName)) selLocker = lockerName;
            lockerPop.SetActive(false);
            stopsScr.SetActive(false);
            cardScr.SetActive(true);
            cardScr.transform.SetAsLastSibling();
            toastBg.transform.SetAsLastSibling();
            cardFade = 0f;
            cardGroup.alpha = 0f;

            cardCat.text = st.category;
            cardTitle.text = st.title;
            cardSub.text = st.subtitle;
            tabsRow.SetActive(st.hasCabinet);
            cardNext.gameObject.SetActive(showNext);
            UIKit.LabelOf(cardNext).text = isLast ? "Finish tour" : "Next stop →";
            SetCardTab(st.hasCabinet ? Mathf.Clamp(tab, 0, 2) : 0);
        }

        public void HideCard()
        {
            if (cardScr) cardScr.SetActive(false);
        }

        void SetCardTab(int tab)
        {
            cardTab = tab;
            for (int i = 0; i < tabBtns.Count; i++)
            {
                tabBtns[i].GetComponent<Image>().color = i == tab ? UIKit.Bright : UIKit.Card2;
                UIKit.LabelOf(tabBtns[i]).color = i == tab ? UIKit.Dark : UIKit.TextMain;
            }
            UIKit.Clear(cardBody);
            if (tab == 1) BuildLockerTab();
            else if (tab == 2) BuildCompareTab();
            else BuildOverviewTab();
        }

        void BuildOverviewTab()
        {
            var st = cardStation;
            RectTransform left, right;
            if (portrait)
            {
                // One scrolling column: safety first, then the animation, then everything else.
                var col = UIKit.Scroll(cardBody, "Overview", 18);
                UIKit.Stretch((RectTransform)col.parent.parent);
                left = right = col;
                AddSafety(right, st);
            }
            else
            {
                var row = UIKit.Rt("Overview", cardBody);
                UIKit.Stretch(row);
                UIKit.HStack(row, 28, 0, TextAnchor.UpperLeft).childForceExpandHeight = true;
                // Left: animation + quick specs.
                left = UIKit.Scroll(row, "Left", 14);
                UIKit.LE(left.parent.parent.GetComponent<RectTransform>(), -1, 540);
                // Right: safety first, then the rest.
                right = UIKit.Scroll(row, "Right", 18);
                UIKit.LE(right.parent.parent.GetComponent<RectTransform>(), -1, -1, 1);
                AddSafety(right, st);
            }

            var frame = UIKit.Panel(left, UIKit.Card2, "Animation");
            UIKit.LE(frame, 358);
            var raw = UIKit.Rt("Demo", frame.transform).gameObject.AddComponent<RawImage>();
            raw.texture = cardDemo;
            raw.raycastTarget = false;
            UIKit.Stretch(raw.rectTransform, 8, 8, 8, 8);
            DemoCaptions.TryGetValue(st.demo ?? "", out var cap);
            UIKit.Label(left, "<b>What you're seeing:</b> " + (cap ?? "A simplified animation of this equipment."), 20, UIKit.TextDim);

            if (st.specs.Count > 0)
            {
                var specs = UIKit.Panel(left, UIKit.Card, "Specs");
                UIKit.VStack(specs, 10, 22);
                UIKit.Label(specs.transform, "QUICK FACTS", 19, UIKit.Bright, FontStyles.Bold);
                foreach (var sr in st.specs)
                {
                    var line = UIKit.Rt("Spec", specs.transform);
                    UIKit.HStack(line, 12, 0, TextAnchor.UpperLeft);
                    UIKit.LE(UIKit.Label(line, sr.label, 20, UIKit.TextDim, FontStyles.Bold), -1, 160);
                    UIKit.LE(UIKit.Label(line, sr.value, 21, UIKit.TextMain), -1, -1, 1);
                }
            }

            foreach (var sec in st.sections)
            {
                UIKit.Label(right, sec.heading, 30, UIKit.Bright, FontStyles.Bold);
                UIKit.Label(right, sec.body, 26, UIKit.TextMain);
            }
            if (!string.IsNullOrEmpty(st.whoToAsk))
            {
                UIKit.Label(right, "Who to ask", 30, UIKit.Bright, FontStyles.Bold);
                UIKit.Label(right, st.whoToAsk, 26, UIKit.TextMain);
            }
            if (st.hasCabinet)
            {
                var hint = UIKit.Btn(right, "Find a headset: open \"Which locker?\" →", () => SetCardTab(1), UIKit.Card3, UIKit.TextMain, 24);
                UIKit.LE(hint, 76);
            }
        }

        static void AddSafety(Transform parent, Station st)
        {
            if (string.IsNullOrEmpty(st.safety)) return;
            var safety = UIKit.Panel(parent, UIKit.Safety, "Safety");
            UIKit.VStack(safety, 6, 24);
            UIKit.Label(safety.transform, "SAFETY FIRST", 22, UIKit.Dark, FontStyles.Bold);
            UIKit.Label(safety.transform, st.safety, 26, UIKit.Dark);
        }

        void BuildLockerTab()
        {
            var cab = app.Data.cabinet;
            Transform row;
            if (portrait)
            {
                // Map on top, details underneath, all in one scrolling column.
                var col = UIKit.Scroll(cardBody, "Lockers", 20);
                UIKit.Stretch((RectTransform)col.parent.parent);
                row = col;
            }
            else
            {
                var r = UIKit.Rt("Lockers", cardBody);
                UIKit.Stretch(r);
                UIKit.HStack(r, 28, 0, TextAnchor.UpperLeft).childForceExpandHeight = true;
                row = r;
            }

            var left = UIKit.Rt("Map", row);
            UIKit.VStack(left, 12);
            UIKit.LE(left, -1, -1, 1);
            UIKit.Label(left, "Cabinet map, as you face it  ·  columns A–F, rows 1–5 (top to bottom)", 22, UIKit.TextDim);

            const float mapW = 760f;
            float scale = mapW / cab.GridWidthIn;
            float mapH = cab.GridHeightIn * scale;
            var map = UIKit.Panel(left, UIKit.Card2, "Cabinet");
            UIKit.LE(map, mapH + 28, mapW + 28);
            var grid = UIKit.Rt("Grid", map.transform);
            UIKit.Place(grid, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(mapW, mapH));
            for (int r = 0; r < cab.rows; r++)
                for (int c = 0; c < cab.cols; c++)
                {
                    int rr = r, cc = c;
                    string name = Cabinet.Name(r, c);
                    var locker = cab.Find(r, c);
                    var hs = locker != null ? cab.FindHeadset(locker.headsetId) : null;
                    bool sel = name == selLocker;
                    var cell = UIKit.Panel(grid, sel ? UIKit.Bright : hs != null ? UIKit.Card3 : UIKit.Card, "Locker " + name, true, true);
                    var rt = cell.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
                    rt.pivot = new Vector2(0f, 0f);
                    rt.anchoredPosition = new Vector2(cab.ColumnLeftIn(c) * scale, cab.RowBottomIn(r) * scale);
                    rt.sizeDelta = new Vector2(cab.lockerWidthIn * scale, cab.lockerHeightIn * scale);
                    var b = cell.gameObject.AddComponent<Button>();
                    b.targetGraphic = cell;
                    b.onClick.AddListener(() => { selLocker = Cabinet.Name(rr, cc); app.SelectLocker(rr, cc); SetCardTab(1); });
                    var lbl = UIKit.Label(cell.transform, $"<b>{name}</b>  " + (hs != null ? (string.IsNullOrEmpty(hs.shortName) ? hs.name : hs.shortName) : "<color=#6B7280>empty</color>"),
                        17, sel ? UIKit.Dark : UIKit.TextMain, FontStyles.Normal, TextAlignmentOptions.Center);
                    UIKit.Stretch(lbl.rectTransform, 4, 2, 4, 2);
                    lbl.alignment = TextAlignmentOptions.Midline;
                    lbl.enableAutoSizing = true;
                    lbl.fontSizeMin = 11;
                    lbl.fontSizeMax = 18;
                }
            if (!cab.lockerAssignmentsVerified)
                UIKit.Label(left, "<i>Locker contents are placeholders until staff confirm them (edit tour_data.json).</i>", 19, UIKit.Safety);
            UIKit.Label(left, "Tip: when you're at the cabinet, tap the glowing locker outlines on the real cabinet too.", 20, UIKit.TextDim);

            var detail = UIKit.Panel(row, UIKit.Card, "Detail");
            UIKit.VStack(detail, 10, 26);
            UIKit.LE(detail, -1, portrait ? -1 : 400);
            if (string.IsNullOrEmpty(selLocker))
            {
                UIKit.Label(detail.transform, "Tap a locker", 34, UIKit.TextMain, FontStyles.Bold);
                UIKit.Label(detail.transform, "to see which headset lives there and what it's good for.", 24, UIKit.TextDim);
                return;
            }
            Headset h = null;
            Locker sl = null;
            for (int r = 0; r < cab.rows && sl == null; r++)
                for (int c = 0; c < cab.cols; c++)
                    if (Cabinet.Name(r, c) == selLocker) { sl = cab.Find(r, c); break; }
            if (sl != null) h = cab.FindHeadset(sl.headsetId);
            UIKit.Label(detail.transform, "Locker " + selLocker, 38, UIKit.TextMain, FontStyles.Bold);
            if (h == null)
            {
                UIKit.Label(detail.transform, "Nothing assigned here yet.", 24, UIKit.TextDim);
                return;
            }
            UIKit.Label(detail.transform, h.name, 32, UIKit.Bright, FontStyles.Bold);
            UIKit.Label(detail.transform, h.type, 23, UIKit.TextDim);
            Fact(detail.transform, "Best for", h.bestFor);
            Fact(detail.transform, "Runs on", h.compute);
            Fact(detail.transform, "Display", h.display);
            if (!string.IsNullOrEmpty(sl.note)) Fact(detail.transform, "Note", sl.note);
            UIKit.LE(UIKit.Btn(detail.transform, "Compare all headsets →", () => SetCardTab(2), UIKit.Card3, UIKit.TextMain, 22), 66);
        }

        static void Fact(Transform parent, string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            UIKit.Label(parent, $"<color=#B2B9C7><b>{label}:</b></color> {value}", 22, UIKit.TextMain);
        }

        void BuildCompareTab()
        {
            var cab = app.Data.cabinet;
            var content = UIKit.Scroll(cardBody, "Compare", 18);
            UIKit.Stretch((RectTransform)content.parent.parent);

            var guide = UIKit.Panel(content, UIKit.Card2, "Quick Guide");
            UIKit.VStack(guide, 6, 22);
            UIKit.Label(guide.transform, "QUICK GUIDE", 19, UIKit.Bright, FontStyles.Bold);
            UIKit.Label(guide.transform,
                "<b>VR</b> blocks out the room.  <b>Mixed reality (passthrough)</b> shows the room through cameras and adds 3D content.  " +
                "<b>Optical AR</b> (see-through lenses or glasses) puts content over what you see directly.  " +
                "<b>Handheld AR</b> uses a tablet or phone screen — like this tour.", 22, UIKit.TextMain);

            int perRow = portrait ? 1 : 3;
            HorizontalLayoutGroup current = null;
            for (int i = 0; i < cab.headsets.Count; i++)
            {
                if (i % perRow == 0)
                {
                    var r = UIKit.Rt("Row", content);
                    current = UIKit.HStack(r, 16, 0, TextAnchor.UpperLeft);
                    current.childForceExpandWidth = true;
                    current.childForceExpandHeight = true;
                }
                var h = cab.headsets[i];
                var cardP = UIKit.Panel(current.transform, UIKit.Card, "Headset " + h.id);
                UIKit.VStack(cardP, 6, 20);
                UIKit.LE(cardP, -1, 100, 1);
                UIKit.Label(cardP.transform, h.name, 28, UIKit.Bright, FontStyles.Bold);
                UIKit.Label(cardP.transform, h.type, 20, UIKit.TextDim, FontStyles.Italic);
                Fact(cardP.transform, "Display", h.display);
                Fact(cardP.transform, "Field of view", h.fov);
                Fact(cardP.transform, "Tracking & input", h.tracking);
                Fact(cardP.transform, "Runs on", h.compute);
                Fact(cardP.transform, "Best for", h.bestFor);
                if (!string.IsNullOrEmpty(h.notes)) UIKit.Label(cardP.transform, h.notes, 19, UIKit.TextDim);
                var lockers = new List<string>();
                foreach (var l in cab.lockers) if (l.headsetId == h.id) lockers.Add(l.column + l.row);
                if (lockers.Count > 0) Fact(cardP.transform, "Locker" + (lockers.Count > 1 ? "s" : ""), string.Join(", ", lockers));
            }
            if (current != null)
                for (int k = cab.headsets.Count % perRow; k != 0 && k < perRow; k++)
                    UIKit.LE(UIKit.Rt("Filler", current.transform), -1, 100, 1);
        }

        // ───────────────────────────────── update ─────────────────────────────────

        void Update()
        {
            ApplySafeArea();
            ApplyLayout(Screen.height > Screen.width);
            UpdateTouchDots();

            if (scanScr.activeSelf && reticle != null)
            {
                float s = 1f + 0.04f * Mathf.Sin(Time.unscaledTime * 3f);
                reticle.localScale = new Vector3(s, s, 1f);
            }

            if (cardScr.activeSelf && cardFade < 1f)
            {
                cardFade = Mathf.Min(1f, cardFade + Time.unscaledDeltaTime / 0.18f);
                cardGroup.alpha = cardFade;
            }

            float left = toastUntil - Time.unscaledTime;
            toastGroup.alpha = left > 0f ? Mathf.Clamp01(left / 0.3f) : 0f;
        }
    }
}
