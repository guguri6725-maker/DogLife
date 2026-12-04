Shader "DogLife/Valley Bark Air"
{
    Properties { _Strength("Visibility", Range(0,1)) = 0 _Age("Wave age", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent+13" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Strength, _Age;
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; };
            struct v2f { float4 pos:SV_POSITION; float3 local:TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.local=v.vertex.xyz*2; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float a=atan2(i.local.z,i.local.x), h=i.local.y;
                float drift=sin(a*5-_Age*7)*.09+sin(a*9+_Age*2)*.045;
                float ribs=pow(saturate(sin((h+drift)*24-_Age*5)),28);
                float window=smoothstep(0,.9,sin(a*6+sin(a*2-_Age*4)));
                // 공기층 상단과 하단을 지워 바닥에 붙은 짧은 바람만 남깁니다.
                float vertical=smoothstep(-.05,.12,h)*(1-smoothstep(.5,.85,h));
                float alpha=ribs*window*vertical*_Strength*.24;
                return float4(float3(1,.96,.82)*alpha*1.4,alpha);
            }
            ENDCG
        }
    }
}
