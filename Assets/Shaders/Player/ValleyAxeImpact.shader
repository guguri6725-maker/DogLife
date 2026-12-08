Shader "SpringValley/Axe Impact"
{
    Properties { _Mode("0 Shock 1 Shard 2 Dust 3 Pressure 4 Spark 5 Scar 6 Ember",Float)=0 _Gain("Brightness",Float)=1 _Tint("Weapon tint",Color)=(1,1,1,1) [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Destination blend",Float)=10 }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha [_DstBlend]
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Mode, _Gain;
            float4 _Tint;
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p)
            {
                float2 g=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash(g),hash(g+float2(1,0)),f.x),lerp(hash(g+float2(0,1)),hash(g+1),f.x),f.y);
            }
            float cloud(float2 p) { return noise(p)*.57+noise(p*2.07+3.1)*.28+noise(p*4.11-5.2)*.15; }
            float4 frag(v2f i):SV_Target
            {
                float2 p=i.uv*2-1; float r=length(p), a=atan2(p.y,p.x);
                float n=cloud(p*4.7), mask=0, shade=1;
                // 규칙적인 별·톱니 대신 불규칙한 압력, 파쇄면, 얇은 먼지 결을 그립니다.
                if(_Mode<.5) {
                    float burst=exp(-r*r*8)*smoothstep(.15,.72,cloud(p*7.5));
                    mask=exp(-r*r*65)*.95+burst*.7+exp(-pow((r-.42-(n-.5)*.13)*18,2))*.20;
                    shade=1+exp(-r*r*45)*1.2;
                } else if(_Mode<1.5) {
                    float edge=max(max(abs(p.x+.22*p.y)*1.9,abs(p.y)*1.1),p.x*.9+p.y*.78+.23);
                    float aa=max(fwidth(edge),.025);
                    mask=1-smoothstep(.69-aa,.69+aa,edge);
                    float bevel=smoothstep(.48,.68,edge);
                    shade=lerp(.38,.88,step(p.x*.7+p.y,-.04))+.34*bevel;
                    shade*=.8+.25*n;
                } else if(_Mode<2.5) {
                    float billow=length(p+(float2(noise(p*3),noise(p*3+8))-.5)*.3);
                    mask=pow(saturate(1-billow),1.25)*smoothstep(.16,.7,n)*2.1;
                    shade=.58+n*.62+saturate(-p.y)*.18;
                } else if(_Mode<3.5) {
                    float rim=.73+(noise(float2(a*2.5,4))-.5)*.04;
                    float broken=smoothstep(.31,.62,noise(float2(a*3,2)));
                    mask=exp(-pow((r-rim)*30,2))*(.15+.85*broken);
                    mask+=exp(-pow((r-rim+.08)*11,2))*n*.12;
                } else if(_Mode<4.5) {
                    mask=pow(saturate(1-abs(p.x)*2.4),3)*pow(saturate(1-abs(p.y)),1.3);
                } else if(_Mode<5.5) {
                    float jagged=p.x+(noise(float2(p.y*13,3))-.5)*.09;
                    float cut=exp(-abs(jagged)*65)*pow(saturate(1-abs(p.y)),.7);
                    float grit=smoothstep(.63,.78,noise(p*34))*exp(-abs(jagged)*11);
                    mask=(cut*.85+grit*.6)*(1-smoothstep(.65,1,r));
                    shade=.5+.4*n;
                } else {
                    mask=exp(-r*r*12)*.72+exp(-r*r*55)*.28;
                }
                // 도끼 재질의 색조는 Inspector에서 무기 오라와 맞춥니다.
                return float4(i.color.rgb*_Tint.rgb*_Gain*shade,saturate(mask)*i.color.a*_Tint.a);
            }
            ENDCG
        }
    }
}
