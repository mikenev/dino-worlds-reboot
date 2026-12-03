using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using DinoWorlds.Game;

namespace DinoWorlds.EditorTools
{
    /// <summary>Generates the M1 scene/material from code and builds WebGL. Batchmode: -executeMethod DinoWorlds.EditorTools.BuildWeb.Build</summary>
    public static class BuildWeb
    {
        public const string ScenePath = "Assets/DinoWorlds/Scenes/Main.unity";
        public const string MaterialPath = "Assets/DinoWorlds/Materials/ToyBase.mat";
        const string Art = "Assets/DinoWorlds/Art/";
        const string Audio = "Assets/DinoWorlds/Audio/";
        public const string DefaultOut = "/workspace/dino-worlds-reboot-build/webgl-m1";

        [MenuItem("Dino Worlds/Regenerate Main Scene")]
        public static void GenerateScene()
        {
            Directory.CreateDirectory("Assets/DinoWorlds/Materials");
            Directory.CreateDirectory("Assets/DinoWorlds/Scenes");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Standard")) { name = "ToyBase", color = Color.white };
                mat.SetFloat("_Glossiness", 0.42f);
                mat.SetFloat("_Metallic", 0f);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }

            // M1 uses the built-in (legacy) Input Manager for desktop mouse/keyboard.
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (ps != null && ps.Length > 0)
            {
                var so = new SerializedObject(ps[0]);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null && prop.intValue != 0) { prop.intValue = 0; so.ApplyModifiedProperties(); }
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.13f, 0.45f, 0.72f);
            camGo.AddComponent<AudioListener>();
            CameraRig.SetupLens(cam);
            camGo.AddComponent<CameraRig>().Apply();

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.95f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.6f;
            sunGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f); // style frame: sun at 50 deg elevation

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.48f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.29f, 0.27f);
            RenderSettings.skybox = null;
            RenderSettings.fog = false;

            var root = new GameObject("Game");
            var gc = root.AddComponent<GameController>();
            gc.BaseMaterial = mat;
            gc.Sun = sun;
            gc.CubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            gc.SphereMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            gc.CylinderMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            // Art Dev's Checkpoint 2 sample pack and Audio Dev's samples (approved for the reboot)
            gc.RaptorModel = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "Models/DW_Velociraptor.fbx");
            gc.AnkyloModel = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "Models/DW_Ankylosaurus.fbx");
            gc.RaptorCard = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "UI/Card_Velociraptor.png");
            gc.AnkyloCard = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "UI/Card_Ankylosaurus.png");
            gc.TitleFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/DinoWorlds/Fonts/LuckiestGuy/LuckiestGuy-Regular.ttf");
            gc.BodyFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/DinoWorlds/Fonts/Baloo2/Baloo2-wght.ttf");
            gc.Music = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "home_roost_loop.ogg");
            gc.CraftSplash = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "craft_splash.ogg");
            gc.RaptorChirp = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "raptor_chirp.ogg");
            gc.TowerPeck = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + "tower_peck.ogg");
            foreach (var pair in new UnityEngine.Object[] { gc.RaptorModel, gc.AnkyloModel, gc.RaptorCard, gc.AnkyloCard, gc.TitleFont, gc.BodyFont, gc.Music, gc.CraftSplash, gc.RaptorChirp, gc.TowerPeck })
                if (pair == null) Debug.LogWarning("DW: a sample-pack asset failed to load; the game falls back to placeholders for it");

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("DW: scene generated at " + ScenePath);
        }

        public static void Build()
        {
            try
            {
                GenerateScene();
                PlayerSettings.productName = "Dino Worlds";
                PlayerSettings.companyName = "mikenev";
                PlayerSettings.defaultWebScreenWidth = 1280;
                PlayerSettings.defaultWebScreenHeight = 720;
                PlayerSettings.runInBackground = true;
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
                PlayerSettings.WebGL.decompressionFallback = false;
                PlayerSettings.WebGL.dataCaching = false;
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
                PlayerSettings.SplashScreen.show = false;
                string outDir = Environment.GetEnvironmentVariable("DW_BUILD_OUT");
                if (string.IsNullOrEmpty(outDir)) outDir = DefaultOut;
                Directory.CreateDirectory(outDir);
                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                };
                var report = BuildPipeline.BuildPlayer(opts);
                Debug.Log("DW: build result " + report.summary.result + " size=" + report.summary.totalSize + " errors=" + report.summary.totalErrors + " -> " + outDir);
                EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(2);
            }
        }

        /// <summary>Batchmode: regenerate the scene only (used before committing).</summary>
        public static void GenerateOnly()
        {
            GenerateScene();
            EditorApplication.Exit(0);
        }
    }
}
