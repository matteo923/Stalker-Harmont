// Lueur de néon : gaine autour des tubes (mesh généré par NeonSign, normales radiales), rendue en
// faces arrière seules : le tube cache le centre, la lueur déborde autour de lui et derrière.
// Opaque tramée (motif de Bayer 4 x 4 à l'écran, densité qui décroît vers les bords de la gaine) :
// elle écrit la profondeur (passe DepthOnly), donc le brouillard volumétrique, composé après les
// transparents, la traite à la distance de l'enseigne et non à celle du ciel ; le bloom adoucit la trame.
// Non éclairée ; couleur HDR linéaire et décroissance pilotées par NeonSign (_Color, _Falloff).
Shader "Harmont/NeonGlow"
{
    Properties
    {
        [HDR] _Color ("Couleur", Color) = (4, 0.1, 0.2, 1)
        _Falloff ("Décroissance vers les bords", Range(0.1, 8)) = 2
        _MaxDensity ("Densité au plus près du tube", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "UniversalMaterialType" = "Unlit"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Falloff;
            half _MaxDensity;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = positions.positionCS;
            output.positionWS = positions.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            return output;
        }

        // Rejette les pixels hors de la trame ; renvoie la densité de lueur.
        half ClipGlow(Varyings input)
        {
            float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
            // Faces arrière : la normale s'éloigne de la caméra ; -dot vaut 1 derrière l'axe du tube.
            half facing = saturate(-dot(normalize(input.normalWS), view));
            half density = pow(facing, _Falloff) * _MaxDensity;

            const half bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            uint2 p = (uint2)input.positionCS.xy & 3;
            half threshold = (bayer[p.y * 4 + p.x] + 0.5h) / 16.0h;
            clip(density - threshold);
            return density;
        }
        ENDHLSL

        Pass
        {
            Name "NeonGlowForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half density = ClipGlow(input);
                return half4(_Color.rgb * (0.5h + 0.5h * density), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            Cull Front
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragDepth
            #pragma multi_compile_instancing

            half FragDepth(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ClipGlow(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
