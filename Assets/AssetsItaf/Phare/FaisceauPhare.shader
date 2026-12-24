// Faisceau du phare : lumière additive douce, transparente, qui s'estompe vers le bout (alpha des sommets).
// URP, sans éclairage, visible des deux côtés, n'écrit pas la profondeur.
Shader "OceanExplorer/FaisceauPhare"
{
    Properties
    {
        _Color ("Couleur", Color) = (1, 0.85, 0.5, 1)
        _Intensite ("Intensité", Range(0, 2)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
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
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.color = v.color;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(ws);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                // Bords du cône plus doux que le centre (vu de côté)
                half facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                half a = i.color.a * facing * facing * _Intensite;
                return half4(_Color.rgb * a, 1);
            }
            ENDHLSL
        }
    }
}
