Shader "DogLife/Spring Valley/Shiba Summon Impact"
{
    Properties
    {
        _Mode("Flash 0 / Fire plume 1 / Smoke 2", Float) = 0
        _Glow("Glow", Range(0,4)) = 1.8
    }
    SubShader
    {
        Tags { "Queue"="Transparent+18" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            float _Mode, _Glow;
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv*2-1; o.color=v.color; return o;
            }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p)
            {
                float2 a=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);
            }
            float4 frag(v2f i):SV_Target
            {
                float age=1-i.color.a;
                float2 p=i.uv;
                // 입자마다 회전한 난류가 말려 올라가며, 밝은 화염 표면과 어두운 홈을 만듭니다.
                float2 flow=p*3.4+float2(age*.7,-age*1.8);
                float n=noise(flow)*.58+noise(flow*2.1+5.7)*.28+noise(flow*4.3+13)*.14;
                float r=length(p)+(.5-n)*.23;
                float mask=smoothstep(1,.35,r);
                float alpha;float3 rgb;
                if (_Mode<.5)
                {
                    alpha=exp2(-r*r*7)*i.color.a;
                    rgb=lerp(i.color.rgb,float3(1,.94,.65),saturate(1-r*2))*_Glow;
                }
                else if(_Mode<1.5)
                {
                    float heat=saturate(n*1.6-r*.25-age*.7);
                    float3 coal=lerp(float3(.11,.055,.025),i.color.rgb*.32,.3);
                    float3 fire=lerp(i.color.rgb*.8,float3(1,.73,.26),smoothstep(.25,.55,heat));
                    fire=lerp(fire,float3(1,.96,.72),smoothstep(.65,.85,heat));
                    rgb=lerp(coal,fire*_Glow,smoothstep(.12,.4,heat));
                    alpha=mask*smoothstep(.13,.48,n)*i.color.a;
                }
                else
                {
                    rgb=i.color.rgb*(.5+n*.8);
                    alpha=mask*smoothstep(.1,.6,n)*i.color.a;
                }
                alpha*=1-smoothstep(.88,1,r);
                return float4(rgb*alpha,alpha);
            }
            ENDCG
        }
    }
}
