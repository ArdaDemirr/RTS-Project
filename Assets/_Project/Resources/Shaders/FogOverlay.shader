// Fog-of-war ground overlay (Task C11). _MainTex is an RGBA texture written by VisibilityService:
// visible = transparent, explored = light grey veil, unexplored = solid black. Kept in Resources so builds include it.
Shader "Emberfront/FogOverlay"
{
    Properties
    {
        _MainTex ("Fog (RGBA)", 2D) = "black" {}
        _Color ("Fog Color", Color) = (0.02, 0.02, 0.04, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "FogOverlay"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half4 _Color;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; float3 worldPos : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = TransformObjectToWorld(v.positionOS.xyz);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                // Multi-tap soft Gaussian/bilinear filter to eliminate square pixel stepping
                float2 tx = _MainTex_TexelSize.xy * 0.85;
                half4 c0 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half4 c1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(-tx.x, -tx.y));
                half4 c2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2( tx.x, -tx.y));
                half4 c3 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(-tx.x,  tx.y));
                half4 c4 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2( tx.x,  tx.y));
                half4 col = c0 * 0.36 + (c1 + c2 + c3 + c4) * 0.16;

                // Smooth S-curve feathering: makes the vision boundary naturally circular (0.55 matches FogExplored alpha 140/255)
                half a = col.a;
                if (a > 0.001 && a < 0.54)
                {
                    half t = smoothstep(0.05, 0.95, a / 0.55);
                    col.a = t * 0.55;
                }
                else if (a >= 0.54 && a < 0.99)
                {
                    half t = smoothstep(0.08, 0.92, (a - 0.55) / (1.0 - 0.55));
                    col.a = 0.55 + t * (1.0 - 0.55);
                }

                // Natural AoE3-style atmospheric rolling mist at the boundary
                half edgeZone = sin(saturate(col.a) * 3.14159265);
                if (edgeZone > 0.08)
                {
                    float2 np = i.worldPos.xz * 0.09;
                    float wisp = sin(np.x * 2.1 + np.y * 1.6) * cos(np.x * 1.8 - np.y * 2.2);
                    col.a = saturate(col.a + wisp * 0.04 * edgeZone);
                }

                return col;
            }
            ENDHLSL
        }
    }
}
