using ProjectC.World.Snow;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace ProjectC.Rendering
{
    /// <summary>
    /// T-SNOW01: экранный слой снега по глубине и нормалям.
    /// Один фуллскрин-проход после непрозрачных объектов; при нулевом покрытии
    /// пасс не ставится вообще. DepthNormals-препасс уже запрашивается EdgeDetection.
    /// </summary>
    [DisallowMultipleRendererFeature("Snow Overlay")]
    [SupportedOnRenderer(typeof(UniversalRendererData))]
    public sealed class SnowOverlayRenderFeature : ScriptableRendererFeature
    {
        [Header("Material")]
        public Material OverrideMaterial;

        [Tooltip("Ссылка на hidden shader (нужна для попадания шейдера в билд).")]
        [SerializeField] private Shader _snowShader;

        public Shader SnowShader
        {
            get => _snowShader;
            set => _snowShader = value;
        }

        private Material _material;
        private SnowOverlayPass _pass;

        public override void Create()
        {
            _pass = new SnowOverlayPass();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!isActive) return;

            CameraType type = renderingData.cameraData.cameraType;
            if (type == CameraType.Preview || type == CameraType.Reflection) return;
            if (!SnowAccumulationController.IsActive) return;

            Material material = GetOrCreateMaterial();
            if (material == null) return;

            _pass.Setup(material);
            renderer.EnqueuePass(_pass);
        }

        public Material GetOrCreateMaterial()
        {
            if (_material != null && _material.shader != null) return _material;

            if (OverrideMaterial != null)
            {
                _material = OverrideMaterial;
                return _material;
            }

            Shader shader = _snowShader != null ? _snowShader : Shader.Find("Hidden/ProjectC/SnowOverlay");
            if (shader == null)
            {
                Debug.LogError("[SnowOverlay] Shader not found: Hidden/ProjectC/SnowOverlay");
                return null;
            }

            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return _material;
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposing) return;

#if UNITY_EDITOR
            if (_material != null && _material != OverrideMaterial) Object.DestroyImmediate(_material);
#else
            if (_material != null && _material != OverrideMaterial) Object.Destroy(_material);
#endif

            _material = null;
        }
    }

    internal sealed class SnowOverlayPass : ScriptableRenderPass
    {
        private const string PassName = "SnowOverlay";
        private const string CopyName = "CopyColorForSnow";

        private Material _material;

        private sealed class PassData
        {
            public Material Material;
            public TextureHandle Source;
        }

        public SnowOverlayPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
            profilingSampler = new ProfilingSampler(PassName);
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
        }

        public void Setup(Material material)
        {
            _material = material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null) return;

            var resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle colorTarget = resourceData.activeColorTexture;
            if (!colorTarget.IsValid()) return;

            var desc = colorTarget.GetDescriptor(renderGraph);
            desc.depthBufferBits = 0;
            desc.msaaSamples = (MSAASamples)1;
            desc.name = "SnowSourceCopy";
            TextureHandle source = renderGraph.CreateTexture(desc);
            RenderGraphUtils.AddCopyPass(renderGraph, colorTarget, source, CopyName, false);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                       PassName, out PassData passData, profilingSampler))
            {
                passData.Material = _material;
                passData.Source = source;

                builder.SetRenderAttachment(colorTarget, 0, AccessFlags.Write);
                builder.UseTexture(source, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalTexture(SnowShaderIds.SourceTexture, data.Source);
                    context.cmd.DrawProcedural(Matrix4x4.identity, data.Material, 0,
                        MeshTopology.Triangles, 3, 1);
                });
            }
        }
    }
}
