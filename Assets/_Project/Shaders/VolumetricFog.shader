// Brouillard volumétrique (VolumetricFogFeature), en deux passes :
// 0) en résolution réduite (_FogTarget.z = 1, 2 ou 4), pour chaque pixel la position monde est
//    reconstruite depuis la profondeur ; un rayon est marché de la caméra jusqu'à elle (bornée par
//    _FogParams.y, le ciel étant placé à cette distance) en _FogParams.z pas, au départ décalé par
//    un bruit entrelacé changeant à chaque image ; sortie : diffusion (rgb) + transmittance (a) ;
// 1) en pleine résolution, suréchantillonnage bilatéral guidé par la profondeur, mélangé à la
//    couleur caméra (scène × transmittance + diffusion).
// Densité : _FogParams.x, décroissant exponentiellement au-dessus de _HeightParams.x
// (taux _HeightParams.y), modulée par un bruit de valeur 3D animé (_NoiseParams, _NoiseWind).
// Éclairage de chaque pas : ambiant (_FogColor) + lumière principale (ombres en cascades)
// + lumières additionnelles en Forward+ (boucle de clusters : lampadaires, lampe torche,
// ombres et cookies), pondérées par la phase de Henyey-Greenstein (_LightParams.y)
// et multipliées par _LightParams.x (principale) et _LightParams.z (additionnelles).
// Hors Forward+, un blit n'a pas de données de lumières par objet : seule la principale éclaire.
Shader "Hidden/Harmont/VolumetricFog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _FogTarget;    // xy : taille pleine résolution (px), z : réduction (1, 2, 4), w : indice d'image
        ENDHLSL

        Pass
        {
            Name "VolumetricFogRaymarch"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragRaymarch

            // Ombres dures (pas de _SHADOWS_SOFT) : elles sont échantillonnées à chaque pas.
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _LIGHT_FALLOFF_QUADRATIC

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 _FogColor;
            float4 _FogParams;    // x : densité (1/m), y : distance max (m), z : nombre de pas
            float4 _HeightParams; // x : hauteur de base (m), y : décroissance (1/m)
            float4 _NoiseParams;  // x : échelle (1/m), y : intensité (0..1)
            float4 _NoiseWind;    // xyz : vitesse de défilement du bruit (m/s)
            float4 _LightParams;  // x : intensité principale, y : anisotropie g, z : intensité additionnelles

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash13(i);
                float n100 = Hash13(i + float3(1, 0, 0));
                float n010 = Hash13(i + float3(0, 1, 0));
                float n110 = Hash13(i + float3(1, 1, 0));
                float n001 = Hash13(i + float3(0, 0, 1));
                float n101 = Hash13(i + float3(1, 0, 1));
                float n011 = Hash13(i + float3(0, 1, 1));
                float n111 = Hash13(i + float3(1, 1, 1));
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            float FogDensity(float3 positionWS)
            {
                float height = max(positionWS.y - _HeightParams.x, 0.0);
                float density = _FogParams.x * exp(-height * _HeightParams.y);

                // Deux octaves, moyenne ~0,5 : 2n garde la densité moyenne.
                float3 p = positionWS * _NoiseParams.x - _NoiseWind.xyz * _Time.y;
                float n = ValueNoise(p) * 0.65 + ValueNoise(p * 2.13 + 17.0) * 0.35;
                return density * lerp(1.0, 2.0 * n, _NoiseParams.y);
            }

            // Henyey-Greenstein, normalisée pour valoir 1 en diffusion isotrope (g = 0).
            float Phase(float cosTheta, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5);
            }

            // Lumière reçue en positionWS et diffusée vers la caméra (dir : caméra → point).
            float3 InScatteredLight(float3 positionWS, float3 dir, float2 screenUV)
            {
                float g = _LightParams.y;
                half4 shadowMask = half4(1, 1, 1, 1);

                // Le blit n'a pas de unity_LightData : distanceAttenuation de la principale ignorée.
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, shadowMask, true, false);
                float3 light = _LightParams.x * mainLight.color * mainLight.shadowAttenuation
                    * Phase(dot(dir, mainLight.direction), g);

                #if defined(_ADDITIONAL_LIGHTS) && USE_CLUSTER_LIGHT_LOOP
                    // InputData : requis par LIGHT_LOOP_BEGIN (positionWS, UV écran pleine résolution).
                    InputData inputData = (InputData)0;
                    inputData.positionWS = positionWS;
                    inputData.normalizedScreenSpaceUV = screenUV;

                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                        Light l = GetAdditionalLight(lightIndex, positionWS, shadowMask, true);
                        light += _LightParams.z * l.color * (l.distanceAttenuation * l.shadowAttenuation) * Phase(dot(dir, l.direction), g);
                    }

                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light l = GetAdditionalLight(lightIndex, positionWS, shadowMask, true);
                        light += _LightParams.z * l.color * (l.distanceAttenuation * l.shadowAttenuation) * Phase(dot(dir, l.direction), g);
                    LIGHT_LOOP_END
                #endif

                return light;
            }

            // Le pixel bas (x, y) marche le rayon du texel de profondeur pleine résolution
            // (x, y) × réduction ; la passe 1 relit ces mêmes texels pour comparer les profondeurs.
            float4 FragRaymarch(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                uint2 fullSize = (uint2)_FogTarget.xy;
                uint2 fullPixel = min((uint2)input.positionCS.xy * (uint)_FogTarget.z, fullSize - 1);
                float2 uv = (fullPixel + 0.5) / _FogTarget.xy;

                float rawDepth = LoadSceneDepth(fullPixel);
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
                // Décalage aléatoire du départ, changeant à chaque image : l'escalier des pas
                // devient un grain fin, adouci par le suréchantillonnage.
                float jitter = InterleavedGradientNoise(input.positionCS.xy, (int)_FogTarget.w);

                float transmittance = 1.0;
                float3 inScattered = 0.0;
                for (int i = 0; i < steps; i++)
                {
                    float3 samplePos = _WorldSpaceCameraPos + dir * ((i + jitter) * stepLength);
                    float density = FogDensity(samplePos);
                    if (density <= 1e-6)
                        continue;

                    float stepTransmittance = exp(-density * stepLength);
                    float3 luminance = _FogColor.rgb + InScatteredLight(samplePos, dir, uv);
                    inScattered += transmittance * (1.0 - stepTransmittance) * luminance;
                    transmittance *= stepTransmittance;
                }

                return float4(inScattered, transmittance);
            }
            ENDHLSL
        }

        // Suréchantillonnage : les 4 pixels bas voisins sont pondérés en bilinéaire × proximité de
        // profondeur relative au pixel (un voisin d'un autre plan ne compte presque pas : pas de
        // halo sur les silhouettes) ; si aucun ne convient, le plus proche en profondeur est pris.
        // Blend One SrcAlpha : scène × transmittance + diffusion, alpha de la scène conservé.
        Pass
        {
            Name "VolumetricFogUpsample"
            Blend One SrcAlpha
            ColorMask RGB

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragUpsample

            float4 FragUpsample(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int scale = (int)_FogTarget.z;
                int2 fullPixel = (int2)input.positionCS.xy;
                if (scale <= 1)
                    return LOAD_TEXTURE2D_X(_BlitTexture, fullPixel);

                int2 fullSize = (int2)_FogTarget.xy;
                int2 lowSize = (fullSize + scale - 1) / scale;
                float depth = LinearEyeDepth(LoadSceneDepth(fullPixel), _ZBufferParams);

                // Le pixel bas i est centré sur le texel pleine résolution i × réduction.
                float2 lowPos = (input.positionCS.xy - 0.5) / scale;
                int2 basePixel = (int2)floor(lowPos);
                float2 f = lowPos - basePixel;

                float4 sum = 0.0;
                float weightSum = 0.0;
                float4 nearest = 0.0;
                float nearestDelta = 1e30;

                [unroll] for (int k = 0; k < 4; k++)
                {
                    int2 offset = int2(k & 1, k >> 1);
                    int2 lowPixel = clamp(basePixel + offset, 0, lowSize - 1);
                    int2 depthPixel = min(lowPixel * scale, fullSize - 1);

                    float tapDepth = LinearEyeDepth(LoadSceneDepth(depthPixel), _ZBufferParams);
                    float delta = abs(tapDepth - depth) / depth;
                    float4 tap = LOAD_TEXTURE2D_X(_BlitTexture, lowPixel);

                    float2 bilinear2 = lerp(1.0 - f, f, (float2)offset);
                    float weight = (bilinear2.x * bilinear2.y + 1e-3) * exp(-delta * 40.0);
                    sum += tap * weight;
                    weightSum += weight;

                    if (delta < nearestDelta)
                    {
                        nearestDelta = delta;
                        nearest = tap;
                    }
                }

                return weightSum > 1e-4 ? sum / weightSum : nearest;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
