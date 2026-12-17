// Ô kính cửa sổ (tường không khoét lỗ) -> "ô nhìn ra ngoài":
//  Lượt 1 (SRPDefaultUnlit, vẽ trước): kiểm tra độ sâu bình thường, chỉ đánh dấu stencil 37 ở phần kính THẤY ĐƯỢC
//        (đồ / người chơi đứng trước cửa sổ vẫn che như thường).
//  Lượt 2 (UniversalForward): trong vùng đã đánh dấu, tô màu trời đêm và đẩy độ sâu ra xa nhất
//        -> thứ đứng NGOÀI nhà dùng shader WindowPeeker (Hàng Xóm Tò Mò) hiện ra đúng trong khung kính.
// (Ghi SV_Depth thì GPU kiểm tra độ sâu SAU shader, nên không thể gộp 2 việc vào một lượt ZTest LEqual.)
Shader "HorsingAround/WindowPortal"
{
    Properties
    {
        _BaseColor ("Night Color", Color) = (0.02, 0.03, 0.06, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+20" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
        CBUFFER_END
        struct A { float4 pos : POSITION; };
        struct V { float4 pos : SV_POSITION; };
        V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); return o; }
        ENDHLSL

        Pass
        {
            Name "PortalMark"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            ColorMask 0
            Stencil { Ref 37 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "PortalPunch"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest Always
            Cull Off
            Stencil { Ref 37 Comp Equal }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(V i, out float depth : SV_Depth) : SV_Target
            {
                #if UNITY_REVERSED_Z
                depth = 0.000001; // sát mặt xa nhưng vẫn trước skybox (giữ màu trời đêm)
                #else
                depth = 0.999999;
                #endif
                return _BaseColor;
            }
            ENDHLSL
        }
    }
}
