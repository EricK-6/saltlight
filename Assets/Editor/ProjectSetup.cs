using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Saltlight.Editor
{
    /// <summary>
    /// Rebuilds every generated asset (pipeline, materials, UI panel, scene) from code, so the project's setup can be
    /// read and reviewed instead of clicked together. Safe to run again: existing assets keep their GUIDs.
    /// </summary>
    public static class ProjectSetup
    {
        const string Settings = "Assets/Settings/", Materials = "Assets/Settings/Materials/";
        public const string ScenePath = "Assets/Scenes/Saltlight.unity";

        [MenuItem("Saltlight/Rebuild project setup")]
        public static void Run()
        {
            Directory.CreateDirectory(Materials);
            SetPlayer();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); // a colour space change re-imports textures the pipeline needs
            SetPipeline();
            BuildScene(MakeLook(), MakePanel());
            AssetDatabase.SaveAssets();
        }

        static void SetPlayer()
        {
            PlayerSettings.companyName = "Saltlight";
            PlayerSettings.productName = "Saltlight";
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "io.saltlight.game");
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true; // GitHub Pages does not send Content-Encoding
            PlayerSettings.WebGL.template = "PROJECT:Saltlight";
            PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            settings.FindProperty("activeInputHandler").intValue = 1; // the Input System package only
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetPipeline()
        {
            var renderer = LoadOrCreate<UniversalRendererData>(Settings + "Renderer.asset");
            renderer.renderingMode = RenderingMode.Forward;
            var film = renderer.rendererFeatures.Find(f => f is FilmFeature) as FilmFeature;
            if (film == null)
            {
                film = ScriptableObject.CreateInstance<FilmFeature>();
                film.name = "Film";
                AssetDatabase.AddObjectToAsset(film, renderer);
                renderer.rendererFeatures.Add(film);
            }
            film.SetShader(Shader.Find("Hidden/Saltlight/Post"));
            film.Create();
            EditorUtility.SetDirty(film);
            EditorUtility.SetDirty(renderer);

            const string path = Settings + "Pipeline.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, path);
            }
            pipeline.supportsHDR = true;
            pipeline.hdrColorBufferPrecision = HDRColorBufferPrecision._64Bits; // dark night gradients band at 32
            pipeline.msaaSampleCount = 4;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            EditorUtility.SetDirty(pipeline);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
                QualitySettings.vSyncCount = 1;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        static Look MakeLook()
        {
            var look = LoadOrCreate<Look>(Settings + "Look.asset");
            look.painted = MakeMaterial("Painted", "Saltlight/Painted");
            look.fading = MakeMaterial("Fading", "Saltlight/Painted");
            look.fading.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            look.fading.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            look.fading.renderQueue = 2900; // blends, but still writes depth before the effects
            look.ocean = MakeMaterial("Ocean", "Saltlight/Ocean");
            look.sky = MakeMaterial("Sky", "Saltlight/Sky");
            look.rain = MakeMaterial("Rain", "Saltlight/Rain");
            look.cone = MakeMaterial("Beam cone", "Saltlight/Cone");
            look.bolt = MakeMaterial("Bolt", "Saltlight/Bolt");
            look.shade = MakeMaterial("Shade", "Saltlight/Shade");
            look.shade.enableInstancing = true;
            look.sparks = MakeBillboard("Sparks", 0, BlendMode.One, 3004);
            look.smoke = MakeBillboard("Smoke", 0, BlendMode.OneMinusSrcAlpha, 3005);
            look.eyes = MakeBillboard("Eyes", 1, BlendMode.One, 3004);
            look.glow = MakeBillboard("Glow", 2, BlendMode.One, 3000);
            look.glare = MakeBillboard("Glare", 2, BlendMode.One, 3006);
            EditorUtility.SetDirty(look);
            return look;
        }

        static Material MakeBillboard(string name, int shape, BlendMode blend, int queue)
        {
            var m = MakeMaterial(name, "Saltlight/Billboard");
            m.SetFloat("_Shape", shape);
            m.SetFloat("_DstBlend", (float)blend);
            m.renderQueue = queue;
            return m;
        }

        static Material MakeMaterial(string name, string shader)
        {
            string path = $"{Materials}{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find(shader) ?? throw new BuildFailedException($"Shader missing: {shader}"));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static PanelSettings MakePanel()
        {
            var panel = LoadOrCreate<PanelSettings>(Settings + "Panel.asset");
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/UI/Theme.tss");
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            EditorUtility.SetDirty(panel);
            return panel;
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static void BuildScene(Look look, PanelSettings panel)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;

            var camera = new GameObject("Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.nearClipPlane = 0.5f;
            camera.farClipPlane = 1400f;
            camera.fieldOfView = 42f;
            camera.GetUniversalAdditionalCameraData().renderShadows = false;

            var app = new GameObject("Saltlight", typeof(UIDocument), typeof(SaltlightApp));
            var document = app.GetComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Saltlight.uxml");
            var game = app.GetComponent<SaltlightApp>();
            (game.look, game.view, game.actions) = (look, camera, AssetDatabase.LoadAssetAtPath<InputActionAsset>(Settings + "Saltlight.inputactions"));
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
