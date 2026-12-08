using System.IO;
using StudioNav;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;

namespace StudioNav.EditorTools
{
    /// <summary>
    /// One click setup: Android + ARCore settings, the scene, and the build list.
    /// Runs by itself the first time the project is opened; run it again from the menu "Studio Nav".
    /// </summary>
    [InitializeOnLoad]
    public static class StudioNavSetup
    {
        const string ScenePath = "Assets/StudioNav/Scenes/StudioNav.unity";
        const string DoneKey = "StudioNav.SetupDone";

        static StudioNavSetup()
        {
            if (!File.Exists(ScenePath) && !SessionState.GetBool(DoneKey, false))
            {
                SessionState.SetBool(DoneKey, true);
                EditorApplication.delayCall += () => { if (!EditorApplication.isCompiling) SetUp(); };
            }
        }

        [MenuItem("Studio Nav/Set up project (Android + ARCore + scene)")]
        public static void SetUp()
        {
            var log = new System.Text.StringBuilder();
            ConfigureAndroid(log);
            ConfigureXR(log);
            CreateScene(log);
            Debug.Log("Studio Nav setup:\n" + log);
            EditorUtility.DisplayDialog("Studio Nav",
                "Setup finished.\n\n" + log +
                "\nNext: plug in the Samsung (USB debugging on), then File > Build And Run.", "OK");
        }

        [MenuItem("Studio Nav/Open scene")]
        public static void OpenScene()
        {
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
        }

        static void ConfigureAndroid(System.Text.StringBuilder log)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                if (EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                    log.AppendLine("• Switched the platform to Android.");
                else
                    log.AppendLine("• Could NOT switch to Android: install \"Android Build Support\" for this Unity version in Unity Hub, then run Studio Nav > Set up project again.");
            }

            var android = NamedBuildTarget.Android;
            PlayerSettings.companyName = "StudioNav";
            PlayerSettings.productName = "Studio Navigator";
            PlayerSettings.SetApplicationIdentifier(android, "com.studionav.app");
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)26; // Unity 6.5 needs Android 8.0+
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            log.AppendLine("• Android: IL2CPP, ARM64, OpenGL ES 3, Android 8.0+, portrait, id com.studionav.app.");

            // AR Foundation reads the phone pose through the Input System package.
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (ps != null && ps.Length > 0)
            {
                var so = new SerializedObject(ps[0]);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null && prop.intValue != 1)
                {
                    prop.intValue = 1; // Input System Package only ("Both" is not supported on Android)
                    so.ApplyModifiedPropertiesWithoutUndo();
                    log.AppendLine("• Turned on the Input System. Unity may ask to restart: say Yes.");
                }
            }
        }

        static void ConfigureXR(System.Text.StringBuilder log)
        {
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                Directory.CreateDirectory("Assets/XR");
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }

            var settings = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettings>();
                settings.name = "Android Settings";
                perTarget.SetSettingsForBuildTarget(BuildTargetGroup.Android, settings);
                AssetDatabase.AddObjectToAsset(settings, perTarget);
            }
            if (settings.Manager == null)
            {
                var manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                manager.name = "Android Providers";
                AssetDatabase.AddObjectToAsset(manager, perTarget);
                settings.Manager = manager;
            }
            settings.InitManagerOnStart = true;

            bool ok = XRPackageMetadataStore.AssignLoader(settings.Manager, "UnityEngine.XR.ARCore.ARCoreLoader", BuildTargetGroup.Android);
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(settings.Manager);
            EditorUtility.SetDirty(perTarget);
            AssetDatabase.SaveAssets();
            log.AppendLine(ok || settings.Manager.activeLoaders.Count > 0
                ? "• XR Plug-in Management: ARCore turned on for Android."
                : "• Could NOT turn on ARCore. Do it by hand: Edit > Project Settings > XR Plug-in Management > Android tab > tick ARCore.");
        }

        static void CreateScene(System.Text.StringBuilder log)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Prefer AR Foundation's own menu items: they wire the camera and pose tracking correctly.
            EditorApplication.ExecuteMenuItem("GameObject/XR/AR Session");
            EditorApplication.ExecuteMenuItem("GameObject/XR/XR Origin (Mobile AR)");

            if (Object.FindAnyObjectByType<ARSession>() == null)
            {
                new GameObject("AR Session").AddComponent<ARSession>();
            }
            if (Object.FindAnyObjectByType<XROrigin>() == null)
                log.AppendLine("• Could NOT create the XR Origin automatically. Add it by hand: GameObject > XR > XR Origin (Mobile AR), then save the scene.");

            var origin = Object.FindAnyObjectByType<XROrigin>();
            if (origin != null && origin.Camera != null)
            {
                origin.Camera.nearClipPlane = 0.05f;
                origin.Camera.farClipPlane = 100f;
            }

            var app = new GameObject("Studio Navigator").AddComponent<StudioNavigator>();
            app.modelObj = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/StudioNav/Resources/StudioNav/studio_obj.bytes");

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            log.AppendLine("• Scene created and added to the build: " + ScenePath);
        }
    }
}
