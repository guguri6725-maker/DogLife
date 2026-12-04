Shader "DogLife/Valley Whirlwind Sweep"
{
    Properties
    {
        _Intensity("Brightness", Range(0, 3)) = 1.3
        _Filaments("Fine streaks", Range(0, 1)) = .5
    }
    SubShader
    {
        Tags { "Queue"="Transparent+14" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Intensity, _Filaments;
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // 끝과 옆면을 부드럽게 지우고 가는 결을 넣어 단단한 원판처럼 보이지 않게 합니다.
                float x=saturate(i.uv.x), y=i.uv.y;
                float soft=pow(saturate(1-abs(y-.5)*2),1.3);
                float ends=smoothstep(0,.02,x)*pow(saturate(1-x),.7);
                float flow=sin(y*72 + sin(x*11-_Time.y*9)*.65);
                float strands=pow(saturate(flow),10);
                float alpha=soft*ends*i.color.a*lerp(.8,.45+strands*.8,_Filaments);
                float3 tint=lerp(i.color.rgb,float3(1,.96,.83),strands*.3);
                return float4(tint*alpha*_Intensity,alpha);
            }
            ENDCG
        }
    }
}
