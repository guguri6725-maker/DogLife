Shader "DogLife/Valley Fury Energy"
{
    Properties
    {
        _Strength("Visibility", Range(0,1)) = 0
        _Charge("Stored anger", Range(0,1)) = 0
        _FlowAge("Flow age", Float) = 0
        _Pulse("Hit pulse", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Strength, _Charge, _FlowAge, _Pulse;
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 빛의 덩어리가 항상 막(0)에서 무기(1) 쪽으로 흐릅니다.
                float edge=pow(saturate(1-abs(i.uv.y*2-1)),2);
                float tip=smoothstep(0,.08,i.uv.x)*(1-smoothstep(.88,1,i.uv.x));
                float packet=exp(-pow((frac(i.uv.x*2.1-_FlowAge*2.6)-.5)*6,2));
                float core=pow(edge,4);
                float3 tint=lerp(float3(1,.47,.17),float3(1,.10,.035),_Charge);
                float3 color=lerp(tint,float3(1,.83,.48),core*packet*.75);
                float alpha=edge*tip*(.15+packet*(.55+_Pulse*.3))*_Strength;
                return float4(color*alpha*(1+core*.7),saturate(alpha));
            }
            ENDCG
        }
    }
}
