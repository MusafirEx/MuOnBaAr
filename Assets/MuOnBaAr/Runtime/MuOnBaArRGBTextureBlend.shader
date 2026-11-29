Shader "MusafirEx/RGB 3-Layer Texture Blend"
{
    Properties
    {
        [Header(RGB Mask)]
        _MaskTex ("RGB Mask (R / G / B)", 2D) = "white" {}
        _BlendSharpness ("Blend Sharpness", Range(0.25, 8)) = 1

        [Header(Red Channel Layer)]
        _RedTex ("Red Layer Texture", 2D) = "white" {}
        _RedTint ("Red Layer Tint", Color) = (1,1,1,1)

        [Header(Green Channel Layer)]
        _GreenTex ("Green Layer Texture", 2D) = "white" {}
        _GreenTint ("Green Layer Tint", Color) = (1,1,1,1)

        [Header(Blue Channel Layer)]
        _BlueTex ("Blue Layer Texture", 2D) = "white" {}
        _BlueTint ("Blue Layer Tint", Color) = (1,1,1,1)

        [Header(Lighting)]
        _GlobalTint ("Global Tint", Color) = (1,1,1,1)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Smoothness ("Smoothness", Range(0,1)) = 0.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 250

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MaskTex;
        sampler2D _RedTex;
        sampler2D _GreenTex;
        sampler2D _BlueTex;

        half _BlendSharpness;
        half _Metallic;
        half _Smoothness;
        fixed4 _RedTint;
        fixed4 _GreenTint;
        fixed4 _BlueTint;
        fixed4 _GlobalTint;

        struct Input
        {
            float2 uv_MaskTex;
            float2 uv_RedTex;
            float2 uv_GreenTex;
            float2 uv_BlueTex;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // R = red texture, G = green texture, B = blue texture.
            // RGB masks should be imported as data (sRGB disabled).
            half3 mask = saturate(tex2D(_MaskTex, IN.uv_MaskTex).rgb);

            // Increase sharpness to make overlap regions select the dominant
            // channel more strongly; 1 keeps the original mask proportions.
            half3 weight = pow(mask, half3(_BlendSharpness, _BlendSharpness, _BlendSharpness));
            half total = weight.r + weight.g + weight.b;

            // Normalize overlapping channels, preventing overbright results.
            // If every channel is black, use the green/background layer.
            weight = (total > 0.0001h) ? weight / total : half3(0, 1, 0);

            // Each layer uses its own material Tiling / Offset settings.
            fixed3 redLayer = tex2D(_RedTex, IN.uv_RedTex).rgb * _RedTint.rgb;
            fixed3 greenLayer = tex2D(_GreenTex, IN.uv_GreenTex).rgb * _GreenTint.rgb;
            fixed3 blueLayer = tex2D(_BlueTex, IN.uv_BlueTex).rgb * _BlueTint.rgb;

            o.Albedo = (redLayer * weight.r +
                        greenLayer * weight.g +
                        blueLayer * weight.b) * _GlobalTint.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Smoothness;
            o.Alpha = 1;
        }
        ENDCG
    }

    Fallback "Standard"
}
