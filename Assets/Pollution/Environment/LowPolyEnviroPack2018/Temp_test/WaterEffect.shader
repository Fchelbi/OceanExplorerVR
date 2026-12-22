// Shader created with Shader Forge v1.38 
// Shader Forge (c) Neat Corporation / Joachim Holmer - http://www.acegikmo.com/shaderforge/
// Note: Manually altering this data may prevent you from opening it in Shader Forge
/*SF_DATA;ver:1.38;sub:START;pass:START;ps:flbk:,iptp:0,cusa:False,bamd:0,cgin:,lico:1,lgpr:1,limd:3,spmd:1,trmd:0,grmd:0,uamb:True,mssp:True,bkdf:False,hqlp:True,rprd:True,enco:False,rmgx:True,imps:True,rpth:0,vtps:0,hqsc:True,nrmq:1,nrsp:0,vomd:0,spxs:False,tesm:0,olmd:1,culm:0,bsrc:0,bdst:1,dpts:2,wrdp:True,dith:0,atcv:False,rfrpo:True,rfrpn:Refraction,coma:15,ufog:True,aust:True,igpj:False,qofs:0,qpre:1,rntp:1,fgom:False,fgoc:False,fgod:False,fgor:False,fgmd:0,fgcr:0.8897059,fgcg:0.9771805,fgcb:1,fgca:1,fgde:0.01,fgrn:0,fgrf:300,stcl:False,atwp:False,stva:128,stmr:255,stmw:255,stcp:6,stps:0,stfa:0,stfz:0,ofsf:0,ofsu:0,f2p0:False,fnsp:False,fnfb:False,fsmp:False;n:type:ShaderForge.SFN_Final,id:7242,x:33934,y:32769,varname:node_7242,prsc:2|diff-1813-RGB,spec-1813-R,gloss-1813-A,normal-6551-OUT,voffset-5611-OUT;n:type:ShaderForge.SFN_Tex2dAsset,id:5743,x:31607,y:33225,ptovrint:False,ptlb:Water_Normal,ptin:_Water_Normal,varname:node_5743,glob:False,taghide:False,taghdr:False,tagprd:False,tagnsco:False,tagnrm:False,ntxv:0,isnm:False;n:type:ShaderForge.SFN_Tex2d,id:2587,x:32264,y:32814,varname:node_2587,prsc:2,ntxv:0,isnm:False|UVIN-1895-OUT,TEX-5743-TEX;n:type:ShaderForge.SFN_Tex2d,id:227,x:32264,y:33001,varname:node_227,prsc:2,ntxv:0,isnm:False|UVIN-5647-UVOUT,TEX-5743-TEX;n:type:ShaderForge.SFN_Tex2d,id:9334,x:32264,y:33193,varname:node_9334,prsc:2,ntxv:0,isnm:False|UVIN-7104-OUT,TEX-5743-TEX;n:type:ShaderForge.SFN_Color,id:1813,x:32264,y:32608,ptovrint:False,ptlb:Base-Metal(r)Gloss(a),ptin:_BaseMetalrGlossa,varname:node_1813,prsc:2,glob:False,taghide:False,taghdr:False,tagprd:False,tagnsco:False,tagnrm:False,c1:0.5,c2:0.5,c3:0.5,c4:1;n:type:ShaderForge.SFN_Panner,id:683,x:31803,y:32666,varname:node_683,prsc:2,spu:0.1,spv:0.1|UVIN-2539-UVOUT;n:type:ShaderForge.SFN_TexCoord,id:2539,x:31522,y:32654,varname:node_2539,prsc:2,uv:0,uaff:False;n:type:ShaderForge.SFN_Panner,id:1951,x:31858,y:33120,varname:node_1951,prsc:2,spu:-0.1,spv:-0.1|UVIN-5647-UVOUT;n:type:ShaderForge.SFN_Rotator,id:5647,x:32040,y:32892,varname:node_5647,prsc:2|UVIN-2539-UVOUT,PIV-2000-OUT,SPD-8178-OUT;n:type:ShaderForge.SFN_Vector2,id:2000,x:31505,y:32912,varname:node_2000,prsc:2,v1:0.5,v2:0.5;n:type:ShaderForge.SFN_Normalize,id:7944,x:32902,y:32936,varname:node_7944,prsc:2|IN-8647-OUT;n:type:ShaderForge.SFN_Lerp,id:9392,x:33146,y:33078,varname:node_9392,prsc:2|A-8834-OUT,B-7944-OUT,T-8384-OUT;n:type:ShaderForge.SFN_Vector3,id:8834,x:32902,y:33108,varname:node_8834,prsc:2,v1:0,v2:0,v3:1;n:type:ShaderForge.SFN_Slider,id:8384,x:32838,y:33472,ptovrint:False,ptlb:Normal_Amount,ptin:_Normal_Amount,varname:node_8384,prsc:2,glob:False,taghide:False,taghdr:False,tagprd:False,tagnsco:False,tagnrm:False,min:0,cur:0.5,max:2;n:type:ShaderForge.SFN_Multiply,id:3437,x:33388,y:33179,varname:node_3437,prsc:2|A-9392-OUT,B-8354-OUT;n:type:ShaderForge.SFN_Posterize,id:6551,x:33615,y:32935,varname:node_6551,prsc:2|IN-9392-OUT,STPS-8967-OUT;n:type:ShaderForge.SFN_Multiply,id:1895,x:31991,y:32730,varname:node_1895,prsc:2|A-683-UVOUT,B-8354-OUT;n:type:ShaderForge.SFN_Multiply,id:7104,x:32075,y:33288,varname:node_7104,prsc:2|A-1951-UVOUT,B-8354-OUT;n:type:ShaderForge.SFN_ValueProperty,id:8967,x:33426,y:33009,ptovrint:False,ptlb:Posterization,ptin:_Posterization,varname:node_8967,prsc:2,glob:False,taghide:False,taghdr:False,tagprd:False,tagnsco:False,tagnrm:False,v1:16;n:type:ShaderForge.SFN_Multiply,id:8178,x:31752,y:32952,varname:node_8178,prsc:2|A-8354-OUT,B-9277-OUT;n:type:ShaderForge.SFN_Vector1,id:9277,x:31505,y:33034,varname:node_9277,prsc:2,v1:0.25;n:type:ShaderForge.SFN_Multiply,id:5611,x:33597,y:33207,varname:node_5611,prsc:2|A-3437-OUT,B-4668-OUT;n:type:ShaderForge.SFN_Vector3,id:4668,x:33508,y:33435,varname:node_4668,prsc:2,v1:0.5,v2:0.5,v3:0.01;n:type:ShaderForge.SFN_Slider,id:8354,x:31114,y:32751,ptovrint:False,ptlb:WaterMotion,ptin:_WaterMotion,varname:node_8354,prsc:2,glob:False,taghide:False,taghdr:False,tagprd:False,tagnsco:False,tagnrm:False,min:0,cur:0.01,max:1;n:type:ShaderForge.SFN_Blend,id:6776,x:32625,y:32958,varname:node_6776,prsc:2,blmd:10,clmp:True|SRC-2587-RGB,DST-585-OUT;n:type:ShaderForge.SFN_Append,id:585,x:32462,y:33050,varname:node_585,prsc:2|A-227-R,B-227-G,C-7198-OUT;n:type:ShaderForge.SFN_Vector1,id:7198,x:32264,y:33129,varname:node_7198,prsc:2,v1:1;n:type:ShaderForge.SFN_Blend,id:8647,x:32699,y:33301,varname:node_8647,prsc:2,blmd:10,clmp:True|SRC-6776-OUT,DST-6923-OUT;n:type:ShaderForge.SFN_Append,id:6923,x:32486,y:33239,varname:node_6923,prsc:2|A-9334-R,B-9334-G,C-7198-OUT;proporder:1813-5743-8384-8967-8354;pass:END;sub:END;*/

Shader "Custom/WaterEffect" {
    Properties {
        _BaseMetalrGlossa ("Base-Metal(r)Gloss(a)", Color) = (0.5,0.5,0.5,1)
        _Water_Normal ("Water_Normal", 2D) = "white" {}
        _Normal_Amount ("Normal_Amount", Range(0, 2)) = 0.5
        _Posterization ("Posterization", Float ) = 16
        _WaterMotion ("WaterMotion", Range(0, 1)) = 0.01
    }
    SubShader {
        Tags {
            "RenderType"="Opaque"
        }
        LOD 200
        Pass {
            Name "FORWARD"
            Tags {
                "LightMode"="ForwardBase"
            }
            
            
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #define UNITY_PASS_FORWARDBASE
            #define _GLOSSYENV 1
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "UnityPBSLighting.cginc"
            #include "UnityStandardBRDF.cginc"
            #pragma multi_compile_fwdbase_fullshadows
            #pragma multi_compile_fog
            #pragma only_renderers d3d9 d3d11 glcore gles 
            #pragma target 3.0
            uniform sampler2D _Water_Normal; uniform float4 _Water_Normal_ST;
            uniform float4 _BaseMetalrGlossa;
            uniform float _Normal_Amount;
            uniform float _Posterization;
            uniform float _WaterMotion;
            struct VertexInput {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 texcoord0 : TEXCOORD0;
            };
            struct VertexOutput {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float4 posWorld : TEXCOORD1;
                float3 normalDir : TEXCOORD2;
                float3 tangentDir : TEXCOORD3;
                float3 bitangentDir : TEXCOORD4;
                LIGHTING_COORDS(5,6)
                UNITY_FOG_COORDS(7)
            };
            VertexOutput vert (VertexInput v) {
                VertexOutput o = (VertexOutput)0;
                o.uv0 = v.texcoord0;
                o.normalDir = UnityObjectToWorldNormal(v.normal);
                o.tangentDir = normalize( mul( unity_ObjectToWorld, float4( v.tangent.xyz, 0.0 ) ).xyz );
                o.bitangentDir = normalize(cross(o.normalDir, o.tangentDir) * v.tangent.w);
                float4 node_9985 = _Time;
                float2 node_1895 = ((o.uv0+node_9985.g*float2(0.1,0.1))*_WaterMotion);
                float4 node_2587 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_1895, _Water_Normal),0.0,0));
                float node_5647_ang = node_9985.g;
                float node_5647_spd = (_WaterMotion*0.25);
                float node_5647_cos = cos(node_5647_spd*node_5647_ang);
                float node_5647_sin = sin(node_5647_spd*node_5647_ang);
                float2 node_5647_piv = float2(0.5,0.5);
                float2 node_5647 = (mul(o.uv0-node_5647_piv,float2x2( node_5647_cos, -node_5647_sin, node_5647_sin, node_5647_cos))+node_5647_piv);
                float4 node_227 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_5647, _Water_Normal),0.0,0));
                float node_7198 = 1.0;
                float2 node_7104 = ((node_5647+node_9985.g*float2(-0.1,-0.1))*_WaterMotion);
                float4 node_9334 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_7104, _Water_Normal),0.0,0));
                float3 node_9392 = lerp(float3(0,0,1),normalize(saturate(( float3(node_9334.r,node_9334.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_9334.r,node_9334.g,node_7198)-0.5))*(1.0-saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) )))) : (2.0*float3(node_9334.r,node_9334.g,node_7198)*saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) ))) ))),_Normal_Amount);
                v.vertex.xyz += ((node_9392*_WaterMotion)*float3(0.5,0.5,0.01));
                o.posWorld = mul(unity_ObjectToWorld, v.vertex);
                float3 lightColor = _LightColor0.rgb;
                o.pos = UnityObjectToClipPos( v.vertex );
                UNITY_TRANSFER_FOG(o,o.pos);
                TRANSFER_VERTEX_TO_FRAGMENT(o)
                return o;
            }
            float4 frag(VertexOutput i) : COLOR {
                i.normalDir = normalize(i.normalDir);
                float3x3 tangentTransform = float3x3( i.tangentDir, i.bitangentDir, i.normalDir);
                float3 viewDirection = normalize(_WorldSpaceCameraPos.xyz - i.posWorld.xyz);
                float4 node_9985 = _Time;
                float2 node_1895 = ((i.uv0+node_9985.g*float2(0.1,0.1))*_WaterMotion);
                float4 node_2587 = tex2D(_Water_Normal,TRANSFORM_TEX(node_1895, _Water_Normal));
                float node_5647_ang = node_9985.g;
                float node_5647_spd = (_WaterMotion*0.25);
                float node_5647_cos = cos(node_5647_spd*node_5647_ang);
                float node_5647_sin = sin(node_5647_spd*node_5647_ang);
                float2 node_5647_piv = float2(0.5,0.5);
                float2 node_5647 = (mul(i.uv0-node_5647_piv,float2x2( node_5647_cos, -node_5647_sin, node_5647_sin, node_5647_cos))+node_5647_piv);
                float4 node_227 = tex2D(_Water_Normal,TRANSFORM_TEX(node_5647, _Water_Normal));
                float node_7198 = 1.0;
                float2 node_7104 = ((node_5647+node_9985.g*float2(-0.1,-0.1))*_WaterMotion);
                float4 node_9334 = tex2D(_Water_Normal,TRANSFORM_TEX(node_7104, _Water_Normal));
                float3 node_9392 = lerp(float3(0,0,1),normalize(saturate(( float3(node_9334.r,node_9334.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_9334.r,node_9334.g,node_7198)-0.5))*(1.0-saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) )))) : (2.0*float3(node_9334.r,node_9334.g,node_7198)*saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) ))) ))),_Normal_Amount);
                float3 normalLocal = floor(node_9392 * _Posterization) / (_Posterization - 1);
                float3 normalDirection = normalize(mul( normalLocal, tangentTransform )); // Perturbed normals
                float3 viewReflectDirection = reflect( -viewDirection, normalDirection );
                float3 lightDirection = normalize(_WorldSpaceLightPos0.xyz);
                float3 lightColor = _LightColor0.rgb;
                float3 halfDirection = normalize(viewDirection+lightDirection);
////// Lighting:
                float attenuation = LIGHT_ATTENUATION(i);
                float3 attenColor = attenuation * _LightColor0.xyz;
                float Pi = 3.141592654;
                float InvPi = 0.31830988618;
///////// Gloss:
                float gloss = _BaseMetalrGlossa.a;
                float perceptualRoughness = 1.0 - _BaseMetalrGlossa.a;
                float roughness = perceptualRoughness * perceptualRoughness;
                float specPow = exp2( gloss * 10.0 + 1.0 );
/////// GI Data:
                UnityLight light;
                #ifdef LIGHTMAP_OFF
                    light.color = lightColor;
                    light.dir = lightDirection;
                    light.ndotl = LambertTerm (normalDirection, light.dir);
                #else
                    light.color = half3(0.f, 0.f, 0.f);
                    light.ndotl = 0.0f;
                    light.dir = half3(0.f, 0.f, 0.f);
                #endif
                UnityGIInput d;
                d.light = light;
                d.worldPos = i.posWorld.xyz;
                d.worldViewDir = viewDirection;
                d.atten = attenuation;
                #if UNITY_SPECCUBE_BLENDING || UNITY_SPECCUBE_BOX_PROJECTION
                    d.boxMin[0] = unity_SpecCube0_BoxMin;
                    d.boxMin[1] = unity_SpecCube1_BoxMin;
                #endif
                #if UNITY_SPECCUBE_BOX_PROJECTION
                    d.boxMax[0] = unity_SpecCube0_BoxMax;
                    d.boxMax[1] = unity_SpecCube1_BoxMax;
                    d.probePosition[0] = unity_SpecCube0_ProbePosition;
                    d.probePosition[1] = unity_SpecCube1_ProbePosition;
                #endif
                d.probeHDR[0] = unity_SpecCube0_HDR;
                d.probeHDR[1] = unity_SpecCube1_HDR;
                Unity_GlossyEnvironmentData ugls_en_data;
                ugls_en_data.roughness = 1.0 - gloss;
                ugls_en_data.reflUVW = viewReflectDirection;
                UnityGI gi = UnityGlobalIllumination(d, 1, normalDirection, ugls_en_data );
                lightDirection = gi.light.dir;
                lightColor = gi.light.color;
////// Specular:
                float NdotL = saturate(dot( normalDirection, lightDirection ));
                float LdotH = saturate(dot(lightDirection, halfDirection));
                float3 specularColor = _BaseMetalrGlossa.r;
                float specularMonochrome;
                float3 diffuseColor = _BaseMetalrGlossa.rgb; // Need this for specular when using metallic
                diffuseColor = DiffuseAndSpecularFromMetallic( diffuseColor, specularColor, specularColor, specularMonochrome );
                specularMonochrome = 1.0-specularMonochrome;
                float NdotV = abs(dot( normalDirection, viewDirection ));
                float NdotH = saturate(dot( normalDirection, halfDirection ));
                float VdotH = saturate(dot( viewDirection, halfDirection ));
                float visTerm = SmithJointGGXVisibilityTerm( NdotL, NdotV, roughness );
                float normTerm = GGXTerm(NdotH, roughness);
                float specularPBL = (visTerm*normTerm) * UNITY_PI;
                #ifdef UNITY_COLORSPACE_GAMMA
                    specularPBL = sqrt(max(1e-4h, specularPBL));
                #endif
                specularPBL = max(0, specularPBL * NdotL);
                #if defined(_SPECULARHIGHLIGHTS_OFF)
                    specularPBL = 0.0;
                #endif
                half surfaceReduction;
                #ifdef UNITY_COLORSPACE_GAMMA
                    surfaceReduction = 1.0-0.28*roughness*perceptualRoughness;
                #else
                    surfaceReduction = 1.0/(roughness*roughness + 1.0);
                #endif
                specularPBL *= any(specularColor) ? 1.0 : 0.0;
                float3 directSpecular = attenColor*specularPBL*FresnelTerm(specularColor, LdotH);
                half grazingTerm = saturate( gloss + specularMonochrome );
                float3 indirectSpecular = (gi.indirect.specular);
                indirectSpecular *= FresnelLerp (specularColor, grazingTerm, NdotV);
                indirectSpecular *= surfaceReduction;
                float3 specular = (directSpecular + indirectSpecular);
/////// Diffuse:
                NdotL = max(0.0,dot( normalDirection, lightDirection ));
                half fd90 = 0.5 + 2 * LdotH * LdotH * (1-gloss);
                float nlPow5 = Pow5(1-NdotL);
                float nvPow5 = Pow5(1-NdotV);
                float3 directDiffuse = ((1 +(fd90 - 1)*nlPow5) * (1 + (fd90 - 1)*nvPow5) * NdotL) * attenColor;
                float3 indirectDiffuse = float3(0,0,0);
                indirectDiffuse += UNITY_LIGHTMODEL_AMBIENT.rgb; // Ambient Light
                float3 diffuse = (directDiffuse + indirectDiffuse) * diffuseColor;
/// Final Color:
                float3 finalColor = diffuse + specular;
                fixed4 finalRGBA = fixed4(finalColor,1);
                UNITY_APPLY_FOG(i.fogCoord, finalRGBA);
                return finalRGBA;
            }
            ENDCG
        }
        Pass {
            Name "FORWARD_DELTA"
            Tags {
                "LightMode"="ForwardAdd"
            }
            Blend One One
            
            
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #define UNITY_PASS_FORWARDADD
            #define _GLOSSYENV 1
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "UnityPBSLighting.cginc"
            #include "UnityStandardBRDF.cginc"
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #pragma only_renderers d3d9 d3d11 glcore gles 
            #pragma target 3.0
            uniform sampler2D _Water_Normal; uniform float4 _Water_Normal_ST;
            uniform float4 _BaseMetalrGlossa;
            uniform float _Normal_Amount;
            uniform float _Posterization;
            uniform float _WaterMotion;
            struct VertexInput {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 texcoord0 : TEXCOORD0;
            };
            struct VertexOutput {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float4 posWorld : TEXCOORD1;
                float3 normalDir : TEXCOORD2;
                float3 tangentDir : TEXCOORD3;
                float3 bitangentDir : TEXCOORD4;
                LIGHTING_COORDS(5,6)
                UNITY_FOG_COORDS(7)
            };
            VertexOutput vert (VertexInput v) {
                VertexOutput o = (VertexOutput)0;
                o.uv0 = v.texcoord0;
                o.normalDir = UnityObjectToWorldNormal(v.normal);
                o.tangentDir = normalize( mul( unity_ObjectToWorld, float4( v.tangent.xyz, 0.0 ) ).xyz );
                o.bitangentDir = normalize(cross(o.normalDir, o.tangentDir) * v.tangent.w);
                float4 node_8276 = _Time;
                float2 node_1895 = ((o.uv0+node_8276.g*float2(0.1,0.1))*_WaterMotion);
                float4 node_2587 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_1895, _Water_Normal),0.0,0));
                float node_5647_ang = node_8276.g;
                float node_5647_spd = (_WaterMotion*0.25);
                float node_5647_cos = cos(node_5647_spd*node_5647_ang);
                float node_5647_sin = sin(node_5647_spd*node_5647_ang);
                float2 node_5647_piv = float2(0.5,0.5);
                float2 node_5647 = (mul(o.uv0-node_5647_piv,float2x2( node_5647_cos, -node_5647_sin, node_5647_sin, node_5647_cos))+node_5647_piv);
                float4 node_227 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_5647, _Water_Normal),0.0,0));
                float node_7198 = 1.0;
                float2 node_7104 = ((node_5647+node_8276.g*float2(-0.1,-0.1))*_WaterMotion);
                float4 node_9334 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_7104, _Water_Normal),0.0,0));
                float3 node_9392 = lerp(float3(0,0,1),normalize(saturate(( float3(node_9334.r,node_9334.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_9334.r,node_9334.g,node_7198)-0.5))*(1.0-saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) )))) : (2.0*float3(node_9334.r,node_9334.g,node_7198)*saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) ))) ))),_Normal_Amount);
                v.vertex.xyz += ((node_9392*_WaterMotion)*float3(0.5,0.5,0.01));
                o.posWorld = mul(unity_ObjectToWorld, v.vertex);
                float3 lightColor = _LightColor0.rgb;
                o.pos = UnityObjectToClipPos( v.vertex );
                UNITY_TRANSFER_FOG(o,o.pos);
                TRANSFER_VERTEX_TO_FRAGMENT(o)
                return o;
            }
            float4 frag(VertexOutput i) : COLOR {
                i.normalDir = normalize(i.normalDir);
                float3x3 tangentTransform = float3x3( i.tangentDir, i.bitangentDir, i.normalDir);
                float3 viewDirection = normalize(_WorldSpaceCameraPos.xyz - i.posWorld.xyz);
                float4 node_8276 = _Time;
                float2 node_1895 = ((i.uv0+node_8276.g*float2(0.1,0.1))*_WaterMotion);
                float4 node_2587 = tex2D(_Water_Normal,TRANSFORM_TEX(node_1895, _Water_Normal));
                float node_5647_ang = node_8276.g;
                float node_5647_spd = (_WaterMotion*0.25);
                float node_5647_cos = cos(node_5647_spd*node_5647_ang);
                float node_5647_sin = sin(node_5647_spd*node_5647_ang);
                float2 node_5647_piv = float2(0.5,0.5);
                float2 node_5647 = (mul(i.uv0-node_5647_piv,float2x2( node_5647_cos, -node_5647_sin, node_5647_sin, node_5647_cos))+node_5647_piv);
                float4 node_227 = tex2D(_Water_Normal,TRANSFORM_TEX(node_5647, _Water_Normal));
                float node_7198 = 1.0;
                float2 node_7104 = ((node_5647+node_8276.g*float2(-0.1,-0.1))*_WaterMotion);
                float4 node_9334 = tex2D(_Water_Normal,TRANSFORM_TEX(node_7104, _Water_Normal));
                float3 node_9392 = lerp(float3(0,0,1),normalize(saturate(( float3(node_9334.r,node_9334.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_9334.r,node_9334.g,node_7198)-0.5))*(1.0-saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) )))) : (2.0*float3(node_9334.r,node_9334.g,node_7198)*saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) ))) ))),_Normal_Amount);
                float3 normalLocal = floor(node_9392 * _Posterization) / (_Posterization - 1);
                float3 normalDirection = normalize(mul( normalLocal, tangentTransform )); // Perturbed normals
                float3 lightDirection = normalize(lerp(_WorldSpaceLightPos0.xyz, _WorldSpaceLightPos0.xyz - i.posWorld.xyz,_WorldSpaceLightPos0.w));
                float3 lightColor = _LightColor0.rgb;
                float3 halfDirection = normalize(viewDirection+lightDirection);
////// Lighting:
                float attenuation = LIGHT_ATTENUATION(i);
                float3 attenColor = attenuation * _LightColor0.xyz;
                float Pi = 3.141592654;
                float InvPi = 0.31830988618;
///////// Gloss:
                float gloss = _BaseMetalrGlossa.a;
                float perceptualRoughness = 1.0 - _BaseMetalrGlossa.a;
                float roughness = perceptualRoughness * perceptualRoughness;
                float specPow = exp2( gloss * 10.0 + 1.0 );
////// Specular:
                float NdotL = saturate(dot( normalDirection, lightDirection ));
                float LdotH = saturate(dot(lightDirection, halfDirection));
                float3 specularColor = _BaseMetalrGlossa.r;
                float specularMonochrome;
                float3 diffuseColor = _BaseMetalrGlossa.rgb; // Need this for specular when using metallic
                diffuseColor = DiffuseAndSpecularFromMetallic( diffuseColor, specularColor, specularColor, specularMonochrome );
                specularMonochrome = 1.0-specularMonochrome;
                float NdotV = abs(dot( normalDirection, viewDirection ));
                float NdotH = saturate(dot( normalDirection, halfDirection ));
                float VdotH = saturate(dot( viewDirection, halfDirection ));
                float visTerm = SmithJointGGXVisibilityTerm( NdotL, NdotV, roughness );
                float normTerm = GGXTerm(NdotH, roughness);
                float specularPBL = (visTerm*normTerm) * UNITY_PI;
                #ifdef UNITY_COLORSPACE_GAMMA
                    specularPBL = sqrt(max(1e-4h, specularPBL));
                #endif
                specularPBL = max(0, specularPBL * NdotL);
                #if defined(_SPECULARHIGHLIGHTS_OFF)
                    specularPBL = 0.0;
                #endif
                specularPBL *= any(specularColor) ? 1.0 : 0.0;
                float3 directSpecular = attenColor*specularPBL*FresnelTerm(specularColor, LdotH);
                float3 specular = directSpecular;
/////// Diffuse:
                NdotL = max(0.0,dot( normalDirection, lightDirection ));
                half fd90 = 0.5 + 2 * LdotH * LdotH * (1-gloss);
                float nlPow5 = Pow5(1-NdotL);
                float nvPow5 = Pow5(1-NdotV);
                float3 directDiffuse = ((1 +(fd90 - 1)*nlPow5) * (1 + (fd90 - 1)*nvPow5) * NdotL) * attenColor;
                float3 diffuse = directDiffuse * diffuseColor;
/// Final Color:
                float3 finalColor = diffuse + specular;
                fixed4 finalRGBA = fixed4(finalColor * 1,0);
                UNITY_APPLY_FOG(i.fogCoord, finalRGBA);
                return finalRGBA;
            }
            ENDCG
        }
        Pass {
            Name "ShadowCaster"
            Tags {
                "LightMode"="ShadowCaster"
            }
            Offset 1, 1
            Cull Back
            
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #define UNITY_PASS_SHADOWCASTER
            #define _GLOSSYENV 1
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "UnityPBSLighting.cginc"
            #include "UnityStandardBRDF.cginc"
            #pragma fragmentoption ARB_precision_hint_fastest
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_fog
            #pragma only_renderers d3d9 d3d11 glcore gles 
            #pragma target 3.0
            uniform sampler2D _Water_Normal; uniform float4 _Water_Normal_ST;
            uniform float _Normal_Amount;
            uniform float _WaterMotion;
            struct VertexInput {
                float4 vertex : POSITION;
                float2 texcoord0 : TEXCOORD0;
            };
            struct VertexOutput {
                V2F_SHADOW_CASTER;
                float2 uv0 : TEXCOORD1;
            };
            VertexOutput vert (VertexInput v) {
                VertexOutput o = (VertexOutput)0;
                o.uv0 = v.texcoord0;
                float4 node_938 = _Time;
                float2 node_1895 = ((o.uv0+node_938.g*float2(0.1,0.1))*_WaterMotion);
                float4 node_2587 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_1895, _Water_Normal),0.0,0));
                float node_5647_ang = node_938.g;
                float node_5647_spd = (_WaterMotion*0.25);
                float node_5647_cos = cos(node_5647_spd*node_5647_ang);
                float node_5647_sin = sin(node_5647_spd*node_5647_ang);
                float2 node_5647_piv = float2(0.5,0.5);
                float2 node_5647 = (mul(o.uv0-node_5647_piv,float2x2( node_5647_cos, -node_5647_sin, node_5647_sin, node_5647_cos))+node_5647_piv);
                float4 node_227 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_5647, _Water_Normal),0.0,0));
                float node_7198 = 1.0;
                float2 node_7104 = ((node_5647+node_938.g*float2(-0.1,-0.1))*_WaterMotion);
                float4 node_9334 = tex2Dlod(_Water_Normal,float4(TRANSFORM_TEX(node_7104, _Water_Normal),0.0,0));
                float3 node_9392 = lerp(float3(0,0,1),normalize(saturate(( float3(node_9334.r,node_9334.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_9334.r,node_9334.g,node_7198)-0.5))*(1.0-saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) )))) : (2.0*float3(node_9334.r,node_9334.g,node_7198)*saturate(( float3(node_227.r,node_227.g,node_7198) > 0.5 ? (1.0-(1.0-2.0*(float3(node_227.r,node_227.g,node_7198)-0.5))*(1.0-node_2587.rgb)) : (2.0*float3(node_227.r,node_227.g,node_7198)*node_2587.rgb) ))) ))),_Normal_Amount);
                v.vertex.xyz += ((node_9392*_WaterMotion)*float3(0.5,0.5,0.01));
                o.pos = UnityObjectToClipPos( v.vertex );
                TRANSFER_SHADOW_CASTER(o)
                return o;
            }
            float4 frag(VertexOutput i) : COLOR {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
    CustomEditor "ShaderForgeMaterialInspector"
}
