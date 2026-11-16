using System.Collections.Generic;
using System.IO;
using LabTour;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARSubsystems;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LabTour.EditorTools
{
    /// <summary>
    /// One click builds everything Unity needs that can't live in plain text files:
    /// the AR scene, the marker (sign) library, materials, and iPad player settings.
    /// Safe to run again any time (e.g. after adding a marker image).
    /// </summary>
    public static class LabTourSceneBuilder
    {
        const string Root = "Assets/LabTour";
        const string Generated = Root + "/Generated";
        const string MarkersDir = Root + "/Markers";
        const string ScenePath = Root + "/LabTour.unity";
        const string LibraryPath = Generated + "/LabTourMarkers.asset";
        const string LitPath = Generated + "/LT_Lit.mat";
        const string TransparentPath = Generated + "/LT_Transparent.mat";

        [MenuItem("Lab Tour/Build Lab Tour Scene", priority = 0)]
        public static void Build()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Lab Tour", "Stop Play mode first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (!AssetDatabase.IsValidFolder(Generated)) AssetDatabase.CreateFolder(Root, "Generated");

            var data = LoadData();
            var lit = CreateLit();
            var transparent = CreateTransparent();
            var library = BuildLibrary(data != null ? data.markerSizeMeters : 0.15f, out int markerCount);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // AR session.
            var session = new GameObject("AR Session", typeof(ARSession), typeof(ARInputManager));

            // XR Origin (AR Rig) from the XR Interaction Toolkit AR Starter Assets sample.
            GameObject rig = null;
            foreach (var guid in AssetDatabase.FindAssets("XR Origin (AR Rig) t:Prefab"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && Path.GetFileNameWithoutExtension(path) == "XR Origin (AR Rig)")
                {
                    rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                    break;
                }
            }
            if (rig == null)
            {
                EditorUtility.DisplayDialog("Lab Tour",
                    "Couldn't find the 'XR Origin (AR Rig)' prefab.\n\nImport it from Window ▸ Package Manager ▸ XR Interaction Toolkit ▸ Samples ▸ AR Starter Assets, then run this again.",
                    "OK");
                return;
            }

            var origin = rig.GetComponentInChildren<Unity.XR.CoreUtils.XROrigin>();
            var originGO = origin != null ? origin.gameObject : rig;
            var cam = rig.GetComponentInChildren<Camera>();

            // Image tracking with our sign library.
            if (!originGO.TryGetComponent<ARTrackedImageManager>(out var tim)) tim = originGO.AddComponent<ARTrackedImageManager>();
            var so = new SerializedObject(tim);
            var libProp = so.FindProperty("m_SerializedLibrary");
            if (libProp != null) libProp.objectReferenceValue = library;
            var moving = so.FindProperty("m_MaxNumberOfMovingImages");
            if (moving != null) moving.intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (libProp == null) tim.referenceLibrary = library;

            // Planes aren't needed (the signs define the floor) and their visuals clutter the view.
            foreach (var pm in rig.GetComponentsInChildren<ARPlaneManager>(true)) pm.enabled = false;

            // Light.
            var lightGO = new GameObject("Directional Light");
            var light = lightGO.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.None;
            lightGO.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // Event system for the touch UI.
            var es = new GameObject("EventSystem", typeof(EventSystem));
            var module = es.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();

            // The app.
            var appGO = new GameObject("Lab Tour App");
            var app = appGO.AddComponent<LabTourApp>();
            app.imageManager = tim;
            app.arCamera = cam;
            app.litMaterial = lit;
            app.transparentMaterial = transparent;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            ConfigurePlayer();
            AssetDatabase.SaveAssets();

            Selection.activeGameObject = appGO;
            Debug.Log($"[LabTour] Built {ScenePath} with {markerCount} markers. Press Play, then 'Simulate START scan' to try it in the editor.");
            EditorUtility.DisplayDialog("Lab Tour",
                $"Scene built: {ScenePath}\nMarkers in library: {markerCount}\n\nPress Play and use 'Simulate START scan' to test in the editor, or File ▸ Build Profiles ▸ iOS to build for the iPad.",
                "OK");
        }

        [MenuItem("Lab Tour/Open Printable Signs Folder", priority = 20)]
        public static void RevealMarkers()
        {
            var pdf = MarkersDir + "/LabTour_Signs_Print.pdf";
            EditorUtility.RevealInFinder(File.Exists(pdf) ? pdf : MarkersDir);
        }

        [MenuItem("Lab Tour/Edit Tour Content (tour_data.json)", priority = 21)]
        public static void SelectData()
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Resources/LabTour/tour_data.json");
            if (ta != null) { Selection.activeObject = ta; EditorGUIUtility.PingObject(ta); AssetDatabase.OpenAsset(ta); }
        }

        static TourData LoadData()
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Resources/LabTour/tour_data.json");
            if (ta == null) return null;
            try { return JsonUtility.FromJson<TourData>(ta.text); }
            catch (System.Exception e)
            {
                Debug.LogError("[LabTour] tour_data.json has a typo: " + e.Message);
                return null;
            }
        }

        static Material CreateLit()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(LitPath);
            if (m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader) { name = "LT_Lit" };
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
            AssetDatabase.CreateAsset(m, LitPath);
            return m;
        }

        static Material CreateTransparent()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(TransparentPath);
            if (m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            m = new Material(shader) { name = "LT_Transparent" };
            // URP transparent setup (what the material inspector does when you pick Surface Type = Transparent).
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);   // double-sided
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, TransparentPath);
            return m;
        }

        static XRReferenceImageLibrary BuildLibrary(float sizeMeters, out int count)
        {
            var lib = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            while (lib.count > 0) lib.RemoveAt(0);

            var paths = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { MarkersDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(p).StartsWith("LT_") && p.EndsWith(".png")) paths.Add(p);
            }
            paths.Sort();
            foreach (var p in paths)
            {
                // Keep the sign image crisp and un-resized so ARKit sees the real pattern.
                if (AssetImporter.GetAtPath(p) is TextureImporter ti)
                {
                    bool dirty = ti.npotScale != TextureImporterNPOTScale.None || ti.mipmapEnabled || ti.textureCompression != TextureImporterCompression.Uncompressed;
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.mipmapEnabled = false;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    if (dirty) ti.SaveAndReimport();
                }
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                lib.Add();
                int i = lib.count - 1;
                lib.SetTexture(i, tex, false);
                lib.SetName(i, Path.GetFileNameWithoutExtension(p));
                lib.SetSpecifySize(i, true);
                lib.SetSize(i, new Vector2(sizeMeters, sizeMeters));
            }
            EditorUtility.SetDirty(lib);
            count = paths.Count;
            if (count == 0) Debug.LogWarning("[LabTour] No LT_*.png marker images found in " + MarkersDir);
            return lib;
        }

        static void AddSceneToBuild(string path)
        {
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(path, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != path) list.Add(new EditorBuildSettingsScene(s.path, false));
            EditorBuildSettings.scenes = list.ToArray();
        }

        static void ConfigurePlayer()
        {
            // iPad, landscape only (the info card and HUD are laid out for it).
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            if (string.IsNullOrEmpty(PlayerSettings.iOS.cameraUsageDescription) || PlayerSettings.iOS.cameraUsageDescription == "AR Camera")
                PlayerSettings.iOS.cameraUsageDescription = "The camera finds the lab's signs and shows directions on top of the room.";
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
        }
    }
}
