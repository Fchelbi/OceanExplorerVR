// Balise du parcours guidé : halo lumineux additif (bords plus brillants, effet de bulle de lumière)
// ou colonne de lumière qui s'estompe vers le haut (_Colonne = 1, coordonnée v de l'UV = hauteur).
// URP, sans éclairage, n'écrit pas la profondeur, visible des deux côtés, compatible Single Pass Instanced.
Shader "OceanExplorer/BaliseGuide"
{
    Properties
    {
        _Color ("Couleur", Color) = (0.12, 0.78, 0.78, 1)
        _Intensite ("Intensité", Range(0, 4)) = 1
        _Colonne ("Colonne (0 = halo, 1 = colonne)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensite;
                half _Colonne;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(ws);
                o.uv = v.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                half halo = pow(1.0h - facing, 3.0h) * 0.9h + 0.03h;            // bords brillants
                half colonne = facing * facing * saturate(1.0h - i.uv.y) * 0.6h; // s'estompe vers le haut
                half a = lerp(halo, colonne, _Colonne) * _Intensite;
                return half4(_Color.rgb * a, 1);
            }
            ENDHLSL
        }
    }
}
