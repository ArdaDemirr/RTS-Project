Shader "Custom/SelectionBeam"
{
    Properties
    {
        _MainTex        ("Scroll Texture (alpha)", 2D)          = "white" {}
        [HDR] _Color    ("Color (HDR)", Color)                  = (1.0, 0.82, 0.22, 0.18)
        _ScrollSpeed    ("Scroll Speed", Float)                 = 0.0
        _BottomFade     ("Bottom Soft Edge (0-1)", Range(0, 0.5))    = 0.04
        _TopFade        ("Top Soft Edge (0.5-1)", Range(0.5, 1.0))   = 0.80
        _FresnelPower   ("Fresnel Power", Range(0.1, 8))        = 3.0
        _FresnelIntensity("Fresnel Intensity", Range(0, 5))    = 0.8
        _Intensity      ("Overall Brightness", Range(0, 10))   = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue"             = "Transparent"
            "RenderType"        = "Transparent"
            "IgnoreProjector"   = "True"
            "RenderPipeline"    = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha One      // Additive: brightens like a light beam, never occludes

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // ── Textures (must be outside CBUFFER) ──────────────────────────
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            // ── Per-material constants ───────────────────────────────────────
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4  _Color;
                float  _ScrollSpeed;
                float  _BottomFade;
                float  _TopFade;
                float  _FresnelPower;
                float  _FresnelIntensity;
                float  _Intensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float2 uv           : TEXCOORD0;
                float3 normalOS     : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float2 uv           : TEXCOORD0;
                float3 normalWS     : TEXCOORD1;
                float3 viewDirWS    : TEXCOORD2;
                float  vCoord       : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs   nrmInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS  = posInputs.positionCS;
                OUT.uv          = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.normalWS    = nrmInputs.normalWS;
                OUT.viewDirWS   = GetWorldSpaceViewDir(posInputs.positionWS);
                OUT.vCoord      = IN.uv.y;   // 0.0 at mesh base, 1.0 at mesh top
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // 1. Scrolling UV (or static if _ScrollSpeed == 0)
                float2 scrolledUV  = IN.uv;
                scrolledUV.y       = frac(scrolledUV.y - _Time.y * _ScrollSpeed);
                half4 tex          = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, scrolledUV);

                // 2. Vertical gradient: smooth enter at bottom (0), dissolve at top (1)
                float normY    = saturate(IN.vCoord);
                float bFade    = smoothstep(0.0, max(0.001, _BottomFade), normY);
                float tFade    = smoothstep(1.0, min(0.999, _TopFade),    normY);
                float vFade    = bFade * tFade;

                // 3. Fresnel rim glow (edge brightening viewed from camera)
                float3 N       = normalize(IN.normalWS);
                float3 V       = normalize(IN.viewDirWS);
                float  NdotV   = saturate(dot(N, V));
                float  fresnel = pow(1.0 - NdotV, _FresnelPower) * _FresnelIntensity;

                // 4. Combine
                half4 col  = _Color * tex * _Intensity;
                col.a     *= vFade;
                col.rgb   += _Color.rgb * fresnel * vFade;

                return col;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
