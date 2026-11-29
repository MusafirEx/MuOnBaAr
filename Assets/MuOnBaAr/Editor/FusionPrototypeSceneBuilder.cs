using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fusion;
using Fusion.Addons.SimpleKCC;
using MuOnBaAr.Networking;
using MuOnBaAr.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MuOnBaAr.Editor
{
    // Explicit, opt-in editor tool. Does not touch Photon configuration or project secrets.
    internal static class FusionPrototypeSceneBuilder
    {
        private const string GeneratedFolder = "Assets/MuOnBaAr/PrototypeGenerated";
        private const string ScenePath = "Assets/Scenes/MuOnBaArPrototype.unity";
        private const string PlayerPath = GeneratedFolder + "/NetworkRiderPlayer.prefab";
        private const string ActorPath = GeneratedFolder + "/PrototypeActor.asset";
        private const string BaseFormPath = GeneratedFolder + "/PrototypeBalanced.asset";
        private const string SpeedFormPath = GeneratedFolder + "/PrototypeSpeed.asset";

        [MenuItem("Tools/MuOnBaAr/Create Fusion Prototype Scene")]
        private static void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("MuOnBaAr", "Exit Play Mode first.", "OK");
                return;
            }

            string[] reserved = { ScenePath, PlayerPath, ActorPath, BaseFormPath, SpeedFormPath };
            if (reserved.Any(path => AssetDatabase.LoadAssetAtPath<Object>(path) != null ||
                                     File.Exists(path)))
            {
                EditorUtility.DisplayDialog(
                    "MuOnBaAr",
                    "Prototype assets or scene already exist. Existing content will not be overwritten.",
                    "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog(
                    "Create Fusion Prototype",
                    "Create a new two-player test scene, a network player prefab, " +
                    "and two sample forms? The active scene will be saved if needed " +
                    "and the generated scene added to Build Settings.",
                    "Create", "Cancel"))
                return;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (!AssetDatabase.IsValidFolder(GeneratedFolder))
                AssetDatabase.CreateFolder("Assets/MuOnBaAr", "PrototypeGenerated");

            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");

            FormDefinition balanced = NewForm(
                BaseFormPath, "balanced", "Balanced", 1f, 0);
            FormDefinition speed = NewForm(
                SpeedFormPath, "speed", "Speed", 1.6f, 5);

            ActorDefinition actor = ScriptableObject.CreateInstance<ActorDefinition>();
            var actorProperties = new SerializedObject(actor);
            actorProperties.FindProperty("actorId").stringValue = "prototype_rider";
            actorProperties.FindProperty("maxHealth").intValue = 100;
            actorProperties.FindProperty("maxEnergy").intValue = 100;
            actorProperties.FindProperty("moveSpeed").floatValue = 4.5f;
            var forms = actorProperties.FindProperty("forms");
            forms.arraySize = 2;
            forms.GetArrayElementAtIndex(0).objectReferenceValue = balanced;
            forms.GetArrayElementAtIndex(1).objectReferenceValue = speed;
            actorProperties.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(actor, ActorPath);

            NetworkObject playerPrefab = NewPlayerPrefab(actor);
            AssetDatabase.SaveAssets();

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(3f, 1f, 3f);

            var launcherObject = new GameObject("Fusion Session Launcher");
            var launcher = launcherObject.AddComponent<FusionPrototypeLauncher>();
            var launcherProperties = new SerializedObject(launcher);
            launcherProperties.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            launcherProperties.ApplyModifiedPropertiesWithoutUndo();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError("Could not save Fusion prototype scene.", launcherObject);
                return;
            }

            var buildScenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!buildScenes.Any(entry => entry.path == ScenePath))
                buildScenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();

            Selection.activeGameObject = launcherObject;
            Debug.Log(
                "MuOnBaAr Fusion prototype scene created. Enter Play Mode and HOST, " +
                "then JOIN from a Windows build. See Docs/Fusion-2.1.3-Prototype-Setup.md.");
        }

        private static FormDefinition NewForm(
            string path, string id, string title, float moveMultiplier, int energyCost)
        {
            FormDefinition form = ScriptableObject.CreateInstance<FormDefinition>();
            var serialized = new SerializedObject(form);
            serialized.FindProperty("formId").stringValue = id;
            serialized.FindProperty("displayName").stringValue = title;
            serialized.FindProperty("movementMultiplier").floatValue = moveMultiplier;
            serialized.FindProperty("changeEnergyCost").intValue = energyCost;
            serialized.FindProperty("changeLockSeconds").floatValue = 0.4f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(form, path);
            return form;
        }

        private static NetworkObject NewPlayerPrefab(ActorDefinition actor)
        {
            var root = new GameObject("NetworkRiderPlayer");
            root.AddComponent<NetworkObject>();
            Rigidbody physicsBody = root.AddComponent<Rigidbody>();
            physicsBody.isKinematic = true;
            physicsBody.useGravity = false;
            root.AddComponent<SimpleKCC>();
            var rider = root.AddComponent<NetworkRiderController>();

            var visuals = new GameObject("VisualRoot").transform;
            visuals.SetParent(root.transform, false);
            visuals.localPosition = Vector3.up;
            GameObject placeholder = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            placeholder.name = "Placeholder";
            placeholder.transform.SetParent(visuals, false);
            var collider = placeholder.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);

            var properties = new SerializedObject(rider);
            properties.FindProperty("actor").objectReferenceValue = actor;
            properties.FindProperty("visualRoot").objectReferenceValue = visuals;
            properties.FindProperty("placeholderRenderer").objectReferenceValue =
                placeholder.GetComponent<Renderer>();
            properties.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
            Object.DestroyImmediate(root);
            return prefab != null ? prefab.GetComponent<NetworkObject>() : null;
        }
    }
}

namespace MuOnBaAr.Editor
{
    // Explicit one-time, Undo-capable scene conversion. No new file or .meta.
    internal static class MuOnBaArTMPMigration
    {
        private sealed class InputData
        {
            public GameObject Root;
            public GameObject TextObject;
            public GameObject PlaceholderObject;
            public UnityEngine.UI.Graphic TargetGraphic;
            public string Value;
        }

        [MenuItem("Tools/MuOnBaAr/Convert Active Lobby UI to TMP")]
        private static void ConvertActiveLobby()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("MuOnBaAr TMP",
                    "Exit Play Mode before modifying a scene.", "OK");
                return;
            }

            Scene scene = SceneManager.GetActiveScene();
            if (scene.name != "FindPlayerAndCharacterSelection")
            {
                EditorUtility.DisplayDialog("MuOnBaAr TMP",
                    "Open the FindPlayerAndCharacterSelection scene first.", "OK");
                return;
            }

            var roots = scene.GetRootGameObjects();
            var lobby = roots.FirstOrDefault(root => root.name == "MuOnBaAr Lobby UI");
            if (lobby == null)
            {
                EditorUtility.DisplayDialog("MuOnBaAr TMP", "Lobby UI root not found.", "OK");
                return;
            }

            var legacy = lobby.GetComponentsInChildren<UnityEngine.UI.Text>(true);
            var inputs = lobby.GetComponentsInChildren<UnityEngine.UI.InputField>(true);
            if (TMPro.TMP_Settings.defaultFontAsset == null)
            {
                EditorUtility.DisplayDialog("MuOnBaAr TMP",
                    "Import TextMeshPro Essential Resources first.", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog("Convert Lobby UI to TMP",
                "Convert " + legacy.Length + " UI.Text labels and " + inputs.Length +
                " InputField(s) to TextMeshProUGUI / TMP_InputField? " +
                "The original RectTransforms, hierarchy and Button components are preserved. " +
                "Conversion supports Undo and saves the active scene.",
                "Convert & Save", "Cancel"))
                return;

            var inputData = new List<InputData>();
            foreach (UnityEngine.UI.InputField field in inputs)
            {
                inputData.Add(new InputData {
                    Root = field.gameObject,
                    TextObject = field.textComponent != null
                        ? field.textComponent.gameObject : null,
                    PlaceholderObject = field.placeholder != null
                        ? field.placeholder.gameObject : null,
                    TargetGraphic = field.targetGraphic,
                    Value = field.text
                });
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("MuOnBaAr Lobby UI to TMP");
            int changed = 0;

            foreach (UnityEngine.UI.Text old in legacy)
            {
                if (old == null) continue;
                GameObject go = old.gameObject;
                string value = old.text;
                Color tint = old.color;
                int size = old.fontSize;
                bool enabled = old.enabled;
                bool autoSize = old.resizeTextForBestFit;
                int minSize = old.resizeTextMinSize;
                int maxSize = old.resizeTextMaxSize;
                TextAnchor anchor = old.alignment;
                FontStyle oldStyle = old.fontStyle;
                bool raycast = old.raycastTarget;

                Undo.DestroyObjectImmediate(old);
                var tmp = Undo.AddComponent<TMPro.TextMeshProUGUI>(go);
                tmp.font = TMPro.TMP_Settings.defaultFontAsset;
                tmp.text = value;
                tmp.fontSize = size;
                tmp.fontSizeMin = minSize;
                tmp.fontSizeMax = maxSize;
                tmp.enableAutoSizing = autoSize;
                tmp.color = tint;
                tmp.raycastTarget = raycast;
                tmp.enabled = enabled;
                tmp.fontStyle = oldStyle == FontStyle.Bold ? TMPro.FontStyles.Bold :
                    oldStyle == FontStyle.Italic ? TMPro.FontStyles.Italic :
                    oldStyle == FontStyle.BoldAndItalic
                    ? (TMPro.FontStyles.Bold | TMPro.FontStyles.Italic) : TMPro.FontStyles.Normal;
                tmp.alignment = Alignment(anchor);
                EditorUtility.SetDirty(go);
                changed++;
            }

            foreach (InputData old in inputData)
            {
                var input = old.Root.GetComponent<UnityEngine.UI.InputField>();
                if (input == null) continue;
                Undo.DestroyObjectImmediate(input);
                var tmpInput = Undo.AddComponent<TMPro.TMP_InputField>(old.Root);
                var text = old.TextObject != null
                    ? old.TextObject.GetComponent<TMPro.TextMeshProUGUI>() : null;
                var placeholder = old.PlaceholderObject != null
                    ? old.PlaceholderObject.GetComponent<TMPro.TextMeshProUGUI>() : null;
                if (text == null)
                {
                    Debug.LogError("[MuOnBaAr][TMP] Missing input text on " +
                        old.Root.name + ". Undo the migration.", old.Root);
                    continue;
                }
                tmpInput.textComponent = text;
                tmpInput.textViewport = text.rectTransform;
                tmpInput.placeholder = placeholder;
                tmpInput.targetGraphic = old.TargetGraphic;
                tmpInput.characterLimit = 32;
                tmpInput.text = old.Value;
                EditorUtility.SetDirty(old.Root);
            }

            Transform[] descendants = lobby.GetComponentsInChildren<Transform>(true);
            foreach (Transform node in descendants)
            {
                if (node.name != "Match Mode 2v2") continue;
                Undo.RecordObject(node.gameObject, "Rename 2v2 button to 3v3");
                node.name = "Match Mode 3v3";
                var caption = node.GetComponentInChildren<TMPro.TMP_Text>(true);
                if (caption != null)
                {
                    Undo.RecordObject(caption, "Change mode caption to 3v3");
                    caption.text = "3 VS 3";
                }
            }

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                Debug.LogError("[MuOnBaAr][TMP] Could not save lobby scene.");
            else
                Debug.Log("[MuOnBaAr][TMP] Converted " + changed +
                    " labels and " + inputs.Length + " inputs; saved " + scene.path);
        }

        private static TMPro.TextAlignmentOptions Alignment(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.UpperLeft: return TMPro.TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TMPro.TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TMPro.TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TMPro.TextAlignmentOptions.Left;
                case TextAnchor.MiddleCenter: return TMPro.TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight: return TMPro.TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TMPro.TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TMPro.TextAlignmentOptions.Bottom;
                default: return TMPro.TextAlignmentOptions.BottomRight;
            }
        }
    }
}
