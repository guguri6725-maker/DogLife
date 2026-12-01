Shader "DogLife/Guardian Roar Wave"
{
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off Cull Off Offset -1,-1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            output vert(input v) { output o; o.vertex=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            fixed4 frag(output i):SV_Target
            {
                // 얇은 밝은 중심과 잘게 흐르는 결로 실제 피해 고리를 선명하게 구분합니다.
                float edge=abs(i.uv.y*2-1);
                float soft=pow(saturate(1-edge),1.5);
                float filament=exp(-edge*edge*70);
                float flow=.84+.16*sin(i.uv.x*603.185-_Time.y*9+sin(i.uv.x*188.495));
                return float4(lerp(i.color.rgb,float3(1,1,.88),filament*.7)*(1+filament)*flow,
                    i.color.a*max(soft*.65,filament));
            }
            ENDCG
        }
    }
}
