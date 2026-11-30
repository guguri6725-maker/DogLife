Shader "DogLife/SpiritArrowWake"
{
    Properties { _Color ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            fixed4 _Color;
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color*_Color; return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // 가장자리를 부드럽게 감쇠하고 두 가닥의 빛이 흐르는 잔광을 만듭니다.
                float edge=saturate(1-abs(i.uv.y*2-1));
                float ripple=sin(i.uv.x*28-_Time.y*17)*.13;
                float thread=exp(-pow((i.uv.y-.5-ripple)*9,2));
                float soft=pow(edge,2.5)*(.25+.75*thread);
                return fixed4(i.color.rgb*(.8+.4*thread),i.color.a*soft);
            }
            ENDCG
        }
    }
}
