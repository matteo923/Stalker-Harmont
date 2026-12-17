using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Harmont.Core.Rendering
{
    /// <summary>
    /// Brouillard volumétrique de base, en Render Graph uniquement : pour chaque pixel, un rayon
    /// est marché de la caméra jusqu'à la profondeur de la scène (bornée par maxDistance), à travers
    /// un milieu de densité variable (hauteur, bruit) éclairé par les lumières de la scène et leurs
    /// ombres (textures globales d'ombres). La couleur de la caméra est remplacée par le résultat.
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

            readonly Material m_Material;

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

                TextureDesc desc = renderGraph.GetTextureDesc(source);
                desc.name = "_HarmontVolumetricFog";
                desc.clearBuffer = false;
                TextureHandle destination = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                           passName, out PassData passData, profilingSampler))
                {
                    passData.source = source;
                    passData.material = m_Material;

                    builder.UseTexture(source);
                    builder.UseTexture(depth);
                    // Cartes d'ombres et cookies des lumières : textures globales du Render Graph.
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(destination, 0);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, 0));
                }

                resourceData.cameraColor = destination;
            }
        }
    }
}
