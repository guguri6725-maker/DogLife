Shader "Valley/UI/LiquidOrb"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _HealthFill ("Health", Range(0,1)) = 1
        _ManaFill ("Mana", Range(0,1)) = 1
        _ShieldFill ("Shield over health", Range(0,1)) = 0
        _FlowTime ("Flow time", Float) = 0
        _Agitation ("Impact waves", Float) = 0
        _HealthColor ("Health liquid", Color) = (.64,.29,.32,1)
        _ManaColor ("Mana liquid", Color) = (.25,.49,.6,1)
        _ShieldColor ("Shield liquid", Color) = (1,.91,.63,1)
        _ShieldOpacity ("Shield opacity", Range(0,1)) = .38
        _SurfaceStrength ("Surface reflection", Range(0,1)) = .25
        _FlowStrength ("Internal currents", Range(0,1)) = .5
        _GlassStrength ("Glass highlights", Range(0,1)) = .65
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; float4 world:TEXCOORD1; };
            float _HealthFill, _ManaFill, _ShieldFill, _FlowTime, _Agitation;
            float4 _HealthColor, _ManaColor, _ShieldColor;
            float _SurfaceStrength, _FlowStrength, _GlassStrength, _ShieldOpacity;
            float4 _ClipRect;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; o.world=v.vertex; return o; }
            float hash21(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise21(float2 p)
            {
                float2 cell=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash21(cell),hash21(cell+float2(1,0)),f.x),
                    lerp(hash21(cell+float2(0,1)),hash21(cell+1),f.x),f.y);
            }
            fixed4 frag(v2f i):SV_Target
            {
                // 구의 두께에 따른 흡광과 굴절로 유리 안쪽 액체의 깊이를 표현합니다.
                float2 p=i.uv*2-1;
                float radius=length(p);
                float edge=max(fwidth(radius)*1.2,.004);
                float alpha=1-smoothstep(.99-edge,.99+edge,radius);
                float side=step(.5,i.uv.x);
                float fill=saturate(lerp(_HealthFill,_ManaFill,side));
                float present=step(.001,fill);
                float t=_FlowTime;
                float thickness=sqrt(saturate(1-dot(p,p)));
                float wave=(sin(p.x*5.7+t*1.3)+.36*sin(p.x*11-t*.85))*(.012+.028*saturate(_Agitation));
                float level=lerp(-1.08,.80,fill)+wave;
                float surfaceWidth=sqrt(max(.002,1-level*level));
                float surfaceHalfHeight=.055*surfaceWidth;
                float crossSection=sqrt(saturate(1-p.x*p.x/max(.002,surfaceWidth*surfaceWidth)));
                float frontLine=level-surfaceHalfHeight*crossSection;
                float rearLine=level+surfaceHalfHeight*crossSection;
                float wet=(1-smoothstep(rearLine-.009,rearLine+.009,p.y))*present;
                float3 baseColor=lerp(_HealthColor.rgb,_ManaColor.rgb,side);

                // 넓은 소용돌이와 가는 빛무늬를 서로 다른 속도로 흘려 반복감을 줄입니다.
                float2 refracted=p*(.82+.18*thickness);
                float2 flow=refracted*3+float2(t*.09,-t*.12);
                float n=noise21(flow+float2(sin(p.y*3+t*.3),cos(p.x*4-t*.24))*.55);
                float cloud=noise21(flow*1.85+float2(n,-n)*1.3);
                float ribbon=sin(p.y*13+p.x*5+n*7-t*.6);
                float caustic=pow(saturate(1-abs(ribbon)),7)*(.3+.7*cloud);
                float3 water=baseColor*(.32+.76*thickness);
                water*=1+(n-.5)*.48*_FlowStrength+(cloud-.5)*.22;
                water+=baseColor*caustic*.30*_FlowStrength;
                water+=baseColor*pow(saturate(1-length((p-float2(.12,-.45))*float2(1.4,2))),2)*.20;
                float3 glass=lerp(float3(.030,.018,.023),float3(.015,.028,.038),side)*(.7+.3*thickness);
                float3 rgb=lerp(glass,water,wet);

                // 타원형 수면과 앞뒤 메니스커스는 잔량이 줄어도 경계를 또렷하게 유지합니다.
                float surface=(smoothstep(frontLine-.009,frontLine+.009,p.y)
                    -smoothstep(rearLine-.009,rearLine+.009,p.y))*present;
                rgb=lerp(rgb,baseColor*(.9+.2*cloud)+float3(.09,.12,.13)*_SurfaceStrength,surface*.78);
                float meniscus=exp(-abs(p.y-frontLine)*150)*present*step(abs(p.x),surfaceWidth);
                rgb+=meniscus*lerp(baseColor,float3(.74,.78,.76),.38)*_SurfaceStrength;

                // 소수의 작은 기포만 천천히 상승시켜 번쩍이는 입자처럼 보이지 않게 합니다.
                float bubbles=0;
                [unroll] for(int b=0;b<5;b++)
                {
                    float seed=hash21(float2(b+2,side+7));
                    float by=frac(t*(.028+seed*.016)+seed*5)*1.9-.98;
                    float bx=lerp(-.86,-.10,seed)+side*.96+sin(by*5+t*.35+seed*9)*.025;
                    float br=.010+seed*.008;
                    float d=length(p-float2(bx,by));
                    bubbles+=exp(-abs(d-br)*330)*smoothstep(.0,.07,level-by)*(.5+.5*seed);
                }
                rgb+=bubbles*lerp(baseColor,float3(.65,.77,.8),.4)*.23*wet;

                // 체력 반구 안에 독립적인 금빛 수면을 겹쳐 보호막 흡수량을 보여줍니다.
                // 마나 반구와 기존 체력 높이는 유지하며 보호막이 없으면 원래 색 그대로입니다.
                float shieldPresent=step(.0001,_ShieldFill)*(1-side);
                float shieldLevel=lerp(-1.08,.80,saturate(_ShieldFill))+wave*.75;
                float shieldWidth=sqrt(max(.002,1-shieldLevel*shieldLevel));
                float shieldSection=sqrt(saturate(1-p.x*p.x/max(.002,shieldWidth*shieldWidth)));
                float shieldFront=shieldLevel-.045*shieldWidth*shieldSection;
                float shieldRear=shieldLevel+.045*shieldWidth*shieldSection;
                float shieldWet=(1-smoothstep(shieldRear-.009,shieldRear+.009,p.y))*shieldPresent;
                // 보호막 층의 농도만 낮춰 아래 체력 액체와 흐름이 비쳐 보이게 합니다.
                float shieldOpacity=saturate(_ShieldOpacity)*saturate(_ShieldColor.a);
                float3 shieldWater=_ShieldColor.rgb*(.45+.48*thickness);
                shieldWater*=1+(n-.5)*.2*_FlowStrength+(cloud-.5)*.12;
                shieldWater+=_ShieldColor.rgb*caustic*.13*_FlowStrength;
                rgb=lerp(rgb,shieldWater,shieldWet*.9*shieldOpacity);
                float shieldSurface=(smoothstep(shieldFront-.009,shieldFront+.009,p.y)
                    -smoothstep(shieldRear-.009,shieldRear+.009,p.y))*shieldPresent;
                rgb=lerp(rgb,_ShieldColor.rgb*(.83+.12*cloud),shieldSurface*.9*shieldOpacity);
                float shieldMeniscus=exp(-abs(p.y-shieldFront)*145)*shieldPresent*step(abs(p.x),shieldWidth);
                rgb+=shieldMeniscus*lerp(_ShieldColor.rgb,float3(1,.98,.87),.45)*_SurfaceStrength*.65*shieldOpacity;

                // 고정된 창 반사와 비스듬한 가장자리 광택으로 재질을 유리처럼 보이게 합니다.
                float highlight=exp(-pow((p.x+.38+p.y*.13)*7,2)-pow((p.y-.49)*4.5,2));
                float pin=exp(-pow((p.x+.43)*20,2)-pow((p.y-.58)*18,2));
                float rim=exp(-pow((radius-.934)*40,2));
                float rimLight=saturate(dot(normalize(p+float2(.0001,0)),normalize(float2(-.7,.7))));
                rgb+=(highlight*.23+pin*.38)*float3(.81,.88,.89)*_GlassStrength;
                rgb+=rim*(.025+pow(rimLight,7)*.31)*float3(.65,.77,.79)*_GlassStrength;
                rgb*=1-exp(-abs(p.x)*150)*.35;
                #ifdef UNITY_UI_CLIP_RECT
                alpha*=UnityGet2DClipping(i.world.xy,_ClipRect);
                #endif
                alpha*=i.color.a;
                #ifdef UNITY_UI_ALPHACLIP
                clip(alpha-.001);
                #endif
                return fixed4(rgb*i.color.rgb,alpha);
            }
            ENDCG
        }
    }
}
