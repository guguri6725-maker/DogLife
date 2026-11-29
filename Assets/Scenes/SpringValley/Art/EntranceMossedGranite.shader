Shader "DogLife/Spring Valley/Entrance Mossed Granite"
{
    Properties
    {
        _MainTex ("Granite grain", 2D) = "white" {}
        _Loam ("Organic grain", 2D) = "gray" {}
        _Stone ("Stone tint", Color) = (0.75,0.73,0.69,1)
        _Moss ("Moss tint", Color) = (0.36,0.395,0.255,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _Loam;
        fixed4 _Stone, _Moss;
        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
            float3 worldNormal;
        };
        float hash2(float2 p)
        {
            float3 q = frac(float3(p.xyx) * 0.1031);
            q += dot(q, q.yzx + 33.33);
            return frac((q.x + q.y) * q.z);
        }
        float patchNoise(float2 p)
        {
            float2 cell = floor(p), w = frac(p);
            w = w * w * (3.0 - 2.0 * w);
            return lerp(lerp(hash2(cell), hash2(cell + float2(1,0)), w.x),
                        lerp(hash2(cell + float2(0,1)), hash2(cell + 1), w.x), w.y);
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 p = i.worldPos.xz + float2(0.31,0.48) * i.worldPos.y;
            half3 granite = tex2D(_MainTex, i.uv_MainTex).rgb * _Stone.rgb;
            half grit = dot(tex2D(_Loam, p * 1.7).rgb, half3(0.30,0.56,0.14));
            float broad = patchNoise(p * 1.8);
            float broken = patchNoise(p * 6.3);
            float slope = saturate(normalize(i.worldNormal).y);
            float cover = smoothstep(0.51, 0.82, .47 * broad + .23 * broken + .33 * slope + .15 * grit);
            half3 growth = _Moss.rgb * (.52 + .92 * grit + .29 * broken);
            o.Albedo = lerp(granite, growth, cover * .82);
            o.Metallic = 0;
            o.Smoothness = lerp(.12, .055, cover);
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
