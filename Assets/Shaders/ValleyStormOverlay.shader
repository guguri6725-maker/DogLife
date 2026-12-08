Shader "Valley/Storm/Overlay"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Current ("Current circle", Vector) = (.5,.5,.5,.5)
        _Next ("Next circle", Vector) = (.5,.5,.3,.3)
        _MapSize ("Map pixels", Vector) = (246,246,0,0)
        _ShowNext ("Next visible", Float) = 1
        _Vignette ("Screen edges", Float) = 0
        _Strength ("Warning strength", Float) = 0
        _DangerColor ("Outside safe zone", Color) = (.85,.08,.12,.30)
        _EdgeFeather ("Map edge feather", Range(0,.2)) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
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
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; float4 world:TEXCOORD1; };
            float4 _ClipRect, _Current, _Next, _MapSize, _DangerColor;
            float _ShowNext, _Vignette, _Strength, _EdgeFeather;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; o.world=v.vertex; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float3 color; float alpha;
                if(_Vignette>.5)
                {
                    // 자기장 밖에서는 화면에 옅은 붉은 기를 더하고 가장자리만 조금 진하게 표시합니다.
                    float edge=pow(saturate(length((i.uv-.5)*1.45)),2.5);
                    color=float3(.72,.035,.05); alpha=lerp(.025,.22,edge)*_Strength;
                }
                else
                {
                    float2 p=(i.uv-_Current.xy)/max(_Current.zw,float2(.0001,.0001));
                    float d=length(p);
                    // 빨간 위험 영역에는 경계선을 더하지 않고, 다음 안전 원만 흰 실선으로 예고합니다.
                    color=_DangerColor.rgb;
                    alpha=smoothstep(.998,1.002,d)*_DangerColor.a;
                    float2 n=(i.uv-_Next.xy)/max(_Next.zw,float2(.0001,.0001));
                    float nextPixels=max(1,min(_Next.z*_MapSize.x,_Next.w*_MapSize.y));
                    float nextLine=(1-smoothstep(.65,1.8,abs(length(n)-1)*nextPixels))*_ShowNext;
                    color=lerp(color,float3(1,1,1),nextLine); alpha=max(alpha,nextLine);
                    float2 edge=min(i.uv,1-i.uv);
                    alpha*=smoothstep(0,max(.0001,_EdgeFeather),min(edge.x,edge.y));
                }
                #ifdef UNITY_UI_CLIP_RECT
                alpha*=UnityGet2DClipping(i.world.xy,_ClipRect);
                #endif
                return fixed4(color*i.color.rgb,alpha*i.color.a);
            }
            ENDCG
        }
    }
}
