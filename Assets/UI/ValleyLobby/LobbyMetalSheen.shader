Shader "Valley/UI/Lobby Metal Sheen"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _SheenColor ("Metal reflection", Color) = (1, .84, .57, 1)
        _SheenStrength ("Reflection strength", Range(0, 1)) = .48
        _PointerStrength ("Pointer reflection", Range(0, 1)) = .18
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

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 state : TEXCOORD1;
                float4 local : TEXCOORD2;
                fixed4 color : COLOR;
            };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 state : TEXCOORD1;
                float4 local : TEXCOORD2;
                float2 position : TEXCOORD3;
                fixed4 color : COLOR;
            };
            sampler2D _MainTex;
            fixed4 _TextureSampleAdd, _SheenColor;
            float4 _ClipRect;
            float _SheenStrength, _PointerStrength;

            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.position = input.vertex.xy;
                output.uv = input.uv;
                output.state = input.state;
                output.local = input.local;
                output.color = input.color;
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                fixed4 source = tex2D(_MainTex, input.uv) + _TextureSampleAdd;
                fixed4 color = source * input.color;
                // 원본의 밝은 금속 무늬만 반사시켜 가죽이나 투명 여백이 번쩍이지 않게 합니다.
                float luminance = dot(source.rgb, float3(.2126, .7152, .0722));
                float metal = smoothstep(.08, .42, luminance);
                float shadowMask = smoothstep(.08, .5, max(input.color.r, max(input.color.g, input.color.b)));
                float2 uv = input.local.xy;
                float sweepCenter = lerp(-.3, 1.3, input.state.y);
                float distanceToSweep = (uv.x + (uv.y - .5) * .16 - sweepCenter) / .15;
                float sweep = exp2(-distanceToSweep * distanceToSweep * 2);
                sweep *= smoothstep(0, .12, input.state.y) * (1 - smoothstep(.85, 1, input.state.y));
                float2 pointerDelta = (uv - float2(input.state.w, input.local.z)) * float2(min(input.local.w, 4), 1);
                float pointerLight = exp2(-dot(pointerDelta, pointerDelta) * 2.4);
                float reflection = (.045 + sweep * _SheenStrength + pointerLight * _PointerStrength)
                    * metal * shadowMask * input.state.x * (1 - input.state.z * .65);
                color.rgb += _SheenColor.rgb * reflection;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(input.position, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - .001);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
