Shader "DogLife/Valley Bark Ribbon"
{
    Properties
    {
        _Intensity("Brightness", Range(0,2)) = 1.15
        _Age("Wave age", Float) = 0
        _Seed("Ribbon offset", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Intensity, _Age, _Seed;
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float theta=i.uv.x*6.2831853;
                float drift=sin(theta*5+_Seed+_Age*3)*.13+sin(theta*13-_Age*4)*.035;
                float y=i.uv.y-.5+drift;
                // 너비가 다른 세 가닥과 끊어진 바람결로 딱딱한 테두리를 풀어 줍니다.
                float body=exp(-y*y*24)*.22;
                float strand=exp(-pow((y-.11)*28,2))*.65+exp(-pow((y+.12)*35,2))*.4;
                float feather=smoothstep(-.4,.65,sin(theta*7+_Seed+sin(theta*3-_Age*5)));
                float ends=saturate(1-abs(i.uv.y-.5)*2);
                float alpha=(body+strand)*lerp(.08,1,feather)*ends*i.color.a;
                float3 tint=lerp(i.color.rgb,float3(1,.99,.93),strand*.45);
                return float4(tint*alpha*_Intensity,alpha);
            }
            ENDCG
        }
    }
}
