Shader "DogLife/Valley Bark Shell"
{
    Properties
    {
        _Tint("Ivory gold", Color) = (1,.89,.61,1)
        _Strength("Visibility", Range(0,1)) = 0
        _Age("Age", Float) = 0
        _HitAge("Impact age", Float) = 100
        _HitPosition("Impact point", Vector) = (0,0,0,0)
        _Ankle("Ankle wisps", Range(0,1)) = 0
        _Dissolve("Dissolve", Range(0,1)) = 0
        _ShieldPresence("Shield visibility", Range(0,2)) = 1
        _ShieldGlow("Shield glow", Range(1,2)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+16" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Tint, _HitPosition;
            float _Strength, _Age, _HitAge, _Ankle, _Dissolve, _ShieldPresence, _ShieldGlow;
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
                float3 cell=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(cell),hash(cell+float3(1,0,0)),f.x),lerp(hash(cell+float3(0,1,0)),hash(cell+float3(1,1,0)),f.x),f.y),
                    lerp(lerp(hash(cell+float3(0,0,1)),hash(cell+float3(1,0,1)),f.x),lerp(hash(cell+float3(0,1,1)),hash(cell+1),f.x),f.y),f.z);
            }
            fixed4 frag(v2f i):SV_Target
            {
                float3 n=normalize(i.normal), view=normalize(_WorldSpaceCameraPos-i.world);
                float facing=1-saturate(dot(n,view));
                float rim=pow(facing,6);
                float angle=atan2(i.local.z,i.local.x);
                // 감속은 끊어진 어두운 연기가 발목을 아래로 끌어당기는 형태로 표시합니다.
                if (_Ankle > .5)
                {
                    float fog=noise(i.local*3.6+float3(0,_Age*1.7,0));
                    float fray=noise(i.local*9+float3(_Age*.12,_Age*3.2,0));
                    float heightFade=smoothstep(-.98,-.65,i.local.y)
                        *(1-smoothstep(.18,.8,i.local.y));
                    float warpedAngle=angle+sin(i.local.y*4.5+_Age*1.3)*.16;
                    float lanes=pow(saturate(sin(warpedAngle*7+fog*.9)),2);
                    // 위쪽으로 샘플링하는 패턴은 화면에서 아래로 흘러내립니다.
                    float descent=frac((i.local.y+1)*.45+_Age*.78+sin(angle*3)*.19);
                    float head=exp(-pow((descent-.38)/.1,2));
                    float tail=exp(-pow((descent-.57)/.24,2));
                    float strands=lanes*(.4+head*.6+tail*.5)*lerp(.6,1,fray);
                    float smoke=smoothstep(.28,.68,fog)*lanes*.8;
                    float entry=exp(-_Age*8)*smoke*.3;
                    float edgeFade=1-smoothstep(.94,1,facing)*.35;
                    float alpha=saturate((smoke*.5+strands*.95+entry)*heightFade*edgeFade*_Strength);
                    // 흰 발광과 원형 테두리 없이, 짙은 연기 속 자줏빛 잔상만 남깁니다.
                    float3 tint=lerp(float3(.075,.025,.10),_Tint.rgb,saturate(strands*1.8));
                    return float4(tint*alpha,alpha);
                }
                float grain=noise(i.local*7+float3(_Age*.1,-_Age*.25,0));
                float drift=sin(angle*3+_Age*.9)*.10+sin(angle*5-_Age)*.035;
                float track=sin((i.local.y+drift)*17-_Age*1.6);
                float ribbon=pow(saturate(track),44);
                float thread=pow(saturate(sin((i.local.y-drift*.7)*30+_Age)),60);
                float window=smoothstep(-.3,.8,sin(angle*2-_Age*.55));
                // 연속된 구의 테두리와 가로 줄을 없애고 느리게 흐르는 넓은 빛의 결만 남깁니다.
                float cloud=noise(i.local*2.2+float3(_Age*.14,-_Age*.24,_Age*.10));
                float detail=noise(i.local*4.3+float3(-_Age*.11,_Age*.08,_Age*.17));
                float patches=smoothstep(.30,.68,cloud*.8+detail*.2);
                float softRim=exp(-pow((facing-.72)*4.7,2));
                float edgeFade=1-smoothstep(.94,1,facing);
                float lowerFade=smoothstep(-.95,-.42,i.local.y);
                float silk=pow(saturate(1-abs(cloud-.55)*8),4)*pow(facing,1.5);
                // 밝은 호 사이에도 약한 막을 남겨 어느 방향에서도 보호 상태가 읽히게 합니다.
                float arc=lerp(.25,1,smoothstep(-.45,.8,sin(angle*2+i.local.y*2.1-_Age*.48+cloud*.8)));
                float skin=(softRim*(.045+patches*.32)+silk*.045)*arc*edgeFade*lowerFade;
                float entry=exp(-_Age*12)*softRim*patches*arc*.18;
                float distanceToHit=distance(i.world,_HitPosition.xyz);
                float impact=(exp(-pow((distanceToHit-_HitAge*3.2)*15,2))
                    +exp(-pow((distanceToHit-_HitAge*3.2+.14)*24,2))*.45)*saturate(1-_HitAge/.5);
                float band=pow(saturate(1-abs(i.local.y)*1.6),1.7);
                float ankle=(ribbon*.8+thread*.35+rim*.08)*band*lerp(.15,1,window);
                float breakup=smoothstep(_Dissolve*.95-.08,_Dissolve*.95+.04,grain);
                float dissolveEdge=(1-smoothstep(.015,.07,abs(grain-_Dissolve*.95)))*step(.02,_Dissolve)*.26;
                dissolveEdge*=lerp(softRim*arc*lowerFade,1,_Ankle);
                float alpha=saturate((lerp((skin+impact*.7+entry)*_ShieldPresence,ankle,_Ankle)*breakup+dissolveEdge)*_Strength);
                float3 tint=lerp(_Tint.rgb,float3(1,.99,.93),saturate(softRim*.35+impact+entry));
                return float4(tint*alpha*1.15*lerp(_ShieldGlow,1,_Ankle),alpha);
            }
            ENDCG
        }
    }
}
