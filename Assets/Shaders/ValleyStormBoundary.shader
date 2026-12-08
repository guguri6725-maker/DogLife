Shader "Valley/Storm/Boundary"
{
    Properties
    {
        _Tint ("Storm tint", Color) = (.37,.40,.88,1)
        _FlowTime ("Flow time", Float) = 0
        _Strength ("Visibility", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; };
            float4 _Tint; float _FlowTime, _Strength;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.world=mul(unity_ObjectToWorld,v.vertex).xyz; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 지면은 선명하게 남기고 위로 갈수록 흐릿해지는 파동 장막입니다.
                float fade=pow(saturate(1-i.uv.y),1.6);
                float wave=sin(i.world.x*.16+i.world.z*.23+i.world.y*.12-_FlowTime*.8);
                float threads=pow(saturate(sin((i.world.x+i.world.z)*.48+wave*.8-_FlowTime*.22)),14);
                float ripple=pow(saturate(sin(i.uv.y*65-_FlowTime*1.6+wave)),12);
                float edge=exp(-i.uv.y*180);
                float alpha=(.14+threads*.16+ripple*.055)*fade+edge*.7;
                float3 color=lerp(_Tint.rgb,float3(.65,.84,1),saturate(edge*.9+threads*.55));
                return fixed4(color, saturate(alpha*_Strength));
            }
            ENDCG
        }
    }
}
