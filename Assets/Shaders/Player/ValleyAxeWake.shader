Shader "SpringValley/Axe Pressure Wake"
{
    Properties { _Gain("Brightness",Float)=1.3 }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Gain;
            struct appdata { float4 vertex:POSITION;float2 uv:TEXCOORD0;float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 color:COLOR; };
            v2f vert(appdata v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o; }
            float4 frag(v2f i):SV_Target
            {
                // 가느다란 검광 대신 폭이 넓고 끊어진 바람 결을 남깁니다.
                float x=i.uv.x, y=abs(i.uv.y-.5)*2;
                float rib=sin(x*71+y*13-_Time.y*18)*sin(x*37-y*7)*.5+.5;
                float edge=.78+.06*sin(x*31-_Time.y*10);
                float veil=pow(saturate(1-y/edge),1.4)*(.18+.25*rib);
                float crest=exp(-pow((y-.60-.02*sin(x*29))*32,2))*.55;
                float fade=smoothstep(0,.05,x)*pow(saturate(1-x),.7);
                return float4(lerp(i.color.rgb,float3(1,.87,.64),crest)*_Gain,(veil+crest)*fade*i.color.a);
            }
            ENDCG
        }
    }
}
