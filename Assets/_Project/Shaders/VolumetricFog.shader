// Brouillard volumétrique plein écran (VolumetricFogFeature) : pour chaque pixel, la position
// monde est reconstruite depuis la profondeur de la scène ; un rayon est marché de la caméra
// jusqu'à elle (bornée par _FogParams.y, le ciel étant placé à cette distance) en _FogParams.z pas,
// décalés par un bruit de gradient entrelacé. Densité uniforme _FogParams.x (extinction par mètre) :
// la transmittance et la lumière diffusée (_FogColor) sont accumulées pas à pas, prêtes pour
// une densité ou un éclairage variables.
Shader "Hidden/Harmont/VolumetricFog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        ZTest Always
        ZWrite Off
        Cull Off
        Blend Off

        Pass
        {
            Name "VolumetricFog"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half4 _FogColor;
            float4 _FogParams; // x : densité (1/m), y : distance max (m), z : nombre de pas

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                float rawDepth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool isSky = rawDepth <= 0.0;
                #else
                    bool isSky = rawDepth >= 1.0;
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif

                float3 worldPos = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                float3 toPixel = worldPos - _WorldSpaceCameraPos;
                float sceneDistance = length(toPixel);
                float3 dir = toPixel / max(sceneDistance, 1e-5);
                float rayLength = isSky ? _FogParams.y : min(sceneDistance, _FogParams.y);

                int steps = max((int)_FogParams.z, 1);
                float stepLength = rayLength / steps;
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);

                float transmittance = 1.0;
                float3 inScattered = 0.0;
                for (int i = 0; i < steps; i++)
                {
                    float3 samplePos = _WorldSpaceCameraPos + dir * ((i + jitter) * stepLength);
                    float density = _FogParams.x; // uniforme : samplePos servira aux densités variables
                    float stepTransmittance = exp(-density * stepLength);
                    inScattered += transmittance * (1.0 - stepTransmittance) * _FogColor.rgb;
                    transmittance *= stepTransmittance;
                }

                return half4(scene.rgb * transmittance + inScattered, scene.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
