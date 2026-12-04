Shader "DogLife/Valley Slow Smoke"
{
    Properties
    {
        _Tint("Muted plum smoke", Color) = (.24,.12,.20,.7)
        _Strength("Visibility", Range(0,1)) = 0
        _Age("Effect age", Float) = 0
        _GroundY("Ground height", Float) = -10000
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Tint;
            float _Strength, _Age, _GroundY;
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; float4 color:COLOR; };
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz; o.color=v.color; return o;
            }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p)
            {
                float2 cell=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),
                    lerp(hash(cell+float2(0,1)),hash(cell+1),f.x),f.y);
            }
            fixed4 frag(v2f i):SV_Target
            {
                // 둥근 덩어리의 외곽선 대신 여러 크기의 결이 섞여 부드럽게 흩어집니다.
                float2 p=i.uv*2-1;
                float2 flow=i.uv*float2(3.2,4.1)+float2(_Age*.22,-_Age*.4);
                flow.x+=sin(flow.y*1.7+_Age*.5)*.25;
                float fog=noise(flow)*.6+noise(flow*2.1)*.28+noise(flow*4.3)*.12;
                float edge=pow(saturate(1-dot(p,p)),1.4);
                float ground=smoothstep(_GroundY-.02,_GroundY+.12,i.world.y);
                float alpha=edge*smoothstep(.25,.7,fog)*ground*_Tint.a*i.color.a*_Strength;
                float3 tint=lerp(_Tint.rgb*.55,_Tint.rgb,smoothstep(.3,.8,fog))*i.color.rgb;
                return float4(tint,alpha);
            }
            ENDCG
        }
    }
}
