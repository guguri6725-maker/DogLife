Shader "DogLife/Guardian Core Beam"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            output vert(input v) { output o; o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o; }
            fixed4 frag(output i):SV_Target
            {
                // 가장자리는 부드럽게, 중심은 밝게 유지하고 에너지는 발사 방향으로 흐릅니다.
                float edge=pow(saturate(1-abs(i.uv.y*2-1)),1.6);
                float flow=.82+.18*sin(i.uv.x*80-_Time.y*25);
                return float4(i.color.rgb*(.9+.6*edge)*flow,i.color.a*edge);
            }
            ENDCG
        }
    }
}
