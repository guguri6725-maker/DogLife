Shader "DogLife/Spring Valley/Spirit sword sweep"
{
    Properties
    {
        _Ember ("Coral dust", Color) = (.83,.278,.25,1)
        _Coral ("Warm coral", Color) = (1,.385,.315,1)
        _Glint ("Peach glint", Color) = (1,.705,.575,1)
        _Sweep ("Reserved, stroke variation, finisher, age", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            float4 _Ember, _Coral, _Glint, _Sweep;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * .1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f*f*(3.-2.*f);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),
                            lerp(hash(cell+float2(0,1)),hash(cell+1.),f.x),f.y);
            }

            // One soft elliptical grain per irregularly populated cell.
            float dust(float2 grid, float seed)
            {
                float2 cell = floor(grid);
                float pick = hash(cell + seed);
                float2 offset = float2(pick, hash(cell.yx + seed + 17.1));
                float2 d = (frac(grid) - (.23 + .54 * offset)) * float2(1.0, 1.32);
                float radius = lerp(.105, .29, pick);
                float aa = min(.18, max(.035, .45 * max(fwidth(grid.x), fwidth(grid.y))));
                return (1.0 - smoothstep(max(0.0, radius - aa), radius + aa, length(d))) * (.32 + .68 * pick);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float u = saturate(i.uv.x);
                float y = i.uv.y * 2.0 - 1.0;
                float age = saturate(_Sweep.w);
                float phase = _Sweep.y;
                float head = .18 + 1.07 * smoothstep(0.0, .29, age);
                float revealed = 1.0 - smoothstep(head - .14, head, u);
                float belly = sin(3.14159*u);
                float taper = smoothstep(0.,.035,u)*(1.-smoothstep(.967,1.,u));
                float behind = saturate((age-.15-.28*u)/.57);
                float2 field = float2(u*8.4+phase-age*.83, y*1.80+phase*.43);
                float billow = noise(field);
                float breaks = .62*billow + .38*noise(field*2.75+float2(6.7,1.9));
                float lip = .52+.12*belly+.045*sin(u*7.3+phase);
                float depth = lip-y;
                float aa = clamp(fwidth(depth),.01,.16);
                float inside = smoothstep(-aa,aa,depth);
                float breadth = (.64+.44*belly+.15*_Sweep.z)*(.68+.56*breaks);
                float d = max(0.,depth)/breadth;

                // One blade edge. Its inner face breaks up into patches as the wake cools.
                float edge = exp2(-abs(depth)*18.);
                float falloff = 1.-smoothstep(.06,1.12,d);
                float rag = saturate(d*.85+.86*behind);
                float paint = smoothstep(.06,.31,breaks+.27-.76*rag);
                float sheet = inside*falloff*paint*(.48+.34*breaks);
                float2 cells=float2(u*93.-age*3.4,y*8.1)+float2(billow*.9,phase);
                float specks = dust(cells,phase+2.8);
                float spray = dust(cells*float2(.65,1.24)+4.3,phase+6.1);
                float mist = inside * (1.-smoothstep(.27,1.68,d));
                float fragments = (.73*specks+.45*spray)*mist*(.33+.82*rag);
                float front = exp2(-16.*abs(u-head+.105));
                float flash = front*exp2(-abs(depth)*7.);
                float edgeLife = 1.-smoothstep(.10,.87,behind);
                float opacity = (sheet+.64*edge+.24*flash)*edgeLife
                              +fragments*(1.-behind);
                float3 pigment = lerp(_Ember.rgb,_Coral.rgb,saturate(.39+.47*falloff+.22*breaks));
                float gleam = saturate(.54*edge+.56*flash+.30*specks*mist+.12*_Sweep.z*edge);
                pigment=lerp(pigment,_Glint.rgb,gleam);
                // 마지막 타만 금빛 외곽과 크림색 중심으로 밝게 터집니다.
                float3 finalGold=lerp(float3(1,.52,.10),float3(1.35,1.20,.83),gleam);
                pigment=lerp(pigment,finalGold,_Sweep.z);
                half4 color=half4(pigment,saturate(opacity*revealed*taper*(1.-smoothstep(.84,1.,abs(y)))));
                UNITY_APPLY_FOG(i.fogCoord, color);
                return color;
            }
            ENDCG
        }
    }
}
