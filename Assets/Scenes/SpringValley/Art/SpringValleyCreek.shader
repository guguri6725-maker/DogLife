Shader "DogLife/Spring Valley/Flowing Creek"
{
    Properties
    {
        _Deep ("Channel", Color) = (.12,.32,.32,1)
        _Shallow ("Shoal", Color) = (.34,.49,.43,1)
        _Sky ("Reflected sky", Color) = (.57,.72,.78,1)
        _Foam ("Broken water", Color) = (.78,.85,.78,1)
        _Fall ("Chute aeration", Range(0,1)) = 0
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; UNITY_FOG_COORDS(2) };
            fixed4 _Deep,_Shallow,_Sky,_Foam;
            half _Fall;
            Varyings vert(appdata_base v)
            {
                Varyings o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord.xy;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz; UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            float hash21(float2 p) { float3 q=frac(p.xyx*.1031); q+=dot(q,q.yzx+33.33); return frac((q.x+q.y)*q.z); }
            float noise(float2 p) { float2 i=floor(p), f=frac(p); f=f*f*(3.-2.*f); return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y); }
            fixed4 frag(Varyings i):SV_Target
            {
                float x=i.uv.x, y=i.uv.y/1.52, t=_Time.y;
                float bank=saturate(2.*min(y,1.-y));
                float2 flow=float2(x*.90-t*.28,y*4.);
                float current=noise(flow), crosswave=noise(flow*float2(3.8,2.)+float2(-t*.34,t*.07));
                float depth=smoothstep(.02,.90,bank+.18*(current-.5));
                float wave=sin(x*32.-t*4.8+8.*current+crosswave*2.);
                float fine=sin(x*73.-t*6.1+y*22.+9.*crosswave);
                float3 n=normalize(float3(.075*wave+.028*fine,1.,.095*(crosswave-.5)));
                float3 eye=normalize(_WorldSpaceCameraPos-i.world);
                float fres=pow(1.-saturate(dot(n,eye)),2.7);
                fixed3 col=lerp(_Shallow.rgb,_Deep.rgb,depth)*(.88+.19*current+.10*crosswave);
                col=lerp(col,_Sky.rgb,.09+.51*fres);
                float riffle=smoothstep(.52,.77,noise(float2(x*.78+4.,y*3.2))) * smoothstep(.48,.74,crosswave);
                float crest=smoothstep(.80,.98,wave*.74+.26*fine);
                col=lerp(col,_Foam.rgb,riffle*crest*.76);
                float lane=noise(float2(y*22.+1.4*noise(float2(x*.6,y*4.)),x*.58-t*.75));
                float threads=noise(float2(y*74.+2.*lane,x*1.9-t*2.1));
                float air=smoothstep(.32,.82,.63*lane+.37*threads);
                col=lerp(col,lerp(col*.82,_Foam.rgb,.17+.83*air),_Fall);
                fixed4 o=fixed4(col,lerp(.55,.93,depth)*smoothstep(-.015,.08,bank));
                UNITY_APPLY_FOG(i.fogCoord,o);return o;
            }
            ENDCG
        }
    }
}
