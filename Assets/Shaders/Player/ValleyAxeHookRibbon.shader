Shader "SpringValley/Axe Hook Ribbon"
{
    Properties { [HDR] _Tint("Tint",Color)=(1,.65,.18,1) }
    SubShader
    {
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Tint;
            struct app { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            v2f vert(app v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color;o.uv=v.uv;return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 얇은 중심선과 부드러운 외곽을 겹쳐 굵은 밧줄 대신 빛의 연결선을 만듭니다.
                float edge=saturate(1-abs(i.uv.y*2-1));
                float core=pow(edge,5), flow=.78+.22*sin(i.uv.x*28-_Time.y*18);
                return float4(_Tint.rgb*i.color.rgb*(1+core*.8), (edge*.4+core*.6)*flow*i.color.a*_Tint.a);
            }
            ENDCG
        }
    }
}
