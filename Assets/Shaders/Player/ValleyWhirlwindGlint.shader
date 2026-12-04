Shader "DogLife/Valley Whirlwind Glint"
{
    Properties
    {
        _Color("Light", Color) = (1,.86,.55,1)
        _Strength("Strength", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+16" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color; float _Strength;
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            v2f vert(appdata_base v)
            { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord.xy; return o; }
            fixed4 frag(v2f i):SV_Target
            {
                // 텍스처 없이 작은 별빛과 부드러운 중심광을 만듭니다.
                float2 p=(i.uv-.5)*2;
                float core=exp(-dot(p,p)*27);
                float star=exp(-abs(p.x)*42-abs(p.y)*3.8)+exp(-abs(p.y)*42-abs(p.x)*3.8);
                float edge=smoothstep(1,.65,length(p));
                float light=saturate(core+star*.65)*edge;
                return float4(lerp(_Color.rgb,float3(1,.98,.9),core)*1.7,light*_Strength*_Color.a);
            }
            ENDCG
        }
    }
}
