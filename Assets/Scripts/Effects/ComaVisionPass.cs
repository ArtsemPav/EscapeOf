using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Full-screen pass drawing the coma vision material over one camera.
/// It is injected from code only while the event plays, so the renderer asset
/// stays untouched and the effect costs nothing the rest of the time.
/// </summary>
public sealed class ComaVisionPass : ScriptableRenderPass, IDisposable
{
    private const string PassName = "Coma Vision";

    private readonly Material _material;
    private readonly Camera _camera;

    /// <summary>Creates the pass and starts drawing it on the given camera.</summary>
    public ComaVisionPass(Material material, Camera camera)
    {
        _material = material;
        _camera = camera;
        renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        requiresIntermediateTexture = true;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    /// <summary>Stops drawing the effect.</summary>
    public void Dispose()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
    }

    /// <summary>Records the blit through the coma material into a new camera color target.</summary>
    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        UniversalResourceData resources = frameData.Get<UniversalResourceData>();
        if (_material == null || resources.isActiveTargetBackBuffer)
            return;

        TextureHandle source = resources.activeColorTexture;
        TextureDesc description = renderGraph.GetTextureDesc(source);
        description.name = "_ComaVisionColor";
        description.clearBuffer = false;
        description.msaaSamples = MSAASamples.None;
        TextureHandle destination = renderGraph.CreateTexture(description);

        renderGraph.AddBlitPass(
            new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0), PassName);
        resources.cameraColor = destination;
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera == _camera)
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }
}
