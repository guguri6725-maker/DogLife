Shader "SpringValley/Heavy Attack Wake"
{
    Properties { _Gain("Brightness", Float)=2.2 }
    SubShader
    {
        Tags { "Queue"="Transparent+16" "RenderType"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Gain;
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            float4 frag(v2f i):SV_Target
            {
                // 넓은 잔광 속에 뜨거운 중심선, 찢긴 불꽃 결, 바깥 충격선을 겹칩니다.
                float x=i.uv.x, y=abs(i.uv.y-.5)*2;
                float strands=sin(x*64+y*19-_Time.y*22)*sin(x*31-y*12)*.5+.5;
                float core=exp(-y*y*58);
                float curtain=pow(saturate(1-y),1.8)*(.15+.4*strands);
                float crest=exp(-pow((y-.66-.025*sin(x*43))*39,2))*.52;
                float edge=exp(-pow((y-.89-.018*sin(x*77))*48,2))*.2;
                float fade=smoothstep(0,.025,x)*pow(saturate(1-x),.7);
                float3 color=lerp(float3(1,.25,.035),float3(1,.88,.48),saturate(1-y*1.6));
                color=lerp(color,float3(1,.97,.83),saturate(core+crest));
                return float4(color*i.color.rgb*_Gain,(core*.72+curtain+crest+edge)*fade*i.color.a);
            }
            ENDCG
        }
    }
}
