Shader "DogLife/Spring Valley/Corgi surface particles"
{
    Properties
    {
        _Silver ("Silver-blue dust", Color) = (.72,.87,1,1)
        _Ivory ("Warm ivory dust", Color) = (1,.86,.62,1)
        _Motion ("Speed, strike, dash, fade", Vector) = (0,0,0,0)
        _Gait ("Stride phase, frequency, airborne, charge", Vector) = (0,0,0,0)
        _FootHeights ("Fore left/right, hind left/right", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Silver, _Ivory, _Motion, _Gait, _FootHeights;

            struct Grain {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float2 strip:TEXCOORD0;
                float4 seed:TEXCOORD1; // phase, radius, warmth, facial detail
                float3 path:TEXCOORD2; // quadratic surface path from the sampled distance field
                float3 bend:TEXCOORD3;
            };
            struct Output {
                float4 pos:SV_POSITION;
                float4 uv:TEXCOORD0;
                half4 tint:COLOR0;
                half2 style:TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            float3 pose(Grain g, float t, float gait)
            {
                const float tau=6.2831853;
                float seed=g.seed.x;
                float3 rest=g.vertex.xyz;
                float wave=sin(t*(1.35+seed*2.6)+seed*44.8);
                float3 p=rest + g.path*wave + g.bend*wave*wave;
                float detail=step(1.5,g.seed.w);
                float speed=_Motion.x, strike=_Motion.y, dash=_Motion.z, air=_Gait.z;
                float front=smoothstep(-.20,.17,rest.z), right=step(0,rest.x);
                float root=lerp(.53,.55,front);
                float leg=(1-smoothstep(.10,root,rest.y))*smoothstep(.08,.14,abs(rest.x));
                float footPhase=frac(gait+lerp(.54,.00,front)+.5*right+.075*(1-front)*(1-speed));
                float swing=saturate((footPhase-.55)/.45);
                float stepForward=footPhase<.55 ? 1-2*footPhase/.55 : -1+2*smoothstep(0,1,swing);
                // Opposite diagonals take weight in turn. Stance moves back and the paw lifts on return.
                p.z+=leg*(lerp(-.038,.038,right)*(front*2-1)+.228*stepForward*speed*(1-air));
                p.y+=leg*(.152*sin(3.14159*swing)*speed*(1-air)+air*(.096+.05*front));
                p.z+=leg*air*lerp(-.095,.13,front);
                float floorOffset=lerp(lerp(_FootHeights.z,_FootHeights.w,right),lerp(_FootHeights.x,_FootHeights.y,right),front);
                p.y+=floorOffset*lerp(.44,1.,leg);
                p.y+=(1-leg)*(.009*sin(t*2.7)+.023*speed*cos(2*tau*gait));
                float tail=smoothstep(.66,1.,-rest.z);
                p.x+=tail*(.058+.075*speed)*sin(t*(4.3+speed)+rest.y*3.8);
                float ear=smoothstep(1.11,1.46,rest.y)*front;
                p.z+=ear*(.012*sin(t*3.3+right*2.1)-.045*speed);
                float head=smoothstep(.28,.77,rest.z)*smoothstep(.64,.94,rest.y);
                p.x+=head*.026*sin(t*1.38);
                p.y+=head*.015*cos(t*2.4);
                // Particles near the rear peel away at different speeds, then return to their own sites.
                float loose=smoothstep(.25,.96,seed)*(1-.86*detail)*(1-.33*front);
                float release=loose*(.16*speed+.57*dash+.83*strike);
                p.z-=release*(.43+.75*seed);
                p.x+=release*(.10*sin(t*5.0+seed*39.)+.22*rest.x);
                p.y+=release*(.09*cos(t*3.4+seed*52.)+.13);
                p.z+=strike*.16*front;
                p.y=lerp(p.y,.62+(p.y-.62)*.84,_Gait.w);
                return p;
            }

            Output vert(Grain g)
            {
                Output o;
                float age=max(0,g.strip.y),seed=g.seed.x;
                float life=(.21+.49*seed)*lerp(1.,.29,step(1.5,g.seed.w));
                float t=_Time.y,dt=age*life;
                float3 head=pose(g,t,_Gait.x);
                float3 here=pose(g,t-dt,_Gait.x-dt*_Gait.y);
                // Continuous, tapering fur filaments persist when a particle reverses along its surface path.
                float filament=smoothstep(.11,.68,seed)*(1-step(.5,g.seed.w));
                here-=g.path*(.92*filament*age);
                float3 prev=pose(g,t-dt-.018,_Gait.x-(dt+.018)*_Gait.y);
                prev-=g.path*(.92*filament*(age+.018/life));
                float release=(_Motion.x*.038+_Motion.y*.25+_Motion.z*.22)*(.2+.8*seed);
                here.z-=age*release;
                prev.z-=(age+.018/life)*release;
                float3 headVS=UnityObjectToViewPos(head);
                float3 posVS=UnityObjectToViewPos(here);
                float3 prevVS=UnityObjectToViewPos(prev);
                float2 velocity=posVS.xy-prevVS.xy;
                float l=length(velocity);
                float2 fallback=float2(cos(seed*39.),sin(seed*39.));
                float2 axis=l>.0001 ? velocity/l : fallback;
                float2 side=float2(-axis.y,axis.x);
                float radius=max(g.seed.y, 1.60*max(.1,-posVS.z)/(_ScreenParams.y*UNITY_MATRIX_P._m11));
                float cap=g.strip.y<0 ? 1.55 : -age;
                float width=lerp(1.55,.51,smoothstep(.02,.66,age));
                posVS.xy+=(cap*axis+side*g.strip.x*width)*radius;
                o.pos=mul(UNITY_MATRIX_P,float4(posVS,1));
                o.uv=float4((posVS.xy-headVS.xy)/radius,g.strip.x, g.strip.y);
                float3 world=mul(unity_ObjectToWorld,float4(head,1)).xyz;
                float facing=dot(UnityObjectToWorldNormal(g.normal),normalize(_WorldSpaceCameraPos-world));
                float front=smoothstep(-.65,.40,facing);
                float flicker=.78+.22*sin(t*(2.+seed*3.7)+seed*76.);
                float3 color=lerp(_Silver.rgb,_Ivory.rgb,g.seed.z);
                float rim=pow(saturate(1-abs(facing)),2.1);
                color=lerp(color*lerp(float3(.30,.40,.60),float3(.91,.97,1.05),front),lerp(float3(.81,.93,1.),float3(1.,.91,.72),g.seed.z),rim);
                color+=rim*.13;
                float alpha=saturate(lerp(.47,1.,front)*flicker+rim*.29);
                if(g.seed.w>1.5) {
                    color=g.seed.w>3.5 ? float3(1,.97,.84) : lerp(float3(.13,.11,.12),float3(.27,.20,.17),seed);
                    alpha=smoothstep(-.18,.32,facing);
                }
                o.tint=half4(color,alpha*(1-_Motion.w));
                o.style=half2(seed,g.seed.w);
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }

            half4 frag(Output i):SV_Target
            {
                float r=length(i.uv.xy);
                float core=1-smoothstep(.49,1.04,r);
                float halo=.24*exp2(-1.55*r*r);
                float trail=saturate(1-abs(i.uv.z)*1.47)*smoothstep(-.03,.11,i.uv.w)*(1-smoothstep(.20,1.,i.uv.w));
                trail*=lerp(.48,1.,i.style.x)*(1-step(1.5,i.style.y));
                float a=saturate(core+halo+trail)*i.tint.a;
                clip(a-.012);
                float shine=(1-smoothstep(.0,.73,r))*(.18+.18*i.style.x)*(1-step(1.5,i.style.y));
                half4 c=half4(lerp(i.tint.rgb,half3(1,.991,.938),shine),a);
                UNITY_APPLY_FOG(i.fogCoord,c);return c;
            }
            ENDCG
        }
    }
}
