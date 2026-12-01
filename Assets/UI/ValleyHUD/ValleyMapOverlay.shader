Shader "Valley/UI/TransparentMap"
{
    Properties
    {
        [PerRendererData] _MainTex ("Map", 2D) = "white" {}
        _Saturation ("Terrain saturation", Range(0,1)) = .3
        _EdgeFeather ("Soft edge", Range(.001,.2)) = .07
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
            sampler2D _MainTex;
            float4 _MainTex_TexelSize, _ClipRect;
            float _Saturation, _EdgeFeather;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; o.world=v.vertex; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float4 terrain=tex2D(_MainTex,i.uv);
                float luma=dot(terrain.rgb,float3(.2126,.7152,.0722));
                // 같은 지도 캡처를 재사용하고 외곽만 부드럽게 지워 전투 화면을 가리지 않습니다.
                float2 edge=min(i.uv,1-i.uv);
                float feather=smoothstep(0,_EdgeFeather,min(edge.x,edge.y));
                float3 rgb=lerp(luma.xxx,terrain.rgb,_Saturation)*float3(1.04,1.02,.94);
                float alpha=terrain.a*i.color.a*feather;
                #ifdef UNITY_UI_CLIP_RECT
                alpha*=UnityGet2DClipping(i.world.xy,_ClipRect);
                #endif
                return fixed4(rgb*i.color.rgb,alpha);
            }
            ENDCG
        }
    }
}
