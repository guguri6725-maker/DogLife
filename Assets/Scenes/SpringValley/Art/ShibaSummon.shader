Shader "DogLife/Shiba Summon"
{
    Properties
    {
        _CoatTint ("Coat tint", Vector) = (.67,.4,.19,1)
        _ShibaEyes ("Shiba eyes", Float) = 1
        _EyeLeft ("Left eye centre", Vector) = (-.123,1.252,.621,0)
        _EyeRight ("Right eye centre", Vector) = (.089,1.252,.663,0)
        _EyeSize ("Eye width height depth", Vector) = (.038,.028,.035,0)
        _ParticlePass ("Fur particles", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Culling", Float) = 2
        _Assemble ("Assembly", Range(0,1)) = 1
        _Disperse ("Dispersal", Range(0,1)) = 0
        _Charge ("Anticipation", Range(0,1)) = 0
        _Run ("Running", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull [_Cull] ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "ShibaCoat.cginc"
            float _ParticlePass, _Assemble, _Disperse, _Charge, _Run;
            float4x4 _SkinMatrices[29];
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float4 uv:TEXCOORD0; float4 bones:TEXCOORD1; float4 weights:TEXCOORD2; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 tint:TEXCOORD1; float3 rest:TEXCOORD2; float appear:TEXCOORD3; UNITY_FOG_COORDS(4) };
            float hash(float3 p) { return frac(sin(dot(p,float3(12.9898,78.233,37.719)))*43758.5453); }
            v2f vert(appdata v)
            {
                v2f o; float3 rest=v.vertex.xyz,p=0,n=0;
                [unroll] for(int i=0;i<4;i++)
                {
                    p+=mul(_SkinMatrices[(int)v.bones[i]],v.vertex).xyz*v.weights[i];
                    n+=mul((float3x3)_SkinMatrices[(int)v.bones[i]],v.normal)*v.weights[i];
                }
                n=normalize(n); float seed=v.uv.z;
                // 발부터 위로 모이고, 종료 때에는 머리에서 꼬리로 흩어집니다.
                float assemble=smoothstep(saturate(rest.y/1.65)*.55,saturate(rest.y/1.65)*.55+.43,_Assemble);
                float disperse=smoothstep(saturate((.85-rest.z)/1.6)*.4,saturate((.85-rest.z)/1.6)*.4+.56,_Disperse);
                float3 view=normalize(mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz-p);
                float facing=dot(n,view),rim=pow(1-saturate(abs(facing)),3);
                float3 hue=_CoatTint.rgb/max(.35,max(_CoatTint.r,max(_CoatTint.g,_CoatTint.b)));
                float3 accent=lerp(hue,float3(.90,.84,.69),.58);
                // 실제 시바의 크림색 볼/가슴과 눈을 남겨 빛 덩어리 대신 작은 영체로 읽히게 합니다.
                float3 coat=shibaCoat(rest,v.normal);
                float shade=.68+.25*saturate(dot(UnityObjectToWorldNormal(n),normalize(float3(-.3,.8,.5))));
                float3 colour=coat*shade+hue*.07+accent*rim*.30;
                colour+=accent*_Charge*smoothstep(.35,.75,rest.z)*.08;
                float alpha=(.63+rim*.13)*assemble*(1-disperse);
                if(_ParticlePass>.5)
                {
                    float angle=seed*83+_Time.y*1.1;
                    float radius=.25+frac(seed*47)*.45;
                    float3 cloud=float3(sin(angle)*radius,.05+frac(seed*91)*1.5,cos(angle)*radius);
                    p=lerp(cloud,p,assemble);
                    p+=float3(sin(seed*51),.5+frac(seed*27),-1.2-frac(seed*38))*disperse*.8;
                    p.z-=_Run*step(.92,seed)*frac(seed*13)*.35;
                    float3 eye=UnityObjectToViewPos(p);
                    float3 groom=normalize(n*.65+float3(0,-.2,-.8));
                    float2 direction=mul((float3x3)UNITY_MATRIX_MV,groom).xy;
                    direction=dot(direction,direction)>.0001?normalize(direction):float2(0,1);
                    float scatter=1-assemble+disperse;
                    float length=lerp(.018,.007,saturate(scatter));
                    float width=lerp(.0017,.004,saturate(scatter));
                    eye.xy+=direction*((v.uv.y*.5+.5)*length)+float2(-direction.y,direction.x)*v.uv.x*width;
                    o.pos=mul(UNITY_MATRIX_P,float4(eye,1));
                    alpha=lerp(.27,.18,saturate(scatter))*smoothstep(0,.1,_Assemble)*(1-smoothstep(.65,1,disperse));
                    alpha*=.18+.82*smoothstep(-.05,.4,facing);
                    colour=lerp(colour,accent,.25)+accent*scatter*.15;
                }
                else o.pos=UnityObjectToClipPos(float4(p,1));
                o.uv=v.uv.xy;o.tint=float4(colour,alpha);o.rest=rest;o.appear=assemble*(1-disperse);
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            half4 frag(v2f i):SV_Target
            {
                float alpha=i.tint.a;
                if(_ParticlePass>.5)
                    alpha*=(1-smoothstep(.25,1,abs(i.uv.x)))*(1-smoothstep(.65,1,abs(i.uv.y)))*(1-shibaEyeFurMask(i.rest));
                else clip(i.appear-hash(floor(i.rest*60))*.98-.001);
                float3 colour=i.tint.rgb;
                if(_ParticlePass<.5)colour=lerp(colour,shibaEyeColour(i.rest),shibaEye(i.rest));
                half4 c=half4(colour,alpha);
                UNITY_APPLY_FOG(i.fogCoord,c);return c;
            }
            ENDCG
        }
    }
}
