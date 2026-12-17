// Thứ đứng ngoài cửa sổ (Hàng Xóm Tò Mò): chỉ hiện trong vùng kính WindowPortal (stencil 37).
// Không có đèn ngoài trời -> tô kiểu "ánh trăng": sáng mờ từ trên + viền sáng, để mặt tái nhợt nổi lên trong khung kính tối.
Shader "HorsingAround/WindowPeeker"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _BaseMap ("Texture", 2D) = "white" {}
        _Moon ("Moonlight", Range(0, 2)) = 0.55
        _Rim ("Rim", Range(0, 2)) = 0.6
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+30" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Peeker"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest [_ZTest]
            Cull Back
            Stencil { Ref 37 Comp [_StencilComp] }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _BaseMap_ST;
                half _Moon;
                half _Rim;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 wp : TEXCOORD1; float2 uv : TEXCOORD2; };

            V vert(A i)
            {
                V o;
                o.wp = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(o.wp);
                o.n = TransformObjectToWorldNormal(i.n);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float3 n = normalize(i.n);
                float3 v = normalize(GetWorldSpaceViewDir(i.wp));
                half moon = saturate(dot(n, normalize(float3(0.3, 0.8, -0.2)))) * _Moon + 0.18;
                half rim = pow(1.0 - saturate(dot(n, v)), 3.0) * _Rim;
                return half4(c.rgb * moon + rim * half3(0.55, 0.65, 0.8), 1.0);
            }
            ENDHLSL
        }
    }
}
