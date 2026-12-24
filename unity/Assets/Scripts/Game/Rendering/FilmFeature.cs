using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Saltlight
{
    /// <summary>What the game asks of the film look each frame.</summary>
    public static class Film
    {
        public static float Bloom = 0.85f, Grain = 0.045f, Hurt, Time;
    }

    /// <summary>The original's post stack as a render graph feature: bloom, ACES tone map and film grade.</summary>
    public sealed class FilmFeature : ScriptableRendererFeature
    {
        [SerializeField] Shader shader;
        Material material;
        FilmPass pass;

        public void SetShader(Shader s) => shader = s;

        public override void Create()
        {
            if (shader == null) return;
            CoreUtils.Destroy(material);
            material = CoreUtils.CreateEngineMaterial(shader);
            pass = new FilmPass(material) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing, requiresIntermediateTexture = true };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (pass != null && data.cameraData.cameraType == CameraType.Game) renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

        sealed class FilmPass : ScriptableRenderPass
        {
            const int Bright = 0, Blur = 1, Grade = 2;
            const int BloomMax = 1600; // the glow is soft anyway: past this size bloom costs more than the scene
            static readonly int[] Kernels = { 6, 10, 14, 18, 22 };
            static readonly int SourceId = Shader.PropertyToID("_Source"), BlurId = Shader.PropertyToID("_Blur"), StrengthId = Shader.PropertyToID("_BloomStrength"),
                HurtId = Shader.PropertyToID("_Hurt"), GrainId = Shader.PropertyToID("_Grain"), GradeTimeId = Shader.PropertyToID("_GradeTime");
            static readonly int[] BloomIds = { Shader.PropertyToID("_Bloom0"), Shader.PropertyToID("_Bloom1"), Shader.PropertyToID("_Bloom2"), Shader.PropertyToID("_Bloom3"), Shader.PropertyToID("_Bloom4") };

            readonly Material material;
            readonly MaterialPropertyBlock block = new();

            sealed class PassData
            {
                public TextureHandle source;
                public readonly TextureHandle[] bloom = new TextureHandle[5];
                public Vector4 blur;
                public Material material;
                public MaterialPropertyBlock block;
                public int pass;
            }

            public FilmPass(Material material) => this.material = material;

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var scene = resources.cameraColor;
                var desc = graph.GetTextureDesc(scene);
                desc.msaaSamples = MSAASamples.None;
                desc.depthBufferBits = DepthBits.None;
                desc.clearBuffer = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;

                var bloom = AddBloom(graph, scene, desc);
                desc.name = "_FilmGraded";
                var graded = graph.CreateTexture(desc);
                AddPass(graph, "Film grade", scene, graded, Grade, default, bloom);
                resources.cameraColor = graded;
            }

            TextureHandle[] AddBloom(RenderGraph graph, TextureHandle scene, TextureDesc desc)
            {
                float k = Mathf.Min(1f, BloomMax / (float)Mathf.Max(desc.width, desc.height));
                int w = Mathf.Max(1, Mathf.RoundToInt(desc.width * k / 2f)), h = Mathf.Max(1, Mathf.RoundToInt(desc.height * k / 2f));

                TextureHandle Create(string name)
                {
                    (desc.name, desc.width, desc.height) = (name, w, h);
                    return graph.CreateTexture(desc);
                }

                var source = Create("_FilmBright");
                AddPass(graph, "Film bright", scene, source, Bright, default, null);
                var mips = new TextureHandle[Kernels.Length];
                for (int i = 0; i < mips.Length; i++)
                {
                    var across = Create("_FilmBlurH");
                    AddPass(graph, "Film blur across", source, across, Blur, new Vector4(1f / w, 0f, Kernels[i]), null);
                    source = mips[i] = Create("_FilmBlurV");
                    AddPass(graph, "Film blur down", across, source, Blur, new Vector4(0f, 1f / h, Kernels[i]), null);
                    w = Mathf.Max(1, Mathf.RoundToInt(w / 2f));
                    h = Mathf.Max(1, Mathf.RoundToInt(h / 2f));
                }
                return mips;
            }

            void AddPass(RenderGraph graph, string name, TextureHandle source, TextureHandle target, int shaderPass, Vector4 blur, TextureHandle[] bloom)
            {
                using var builder = graph.AddRasterRenderPass<PassData>(name, out var data);
                (data.source, data.blur, data.material, data.block, data.pass) = (source, blur, material, block, shaderPass);
                builder.UseTexture(source);
                for (int i = 0; bloom != null && i < bloom.Length; i++)
                {
                    data.bloom[i] = bloom[i];
                    builder.UseTexture(bloom[i]);
                }
                builder.SetRenderAttachment(target, 0);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) => Execute(d, context.cmd));
            }

            static void Execute(PassData d, RasterCommandBuffer cmd)
            {
                d.block.Clear();
                d.block.SetTexture(SourceId, (RTHandle)d.source);
                d.block.SetVector(BlurId, d.blur);
                if (d.pass == Grade)
                {
                    for (int i = 0; i < BloomIds.Length; i++) d.block.SetTexture(BloomIds[i], (RTHandle)d.bloom[i]);
                    d.block.SetFloat(StrengthId, Film.Bloom);
                    d.block.SetFloat(HurtId, Film.Hurt);
                    d.block.SetFloat(GrainId, Film.Grain);
                    d.block.SetFloat(GradeTimeId, Film.Time);
                }
                cmd.DrawProcedural(Matrix4x4.identity, d.material, d.pass, MeshTopology.Triangles, 3, 1, d.block);
            }
        }
    }
}
