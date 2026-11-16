using System.Collections.Generic;
using UnityEngine;

namespace LabTour
{
    /// <summary>Hands out colored copies of the two base materials the scene builder created.</summary>
    public class LabMaterials
    {
        readonly Material lit;
        readonly Material transparent;
        readonly Dictionary<Color, Material> litCache = new Dictionary<Color, Material>();

        public LabMaterials(Material litBase, Material transparentBase)
        {
            lit = litBase != null ? litBase : Fallback("Universal Render Pipeline/Lit");
            transparent = transparentBase != null ? transparentBase : lit;
        }

        static Material Fallback(string shader)
        {
            var s = Shader.Find(shader);
            if (s == null) s = Shader.Find("Sprites/Default");
            return new Material(s);
        }

        public Material Lit(Color c)
        {
            if (!litCache.TryGetValue(c, out var m))
            {
                m = new Material(lit);
                SetColor(m, c);
                litCache[c] = m;
            }
            return m;
        }

        /// <summary>A material you can recolor every frame (not shared).</summary>
        public Material UniqueLit(Color c) { var m = new Material(lit); SetColor(m, c); return m; }
        public Material UniqueTransparent(Color c) { var m = new Material(transparent); SetColor(m, c); return m; }

        public static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }

    public static class Palette
    {
        public static readonly Color Gold = new Color32(179, 163, 105, 255);       // Georgia Tech gold
        public static readonly Color Bright = new Color32(255, 196, 37, 255);
        public static readonly Color Navy = new Color32(0, 48, 87, 255);
        public static readonly Color White = new Color32(236, 238, 242, 255);
        public static readonly Color Gray = new Color32(140, 146, 158, 255);
        public static readonly Color DarkGray = new Color32(58, 62, 72, 255);
        public static readonly Color Black = new Color32(22, 24, 28, 255);
        public static readonly Color Blue = new Color32(70, 140, 220, 255);
        public static readonly Color Orange = new Color32(240, 120, 40, 255);
        public static readonly Color Red = new Color32(230, 60, 50, 255);
        public static readonly Color Green = new Color32(80, 190, 110, 255);
        public static readonly Color Teal = new Color32(60, 180, 190, 255);
    }

    public static class MeshUtil
    {
        static Mesh arrow;

        /// <summary>Flat 3D arrow pointing along +Z, ~0.22 m long, lying in the XZ plane.</summary>
        public static Mesh Arrow
        {
            get
            {
                if (arrow != null) return arrow;
                // Outline (x, z), counter-clockwise seen from above.
                var outline = new[]
                {
                    new Vector2(-0.025f, -0.11f), new Vector2(0.025f, -0.11f), new Vector2(0.025f, 0.0f),
                    new Vector2(0.07f, 0.0f), new Vector2(0f, 0.11f), new Vector2(-0.07f, 0.0f), new Vector2(-0.025f, 0.0f)
                };
                const float h = 0.012f;
                var verts = new List<Vector3>();
                var tris = new List<int>();
                // Top & bottom: shaft quad + head triangle.
                void Cap(float y, bool up)
                {
                    int b = verts.Count;
                    foreach (var p in outline) verts.Add(new Vector3(p.x, y, p.y));
                    int[] t = { 0, 1, 2, 0, 2, 6, 3, 4, 5 };
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        if (up) { tris.Add(b + t[i]); tris.Add(b + t[i + 2]); tris.Add(b + t[i + 1]); }
                        else { tris.Add(b + t[i]); tris.Add(b + t[i + 1]); tris.Add(b + t[i + 2]); }
                    }
                }
                Cap(h, true);
                Cap(-h, false);
                // Sides.
                for (int i = 0; i < outline.Length; i++)
                {
                    var a = outline[i];
                    var c = outline[(i + 1) % outline.Length];
                    int b = verts.Count;
                    verts.Add(new Vector3(a.x, h, a.y));
                    verts.Add(new Vector3(c.x, h, c.y));
                    verts.Add(new Vector3(c.x, -h, c.y));
                    verts.Add(new Vector3(a.x, -h, a.y));
                    tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                }
                arrow = new Mesh { name = "LT Arrow" };
                arrow.SetVertices(verts);
                arrow.SetTriangles(tris, 0);
                arrow.RecalculateNormals();
                arrow.RecalculateBounds();
                return arrow;
            }
        }

        /// <summary>Creates a primitive without a collider.</summary>
        public static Transform Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale,
            Material mat, Vector3 localEuler = default, string name = null, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);
            }
            if (name != null) go.name = name;
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = Quaternion.Euler(localEuler);
            t.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return t;
        }

        public static Transform Node(Transform parent, Vector3 localPos, string name = "Node", Vector3 localEuler = default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = Quaternion.Euler(localEuler);
            return t;
        }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
        }
    }
}
