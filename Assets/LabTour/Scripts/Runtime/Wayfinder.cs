using System.Collections.Generic;
using UnityEngine;

namespace LabTour
{
    /// <summary>
    /// Gold arrow floating just below eye level in front of the device, plus a trail of small arrows on the floor
    /// that follows the route (waypoints bend it around tables and pillars).
    /// </summary>
    public class Wayfinder : MonoBehaviour
    {
        public bool Active;
        public float advanceRadius = 0.6f;   // small, so the trail doesn't cut corners
        public float crumbSpacing = 0.7f;
        public int maxCrumbs = 16;

        LabAnchoring anchor;
        Camera cam;
        Transform arrow;
        Material arrowMat;
        readonly List<Transform> crumbs = new List<Transform>();
        Material crumbMat;
        List<Vector3> path = new List<Vector3>();
        int index;

        public Vector3? NextPointLab => path.Count > 0 ? path[Mathf.Clamp(index, 0, path.Count - 1)] : (Vector3?)null;

        public void Init(LabAnchoring labAnchor, Camera camera, LabMaterials mats)
        {
            anchor = labAnchor;
            cam = camera;

            var a = new GameObject("Wayfinding Arrow");
            a.AddComponent<MeshFilter>().sharedMesh = MeshUtil.Arrow;
            var r = a.AddComponent<MeshRenderer>();
            arrowMat = mats.UniqueLit(Palette.Bright);
            r.sharedMaterial = arrowMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            arrow = a.transform;
            arrow.localScale = Vector3.one * 1.1f;
            a.SetActive(false);

            crumbMat = mats.UniqueTransparent(new Color(1f, 0.77f, 0.15f, 0.75f));
            for (int i = 0; i < maxCrumbs; i++)
            {
                var c = new GameObject("Floor Arrow " + i);
                c.transform.SetParent(anchor.LabRoot, false);
                c.AddComponent<MeshFilter>().sharedMesh = MeshUtil.Arrow;
                var cr = c.AddComponent<MeshRenderer>();
                cr.sharedMaterial = crumbMat;
                cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                c.SetActive(false);
                crumbs.Add(c.transform);
            }
        }

        public void SetPath(List<Vector3> labPoints)
        {
            path = labPoints ?? new List<Vector3>();
            index = 0;
        }

        void LateUpdate()
        {
            bool show = Active && anchor != null && anchor.IsAnchored && cam != null && path.Count > 0;
            if (!show)
            {
                if (arrow.gameObject.activeSelf) arrow.gameObject.SetActive(false);
                foreach (var c in crumbs) if (c.gameObject.activeSelf) c.gameObject.SetActive(false);
                return;
            }

            Vector3 userLab = anchor.CameraLab;
            while (index < path.Count - 1 && NavGraph.FlatDist(userLab, path[index]) < advanceRadius) index++;

            // Floating arrow.
            var camT = cam.transform;
            var fwd = camT.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = camT.up;
            fwd.y = 0f;
            fwd.Normalize();
            Vector3 targetWorld = anchor.LabToWorld(path[index]);
            Vector3 dir = targetWorld - camT.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = fwd;
            float bob = Mathf.Sin(Time.time * 3f) * 0.01f;
            arrow.gameObject.SetActive(true);
            arrow.position = camT.position + fwd * 0.55f + Vector3.down * (0.2f - bob);
            arrow.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(-12f, 0f, 0f);
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 4f);
            LabMaterials.SetColor(arrowMat, Palette.Bright * pulse + new Color(0f, 0f, 0f, 1f));

            // Floor arrows along the route, starting a little ahead of the user.
            var pts = new List<Vector3> { NavGraph.Flat(userLab) };
            for (int i = index; i < path.Count; i++) pts.Add(path[i]);
            float travel = (Time.time * 0.9f) % crumbSpacing;
            float along = 0.9f + travel;
            int used = 0;
            float segStart = 0f;
            for (int s = 0; s < pts.Count - 1 && used < crumbs.Count; s++)
            {
                Vector3 a = pts[s], b = pts[s + 1];
                float len = NavGraph.FlatDist(a, b);
                while (along <= segStart + len && used < crumbs.Count)
                {
                    float u = len < 1e-4f ? 0f : (along - segStart) / len;
                    var p = Vector3.Lerp(a, b, u);
                    p.y = 0.015f;
                    var c = crumbs[used++];
                    c.gameObject.SetActive(true);
                    c.localPosition = p;
                    var d = b - a;
                    d.y = 0f;
                    c.localRotation = d.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(d, Vector3.up) : Quaternion.identity;
                    float fadeIn = Mathf.Clamp01((along - 0.9f) / 0.6f);
                    c.localScale = Vector3.one * (1.6f * fadeIn + 0.01f);
                    along += crumbSpacing;
                }
                segStart += len;
            }
            for (int i = used; i < crumbs.Count; i++) if (crumbs[i].gameObject.activeSelf) crumbs[i].gameObject.SetActive(false);
        }
    }
}
