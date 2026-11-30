Shader "DogLife/SpiritArrowCrystal"
{
    Properties
    {
        _Color ("Coral", Color) = (0.85,0.22,0.14,1)
        _Metallic ("Metallic", Range(0,1)) = 0.25
        _Glossiness ("Smoothness", Range(0,1)) = 0.65
        _EmissionColor ("Inner light", Color) = (0.65,0.15,0.08,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        fixed4 _Color, _EmissionColor;
        half _Metallic, _Glossiness;
        struct Input { float3 viewDir; float3 worldPos; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // 수정의 면과 가장자리를 살리는 내부광입니다. 큰 발광 덩어리는 만들지 않습니다.
            half rim=pow(1-saturate(dot(normalize(IN.viewDir),float3(0,0,1))),3);
            half pulse=.88+.12*sin(_Time.y*4+IN.worldPos.y*8);
            o.Albedo=_Color.rgb;
            o.Metallic=_Metallic; o.Smoothness=_Glossiness;
            o.Emission=_EmissionColor.rgb*pulse + half3(1,.61,.32)*rim*.65;
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}
