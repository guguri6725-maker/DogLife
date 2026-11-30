Shader "DogLife/Spring Valley/Spirit ground pulse"
{
    Properties { _Progress ("Pulse progress", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent+6" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float _Progress;
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            v2f vert(appdata_base v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord; UNITY_TRANSFER_FOG(o,o.pos); return o; }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p)
            {
                float2 c=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash(c),hash(c+float2(1,0)),f.x),lerp(hash(c+float2(0,1)),hash(c+1),f.x),f.y);
            }
            half4 frag(v2f i):SV_Target
            {
                float2 p=(i.uv-.5)*2;
                float r=length(p), t=_Progress;
                // 검격처럼 얇은 밝은 외곽과 불규칙한 안쪽 잔광으로 퍼집니다.
                float n=noise(p*13+float2(t*2,-t));
                float radius=lerp(.10,.88,1-pow(1-t,2));
                float d=radius-r+(n-.5)*.055;
                float edge=exp2(-abs(d)*95);
                float wake=smoothstep(-.015,.015,d)*(1-smoothstep(.015,.19,d));
                float erosion=smoothstep(.20+t*.42,.57+t*.35,n);
                float alpha=(edge*.84+wake*.58*erosion)*(1-smoothstep(.40,1,t));
                float echo=exp2(-abs(r-radius*.77+(n-.5)*.035)*115)*.22*(1-t);
                float core=exp2(-r*r*170)*(1-smoothstep(0,.25,t));
                alpha=saturate(alpha+echo+core*.65)*(1-smoothstep(.92,1,r));
                float3 colour=lerp(float3(.95,.47,.19),float3(1.12,.91,.63),saturate(edge+core));
                half4 col=half4(colour,alpha);
                UNITY_APPLY_FOG(i.fogCoord,col); return col;
            }
            ENDCG
        }
    }
}
