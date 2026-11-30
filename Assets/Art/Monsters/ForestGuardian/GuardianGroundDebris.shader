Shader "DogLife/Forest Guardian/Ground Debris"
{
    Properties { _Petal("Petal silhouette", Range(0,1))=0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Petal;
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color;o.uv=v.uv;return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 각진 흙조각과 끝이 갈라진 꽃잎을 작고 읽기 쉬운 실루엣으로 표현합니다.
                float2 p=i.uv*2-1;
                float rock=max(abs(p.x)*.85+abs(p.y)*.45,abs(p.y)*.9+abs(p.x)*.23);
                float petal=length(p*float2(1.25,.9));
                float notch=1-smoothstep(.03,.16,abs(p.x))*smoothstep(.3,.85,p.y);
                float alpha=lerp(1-smoothstep(.75,.85,rock),(1-smoothstep(.8,1,petal))*notch,_Petal);
                fixed4 c=i.color;c.a*=alpha;c.rgb*=.7+.3*saturate(.6+p.y*.35-p.x*.2);
                return c;
            }
            ENDCG
        }
    }
}
