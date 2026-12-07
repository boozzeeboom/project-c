// Project C: Day/Night — T-MOON01 (rev.2)
// Проход небесной луны после пост-обработки.
//
// Зачем: луна — небесное тело, а не объект сцены. Если рисовать её обычным
// opaque-проходом, её съедает bloom (URP HDR off, threshold 0.32 при яркости 0.9)
// и она перекрывает дальние горы. Поэтому проход идёт
// AfterRenderingPostProcessing и пишет только там, где по _CameraDepthTexture
// нет непрозрачной геометрии.
//
// Материал выбирается по тегу шейдерного прохода LightMode = "MoonSky"
// (Assets/_Project/Shaders/Moon/MoonLunarPhase.shader), слой и очередь не нужны.

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectC.Rendering
{
    [DisallowMultipleRendererFeature("Moon Sky (post-process)")]
    [SupportedOnRenderer(typeof(UniversalRendererData))]
    public sealed class MoonSkyRenderFeature : ScriptableRendererFeature
    {
        [Tooltip("Выкл = луна не рисуется (небесный проход не ставится).")]
        public bool Active = true;

        [Tooltip("Тег шейдерного прохода луны. Меняйте только вместе с LightMode в шейдере.")]
        [SerializeField] private string _passTag = "MoonSky";

        private MoonSkyPass _pass;

        public override void Create()
        {
            _pass = new MoonSkyPass(new ShaderTagId(string.IsNullOrWhiteSpace(_passTag) ? "MoonSky" : _passTag));
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!Active || _pass == null) return;

            CameraType type = renderingData.cameraData.cameraType;
            if (type == CameraType.Preview || type == CameraType.Reflection) return;

            renderer.EnqueuePass(_pass);
        }
    }

    internal sealed class MoonSkyPass : ScriptableRenderPass
    {
        private const string PassName = "Moon Sky";

        private static readonly int MoonSkyDepthEnabledId = Shader.PropertyToID("_MoonSkyDepthEnabled");
        private static readonly int CameraDepthId = Shader.PropertyToID("_CameraDepthTexture");

        private readonly ShaderTagId _shaderTag;

        private sealed class PassData
        {
            public RendererListHandle Renderers;
            public TextureHandle Depth;
            public bool DepthValid;
        }

        public MoonSkyPass(ShaderTagId passTag)
        {
            _shaderTag = passTag;
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            profilingSampler = new ProfilingSampler(PassName);
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
            UniversalLightData lightData = frameData.Get<UniversalLightData>();
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();

            TextureHandle color = resources.activeColorTexture;
            if (!color.IsValid()) return;

            TextureHandle depth = resources.cameraDepthTexture;

            DrawingSettings drawSettings = RenderingUtils.CreateDrawingSettings(
                _shaderTag, renderingData, cameraData, lightData, SortingCriteria.None);
            FilteringSettings filterSettings = new FilteringSettings(RenderQueueRange.all, -1);

            RendererListHandle renderers = renderGraph.CreateRendererList(
                new RendererListParams(renderingData.cullResults, drawSettings, filterSettings));

            using (var builder = renderGraph.AddRasterRenderPass<PassData>(PassName, out PassData passData, profilingSampler))
            {
                passData.Renderers = renderers;
                passData.Depth = depth;
                passData.DepthValid = depth.IsValid();

                builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                builder.UseRendererList(renderers);
                if (passData.DepthValid) builder.UseTexture(depth, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    // Если карты глубины нет (пас отключён/другой рендерер),
                    // луна рисуется без окклюзии, но не исчезает.
                    context.cmd.SetGlobalFloat(MoonSkyDepthEnabledId, data.DepthValid ? 1f : 0f);
                    if (data.DepthValid) context.cmd.SetGlobalTexture(CameraDepthId, data.Depth);
                    context.cmd.DrawRendererList(data.Renderers);
                });
            }
        }
    }
}
