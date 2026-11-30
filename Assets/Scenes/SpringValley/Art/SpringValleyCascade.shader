Shader "DogLife/Spring Valley/Cascade"
{
    Properties { _Waves ("Water detail",2D)="gray" {} }
    SubShader
    {
        Tags { "Queue"="Transparent-8" "RenderType"="Transparent" }
        GrabPass { "_ValleyOpaqueScene" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _ValleyOpaqueScene, _Waves;
            struct app { float4 vertex:POSITION;float4 flow:TEXCOORD0;float2 energy:TEXCOORD1; };
            struct vout { float4 pos:SV_POSITION;float4 flow:TEXCOORD0;float2 energy:TEXCOORD1;float4 grab:TEXCOORD2;UNITY_FOG_COORDS(3) };
            vout vert(app v){vout o;o.pos=UnityObjectToClipPos(v.vertex);o.grab=ComputeGrabScreenPos(o.pos);o.flow=v.flow;o.energy=v.energy;UNITY_TRANSFER_FOG(o,o.pos);return o;}
            float hash(float2 p){float3 h=frac(float3(p.xyx)*.1031);h+=dot(h,h.yzx+33.33);return frac((h.x+h.y)*h.z);}
            float noise(float2 p){float2 f=frac(p);float2 u=f*f*(3-2*f);float2 q=floor(p);return lerp(lerp(hash(q),hash(q+float2(1,0)),u.x),lerp(hash(q+float2(0,1)),hash(q+1),u.x),u.y);}
            float fbm(float2 p){return .55*noise(p)+.30*noise(p*2.04+11.6)+.15*noise(p*4.13-17.7);}
            fixed4 frag(vout i):SV_Target {
                float x=i.flow.x,y=i.flow.y,t=_Time.y;
                float steep=saturate(i.energy.x),impact=i.energy.y;
                float bend=fbm(float2(x*.36,y*.24-t*.86))-.5;
                float ribbon=fbm(float2(x*.75+bend*1.8,y*.26-t*1.4));
                float rill=fbm(float2(x*2.95+bend*3.1,y*.68-t*3.4));
                float grain=noise(float2(x*11.+ribbon*3,y*2.2-t*8.));
                float churn=fbm(float2(x*1.1+bend,y*1.0-t*2.15));
                float air=smoothstep(.27,.75,.44*ribbon+.38*rill+.18*grain+(steep-.4)*.16);
                float rim=saturate(1.-min(i.flow.z,1.-i.flow.z)*10.);
                float froth=saturate(air*(.24+.68*steep)+impact*(.32+.6*churn)+rim*air*.16);
                float2 wave=tex2D(_Waves,float2(x*.12,y*.11-t*.20)).rg-.5;
                float3 behind=tex2D(_ValleyOpaqueScene,i.grab.xy/i.grab.w+wave*.008).rgb;
                float3 clear=lerp(behind,float3(.16,.32,.32),.44+.19*steep);
                clear+=float3(.06,.08,.075)*rill;
                float3 whites=lerp(float3(.55,.67,.68),float3(.96,.985,.97),.27+.55*churn+.18*grain);
                float3 col=lerp(clear,whites,saturate(froth*1.22));
                col+=.10*smoothstep(.70,.88,rill)*steep;
                float edge=smoothstep(0,.047,min(i.flow.z,1.-i.flow.z)+.037*(churn-.5));
                float alpha=edge*lerp(.69,.985,saturate(froth+.24))*i.flow.w;
                fixed4 outColor=fixed4(col,alpha);UNITY_APPLY_FOG(i.fogCoord,outColor);return outColor;
            }
            ENDCG
        }
    }
}