using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Brouillard volumétrique de base, en Render Graph uniquement : pour chaque pixel, un rayon
    /// est marché de la caméra jusqu'à la profondeur de la scène (bornée par maxDistance), à travers
    /// un milieu de densité variable (hauteur, bruit) éclairé par les lumières de la scène et leurs
    /// ombres (textures globales d'ombres). Le raymarching se fait en résolution réduite (pleine,
    /// demie, quart), puis est suréchantillonné selon la profondeur et mélangé à la couleur caméra.
    /// Réglages dans le VolumeComponent VolumetricFogVolume.
    /// </summary>
    public sealed class VolumetricFogFeature : ScriptableRendererFeature
    {
        public const string ShaderName = "Hidden/Harmont/VolumetricFog";

        [Tooltip("Shader Hidden/Harmont/VolumetricFog (référencé pour être inclus dans les builds).")]
        public Shader shader;

        public RenderPassEvent renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;

        Material m_Material;
        VolumetricFogPass m_Pass;

        public override void Create()
        {
            if (shader == null)
                shader = Shader.Find(ShaderName);

            CoreUtils.Destroy(m_Material);
            m_Material = shader != null ? CoreUtils.CreateEngineMaterial(shader) : null;

            m_Pass = new VolumetricFogPass(m_Material) { renderPassEvent = renderPassEvent };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Material == null)
                return;

            CameraType type = renderingData.cameraData.cameraType;
            if (type == CameraType.Preview || type == CameraType.Reflection)
                return;

            var fog = VolumeManager.instance.stack.GetComponent<VolumetricFogVolume>();
            if (fog == null || !fog.IsActive())
                return;

            m_Pass.Setup(fog);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(m_Material);
            m_Material = null;
        }

        [NoAutoStaticsCleanup] // identifiants de propriétés uniquement : constants
        sealed class VolumetricFogPass : ScriptableRenderPass
        {
            static readonly int s_FogColorId = Shader.PropertyToID("_FogColor");
            static readonly int s_FogParamsId = Shader.PropertyToID("_FogParams");
            static readonly int s_HeightParamsId = Shader.PropertyToID("_HeightParams");
            static readonly int s_NoiseParamsId = Shader.PropertyToID("_NoiseParams");
            static readonly int s_NoiseWindId = Shader.PropertyToID("_NoiseWind");
            static readonly int s_LightParamsId = Shader.PropertyToID("_LightParams");
            static readonly int s_FogTargetId = Shader.PropertyToID("_FogTarget");

            const int k_RaymarchPass = 0;
            const int k_UpsamplePass = 1;
            const int k_JitterFrames = 64;

            static readonly ProfilingSampler s_RaymarchSampler = new ProfilingSampler("Harmont Volumetric Fog Raymarch");
            static readonly ProfilingSampler s_UpsampleSampler = new ProfilingSampler("Harmont Volumetric Fog Upsample");

            readonly Material m_Material;
            int m_Downsample = 2;

            class PassData
            {
                public TextureHandle source;
                public Material material;
            }

            public VolumetricFogPass(Material material)
            {
                m_Material = material;
                profilingSampler = new ProfilingSampler("Harmont Volumetric Fog");
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public void Setup(VolumetricFogVolume fog)
            {
                m_Material.SetColor(s_FogColorId, fog.color.value);
                m_Material.SetVector(s_FogParamsId, new Vector4(
                    fog.density.value, fog.maxDistance.value, fog.steps.value, 0f));
                m_Material.SetVector(s_HeightParamsId, new Vector4(fog.baseHeight.value, fog.heightFalloff.value, 0f, 0f));
                m_Material.SetVector(s_NoiseParamsId, new Vector4(fog.noiseScale.value, fog.noiseStrength.value, 0f, 0f));
                m_Material.SetVector(s_NoiseWindId, fog.noiseWind.value);
                m_Material.SetVector(s_LightParamsId, new Vector4(
                    fog.mainLightScattering.value, fog.anisotropy.value, fog.additionalLightsScattering.value, 0f));
                m_Downsample = Mathf.Max((int)fog.resolution.value, 1);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resourceData = frameData.Get<UniversalResourceData>();
                if (resourceData.isActiveTargetBackBuffer)
                    return;

                TextureHandle source = resourceData.activeColorTexture;
                TextureHandle depth = resourceData.cameraDepthTexture;
                if (!source.IsValid() || !depth.IsValid())
                    return;

                // Taille pleine résolution : celle de la profondeur, relue texel par texel.
                TextureDesc depthDesc = renderGraph.GetTextureDesc(depth);
                int scale = m_Downsample;
                int width = depthDesc.width;
                int height = depthDesc.height;
                m_Material.SetVector(s_FogTargetId, new Vector4(
                    width, height, scale, Time.frameCount % k_JitterFrames));

                var fogDesc = new TextureDesc((width + scale - 1) / scale, (height + scale - 1) / scale)
                {
                    name = "_HarmontVolumetricFogLowRes",
                    format = GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Point,
                    clearBuffer = false,
                };
                TextureHandle fog = renderGraph.CreateTexture(fogDesc);

                // 1) Raymarching en résolution réduite : diffusion (rgb) + transmittance (a).
                using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                           "Harmont Volumetric Fog Raymarch", out PassData passData, s_RaymarchSampler))
                {
                    passData.source = depth;
                    passData.material = m_Material;

                    builder.UseTexture(depth);
                    // Cartes d'ombres et cookies des lumières : textures globales du Render Graph.
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(fog, 0);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, k_RaymarchPass));
                }

                // 2) Suréchantillonnage guidé par la profondeur, mélangé à la couleur caméra.
                using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                           "Harmont Volumetric Fog Upsample", out PassData passData, s_UpsampleSampler))
                {
                    passData.source = fog;
                    passData.material = m_Material;

                    builder.UseTexture(fog);
                    builder.UseTexture(depth);
                    builder.SetRenderAttachment(source, 0, AccessFlags.ReadWrite);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, k_UpsamplePass));
                }
            }
        }
    }
}
