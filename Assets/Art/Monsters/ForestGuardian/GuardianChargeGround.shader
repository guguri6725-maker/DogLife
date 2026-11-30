Shader "DogLife/Guardian Charge Ground"
{
    Properties
    {
        _BaseColor("Warning", Color) = (1,.32,.3,.2)
        _FillColor("Season fill", Color) = (.40,.9,.62,.45)
        _Progress("Charge progress", Range(0,1)) = 0
        _Trail("Ground scrape", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off Offset -1,-1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _BaseColor, _FillColor;
            float _Progress, _Trail;
            struct input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            output vert(input v) { output o; o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o; }
            fixed4 frag(output i):SV_Target
            {
                float edge=abs(i.uv.y*2-1);
                float mask=1-smoothstep(.94,1,edge);
                if(_Trail>.5)
                {
                    // 손가락이 긁은 흙자국은 끝이 흐려지는 여러 가는 줄로 표현합니다.
                    float grain=.35+.65*pow(abs(sin(i.uv.y*26+i.uv.x*2)),3);
                    return float4(_BaseColor.rgb,_BaseColor.a*mask*grain*i.color.a);
                }
                // 먼저 옅은 빨강이 깔리고 봄색이 차오르도록 순서를 통일합니다.
                float fill=1-smoothstep(_Progress-.012,_Progress+.012,i.uv.x);
                float4 c=lerp(_BaseColor,_FillColor,fill);
                float border=smoothstep(.91,.96,edge)*mask;
                c.a=max(c.a,border*.7);
                c.rgb=lerp(c.rgb,float3(1,.83,.65),border*.3);
                return float4(c.rgb,c.a*mask*i.color.a);
            }
            ENDCG
        }
    }
}
