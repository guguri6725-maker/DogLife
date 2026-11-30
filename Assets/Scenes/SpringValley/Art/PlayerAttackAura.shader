Shader "DogLife/Player Attack Aura"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            v2f vert(appdata_full v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord.xy; o.color=v.color; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 몸에서 피어오르는 불규칙한 안개이며 사각 외곽은 완전히 투명하게 처리합니다.
                float2 p=(i.uv-.5)*2;
                p.x+=sin(p.y*7+_Time.y*4)*.12*(1-abs(p.y));
                float cloud=pow(saturate(1-dot(p,p)),2);
                float wisps=.65+.35*sin(p.y*14+p.x*9-_Time.y*5);
                return float4(i.color.rgb,i.color.a*cloud*wisps);
            }
            ENDCG
        }
    }
}
