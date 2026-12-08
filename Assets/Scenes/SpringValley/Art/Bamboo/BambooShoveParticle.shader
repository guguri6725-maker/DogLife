Shader "DogLife/Spring Valley/Bamboo Shove Particle"
{
    Properties
    {
        _Tint("Tint", Color) = (1,1,1,1)
        _Strength("Strength", Range(0,1)) = 1
        _Shape("Dust 0 Leaf 1 Wind 2 Chip 3", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; UNITY_FOG_COORDS(1) };
            fixed4 _Tint;
            float _Strength, _Shape;
            float noise(float2 p)
            {
                float2 a=floor(p), f=frac(p); f=f*f*(3-2*f);
                float4 h=frac(sin(float4(dot(a,float2(127.1,311.7)),dot(a+float2(1,0),float2(127.1,311.7)),
                    dot(a+float2(0,1),float2(127.1,311.7)),dot(a+1,float2(127.1,311.7))))*43758.5453);
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color*_Tint;
                UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float2 p=i.uv*2-1;
                float alpha=saturate(1-dot(p,p));
                // 입자 표면의 무늬를 고정해 카메라가 움직여도 흙먼지가 깜빡이지 않습니다.
                float grain=noise(i.uv*7)*.65+noise(i.uv*17)*.35;
                alpha=alpha*alpha*smoothstep(.12,.7,grain);
                // 잎은 긴 마름모 윤곽과 가는 잎맥, 바람은 가장자리가 흐린 짧은 띠입니다.
                if(_Shape>.5 && _Shape<1.5)
                {
                    p.x+=sin(p.y*2.5)*.1;
                    float contour=abs(p.x)*2.1+pow(abs(p.y),1.7);
                    alpha=1-smoothstep(.82,1,contour);
                    i.color.rgb*=lerp(.72,1.15,saturate(p.x*.5+.5));
                    i.color.rgb+=.08*(1-smoothstep(.015,.055,abs(p.x)));
                }
                else if(_Shape>2.5)
                {
                    alpha=1-smoothstep(.68,.86,max(abs(p.x)*.9+abs(p.y)*.55,abs(p.y)));
                    i.color.rgb*=.7+grain*.5;
                }
                else if(_Shape>1.5) alpha=pow(saturate(1-abs(p.y)),2)*pow(saturate(1-p.x*p.x),.7);
                i.color.a*=alpha*_Strength;
                UNITY_APPLY_FOG(i.fogCoord,i.color);
                return i.color;
            }
            ENDCG
        }
    }
}
