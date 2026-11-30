using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LabTour
{
    /// <summary>Top-down live map for setup: paths, tables, signs and you. START is at the bottom, the room goes up.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class MapGraphic : MaskableGraphic
    {
        LabSetup setup;
        Rect world = new Rect(-2f, -1f, 4f, 4f);
        readonly List<TextMeshProUGUI> labels = new List<TextMeshProUGUI>();
        TextMeshProUGUI startLabel;

        static readonly Color Walk = UIKit.Bright;
        static readonly Color Table = new Color32(120, 132, 156, 255);
        static readonly Color Sign = new Color32(92, 200, 130, 255);
        static readonly Color Me = new Color32(90, 170, 255, 255);

        public void Init(LabSetup s)
        {
            setup = s;
            raycastTarget = false;
            for (int i = 0; i < s.Data.stations.Count; i++) labels.Add(MakeLabel((i + 1).ToString(), UIKit.Dark));
            startLabel = MakeLabel("START", UIKit.TextMain);
        }

        TextMeshProUGUI MakeLabel(string text, Color c)
        {
            var l = UIKit.Label(transform, text, 20, c, FontStyles.Bold, TextAlignmentOptions.Center);
            l.rectTransform.anchorMin = l.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            l.rectTransform.sizeDelta = new Vector2(90, 28);
            l.alignment = TextAlignmentOptions.Midline;
            l.textWrappingMode = TextWrappingModes.NoWrap;
            return l;
        }

        public void Refresh()
        {
            if (setup == null) return;
            Fit();
            for (int i = 0; i < labels.Count; i++)
            {
                var m = setup.Data.stations[i].marker;
                labels[i].gameObject.SetActive(m.surveyed);
                labels[i].rectTransform.anchoredPosition = P(new Vector2(m.x, m.z)) - rectTransform.rect.center;
            }
            startLabel.rectTransform.anchoredPosition = P(Vector2.zero) - rectTransform.rect.center + new Vector2(0, -24);
            SetVerticesDirty();
        }

        void Fit()
        {
            Vector2 lo = new Vector2(-1.5f, -0.5f), hi = new Vector2(1.5f, 2.5f);
            void Add(float x, float z)
            {
                lo = Vector2.Min(lo, new Vector2(x, z));
                hi = Vector2.Max(hi, new Vector2(x, z));
            }
            foreach (var w in setup.Data.waypoints) Add(w.x, w.z);
            foreach (var t in setup.Data.tables) foreach (var c in t.corners) Add(c.x, c.y);
            foreach (var s in setup.Data.stations) if (s.marker.surveyed) Add(s.marker.x, s.marker.z);
            foreach (var c in setup.Preview) Add(c.x, c.y);
            if (setup.Anchor.IsAnchored) { var me = setup.Anchor.CameraLab; Add(me.x, me.z); }
            world = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        Vector2 P(Vector2 lab)
        {
            var r = rectTransform.rect;
            float s = Mathf.Min((r.width - 70f) / world.width, (r.height - 80f) / world.height);
            return r.center + (lab - world.center) * s + new Vector2(0, 8f);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (setup == null) return;
            var d = setup.Data;

            foreach (var t in d.tables) Outline(vh, t.corners, true, Table);

            var pos = new Dictionary<string, Vector2> { ["start"] = Vector2.zero };
            foreach (var s in d.stations) pos[s.id] = Geo.XZ(s.Center);
            foreach (var w in d.waypoints) pos[w.id] = new Vector2(w.x, w.z);
            foreach (var l in d.links)
            {
                if (!pos.TryGetValue(l.a, out var a) || !pos.TryGetValue(l.b, out var b)) continue;
                bool place = l.a == "start" || l.b == "start" || d.Find(l.a) != null || d.Find(l.b) != null;
                bool bad = Geo.Blocked(Geo.Floor(a), Geo.Floor(b), d.tables, place);
                Line(vh, P(a), P(b), 9f, bad ? UIKit.Danger : Walk);
            }

            foreach (var w in d.waypoints)
                Disc(vh, P(pos[w.id]), w.id == setup.Mapper.Selected ? 10f : 6.5f, w.id == setup.Mapper.Selected ? Color.white : Walk, 14);

            Outline(vh, setup.Preview, setup.PreviewClosed, Color.white);
            foreach (var c in setup.Corners) Disc(vh, P(c), 6f, Color.white, 12);
            if (setup.PendingLine(out var pa, out var pb))
                Line(vh, P(Geo.XZ(pa)), P(Geo.XZ(pb)), 4f, Geo.Blocked(pa, pb, d.tables) ? UIKit.Danger : Color.white);

            Disc(vh, P(Vector2.zero), 12f, Color.white, 18);
            foreach (var s in d.stations)
                if (s.marker.surveyed) Disc(vh, P(new Vector2(s.marker.x, s.marker.z)), 16f, Sign, 22);

            if (!setup.Anchor.IsAnchored) return;
            var me = P(Geo.XZ(setup.Anchor.CameraLab));
            var f = setup.Anchor.CameraForwardLab;
            var dir = new Vector2(f.x, f.z);
            if (dir.sqrMagnitude > 1e-4f)
            {
                dir.Normalize();
                var n = new Vector2(-dir.y, dir.x);
                Tri(vh, me + dir * 28f, me + n * 11f, me - n * 11f, Me);
            }
            Disc(vh, me, 11f, Me, 18);
        }

        void Outline(VertexHelper vh, List<Vector2> c, bool close, Color col)
        {
            int n = c.Count;
            for (int i = 0; i < (close ? n : n - 1); i++)
            {
                Line(vh, P(c[i]), P(c[(i + 1) % n]), 6f, col);
                Disc(vh, P(c[i]), 3f, col, 8);
            }
        }

        static void Tri(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            int i = vh.currentVertCount;
            vh.AddVert(a, col, Vector2.zero);
            vh.AddVert(b, col, Vector2.zero);
            vh.AddVert(c, col, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
        }

        static void Line(VertexHelper vh, Vector2 a, Vector2 b, float w, Color col)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            d.Normalize();
            var n = new Vector2(-d.y, d.x) * (w * 0.5f);
            Tri(vh, a - n, a + n, b + n, col);
            Tri(vh, a - n, b + n, b - n, col);
        }

        static void Disc(VertexHelper vh, Vector2 c, float r, Color col, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n;
                Tri(vh, c, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, c + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r, col);
            }
        }
    }
}
