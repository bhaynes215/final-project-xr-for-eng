using System.Collections.Generic;
using UnityEngine;

namespace LabTour
{
    /// <summary>
    /// A tiny off-screen "stage" that renders a looping, low-poly demo of each machine into a texture
    /// shown on the info card. Lives far below the scene on its own layer so the AR camera never sees it.
    /// </summary>
    public class DemoStage : MonoBehaviour
    {
        public const int Layer = 31;

        Camera stageCam;
        RenderTexture rt;
        Transform modelRoot;
        LabMaterials mats;
        string kind;
        float camDistance = 2.4f, camHeight = 0.5f, lookHeight = 0.4f;

        public RenderTexture Texture => rt;

        public void Init(LabMaterials materials)
        {
            mats = materials;
            transform.position = new Vector3(0f, -500f, 0f);

            rt = new RenderTexture(1024, 680, 24) { name = "LT Demo RT", antiAliasing = 4 };
            rt.Create();

            stageCam = new GameObject("Demo Camera").AddComponent<Camera>();
            stageCam.transform.SetParent(transform, false);
            stageCam.cullingMask = 1 << Layer;
            stageCam.clearFlags = CameraClearFlags.SolidColor;
            stageCam.backgroundColor = new Color32(30, 34, 42, 255);
            stageCam.fieldOfView = 30f;
            stageCam.nearClipPlane = 0.05f;
            stageCam.farClipPlane = 30f;
            stageCam.targetTexture = rt;
            stageCam.enabled = false;

            var floor = MeshUtil.Prim(PrimitiveType.Cylinder, transform, new Vector3(0f, -0.01f, 0f), new Vector3(3.2f, 0.01f, 3.2f), mats.Lit(new Color32(52, 58, 70, 255)), default, "Stage Floor");
            MeshUtil.SetLayerRecursive(floor.gameObject, Layer);
        }

        public void Show(string demoKind)
        {
            if (modelRoot != null) Destroy(modelRoot.gameObject);
            kind = string.IsNullOrEmpty(demoKind) ? "headset" : demoKind;
            modelRoot = new GameObject("Demo " + kind).transform;
            modelRoot.SetParent(transform, false);
            var anim = modelRoot.gameObject.AddComponent<DemoAnimator>();
            anim.Build(kind, mats);
            (camDistance, camHeight, lookHeight) = anim.Framing;
            MeshUtil.SetLayerRecursive(modelRoot.gameObject, Layer);
            stageCam.enabled = true;
        }

        public void Hide()
        {
            if (stageCam) stageCam.enabled = false;
            if (modelRoot != null) { Destroy(modelRoot.gameObject); modelRoot = null; }
        }

        void LateUpdate()
        {
            if (stageCam == null || !stageCam.enabled) return;
            float a = Mathf.Sin(Time.time * 0.35f) * 25f - 30f;   // gentle orbit
            var offset = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, camHeight, -camDistance);
            stageCam.transform.localPosition = offset;
            stageCam.transform.LookAt(transform.position + Vector3.up * lookHeight);
        }

        void OnDestroy()
        {
            if (rt != null) rt.Release();
        }
    }

    /// <summary>Builds and animates one low-poly demo model out of Unity primitives.</summary>
    public class DemoAnimator : MonoBehaviour
    {
        public (float distance, float height, float look) Framing = (2.4f, 0.5f, 0.4f);

        string kind;
        LabMaterials m;
        readonly Dictionary<string, Transform> p = new Dictionary<string, Transform>();
        readonly List<Transform> list = new List<Transform>();
        readonly List<Transform> list2 = new List<Transform>();
        Material accent;
        float t0;

        // Robot arm state.
        Transform cargo;
        int armCycle = -1;
        bool attached;

        Transform P(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Color c, Vector3 euler = default, string key = null)
        {
            var t = MeshUtil.Prim(type, parent, pos, scale, m.Lit(c), euler, key);
            if (key != null) p[key] = t;
            return t;
        }

        Transform N(Transform parent, Vector3 pos, string key, Vector3 euler = default)
        {
            var t = MeshUtil.Node(parent, pos, key, euler);
            p[key] = t;
            return t;
        }

        public void Build(string demoKind, LabMaterials materials)
        {
            kind = demoKind;
            m = materials;
            t0 = Time.time;
            var root = transform;
            switch (kind)
            {
                case "headset": BuildHeadset(root); break;
                case "glove": BuildGlove(root); break;
                case "printer": BuildPrinter(root); break;
                case "treadmill": BuildTreadmill(root); break;
                case "racing": BuildRacing(root); break;
                case "robotarm": BuildArm(root); break;
                case "turtlebot": BuildTurtle(root); break;
                case "robotdog": BuildDog(root); break;
                default: BuildHeadset(root); break;
            }
        }

        void Update()
        {
            float t = Time.time - t0;
            switch (kind)
            {
                case "headset": AnimHeadset(t); break;
                case "glove": AnimGlove(t); break;
                case "printer": AnimPrinter(t); break;
                case "treadmill": AnimTreadmill(t); break;
                case "racing": AnimRacing(t); break;
                case "robotarm": AnimArm(t); break;
                case "turtlebot": AnimTurtle(t); break;
                case "robotdog": AnimDog(t); break;
                default: AnimHeadset(t); break;
            }
        }

        // ── Headset: spins and "scans" the room with its cameras ─────────────────
        void BuildHeadset(Transform r)
        {
            Framing = (1.9f, 0.55f, 0.5f);
            var h = N(r, new Vector3(0f, 0.5f, 0f), "hs");
            P(PrimitiveType.Cube, h, Vector3.zero, new Vector3(0.62f, 0.34f, 0.3f), Palette.White);
            P(PrimitiveType.Cube, h, new Vector3(0f, 0f, -0.155f), new Vector3(0.56f, 0.28f, 0.02f), Palette.Black);
            P(PrimitiveType.Sphere, h, new Vector3(-0.17f, -0.03f, -0.17f), new Vector3(0.07f, 0.07f, 0.03f), Palette.DarkGray);
            P(PrimitiveType.Sphere, h, new Vector3(0.17f, -0.03f, -0.17f), new Vector3(0.07f, 0.07f, 0.03f), Palette.DarkGray);
            P(PrimitiveType.Cube, h, new Vector3(-0.33f, 0f, 0.25f), new Vector3(0.04f, 0.08f, 0.42f), Palette.Gray);
            P(PrimitiveType.Cube, h, new Vector3(0.33f, 0f, 0.25f), new Vector3(0.04f, 0.08f, 0.42f), Palette.Gray);
            P(PrimitiveType.Cube, h, new Vector3(0f, 0f, 0.46f), new Vector3(0.7f, 0.1f, 0.05f), Palette.Gray);
            P(PrimitiveType.Cube, h, new Vector3(0f, 0.18f, 0.2f), new Vector3(0.06f, 0.03f, 0.42f), Palette.Gray);
            accent = m.UniqueLit(Palette.Blue);
            // Tracking "rays" from the cameras.
            for (int i = 0; i < 6; i++)
            {
                var ray = MeshUtil.Prim(PrimitiveType.Cube, h, new Vector3(0f, 0f, -0.5f), new Vector3(0.01f, 0.01f, 0.6f), accent, default, "ray");
                list.Add(ray);
            }
        }

        void AnimHeadset(float t)
        {
            var h = p["hs"];
            h.localRotation = Quaternion.Euler(Mathf.Sin(t * 0.8f) * 12f, 180f + Mathf.Sin(t * 0.5f) * 50f, 0f);
            h.localPosition = new Vector3(0f, 0.5f + Mathf.Sin(t * 1.6f) * 0.03f, 0f);
            for (int i = 0; i < list.Count; i++)
            {
                float a = t * 1.5f + i * 1.05f;
                float side = i % 2 == 0 ? -0.17f : 0.17f;
                list[i].localPosition = new Vector3(side + Mathf.Sin(a) * 0.15f, Mathf.Cos(a * 1.3f) * 0.12f, -0.5f);
                list[i].localRotation = Quaternion.Euler(Mathf.Cos(a * 1.3f) * -12f, Mathf.Sin(a) * 15f, 0f);
                list[i].localScale = new Vector3(0.01f, 0.01f, 0.4f + 0.3f * Mathf.Abs(Mathf.Sin(a * 2f)));
            }
        }

        // ── Glove: fingers close on a virtual ball, brakes light up (force feedback) ──
        void BuildGlove(Transform r)
        {
            Framing = (1.5f, 0.75f, 0.45f);
            var hand = N(r, new Vector3(0f, 0.45f, 0f), "hand", new Vector3(0f, 0f, 0f));
            P(PrimitiveType.Cube, hand, Vector3.zero, new Vector3(0.36f, 0.08f, 0.4f), Palette.DarkGray);
            P(PrimitiveType.Cube, hand, new Vector3(0f, 0.06f, -0.02f), new Vector3(0.28f, 0.04f, 0.26f), Palette.Black);
            accent = m.UniqueLit(Palette.Teal);
            float[] xs = { -0.13f, -0.045f, 0.045f, 0.13f };
            foreach (var x in xs) AddFinger(hand, new Vector3(x, 0f, 0.2f), new[] { 0.12f, 0.09f, 0.07f }, Vector3.zero);
            AddFinger(hand, new Vector3(-0.2f, 0f, 0.02f), new[] { 0.09f, 0.08f, 0.06f }, new Vector3(0f, -55f, 0f));
            P(PrimitiveType.Sphere, r, new Vector3(0f, 0.36f, 0.3f), Vector3.one * 0.2f, new Color(0.55f, 0.8f, 1f), default, "ball");
        }

        void AddFinger(Transform hand, Vector3 basePos, float[] lens, Vector3 euler)
        {
            var node = MeshUtil.Node(hand, basePos, "finger", euler);
            list.Add(node);
            var parent = node;
            for (int i = 0; i < lens.Length; i++)
            {
                MeshUtil.Prim(PrimitiveType.Cube, parent, new Vector3(0f, 0f, lens[i] * 0.5f), new Vector3(0.055f, 0.05f, lens[i] * 0.95f), m.Lit(Palette.DarkGray));
                if (i == 0)
                {
                    var brake = MeshUtil.Prim(PrimitiveType.Cube, parent, new Vector3(0f, 0.04f, lens[i] * 0.4f), new Vector3(0.05f, 0.03f, 0.05f), accent, default, "brake");
                    list2.Add(brake);
                }
                if (i < lens.Length - 1)
                {
                    parent = MeshUtil.Node(parent, new Vector3(0f, 0f, lens[i]), "joint");
                    list.Add(parent);
                }
            }
        }

        void AnimGlove(float t)
        {
            float curl = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(t * 0.6f, 1f));
            foreach (var j in list)
            {
                var e = j.localEulerAngles;
                j.localRotation = Quaternion.Euler(curl * 48f, j.name == "finger" ? e.y : 0f, 0f);
            }
            bool squeeze = curl > 0.75f;
            LabMaterials.SetColor(accent, squeeze ? Palette.Orange : Palette.Teal);
            if (p.TryGetValue("ball", out var ball))
                ball.localScale = Vector3.one * (0.2f - (squeeze ? 0.015f * Mathf.Sin(t * 30f) : 0f));
        }

        // ── 3D printer: head traces a part that grows layer by layer ─────────────
        void BuildPrinter(Transform r)
        {
            Framing = (2.7f, 0.9f, 0.55f);
            P(PrimitiveType.Cube, r, new Vector3(0f, 0.05f, 0f), new Vector3(0.8f, 0.1f, 0.6f), Palette.White);
            P(PrimitiveType.Cube, r, new Vector3(0f, 1.05f, 0f), new Vector3(0.8f, 0.1f, 0.6f), Palette.White);
            foreach (var sx in new[] { -0.38f, 0.38f })
                foreach (var sz in new[] { -0.28f, 0.28f })
                    P(PrimitiveType.Cube, r, new Vector3(sx, 0.55f, sz), new Vector3(0.04f, 1f, 0.04f), Palette.White);
            P(PrimitiveType.Cube, r, new Vector3(0f, 0.22f, 0f), new Vector3(0.62f, 0.02f, 0.46f), Palette.Black, default, "bed");
            P(PrimitiveType.Cube, r, new Vector3(0f, 0.95f, 0f), new Vector3(0.74f, 0.03f, 0.03f), Palette.Gray, default, "gantry");
            var head = N(r, new Vector3(0f, 0.6f, 0f), "head");
            P(PrimitiveType.Cube, head, new Vector3(0f, 0.06f, 0f), new Vector3(0.12f, 0.12f, 0.12f), Palette.Blue);
            P(PrimitiveType.Cube, head, new Vector3(0f, -0.02f, 0f), new Vector3(0.025f, 0.05f, 0.025f), Palette.Gray);
            P(PrimitiveType.Cylinder, r, new Vector3(0f, 0.24f, 0f), new Vector3(0.22f, 0.001f, 0.22f), Palette.Orange, default, "part");
            P(PrimitiveType.Cylinder, r, new Vector3(0.52f, 0.75f, 0f), new Vector3(0.3f, 0.05f, 0.3f), Palette.Orange, new Vector3(0f, 0f, 90f), "spool");
        }

        void AnimPrinter(float t)
        {
            const float cycle = 9f, maxH = 0.34f;
            float u = (t % cycle) / cycle;
            float hgt = Mathf.Lerp(0.002f, maxH, Mathf.Clamp01(u * 1.1f));
            var part = p["part"];
            part.localScale = new Vector3(0.22f - 0.06f * (hgt / maxH), hgt * 0.5f, 0.22f - 0.06f * (hgt / maxH));
            part.localPosition = new Vector3(0f, 0.23f + hgt * 0.5f, 0f);
            float ang = t * 7f;
            float rad = 0.1f - 0.03f * (hgt / maxH);
            var head = p["head"];
            head.localPosition = new Vector3(Mathf.Cos(ang) * rad, 0.23f + hgt + 0.045f, Mathf.Sin(ang) * rad);
            p["gantry"].localPosition = new Vector3(0f, head.localPosition.y + 0.16f, head.localPosition.z);
            p["spool"].localRotation = Quaternion.Euler(t * 40f, 0f, 90f);
        }

        // ── Treadmill: a walker turns freely while the floor slides them back to center ──
        void BuildTreadmill(Transform r)
        {
            Framing = (3.0f, 1.3f, 0.6f);
            P(PrimitiveType.Cylinder, r, new Vector3(0f, 0.04f, 0f), new Vector3(1.3f, 0.04f, 1.3f), Palette.Black);
            P(PrimitiveType.Cylinder, r, new Vector3(0f, 0.085f, 0f), new Vector3(1.15f, 0.005f, 1.15f), Palette.DarkGray);
            P(PrimitiveType.Cube, r, new Vector3(0.62f, 0.6f, 0f), new Vector3(0.06f, 1.1f, 0.06f), Palette.Gray);
            P(PrimitiveType.Cube, r, new Vector3(0.48f, 1.12f, 0f), new Vector3(0.3f, 0.05f, 0.05f), Palette.Gray);
            var person = N(r, new Vector3(0f, 0.09f, 0f), "person");
            P(PrimitiveType.Capsule, person, new Vector3(0f, 0.95f, 0f), new Vector3(0.24f, 0.26f, 0.17f), Palette.Navy);
            P(PrimitiveType.Sphere, person, new Vector3(0f, 1.36f, 0f), Vector3.one * 0.18f, new Color32(214, 170, 140, 255));
            P(PrimitiveType.Cube, person, new Vector3(0f, 1.37f, 0.08f), new Vector3(0.17f, 0.08f, 0.08f), Palette.White);
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathf.PI * 2f;
                P(PrimitiveType.Cube, person, new Vector3(Mathf.Cos(a) * 0.3f, 0.82f, Mathf.Sin(a) * 0.3f), new Vector3(0.06f, 0.04f, 0.06f), Palette.Bright);
            }
            foreach (var sx in new[] { -0.07f, 0.07f })
            {
                var hip = MeshUtil.Node(person, new Vector3(sx, 0.72f, 0f), "hip");
                MeshUtil.Prim(PrimitiveType.Capsule, hip, new Vector3(0f, -0.34f, 0f), new Vector3(0.09f, 0.34f, 0.09f), m.Lit(Palette.DarkGray));
                list.Add(hip);
            }
            accent = m.UniqueLit(Palette.Bright);
            for (int i = 0; i < 8; i++)
            {
                var arr = MeshUtil.Node(r, Vector3.zero, "slide", new Vector3(0f, i * 45f, 0f));
                var a = new GameObject("arrow");
                a.transform.SetParent(arr, false);
                a.AddComponent<MeshFilter>().sharedMesh = MeshUtil.Arrow;
                a.AddComponent<MeshRenderer>().sharedMaterial = accent;
                a.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // points to the center
                list2.Add(a.transform);
            }
        }

        void AnimTreadmill(float t)
        {
            var person = p["person"];
            person.localRotation = Quaternion.Euler(0f, t * 25f, 0f);
            for (int i = 0; i < list.Count; i++)
                list[i].localRotation = Quaternion.Euler(Mathf.Sin(t * 5f + i * Mathf.PI) * 28f, 0f, 0f);
            float rr = 0.58f - (t * 0.35f % 0.4f);
            foreach (var a in list2) a.localPosition = new Vector3(0f, 0.1f, rr);
        }

        // ── Racing sim: wheel steers, cockpit leans, road streams past ─────────────
        void BuildRacing(Transform r)
        {
            Framing = (3.2f, 1.3f, 0.45f);
            var rig = N(r, Vector3.zero, "rig");
            P(PrimitiveType.Cube, rig, new Vector3(0f, 0.06f, 0f), new Vector3(0.6f, 0.06f, 1.5f), Palette.DarkGray);
            P(PrimitiveType.Cube, rig, new Vector3(0f, 0.3f, 0.3f), new Vector3(0.48f, 0.1f, 0.48f), Palette.Black);
            P(PrimitiveType.Cube, rig, new Vector3(0f, 0.62f, 0.56f), new Vector3(0.48f, 0.62f, 0.09f), Palette.Black, new Vector3(-14f, 0f, 0f));
            P(PrimitiveType.Cube, rig, new Vector3(-0.27f, 0.42f, 0.3f), new Vector3(0.06f, 0.2f, 0.45f), Palette.Red);
            P(PrimitiveType.Cube, rig, new Vector3(0.27f, 0.42f, 0.3f), new Vector3(0.06f, 0.2f, 0.45f), Palette.Red);
            P(PrimitiveType.Cube, rig, new Vector3(0f, 0.42f, -0.36f), new Vector3(0.08f, 0.6f, 0.08f), Palette.Gray, new Vector3(25f, 0f, 0f));
            var wheel = N(rig, new Vector3(0f, 0.72f, -0.24f), "wheel");
            var spin = N(wheel, Vector3.zero, "spin");
            P(PrimitiveType.Cylinder, spin, Vector3.zero, new Vector3(0.38f, 0.015f, 0.38f), Palette.Black, new Vector3(90f, 0f, 0f));
            P(PrimitiveType.Cube, spin, Vector3.zero, new Vector3(0.36f, 0.04f, 0.03f), Palette.Gray);
            P(PrimitiveType.Cube, spin, new Vector3(0f, 0.15f, -0.01f), new Vector3(0.03f, 0.04f, 0.03f), Palette.Red);
            P(PrimitiveType.Cube, rig, new Vector3(-0.1f, 0.15f, -0.6f), new Vector3(0.07f, 0.12f, 0.03f), Palette.Gray, new Vector3(-30f, 0f, 0f));
            P(PrimitiveType.Cube, rig, new Vector3(0.1f, 0.15f, -0.6f), new Vector3(0.07f, 0.12f, 0.03f), Palette.Gray, new Vector3(-30f, 0f, 0f));
            for (int i = 0; i < 6; i++)
                list.Add(P(PrimitiveType.Cube, r, new Vector3(0f, 0.005f, -1f - i * 0.5f), new Vector3(0.06f, 0.01f, 0.25f), Palette.White));
        }

        void AnimRacing(float t)
        {
            float steer = Mathf.Sin(t * 1.3f) * 70f + Mathf.Sin(t * 3.1f) * 10f;
            p["wheel"].localRotation = Quaternion.Euler(-20f, 0f, 0f);
            p["spin"].localRotation = Quaternion.Euler(0f, 0f, -steer);
            p["rig"].localRotation = Quaternion.Euler(Mathf.Sin(t * 2.2f) * 1.5f, 0f, steer * 0.06f);
            for (int i = 0; i < list.Count; i++)
            {
                float z = -1f - Mathf.Repeat(i * 0.5f - t * 2.5f, 3f);
                list[i].localPosition = new Vector3(Mathf.Sin(t * 1.3f - 0.6f) * -0.25f * (-z - 1f) / 3f, 0.005f, z);
            }
        }

        // ── Robot arm: pick a block, swing, place it, repeat (other direction) ────
        void BuildArm(Transform r)
        {
            Framing = (2.6f, 1.2f, 0.4f);
            P(PrimitiveType.Cube, r, new Vector3(0f, 0.02f, 0.35f), new Vector3(1.6f, 0.04f, 0.9f), new Color32(90, 96, 110, 255));
            P(PrimitiveType.Cylinder, r, new Vector3(0f, 0.08f, 0f), new Vector3(0.24f, 0.04f, 0.24f), Palette.Gray);
            var yaw = N(r, new Vector3(0f, 0.12f, 0f), "yaw");
            P(PrimitiveType.Cylinder, yaw, new Vector3(0f, 0.06f, 0f), new Vector3(0.18f, 0.06f, 0.18f), new Color32(160, 190, 215, 255));
            var sh = N(yaw, new Vector3(0f, 0.14f, 0f), "shoulder");
            P(PrimitiveType.Cylinder, sh, Vector3.zero, new Vector3(0.14f, 0.07f, 0.14f), Palette.Navy, new Vector3(0f, 0f, 90f));
            P(PrimitiveType.Cube, sh, new Vector3(0f, 0.22f, 0f), new Vector3(0.08f, 0.44f, 0.08f), new Color32(160, 190, 215, 255));
            var el = N(sh, new Vector3(0f, 0.44f, 0f), "elbow");
            P(PrimitiveType.Cylinder, el, Vector3.zero, new Vector3(0.12f, 0.06f, 0.12f), Palette.Navy, new Vector3(0f, 0f, 90f));
            P(PrimitiveType.Cube, el, new Vector3(0f, 0.19f, 0f), new Vector3(0.07f, 0.38f, 0.07f), new Color32(160, 190, 215, 255));
            var wr = N(el, new Vector3(0f, 0.38f, 0f), "wrist");
            P(PrimitiveType.Cylinder, wr, new Vector3(0f, 0.03f, 0f), new Vector3(0.08f, 0.03f, 0.08f), Palette.Navy);
            P(PrimitiveType.Cube, wr, new Vector3(0f, 0.08f, 0f), new Vector3(0.12f, 0.04f, 0.06f), Palette.Black);
            var fl = N(wr, new Vector3(-0.04f, 0.1f, 0f), "fingerL");
            var fr = N(wr, new Vector3(0.04f, 0.1f, 0f), "fingerR");
            P(PrimitiveType.Cube, fl, new Vector3(0f, 0.04f, 0f), new Vector3(0.015f, 0.08f, 0.04f), Palette.Black);
            P(PrimitiveType.Cube, fr, new Vector3(0f, 0.04f, 0f), new Vector3(0.015f, 0.08f, 0.04f), Palette.Black);
            N(wr, new Vector3(0f, 0.13f, 0f), "tip");
            cargo = P(PrimitiveType.Cube, r, Vector3.zero, Vector3.one * 0.07f, Palette.Orange, default, "cargo");
            // Place the block exactly where the "reach" pose puts the gripper.
            ApplyArmPose(90f, 62f, 70f, 48f, 0.045f);
            var tip = p["tip"].position;
            cargo.position = new Vector3(tip.x, transform.position.y + 0.075f, tip.z);
        }

        void ApplyArmPose(float yawDeg, float shoulder, float elbow, float wrist, float open)
        {
            p["yaw"].localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            p["shoulder"].localRotation = Quaternion.Euler(shoulder, 0f, 0f);
            p["elbow"].localRotation = Quaternion.Euler(elbow, 0f, 0f);
            p["wrist"].localRotation = Quaternion.Euler(wrist, 0f, 0f);
            p["fingerL"].localPosition = new Vector3(-open, 0.1f, 0f);
            p["fingerR"].localPosition = new Vector3(open, 0.1f, 0f);
        }

        static float Ease(float a, float b, float u) => Mathf.Lerp(a, b, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u)));

        void AnimArm(float t)
        {
            const float cycle = 8f;
            int c = Mathf.FloorToInt(t / cycle);
            float u = t - c * cycle;
            float s = c % 2 == 0 ? 1f : -1f;
            if (c != armCycle) { armCycle = c; attached = false; }

            // keyframes: time, yaw, shoulder, elbow, wrist, open
            float[,] k =
            {
                { 0.0f, 0f, 10f, 60f, 30f, 0.045f },
                { 1.5f, 90f * s, 62f, 70f, 48f, 0.045f },
                { 2.2f, 90f * s, 62f, 70f, 48f, 0.03f },
                { 3.2f, 90f * s, 25f, 70f, 55f, 0.03f },
                { 5.0f, -90f * s, 25f, 70f, 55f, 0.03f },
                { 6.0f, -90f * s, 62f, 70f, 48f, 0.03f },
                { 6.6f, -90f * s, 62f, 70f, 48f, 0.045f },
                { 8.0f, 0f, 10f, 60f, 30f, 0.045f },
            };
            int i = 0;
            while (i < k.GetLength(0) - 2 && u >= k[i + 1, 0]) i++;
            float f = (u - k[i, 0]) / (k[i + 1, 0] - k[i, 0]);
            ApplyArmPose(Ease(k[i, 1], k[i + 1, 1], f), Ease(k[i, 2], k[i + 1, 2], f), Ease(k[i, 3], k[i + 1, 3], f),
                Ease(k[i, 4], k[i + 1, 4], f), Ease(k[i, 5], k[i + 1, 5], f));

            if (!attached && u >= 2.2f && u < 6.6f)
            {
                attached = true;
                cargo.SetParent(p["tip"], true);
                cargo.localPosition = Vector3.zero;
            }
            if (attached && u >= 6.6f)
            {
                attached = false;
                cargo.SetParent(transform, true);
                var pos = cargo.position;
                cargo.position = new Vector3(pos.x, transform.position.y + 0.075f, pos.z);
                cargo.rotation = transform.rotation;
            }
        }

        // ── TurtleBots: four robots circle while their LiDARs sweep ─────────────
        void BuildTurtle(Transform r)
        {
            Framing = (2.6f, 1.4f, 0.1f);
            accent = m.UniqueLit(Palette.Red);
            for (int i = 0; i < 4; i++)
            {
                var bot = MeshUtil.Node(r, Vector3.zero, "bot");
                bot.localScale = Vector3.one * 0.9f;
                MeshUtil.Prim(PrimitiveType.Cylinder, bot, new Vector3(0f, 0.04f, 0f), new Vector3(0.3f, 0.04f, 0.3f), m.Lit(Palette.Black));
                MeshUtil.Prim(PrimitiveType.Cylinder, bot, new Vector3(0f, 0.11f, 0f), new Vector3(0.29f, 0.006f, 0.29f), m.Lit(Palette.DarkGray));
                MeshUtil.Prim(PrimitiveType.Cylinder, bot, new Vector3(0f, 0.21f, 0f), new Vector3(0.29f, 0.006f, 0.29f), m.Lit(Palette.DarkGray));
                foreach (var a in new[] { 45f, 135f, 225f, 315f })
                {
                    var q = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.16f, 0.11f);
                    MeshUtil.Prim(PrimitiveType.Cube, bot, q, new Vector3(0.01f, 0.1f, 0.01f), m.Lit(Palette.Gray));
                }
                MeshUtil.Prim(PrimitiveType.Cube, bot, new Vector3(0f, 0.25f, 0.1f), new Vector3(0.09f, 0.03f, 0.03f), m.Lit(Palette.Gray));
                var lidar = MeshUtil.Node(bot, new Vector3(0f, 0.15f, 0f), "lidar");
                MeshUtil.Prim(PrimitiveType.Cylinder, lidar, Vector3.zero, new Vector3(0.07f, 0.02f, 0.07f), m.Lit(Palette.Black));
                MeshUtil.Prim(PrimitiveType.Cube, lidar, new Vector3(0f, 0f, 0.3f), new Vector3(0.006f, 0.006f, 0.55f), accent);
                list.Add(bot);
                list2.Add(lidar);
            }
        }

        void AnimTurtle(float t)
        {
            for (int i = 0; i < list.Count; i++)
            {
                float a = t * 0.5f + i * Mathf.PI * 0.5f;
                var pos = new Vector3(Mathf.Cos(a) * 0.62f, 0f, Mathf.Sin(a) * 0.62f);
                list[i].localPosition = pos;
                var tangent = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                list[i].localRotation = Quaternion.LookRotation(tangent, Vector3.up);
                list2[i].localRotation = Quaternion.Euler(0f, t * 360f + i * 40f, 0f);
            }
        }

        // ── Robot dog: trotting gait with a spinning LiDAR ───────────────────────
        void BuildDog(Transform r)
        {
            Framing = (2.2f, 0.8f, 0.3f);
            var body = N(r, new Vector3(0f, 0.42f, 0f), "body");
            P(PrimitiveType.Cube, body, Vector3.zero, new Vector3(0.25f, 0.13f, 0.6f), Palette.DarkGray);
            P(PrimitiveType.Cube, body, new Vector3(0f, 0.02f, 0.35f), new Vector3(0.18f, 0.1f, 0.12f), Palette.Black);
            var lidar = N(body, new Vector3(0f, 0.1f, 0.33f), "lidar");
            P(PrimitiveType.Cylinder, lidar, Vector3.zero, new Vector3(0.08f, 0.03f, 0.08f), Palette.Black);
            accent = m.UniqueLit(Palette.Teal);
            MeshUtil.Prim(PrimitiveType.Cube, lidar, new Vector3(0f, 0f, 0.35f), new Vector3(0.006f, 0.006f, 0.6f), accent);
            var legs = new[] { new Vector3(-0.15f, -0.03f, 0.22f), new Vector3(0.15f, -0.03f, 0.22f), new Vector3(-0.15f, -0.03f, -0.22f), new Vector3(0.15f, -0.03f, -0.22f) };
            foreach (var lp in legs)
            {
                var hip = MeshUtil.Node(body, lp, "hip");
                MeshUtil.Prim(PrimitiveType.Cube, hip, new Vector3(0f, -0.1f, 0f), new Vector3(0.06f, 0.2f, 0.07f), m.Lit(Palette.Gray));
                var knee = MeshUtil.Node(hip, new Vector3(0f, -0.2f, 0f), "knee");
                MeshUtil.Prim(PrimitiveType.Cube, knee, new Vector3(0f, -0.09f, 0f), new Vector3(0.04f, 0.18f, 0.04f), m.Lit(Palette.Black));
                MeshUtil.Prim(PrimitiveType.Sphere, knee, new Vector3(0f, -0.18f, 0f), Vector3.one * 0.05f, m.Lit(Palette.Black));
                list.Add(hip);
                list2.Add(knee);
            }
            for (int i = 0; i < 8; i++)
                P(PrimitiveType.Cube, r, new Vector3(-0.35f, 0.003f, 0f), new Vector3(0.04f, 0.006f, 0.2f), new Color32(90, 96, 110, 255), default, "stripe" + i);
        }

        void AnimDog(float t)
        {
            const float w = 7f;
            float[] phase = { 0f, Mathf.PI, Mathf.PI, 0f };   // FL+BR together, FR+BL together
            for (int i = 0; i < list.Count; i++)
            {
                float a = w * t + phase[i];
                list[i].localRotation = Quaternion.Euler(Mathf.Sin(a) * 22f, 0f, 0f);
                list2[i].localRotation = Quaternion.Euler(-35f - 30f * Mathf.Max(0f, Mathf.Cos(a)), 0f, 0f);
            }
            var body = p["body"];
            body.localPosition = new Vector3(0f, 0.42f + Mathf.Sin(2f * w * t) * 0.012f, 0f);
            p["lidar"].localRotation = Quaternion.Euler(0f, t * 300f, 0f);
            for (int i = 0; i < 8; i++)
            {
                float z = Mathf.Repeat(0.8f - i * 0.25f - t * 0.9f, 2f) - 1f;
                p["stripe" + i].localPosition = new Vector3(i % 2 == 0 ? -0.35f : 0.35f, 0.003f, z);
            }
        }
    }
}
