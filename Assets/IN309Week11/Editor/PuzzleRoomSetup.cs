using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace IN309.Week11.Editor
{
    [InitializeOnLoad]
    internal static class PuzzleRoomSetup
    {
        const string Base = "Assets/IN309Week11";
        // Resolve by GUID when importing over the earlier Week 11 folder layout.
        static string ScenePath => AssetDatabase.GUIDToAssetPath("566e02302b255a8da398edc914d6d009");
        const string Preview = "Week 11 Preview Camera";
        const string Toolkit = "com.unity.xr.interaction.toolkit";
        const string Pending = "IN309.Week11.PendingSetup";
        const string Menu = "IN309/Week 11/";
        static AddAndRemoveRequest install;
        static double nextCheck;
        static double deadline;

        static PuzzleRoomSetup()
        {
            EditorSceneManager.sceneOpened += (scene, mode) => RefreshRoom(scene);
            EditorApplication.delayCall += RefreshOpenRoom;
            if (SessionState.GetBool(Pending, false))
                WatchSetup();
        }

        static void RefreshOpenRoom() => RefreshRoom(SceneManager.GetSceneByPath(ScenePath));

        [MenuItem(Menu + "Open Puzzle Room")]
        static void OpenRoom()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (scene.isLoaded) { RefreshRoom(scene); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
        }

        static PackageInfo Package(string id) => PackageInfo.FindForAssetPath("Packages/" + id + "/package.json");

        [MenuItem(Menu + "Set Up XR")]
        static void SetUpXR()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Pending, false)) return;
            OpenRoom();
            if (!SceneManager.GetSceneByPath(ScenePath).isLoaded) return;
            string[] missing = new[] { "com.unity.xr.openxr", Toolkit }.Where(id => Package(id) == null).ToArray();
            SessionState.SetBool(Pending, true);
            try
            {
                if (missing.Length > 0)
                    install = Client.AddAndRemove(missing, Array.Empty<string>());
                WatchSetup();
            }
            catch (Exception ex) { Finish(ex.Message); }
        }

        static void WatchSetup()
        {
            deadline = EditorApplication.timeSinceStartup + 300;
            nextCheck = 0;
            EditorApplication.update -= ContinueSetup;
            EditorApplication.update += ContinueSetup;
        }

        static void Finish(string error = null)
        {
            EditorApplication.update -= ContinueSetup;
            SessionState.EraseBool(Pending);
            install = null;
            if (error != null) Debug.LogWarning("Week 11: " + error + " After resolving this, select IN309 > Week 11 > Set Up XR again.");
        }

        static void ContinueSetup()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 1;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) { Finish("Check Package Manager and Console for an unfinished installation."); return; }
                if (install != null)
                {
                    if (!install.IsCompleted) return;
                    if (install.Status == StatusCode.Failure) { Finish(install.Error.message); return; }
                    install = null;
                }
                var toolkit = Package(Toolkit);
                if (toolkit == null || Package("com.unity.xr.openxr") == null) return;
                var samples = Sample.FindByPackage(Toolkit, toolkit.version).ToArray();
                var starter = samples.FirstOrDefault(s => s.displayName == "Starter Assets");
                var simulator = samples.FirstOrDefault(s => s.displayName.StartsWith("XR Interaction Simulator", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(simulator.displayName))
                    simulator = samples.FirstOrDefault(s => s.displayName.StartsWith("XR Device Simulator", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(starter.displayName) || string.IsNullOrEmpty(simulator.displayName))
                {
                    Finish("In Package Manager, open XR Interaction Toolkit > Samples and import Starter Assets and the simulator for the installed version.");
                    return;
                }
                foreach (var sample in new[] { starter, simulator })
                {
                    if (sample.isImported) continue;
                    if (!sample.Import(Sample.ImportOptions.None)) Finish("Unity could not import " + sample.displayName + ".");
                    return;
                }
                var scene = SceneManager.GetSceneByPath(ScenePath);
                if (!scene.isLoaded) { Finish("Open the PuzzleRoom scene."); return; }
                RefreshRoom(scene);
                if (!Components<MonoBehaviour>(scene).Where(IsOrigin).SelectMany(o => o.GetComponentsInChildren<Camera>(true))
                    .Any(c => c.isActiveAndEnabled && c.targetDisplay == 0 && c.targetTexture == null))
                {
                    Finish("The Starter Assets rig could not be loaded. Check for compilation errors in Console and verify Starter Assets in Package Manager.");
                    return;
                }
                Finish();
                Debug.Log("Week 11: XR Origin is in the room. Save the scene. In Project Settings > XR Plug-in Management > XR Interaction Toolkit, enable Use XR Interaction Simulator in scenes (Use XR Device Simulator in scenes on older versions).");
            }
            catch (Exception ex) { Finish(ex.Message); }
        }

        static T[] Components<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
        static bool IsOrigin(MonoBehaviour m) => m != null && m.GetType().FullName == "Unity.XR.CoreUtils.XROrigin";

        static GameObject FindRig()
        {
            var toolkit = Package(Toolkit);
            if (toolkit == null) return null;
            string folder = "Assets/Samples/" + toolkit.displayName + "/" + toolkit.version + "/Starter Assets";
            if (!AssetDatabase.IsValidFolder(folder)) return null;
            var prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            foreach (var name in new[] { "XR Interaction Setup", "XR Origin (XR Rig)" })
            {
                string path = prefabs.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
                if (path == null) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(IsOrigin) &&
                    prefab.GetComponentInChildren<Camera>(true) != null) return prefab;
            }
            return null;
        }

        static void RefreshRoom(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.path != ScenePath || EditorApplication.isPlayingOrWillChangePlaymode) return;
            FixMaterials();
            var roots = scene.GetRootGameObjects();
            var spawn = roots.FirstOrDefault(go => go.name == "Player Start");
            if (spawn == null) return;
            bool changed = false;
            if (!Components<MonoBehaviour>(scene).Any(IsOrigin))
            {
                var prefab = FindRig();
                if (prefab != null)
                {
                    var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, spawn.transform);
                    rig.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(rig.transform);
                    changed = true;
                }
            }
            var behaviours = Components<MonoBehaviour>(scene);
            if (behaviours.Any(IsOrigin) && !behaviours.Any(s => s != null && s.GetType().Name == "XRInteractionManager"))
            {
                var manager = TypeCache.GetTypesDerivedFrom<MonoBehaviour>().FirstOrDefault(t => !t.IsAbstract && t.Name == "XRInteractionManager");
                if (manager != null)
                {
                    var host = new GameObject("XR Interaction Manager");
                    SceneManager.MoveGameObjectToScene(host, scene);
                    host.AddComponent(manager);
                    changed = true;
                }
            }
            var preview = roots.FirstOrDefault(root => root.name == Preview);
            bool hasCamera = Components<Camera>(scene).Any(c => (preview == null || c.gameObject != preview) &&
                c.isActiveAndEnabled && c.targetTexture == null && c.targetDisplay == 0);
            if (preview == null && !hasCamera)
            {
                preview = new GameObject(Preview);
                SceneManager.MoveGameObjectToScene(preview, scene);
                preview.transform.position = new Vector3(-0.15f, 1.58f, -2.8f);
                preview.transform.LookAt(new Vector3(-0.25f, 1.03f, 0.65f));
                var cam = preview.AddComponent<Camera>();
                cam.fieldOfView = 62;
                cam.nearClipPlane = 0.02f;
                cam.stereoTargetEye = StereoTargetEyeMask.None;
                if (!Components<AudioListener>(scene).Any(l => l.isActiveAndEnabled))
                    preview.AddComponent<AudioListener>();
                changed = true;
            }
            if (preview != null && preview.activeSelf == hasCamera)
            {
                preview.SetActive(!hasCamera);
                changed = true;
            }
            if (changed)
                EditorSceneManager.MarkSceneDirty(scene);
        }

        static void FixMaterials()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            Shader shader;
            if (rp == null) shader = Shader.Find("Standard");
            else
            {
                string type = rp.GetType().FullName;
                if (type.Contains("Universal")) shader = Shader.Find("Universal Render Pipeline/Lit");
                else if (type.Contains("HDRenderPipeline")) shader = Shader.Find("HDRP/Lit");
                else shader = rp.defaultMaterial != null ? rp.defaultMaterial.shader : null;
            }
            if (shader == null || !shader.isSupported) return;
            // The shipped materials store the same authored tint in _BaseColor and _Color,
            // even when Unity cannot resolve their original shader.
            foreach (var name in new[] { "Brass", "Floor", "Graphite", "Inset", "Oxide", "Porcelain", "Trim" })
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(Base + "/Materials/" + name + ".mat");
                if (mat == null || mat.shader == shader) continue;
                var previous = mat.shader;
                if (previous != null && previous.isSupported && previous.name != "Hidden/InternalErrorShader" &&
                    previous.name != "Standard" && previous.name != "Universal Render Pipeline/Lit" && previous.name != "HDRP/Lit")
                    continue;
                var colors = new SerializedObject(mat).FindProperty("m_SavedProperties.m_Colors");
                Color tint = Color.white;
                for (int i = 0; colors != null && i < colors.arraySize; i++)
                {
                    var pair = colors.GetArrayElementAtIndex(i);
                    string key = pair.FindPropertyRelative("first").stringValue;
                    if (key == "_BaseColor" || key == "_Color") { tint = pair.FindPropertyRelative("second").colorValue; break; }
                }
                mat.shader = shader;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssetIfDirty(mat);
            }
        }
    }
}
