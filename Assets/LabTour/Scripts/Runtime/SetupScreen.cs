using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LabTour
{
    /// <summary>The mapping screen: tabs and one clear action on one side, the live map and sign checklist on the other, a dot to aim with in the middle.</summary>
    public class SetupScreen : MonoBehaviour
    {
        LabTourApp app;
        LabSetup setup;
        RectTransform root, actions, mapPanel, mapBox, listBox, buttons, tabs, dot;
        Image dotFill;
        TextMeshProUGUI title, body, live;
        MapGraphic map;
        readonly List<TextMeshProUGUI> rows = new List<TextMeshProUGUI>();
        readonly List<TextMeshProUGUI> states = new List<TextMeshProUGUI>();
        readonly List<Image> rowBg = new List<Image>();
        readonly List<(LabSetup.Step step, Image bg, TextMeshProUGUI label)> tabBtns = new List<(LabSetup.Step, Image, TextMeshProUGUI)>();
        string shown;
        float refresh;
        Button confirmBtn;
        string confirmLabel;
        float confirmUntil;

        public void Build(LabTourApp owner, RectTransform parent, Transform canvas)
        {
            app = owner;
            setup = owner.Setup;
            root = UIKit.Rt("Setup", parent);
            UIKit.Stretch(root);

            var a = UIKit.Panel(root, new Color(UIKit.Card.r, UIKit.Card.g, UIKit.Card.b, 0.96f), "Actions");
            actions = a.rectTransform;
            UIKit.VStack(a, 12, 22);
            tabs = UIKit.Rt("Tabs", actions);
            var tg = UIKit.HStack(tabs, 8);
            tg.childForceExpandWidth = true;
            UIKit.LE(tabs, 60);
            Tab("Signs", LabSetup.Step.Signs);
            Tab("Tables", LabSetup.Step.Tables);
            Tab("Path", LabSetup.Step.Path);
            Tab("Check", LabSetup.Step.Check);
            title = UIKit.Label(actions, "", 34, UIKit.TextMain, FontStyles.Bold);
            body = UIKit.Label(actions, "", 25, UIKit.TextDim);
            live = UIKit.Label(actions, "", 25, UIKit.TextMain, FontStyles.Bold);
            UIKit.LE(UIKit.Rt("Space", actions), -1, -1, -1, 1);
            buttons = UIKit.Rt("Buttons", actions);
            UIKit.VStack(buttons, 10);

            var m = UIKit.Panel(root, new Color(UIKit.Card.r, UIKit.Card.g, UIKit.Card.b, 0.94f), "Map Panel");
            mapPanel = m.rectTransform;
            mapBox = UIKit.Rt("Map", mapPanel);
            map = mapBox.gameObject.AddComponent<MapGraphic>();
            map.Init(setup);
            listBox = UIKit.Rt("Checklist", mapPanel);
            UIKit.VStack(listBox, 5);
            for (int i = 0; i < setup.Data.stations.Count; i++)
            {
                var st = setup.Data.stations[i];
                var row = UIKit.Panel(listBox, UIKit.Card2, "Sign " + st.id, true, true);
                var b = row.gameObject.AddComponent<Button>();
                b.targetGraphic = row;
                b.onClick.AddListener(() => { setup.Go(LabSetup.Step.Signs); setup.Rerecord(st); });
                UIKit.LE(row, 50, -1, -1, 1);
                var t = UIKit.Label(row.transform, "", 23, UIKit.TextMain);
                UIKit.Stretch(t.rectTransform, 14, 2, 116, 2);
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Ellipsis;
                rows.Add(t);
                var s = UIKit.Label(row.transform, "", 22, UIKit.TextDim, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
                UIKit.Stretch(s.rectTransform, 14, 2, 14, 2);
                s.alignment = TextAlignmentOptions.MidlineRight;
                states.Add(s);
                rowBg.Add(row);
            }

            // Exactly the middle of the screen (not of the safe area): that's where the camera looks.
            var ring = UIKit.Panel(canvas, new Color(0f, 0f, 0f, 0.85f), "Aim Dot", true, true);
            ring.raycastTarget = false;
            dot = ring.rectTransform;
            UIKit.Place(dot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16, 16));
            dotFill = UIKit.Panel(dot, Color.white, "Fill", true, true);
            dotFill.raycastTarget = false;
            UIKit.Place(dotFill.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9, 9));
            ring.pixelsPerUnitMultiplier = 2f;
            dotFill.pixelsPerUnitMultiplier = 3f;

            Show(false);
        }

        void Tab(string label, LabSetup.Step s)
        {
            var b = UIKit.Btn(tabs, label, () => { setup.Go(s); refresh = 0f; }, UIKit.Card2, UIKit.TextMain, 22);
            var l = UIKit.LabelOf(b);
            UIKit.Stretch(l.rectTransform, 2, 2, 2, 2);
            UIKit.LE(b, 60, 10, 1);
            tabBtns.Add((s, b.GetComponent<Image>(), l));
        }

        public bool Visible => root != null && root.gameObject.activeSelf;

        public void Show(bool on)
        {
            root.gameObject.SetActive(on);
            dot.gameObject.SetActive(false);
            shown = null;
            refresh = 0f;
        }

        public void Layout(bool portrait)
        {
            if (portrait)
            {
                Dock(mapPanel, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(-40, 480), new Vector2(0, -20));
                Dock(mapBox, new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(-24, -24), new Vector2(4, 0));
                Dock(listBox, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-24, -32), new Vector2(-4, 0));
                Dock(actions, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(-40, 570), new Vector2(0, 20));
            }
            else
            {
                Dock(actions, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(450, -40), new Vector2(20, 0));
                Dock(mapPanel, new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(440, -40), new Vector2(-20, 0));
                Dock(mapBox, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-24, -20), new Vector2(0, 0));
                Dock(listBox, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-32, -28), new Vector2(0, 0));
            }
        }

        static void Dock(RectTransform r, Vector2 min, Vector2 max, Vector2 pivot, Vector2 size, Vector2 pos)
        {
            r.anchorMin = min;
            r.anchorMax = max;
            r.pivot = pivot;
            r.sizeDelta = size;
            r.anchoredPosition = pos;
        }

        // ───────────── buttons ─────────────

        Button Btn(Transform parent, string label, Action a, Color bg, Color fg, float h = 70)
        {
            var b = UIKit.Btn(parent, label, () => { a(); refresh = 0f; }, bg, fg, 25);
            UIKit.Stretch(UIKit.LabelOf(b).rectTransform, 8, 4, 8, 4);
            UIKit.LE(b, h, 10, 1);
            return b;
        }

        void Primary(string label, Action a) => Btn(buttons, label, a, UIKit.Bright, UIKit.Dark, 96);

        void Pair(string l1, Action a1, string l2, Action a2)
        {
            var row = UIKit.Rt("Row", buttons);
            UIKit.HStack(row, 10).childForceExpandWidth = true;
            Btn(row, l1, a1, UIKit.Card3, UIKit.TextMain);
            Btn(row, l2, a2, UIKit.Card3, UIKit.TextMain);
        }

        /// <summary>For anything that throws work away: needs a second tap within 3 seconds.</summary>
        void Risky(Transform parent, string label, Action a)
        {
            Button b = null;
            b = Btn(parent, label, () =>
            {
                if (confirmBtn == b && Time.unscaledTime < confirmUntil) { ResetConfirm(); a(); return; }
                ResetConfirm();
                confirmBtn = b;
                confirmLabel = label;
                confirmUntil = Time.unscaledTime + 3f;
                UIKit.LabelOf(b).text = "Tap again";
            }, UIKit.Card2, UIKit.TextMain, 60);
        }

        void RiskyPair(string l1, Action a1, string l2, Action a2)
        {
            var row = UIKit.Rt("Row", buttons);
            UIKit.HStack(row, 10).childForceExpandWidth = true;
            Risky(row, l1, a1);
            Risky(row, l2, a2);
        }

        void ResetConfirm()
        {
            if (confirmBtn != null) UIKit.LabelOf(confirmBtn).text = confirmLabel;
            confirmBtn = null;
        }

        void BuildButtons()
        {
            var near = setup.Current == LabSetup.Step.Path ? setup.Mapper.StationNearSelected() : null;
            bool onMarker = setup.AimedMarker != null && setup.AimedMarker != setup.Mapper.Selected;
            bool onSelected = setup.AimedMarker != null && !onMarker;
            string key = setup.Current + "/" + setup.Shape + "/" + (setup.Corners.Count >= 3) + "/" + near?.id + "/" + onMarker + onSelected + "/" +
                         (setup.Mapper.Selected == null) + "/" + (setup.AimedTable != null);
            if (key == shown) return;
            shown = key;
            confirmBtn = null;
            UIKit.Clear(buttons);
            switch (setup.Current)
            {
                case LabSetup.Step.Scan:
                    if (Application.isEditor) Primary("Simulate START scan", () => app.SimulateStart());
                    Btn(buttons, "Exit", () => app.ExitSetup(), UIKit.Card3, UIKit.TextMain);
                    break;
                case LabSetup.Step.Floor:
                    Primary("Set floor", () => setup.SetFloor());
                    Btn(buttons, "Exit", () => app.ExitSetup(), UIKit.Card3, UIKit.TextMain);
                    break;
                case LabSetup.Step.Signs:
                    Pair("More", () => setup.Go(LabSetup.Step.More), "Next: Tables", () => setup.Go(LabSetup.Step.Tables));
                    break;
                case LabSetup.Step.Cabinet:
                    Primary("Set cabinet corner", () => setup.SetCabinetAngle());
                    Btn(buttons, "Skip", () => setup.Go(LabSetup.Step.Signs), UIKit.Card3, UIKit.TextMain);
                    break;
                case LabSetup.Step.Tables:
                    if (setup.Shape.HasValue)
                    {
                        Primary(setup.Shape == Geo.Shape.Round ? "Mark edge" : "Mark corner", () => setup.AddCorner());
                        if (setup.Shape == Geo.Shape.Other && setup.Corners.Count >= 3)
                            Btn(buttons, "Finish table", () => setup.FinishTable(), UIKit.Good, Color.white);
                        Pair("Undo", () => setup.UndoCorner(), "Cancel", () => setup.CancelTable());
                    }
                    else
                    {
                        Pair("Rectangle", () => setup.StartTable(Geo.Shape.Rectangle), "L-shape", () => setup.StartTable(Geo.Shape.LShape));
                        Pair("Round", () => setup.StartTable(Geo.Shape.Round), "Other", () => setup.StartTable(Geo.Shape.Other));
                        Pair("Undo", () => setup.Undo(), "Remove table", () => setup.DeleteTable());
                        Pair("More", () => setup.Go(LabSetup.Step.More), "Next: Path", () => setup.Go(LabSetup.Step.Path));
                    }
                    break;
                case LabSetup.Step.Path:
                    if (near != null) Btn(buttons, "Stop for " + near.title, () => setup.ConnectStation(setup.Mapper.StationNearSelected()), UIKit.Good, Color.white);
                    Primary(onMarker && setup.Mapper.Selected != null ? "Connect to this marker" : "Place marker", () => setup.PlaceMarker());
                    Pair("Start here", () => setup.ContinueFromAimed(), "Delete", () => setup.DeleteAimed());
                    Pair("Undo", () => setup.Undo(), "More", () => setup.Go(LabSetup.Step.More));
                    break;
                case LabSetup.Step.Check:
                    Primary("Save and finish", () => app.ExitSetup());
                    Btn(buttons, "More", () => setup.Go(LabSetup.Step.More), UIKit.Card3, UIKit.TextMain);
                    break;
                case LabSetup.Step.More:
                    Pair("Copy map", () => setup.Copy(), "Align cabinet", () => setup.Go(LabSetup.Step.Cabinet));
                    Pair("Re-scan START", () => setup.RescanStart(), "Reset floor", () => setup.SetFloorAgain());
                    RiskyPair("Clear path", () => setup.ClearPath(), "Clear tables", () => setup.ClearTables());
                    RiskyPair("Redo all signs", () => setup.RerecordAll(), "Discard session", () => setup.Discard());
                    Btn(buttons, "Back", () => setup.Back(), UIKit.Card3, UIKit.TextMain, 60);
                    break;
            }
        }

        // ───────────── text ─────────────

        void Update()
        {
            if (!Visible) return;
            if (confirmBtn != null && Time.unscaledTime >= confirmUntil) ResetConfirm();

            // The dot updates every frame so it always tells the truth.
            bool show = setup.UsesDot;
            if (dot.gameObject.activeSelf != show) dot.gameObject.SetActive(show);
            if (show) dotFill.color = DotColor();

            refresh -= Time.unscaledDeltaTime;
            if (refresh > 0f) return;
            refresh = 0.1f;
            Refresh();
        }

        Color DotColor()
        {
            if (setup.Current == LabSetup.Step.Cabinet) return setup.CabinetAngle(out _) ? Color.white : UIKit.Danger;
            if (setup.Current == LabSetup.Step.Path && setup.PendingLine(out var a, out var b) && Geo.Blocked(a, b, setup.Data.tables)) return UIKit.Danger;
            if (setup.Aim.Valid) return setup.Aim.Estimated ? UIKit.Bright : new Color32(90, 235, 140, 255);
            return setup.Aim.Problem == "Hold still…" ? Color.white : UIKit.Danger;
        }

        public void Refresh()
        {
            BuildButtons();
            var step = setup.Current;
            bool early = step == LabSetup.Step.Scan || step == LabSetup.Step.Floor;
            mapPanel.gameObject.SetActive(!early);
            tabs.gameObject.SetActive(!early);
            foreach (var t in tabBtns)
            {
                bool on = t.step == step || (t.step == LabSetup.Step.Signs && step == LabSetup.Step.Cabinet);
                t.bg.color = on ? UIKit.Bright : UIKit.Card2;
                t.label.color = on ? UIKit.Dark : UIKit.TextMain;
            }
            live.text = "";
            string problem = setup.Aim.Valid ? null : setup.Aim.Problem;
            switch (step)
            {
                case LabSetup.Step.Scan:
                    Set("Scan START", "Hold the phone about a foot from the START code and keep it steady. The whole map is measured from here.");
                    live.text = setup.Anchor.SeenRecently ? Warn(setup.Anchor.ScanHint()) : "";
                    break;
                case LabSetup.Step.Floor:
                    Set("Set the floor", "Point the dot at bare floor about a meter in front of you.");
                    live.text = problem != null ? Warn(problem) : Ok($"Floor found, {setup.Anchor.CameraPoint.y - setup.Aim.Point.y:0.00} m below the phone");
                    break;
                case LabSetup.Step.Signs:
                    Set($"Scan the signs ({setup.RecordedCount}/{setup.Data.stations.Count})", "Hold the phone about a foot from each code until it says done. To redo one, tap it in the list.");
                    live.text = SignStatus();
                    break;
                case LabSetup.Step.Cabinet:
                    Set("Line up the cabinet", "Stand by the sign, step back, and put the dot on the cabinet's TOP-LEFT corner at the far end.");
                    live.text = setup.CabinetAngle(out _) ? Ok("Looks right") : Warn("Aim at the far corner from the sign's end");
                    break;
                case LabSetup.Step.Tables:
                    TablesText(problem);
                    break;
                case LabSetup.Step.Path:
                    PathText(problem);
                    break;
                case LabSetup.Step.Check:
                    var p = setup.Problems();
                    Set(p.Count == 0 ? "Ready to go" : "Almost there",
                        p.Count == 0 ? "Every sign is recorded and every station has its own stop and a route." : string.Join("\n\n", p));
                    break;
                case LabSetup.Step.More:
                    Set("More", "The map saves on this device as you go.");
                    break;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                var st = setup.Data.stations[i];
                bool busy = setup.Anchor.Surveying == st;
                bool again = st.marker.surveyed && setup.Anchor.NeedsRecording(st);
                string state;
                if (busy) state = Warn($"{setup.Anchor.SurveyProgress * 100f:0}%");
                else if (again) state = Warn("rescan");
                else if (!st.marker.surveyed) state = "scan";
                else if (setup.Data.links.Count == 0) state = Ok("done");
                else if (!setup.Graph.Reachable(st.id)) state = Warn("no route");
                else if (setup.Graph.IsGuess(st.id)) state = Warn("no stop");
                else state = Ok("done");
                rows[i].text = $"<b>{i + 1}</b>  {st.title}";
                states[i].text = state;
                rowBg[i].color = busy ? UIKit.Card3 : UIKit.Card2;
            }
            if (mapPanel.gameObject.activeSelf) map.Refresh();
        }

        static string Ok(string s) => $"<color=#7CCB93>{s}</color>";
        static string Warn(string s) => $"<color=#FFC425>{s}</color>";
        static string Bad(string s) => $"<color=#FF8A80>{s}</color>";

        string SignStatus()
        {
            if (!LabSetup.Tracking) return Bad("Camera lost its place. Move slowly.");
            var s = setup.Anchor.Surveying;
            if (s == null) return "";
            return setup.Anchor.SurveyTooFar ? Warn($"Get closer to {s.title}") : Warn($"Hold steady on {s.title}…");
        }

        void TablesText(string problem)
        {
            int n = setup.Corners.Count;
            if (!setup.Shape.HasValue)
            {
                Set($"Tables ({setup.Data.tables.Count})", "Choose the table's shape. Pick Round for circles: the square around it is blocked off.");
                live.text = setup.AimedTable != null ? Warn("Dot is on a table") : "";
                return;
            }
            switch (setup.Shape.Value)
            {
                case Geo.Shape.Rectangle:
                    Set($"Rectangle: corner {n + 1} of 3", "Dot on the table top, right at the corner. Go around in order. The 4th corner is worked out.");
                    break;
                case Geo.Shape.LShape:
                    Set($"L-shape: corner {n + 1} of 5", "Dot on each corner in order, including the inside one. The 6th corner is worked out.");
                    break;
                case Geo.Shape.Round:
                    Set($"Round: edge {n + 1} of 2", n == 0 ? "Dot on the table's edge." : "Now the edge directly across.");
                    break;
                default:
                    Set($"Other: corner {n + 1}", "Dot on every corner in order, then Finish.");
                    break;
            }
            if (problem != null) live.text = problem == "Hold still…" ? problem : Warn(problem);
            else if (n > 0) live.text = Ok($"{Vector2.Distance(setup.Corners[n - 1], Geo.XZ(setup.Aim.Point)):0.00} m from the last one");
            else live.text = setup.Aim.Estimated ? Warn("Table height guessed at 0.74 m. Move around to measure it.") : Ok($"Table top found at {setup.Aim.Point.y:0.00} m");
        }

        void PathText(string problem)
        {
            var sel = setup.Mapper.Selected;
            if (sel == null) Set("Path", "Put the dot on a marker and tap Start here, or place a marker to begin a new line.");
            else if (setup.Data.waypoints.Count == 0) Set("Path: first marker", "Put the dot on the floor where visitors should walk first. It connects to START.");
            else Set("Path", "Dot on the floor, place a marker at every turn. At a station, place one where visitors should stand, then tap Stop for.");

            if (problem != null) { live.text = problem == "Hold still…" ? problem : Warn(problem); return; }
            if (setup.PendingLine(out var a, out var b))
            {
                if (Geo.Blocked(a, b, setup.Data.tables)) live.text = Bad("Goes through a table");
                else if (setup.AimedMarker != null && setup.AimedMarker == sel) live.text = "You're on this marker";
                else live.text = Ok((setup.AimedMarker != null ? "On a marker  ·  " : setup.Mapper.OnLine(setup.Aim.Point) ? "On a line  ·  " : "") + $"{NavGraph.FlatDist(a, b):0.00} m");
            }
            else live.text = setup.AimedMarker != null ? Ok("On a marker") : "";
        }

        void Set(string t, string b)
        {
            title.text = t;
            body.text = b;
        }
    }
}
