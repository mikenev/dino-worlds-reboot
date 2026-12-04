using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using DinoWorlds.Game;

namespace DinoWorlds.EditorTools
{
    /// <summary>
    /// Generates the scene/material from code (GenerateOnly, committed) and builds WebGL from the committed scene.
    /// Build never rewrites Main.unity unless it is missing (QA M1). Batchmode: -executeMethod DinoWorlds.EditorTools.BuildWeb.Build
    /// </summary>
    public static class BuildWeb
    {
        public const string ScenePath = "Assets/DinoWorlds/Scenes/Main.unity";
        public const string MaterialPath = "Assets/DinoWorlds/Materials/ToyBase.mat";
        const string Art = "Assets/DinoWorlds/Art/";
        const string Audio = "Assets/DinoWorlds/Audio/";
        public const string DefaultOut = "/workspace/dino-worlds-reboot-build/webgl-m3";
        public const string DefaultQaOut = "/workspace/dino-worlds-reboot-build/webgl-m3-qa";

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
            // Art Dev's Checkpoint 2 sample pack + M2 pack, Audio Dev's samples + M2 pack (all approved for the reboot)
            var a = gc.Art;
            a.Raptor = Model("DW_Velociraptor"); a.Ankylo = Model("DW_Ankylosaurus");
            a.Dilo = Model("M2/DW_Dilophosaurus"); a.TRex = Model("M2/DW_Tyrannosaurus");
            a.Heart = Model("M2/DW_Def_RoostHeart"); a.Peck = Model("M2/DW_Def_PeckTower"); a.Fan = Model("M2/DW_Def_FanSpitter");
            a.Boulder = Model("M2/DW_Def_BoulderNest"); a.Hedge = Model("M2/DW_Def_SpikeHedge_Segment");
            a.ShorePalm = Model("M2/DW_Prop_Shore_Palm"); a.ShoreRock = Model("M2/DW_Prop_Shore_Rock"); a.ShoreBush = Model("M2/DW_Prop_Shore_Bush");
            a.ShoreDriftwood = Model("M2/DW_Prop_Shore_Driftwood"); a.CoralClump = Model("M2/DW_Prop_Coral_Clump"); a.CoralSeaStack = Model("M2/DW_Prop_Coral_SeaStack");
            a.RidgePine = Model("M2/DW_Prop_Ridge_Pine"); a.RidgeCliff = Model("M2/DW_Prop_Ridge_Cliff"); a.RidgeFern = Model("M2/DW_Prop_Ridge_Fern");
            a.CalderaBasalt = Model("M2/DW_Prop_Caldera_Basalt"); a.CalderaSteamVent = Model("M2/DW_Prop_Caldera_SteamVent"); a.CalderaAmber = Model("M2/DW_Prop_Caldera_AmberCrystals");
            a.HomeTile = Model("Home/DW_Home_Tile"); a.HomeHeart = Model("Home/DW_Home_RoostHeart"); a.Hatchery = Model("Home/DW_Home_Hatchery");
            a.AmberPit = Model("Home/DW_Home_AmberPit"); a.Workshop = Model("Home/DW_Home_Workshop");
            a.NestEggs = Model("Home/DW_Home_Nest_Eggs"); a.NestFlowers = Model("Home/DW_Home_Nest_Flowers"); a.NestHatchling = Model("Home/DW_Home_Nest_Hatchling");
            a.CardRaptor = Tex("Card_Velociraptor"); a.CardAnkylo = Tex("Card_Ankylosaurus"); a.CardDilo = Tex("Card_Dilophosaurus"); a.CardTRex = Tex("Card_Tyrannosaurus");
            a.IconAmber = Tex("DW_Icon_Amber_64"); a.IconShards = Tex("DW_Icon_BoneShards_64");
            gc.TitleFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/DinoWorlds/Fonts/LuckiestGuy/LuckiestGuy-Regular.ttf");
            gc.BodyFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/DinoWorlds/Fonts/Baloo2/Baloo2-wght.ttf");
            var au = gc.Sound;
            au.HomeLoop = Clip("home_roost_loop"); au.BattleLoop = Clip("battle_loop");
            au.CraftSplash = Clip("craft_splash"); au.RaptorChirp = Clip("raptor_chirp");
            au.AnkyloCall = Clip("ankylosaurus_call"); au.DiloCall = Clip("dilophosaurus_call"); au.TRexCall = Clip("tyrannosaurus_call");
            au.PeckShot = Clip("peck_tower_shot"); au.PeckHit = Clip("tower_peck"); au.FanShot = Clip("fan_spitter_shot");
            au.HedgeCrunch = Clip("spike_hedge_crunch"); au.BoulderShot = Clip("boulder_nest_shot"); au.BoulderImpact = Clip("boulder_nest_impact");
            au.RoostCrack = Clip("roost_crack"); au.AmberPickup = Clip("amber_pickup"); au.ShardPickup = Clip("bone_shard_pickup");
            au.WinSting = Clip("win_sting"); au.LoseSting = Clip("lose_sting");
            if (gc.TitleFont == null || gc.BodyFont == null) Debug.LogWarning("DW: a font failed to load");

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("DW: scene generated at " + ScenePath);
        }

        static GameObject Model(string name)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "Models/" + name + ".fbx");
            if (go == null) Debug.LogWarning("DW: missing model " + name + " (placeholder used)");
            return go;
        }

        static Texture2D Tex(string name)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "UI/" + name + ".png");
            if (t == null) Debug.LogWarning("DW: missing texture " + name + " (placeholder used)");
            return t;
        }

        static AudioClip Clip(string name)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Audio + name + ".ogg");
            if (c == null) Debug.LogWarning("DW: missing audio " + name + " (silent)");
            return c;
        }

        public static void Build()
        {
            try
            {
                // Build from the committed scene; only generate it when it does not exist (QA M1: builds rewrote Main.unity).
                if (!File.Exists(ScenePath)) GenerateScene();
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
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
                // DW_BUILD_QA=1 builds the QA build (scripting define DW_QA: the ?qa hooks). The shipped build never has them.
                bool qa = Environment.GetEnvironmentVariable("DW_BUILD_QA") == "1";
                string outDir = Environment.GetEnvironmentVariable("DW_BUILD_OUT");
                if (string.IsNullOrEmpty(outDir)) outDir = qa ? DefaultQaOut : DefaultOut;
                Directory.CreateDirectory(outDir);
                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                    extraScriptingDefines = qa ? new[] { "DW_QA" } : new string[0],
                };
                var report = BuildPipeline.BuildPlayer(opts);
                Debug.Log("DW: build " + (qa ? "QA (DW_QA)" : "shipped") + " result " + report.summary.result + " size=" + report.summary.totalSize + " errors=" + report.summary.totalErrors + " -> " + outDir);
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
