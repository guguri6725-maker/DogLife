Shader "DogLife/Valley Fury Shell"
{
    Properties
    {
        _Strength("Visibility", Range(0,1)) = 0
        _Charge("Stored anger", Range(0,1)) = 0
        _Age("Age", Float) = 0
        _HitAge("Impact age", Float) = 100
        _HitPosition("Impact point", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+18" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Strength, _Charge, _Age, _HitAge;
            float4 _HitPosition;
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; };
            struct v2f { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float3 local:TEXCOORD2; };
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(v.normal); o.local=v.vertex.xyz*2; return o;
            }
            float hash(float3 p) { p=frac(p*.3183099+.13); p*=17; return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
            float noise(float3 p)
            {
                float3 c=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(c),hash(c+float3(1,0,0)),f.x),lerp(hash(c+float3(0,1,0)),hash(c+float3(1,1,0)),f.x),f.y),
                    lerp(lerp(hash(c+float3(0,0,1)),hash(c+float3(1,0,1)),f.x),lerp(hash(c+float3(0,1,1)),hash(c+1),f.x),f.y),f.z);
            }
            fixed4 frag(v2f i):SV_Target
            {
                float facing=1-saturate(dot(normalize(i.normal),normalize(_WorldSpaceCameraPos-i.world)));
                float rim=pow(facing,2.8);
                float cloud=noise(i.local*3.2+float3(_Age*.16,-_Age*.23,_Age*.08));
                float weave=pow(saturate(1-abs(cloud-.5)*5),3);
                float wave=sin(i.local.y*9+cloud*4-_Age*1.5)*.5+.5;
                float impact=exp(-pow((distance(i.world,_HitPosition.xyz)-_HitAge*3)*9,2))*saturate(1-_HitAge/.45);
                // 충전량에 따라 엷은 복숭아색에서 짙은 주홍색으로 바뀌며 내부 캐릭터는 계속 보입니다.
                float3 tint=lerp(float3(1,.69,.50),float3(.85,.08,.035),_Charge);
                // 밝은 지형에서도 구의 윤곽이 읽히도록 가장자리와 얇은 막의 대비를 높입니다.
                float alpha=((.045+_Charge*.085)+rim*(.25+_Charge*.32)+weave*wave*(.035+_Charge*.065)+impact*.24)*_Strength;
                float3 color=lerp(tint,float3(1,.72,.39),impact*.7);
                return float4(color*alpha*(1+rim*.2),saturate(alpha));
            }
            ENDCG
        }
    }
}
