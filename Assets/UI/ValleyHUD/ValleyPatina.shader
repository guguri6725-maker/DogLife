Shader "Valley/UI/Patina"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Saturation ("Saturation", Range(0,1)) = .62
        _Contrast ("Contrast", Range(0,1)) = .72
        _Lift ("Shadow lift", Range(0,.1)) = .024
        _Opacity ("Opacity", Range(0,1)) = .94
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            sampler2D _MainTex;
            float _Saturation, _Contrast, _Lift, _Opacity;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 원본 그림을 보존하면서 가죽의 검정과 금속 반사의 대비만 낮춥니다.
                fixed4 c=tex2D(_MainTex,i.uv);
                float luminance=dot(c.rgb,float3(.2126,.7152,.0722));
                c.rgb=saturate(lerp(luminance.xxx,c.rgb,_Saturation)*_Contrast+_Lift);
                c.a*=_Opacity;
                return c*i.color;
            }
            ENDCG
        }
    }
}
