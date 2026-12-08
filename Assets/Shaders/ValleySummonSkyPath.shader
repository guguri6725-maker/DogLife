Shader "Valley/Skills/Summon Sky Path"
{
    Properties
    {
        _Color ("Spirit colour", Color) = (.7,.85,1,.62)
        _Visibility ("Visibility", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; float3 world:TEXCOORD1; UNITY_FOG_COORDS(2) };
            float4 _Color;
            float _Visibility;
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz; UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // 넓고 부드러운 바닥빛 위에 얇은 가장자리와 흐르는 결만 더합니다.
                float across=abs(i.uv.y*2-1);
                float soft=1-smoothstep(.28,1,across);
                float rails=exp(-pow((across-.70)*22,2));
                float ends=smoothstep(0,.13,i.uv.x)*(1-smoothstep(.82,1,i.uv.x));
                float flow=.5+.5*sin(i.uv.x*26-_Time.y*9+sin(i.uv.y*17)*.6);
                float grain=frac(sin(dot(floor(i.world*32),float3(12.9898,78.233,37.719)))*43758.5453);
                float sparks=smoothstep(.983,1,grain)*soft;
                float alpha=(soft*(.38+.14*flow)+rails*.66+sparks*.5)*ends;
                fixed4 c=fixed4(_Color.rgb*(.9+rails*.4+sparks*.3),alpha*_Color.a*_Visibility)*i.color;
                UNITY_APPLY_FOG(i.fogCoord,c); return c;
            }
            ENDCG
        }
    }
}
