Shader "DogLife/Spring Valley/Highlands"
{
    Properties
    {
        _MainTex ("Granite", 2D) = "gray" {}
        _Color ("Stone tint", Color) = (.52,.59,.59,1)
        _Heather ("Lower slopes", Color) = (.27,.33,.27,1)
        _Treeline ("Treeline height", Float) = 108
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _Color, _Heather;
        half _Treeline;
        struct Input { float3 worldPos; float3 worldNormal; };
        float hash2(float2 p) {float3 q=frac(p.xyx*.1031);q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
        float noise2(float2 p) {float2 a=floor(p),f=frac(p);f=f*f*(3.-2.*f);return lerp(lerp(hash2(a),hash2(a+float2(1,0)),f.x),lerp(hash2(a+float2(0,1)),hash2(a+1),f.x),f.y);}
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            float3 p=i.worldPos;
            half3 n=normalize(i.worldNormal);
            half3 w=abs(n);w*=w;w/=max(.001,w.x+w.y+w.z);
            fixed3 stone=tex2D(_MainTex,p.zy*.057).rgb*w.x+tex2D(_MainTex,p.xz*.057).rgb*w.y+tex2D(_MainTex,p.xy*.057).rgb*w.z;
            float ridge=.68*noise2(p.xz*.021+p.y*.009)+.32*noise2(p.xz*.083);
            float turf=smoothstep(.30,.78,n.y+.35*(ridge-.5)) * (1.-smoothstep(_Treeline-42.,_Treeline+30.,p.y+23.*ridge));
            float stratum=smoothstep(.68,.91,noise2(float2((p.x+p.z)*.019,p.y*.19)+ridge));
            o.Albedo=lerp(_Color.rgb*(.63+.65*stone+.18*ridge-.10*stratum),_Heather.rgb*(.72+.38*ridge+.23*stone),turf*.93);
            o.Metallic=0; o.Smoothness=.045; o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
