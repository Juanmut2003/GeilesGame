// Vertex-colored low-poly surface. Vertex alpha < 1 makes a face emissive.
// _Wind bends vertices by their world height (y squared), so tree tops and grass tips sway.
Shader "Custom/LowPolyVertexColor"
{
    Properties
    {
        _Glossiness ("Smoothness", Range(0, 1)) = 0.08
        _Wind ("Wind Strength", Float) = 0
        _WindSpeed ("Wind Speed", Float) = 1.6
        _EmissionBoost ("Emission Boost", Float) = 2.5
        _Flash ("Flash (rgb color, a amount)", Color) = (1, 1, 1, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma multi_compile_instancing
        #pragma target 3.0

        half _Glossiness;
        float _Wind;
        float _WindSpeed;
        half _EmissionBoost;
        half4 _Flash;

        struct Input
        {
            float4 color : COLOR;
        };

        void vert(inout appdata_full v)
        {
            if (_Wind <= 0) return;
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 pivot = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
            float h = max(0, wp.y - pivot.y);
            float phase = _Time.y * _WindSpeed + wp.x * 0.35 + wp.z * 0.25;
            float2 offset = float2(sin(phase), sin(phase * 0.73 + 1.7) * 0.6) * _Wind * h * h;
            wp.xz += offset;
            v.vertex.xyz = mul(unity_WorldToObject, float4(wp, 1)).xyz;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 col = IN.color.rgb;
        #ifndef UNITY_COLORSPACE_GAMMA
            col = GammaToLinearSpace(col);
        #endif
            o.Albedo = col;
            o.Emission = col * (1 - IN.color.a) * _EmissionBoost + _Flash.rgb * _Flash.a;
            o.Smoothness = _Glossiness;
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
