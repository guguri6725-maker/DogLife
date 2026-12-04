Shader "DogLife/Valley Bark Mote"
{
    SubShader
    {
        Tags { "Queue"="Transparent+17" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv*2-1; o.color=v.color; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float d=dot(i.uv,i.uv);
                float alpha=pow(saturate(1-d),3)*i.color.a;
                return float4(i.color.rgb*alpha*1.6,alpha);
            }
            ENDCG
        }
    }
}
