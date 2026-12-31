using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Spine.Instancing
{
    /// <summary>
    /// Draws SkeletonInstancing renderers that have <see cref="SkeletonInstancing.forceRenderDepth"/> enabled
    /// (signalled through <see cref="SkeletonInstancing.DepthRenderingLayerMask"/> on the MeshRenderer's renderingLayerMask)
    /// using the "SpineDepthOnly" pass of the Spine/Skeleton-Instancing shader.
    /// </summary>
    public class SpineInstancingDepthFeature : ScriptableRendererFeature
    {
        // ShaderTagId must not be created in a static constructor: Unity forbids Shader.TagToID during
        // serialization (static constructors run while the renderer asset is being deserialized).
        const string kSpineDepthOnlyTagName = "SpineDepthOnly";
        static readonly ProfilingSampler kProfilingSampler = new ProfilingSampler("Spine Instancing Depth");

        SpineDepthPass m_Pass;

        public override void Create()
        {
            m_Pass = new SpineDepthPass
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents
            };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Pass == null)
                return;
            var cameraData = renderingData.cameraData;
            if (cameraData.cameraType == CameraType.Preview || cameraData.cameraType == CameraType.Reflection || cameraData.renderType == CameraRenderType.Overlay)
                return;
            renderer.EnqueuePass(m_Pass);
        }

        class SpineDepthPass : ScriptableRenderPass
        {
            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                var cameraData = renderingData.cameraData;
                if (cameraData.cameraType == CameraType.Preview || cameraData.cameraType == CameraType.Reflection || cameraData.renderType == CameraRenderType.Overlay)
                    return;

                var cmd = CommandBufferPool.Get();
                using (new ProfilingScope(cmd, kProfilingSampler))
                {
                    var sortingSettings = new SortingSettings(cameraData.camera)
                    {
                        criteria = SortingCriteria.CommonTransparent
                    };
                    var drawingSettings = new DrawingSettings(new ShaderTagId(kSpineDepthOnlyTagName), sortingSettings)
                    {
                        enableInstancing = true
                    };
                    var filteringSettings = new FilteringSettings(RenderQueueRange.all, cameraData.camera.cullingMask)
                    {
                        renderingLayerMask = SkeletonInstancing.DepthRenderingLayerMask
                    };
                    context.DrawRenderers(renderingData.cullResults, ref drawingSettings, ref filteringSettings);
                }
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }
    }
}
