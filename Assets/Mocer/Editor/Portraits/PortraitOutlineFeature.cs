using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Mocer.EditorTools
{
    /// <summary>
    /// VRoid の人の輪郭の線（アニメの絵の黒い線）を描く。会話の絵を撮るときだけ、描き方の設定に一時的に足す。
    ///
    /// VRoid の材料（MToon）は、輪郭の線を「MToonOutline」という別の描き方で持っている。URP（このゲームの描き方）は、
    /// それを描く追加の手順が要るが、UniVRM の手順は Unity 6 の新しい描き方（RenderGraph）に対応しておらず、
    /// Unity 6 では切られている（MToonOutlineRenderPass の #if）。そこで、同じことを新しい描き方で書いた。
    /// </summary>
    public class PortraitOutlineFeature : ScriptableRendererFeature
    {
        OutlinePass pass;

        public override void Create()
        {
            pass = new OutlinePass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            renderer.EnqueuePass(pass);
        }

        class OutlinePass : ScriptableRenderPass
        {
            static readonly ShaderTagId Tag = new ShaderTagId("MToonOutline");

            class PassData
            {
                public RendererListHandle list;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                var lightData = frameData.Get<UniversalLightData>();

                using var builder = renderGraph.AddRasterRenderPass<PassData>("MOCER Portrait Outline", out PassData data);
                DrawingSettings drawing = RenderingUtils.CreateDrawingSettings(Tag, rendering, cameraData, lightData, SortingCriteria.CommonOpaque);
                var filtering = new FilteringSettings(RenderQueueRange.all);
                data.list = renderGraph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filtering));
                builder.UseRendererList(data.list);
                builder.SetRenderAttachment(resources.activeColorTexture, 0);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Write);
                builder.SetRenderFunc((PassData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
            }
        }
    }
}
