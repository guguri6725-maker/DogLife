Shader "Valley/UI/MapPlayer"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Tint ("Position ring", Color) = (.18,1,.82,1)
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
            float4 _ClipRect, _Tint;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; o.world=v.vertex; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 지도와 위험 색 위에서도 읽히도록 어두운 외곽, 청록 고리, 흰 중심점을 겹칩니다.
                float2 p=i.uv*2-1;
                float radius=length(p), aa=max(fwidth(radius),.015);
                float backdrop=1-smoothstep(.49,.49+aa,radius);
                float ring=(1-smoothstep(.41,.41+aa,radius))*smoothstep(.29-aa,.29,radius);
                float core=1-smoothstep(.22,.22+aa,radius);
                float arrowDistance=min(p.y-.48,min(.90-p.y,(.90-p.y)*.72-abs(p.x)));
                float arrow=smoothstep(-aa,aa,arrowDistance);
                float arrowBorder=smoothstep(-.07-aa,-.07+aa,arrowDistance);
                float alpha=max(backdrop,arrowBorder);
                float3 color=float3(.025,.07,.08);
                color=lerp(color,_Tint.rgb,ring);
                color=lerp(color,float3(1,1,1),max(core,arrow));
                #ifdef UNITY_UI_CLIP_RECT
                alpha*=UnityGet2DClipping(i.world.xy,_ClipRect);
                #endif
                return fixed4(color*i.color.rgb,alpha*i.color.a);
            }
            ENDCG
        }
    }
}
