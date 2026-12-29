using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Unity 6/7 URP RenderGraph-compatible Water_Volume ScriptableRendererFeature.
/// Updated from legacy URP 12 RenderTargetHandle/Execute API.
/// </summary>
public class Water_Volume : ScriptableRendererFeature
{
    private class WaterVolumeRenderPass : ScriptableRenderPass
    {
        private readonly Material _material;

        private class PassData
        {
            public TextureHandle Source;
            public Material Material;
        }

        public WaterVolumeRenderPass(Material mat)
        {
            _material = mat;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null) return;

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (cameraData.cameraType == CameraType.Reflection || cameraData.cameraType == CameraType.Preview)
            {
                return;
            }

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer)
            {
                return;
            }

            TextureHandle source = resourceData.activeColorTexture;
            if (!source.IsValid()) return;

            TextureDesc desc = renderGraph.GetTextureDesc(source);
            desc.name = "_WaterVolumeTempColor";
            desc.clearBuffer = false;
            TextureHandle tempColor = renderGraph.CreateTexture(desc);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("WaterVolume_Blit", out var passData))
            {
                passData.Source = source;
                passData.Material = _material;
                builder.UseTexture(source, AccessFlags.Read);
                builder.SetRenderAttachment(tempColor, 0, AccessFlags.Write);
                builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                {
                    Blitter.BlitTexture(ctx.cmd, data.Source, new Vector4(1f, 1f, 0f, 0f), data.Material, 0);
                });
            }

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("WaterVolume_CopyBack", out var passData))
            {
                passData.Source = tempColor;
                builder.UseTexture(tempColor, AccessFlags.Read);
                builder.SetRenderAttachment(source, 0, AccessFlags.Write);
                builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                {
                    Blitter.BlitTexture(ctx.cmd, data.Source, new Vector4(1f, 1f, 0f, 0f), 0, false);
                });
            }
        }
    }

    [System.Serializable]
    public class _Settings
    {
        public Material material = null;
        public RenderPassEvent renderPass = RenderPassEvent.AfterRenderingTransparents;
    }

    public _Settings settings = new _Settings();
    private WaterVolumeRenderPass _scriptablePass;

    public override void Create()
    {
        if (settings.material == null)
        {
            settings.material = Resources.Load<Material>("Water_Volume");
        }

        _scriptablePass = new WaterVolumeRenderPass(settings.material)
        {
            renderPassEvent = settings.renderPass
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (settings.material == null || _scriptablePass == null) return;
        renderer.EnqueuePass(_scriptablePass);
    }
}
