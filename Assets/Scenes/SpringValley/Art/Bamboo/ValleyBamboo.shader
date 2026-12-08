Shader "DogLife/Spring Valley/Bamboo"
{
    Properties
    {
        _Color ("Bamboo green", Color) = (.22,.36,.085,1)
        _NodeColor ("Raised nodes", Color) = (.54,.59,.24,1)
        _MainTex ("VARCO base color", 2D) = "white" {}
        _BumpMap ("VARCO normal", 2D) = "bump" {}
        _UseTexture ("Use imported texture", Float) = 0
        _GhostTint ("Preview tint", Color) = (.5,1,.71,1)
        _Preview ("Ghost", Float) = 0
        _Alpha ("Opacity", Range(0,1)) = 1
        _Damage ("Cracks", Range(0,1)) = 0
        _Hit ("Hit flash", Float) = 0
        _ZWrite ("Write depth", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" "PassFlags"="OnlyDirectional" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_ZWrite]
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            float4 _Color, _NodeColor, _GhostTint;
            sampler2D _MainTex, _BumpMap;
            float _Preview, _Alpha, _Damage, _Hit, _UseTexture;
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 normal:TEXCOORD1; float3 world:TEXCOORD2; UNITY_FOG_COORDS(3) float4 tangent:TEXCOORD4; float cut:TEXCOORD5; };
            v2f vert(appdata_full v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord;
                o.normal=UnityObjectToWorldNormal(v.normal); o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.tangent=float4(UnityObjectToWorldDir(v.tangent.xyz),v.tangent.w*unity_WorldTransformParams.w);
                o.cut=v.texcoord1.x;
                UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float3 n=normalize(i.normal), view=normalize(_WorldSpaceCameraPos-i.world);
                // 원본 색과 노멀을 유지하고, 분리한 절단면은 속살 색으로 드러냅니다.
                float cut=saturate(i.cut)*_UseTexture;
                float3 t=normalize(i.tangent.xyz), b=cross(n,t)*i.tangent.w;
                float3 detail=UnpackNormal(tex2D(_BumpMap,i.uv));
                n=normalize(lerp(n,normalize(t*detail.x+b*detail.y+n*detail.z),_UseTexture*(1-cut)*.65));
                // 세로 섬유와 굵은 마디를 그려 단순한 메시에도 대나무 표면을 표현합니다.
                float band=abs(frac(i.uv.y*2.0+.04)-.5);
                float node=1-smoothstep(.018,.048,band);
                float seam=1-smoothstep(.005,.014,abs(band-.045));
                float grain=sin(i.uv.x*360+i.uv.y*3)*.025+sin(i.uv.x*91)*.045;
                float3 coat=lerp(_Color.rgb*(.9+grain+i.uv.y*.18),_NodeColor.rgb,node*.9)*(1-seam*.35);
                coat=lerp(coat,tex2D(_MainTex,i.uv).rgb,_UseTexture);
                coat=lerp(coat,float3(.66,.49,.25)*(1+grain),cut);
                float crack=step(.89,sin(i.uv.x*77+sin(i.uv.y*21)*.4))*step(.62,sin(i.uv.y*14+i.uv.x*13));
                coat*=1-crack*_Damage*.7;
                float diffuse=saturate(dot(n,normalize(_WorldSpaceLightPos0.xyz)));
                float3 lit=coat*(.45+_LightColor0.rgb*diffuse*.9);
                lit+=pow(saturate(dot(n,normalize(view+normalize(_WorldSpaceLightPos0.xyz)))),36)*.12;
                float rim=pow(1-saturate(dot(n,view)),2.5);
                lit=lerp(lit,_GhostTint.rgb*(.6+rim*.65),_Preview);
                lit+=_Hit*.35;
                fixed4 c=fixed4(lit,_Alpha*lerp(1,.7+rim*.3,_Preview));
                UNITY_APPLY_FOG(i.fogCoord,c); return c;
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
