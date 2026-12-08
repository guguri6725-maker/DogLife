Shader "DogLife/Synth Weapon Aura"
{
    Properties
    {
        [HDR] _AuraColor("Aura", Color) = (0.1,0.55,1.5,1)
        _Thickness("Shell thickness", Range(0,0.08)) = 0.012
        _SwordEnhancement("Sword enhancement", Range(0,1)) = 0
        [HDR] _SwordEnhancementColor("Enhancement color", Color) = (1.5,.72,.15,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _AuraColor;
            float _Thickness;
            float _SwordEnhancement;
            float4 _SwordEnhancementColor;
            struct v2f { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float3 local:TEXCOORD2; };
            v2f vert(appdata_base v)
            {
                v2f o;
                // 원본 표면을 조금 감싸는 껍질에 흐르는 빛을 표시합니다.
                v.vertex.xyz += v.normal * (_Thickness + _SwordEnhancement * .018);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.local=v.vertex.xyz;
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float rim=pow(1-saturate(abs(dot(normalize(i.normal),normalize(_WorldSpaceCameraPos-i.world)))),1.8);
                float flow=0.5+0.5*sin(i.local.y*32+i.local.x*17-_Time.y*4);
                float filaments=pow(flow,9)*0.28;
                float pulse=0.8+0.2*sin(_Time.y*2.2);
                // 강화 중에는 검의 윤곽을 감싸는 금빛 흐름을 더하고, 평상시 셰이딩은 보존합니다.
                float spiral=pow(saturate(.5+.5*sin(i.local.y*24+sin(i.local.x*18)*1.5-_Time.y*9)),5);
                float enhanced=(rim*.85+spiral*.5+.12)*_SwordEnhancement;
                float3 color=lerp(_AuraColor.rgb,_SwordEnhancementColor.rgb,saturate(_SwordEnhancement*.9));
                return float4(color, saturate((rim*0.7+filaments)*pulse+enhanced)*_AuraColor.a);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _SwordEnhancement;
            float4 _SwordEnhancementColor, _AuraColor;
            struct v2f { float4 pos:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float3 local:TEXCOORD2; };
            v2f vert(appdata_base v)
            {
                v2f o;
                // 넓고 옅은 바깥층이 칼 표면에서 떠오르는 오라의 두께를 만듭니다.
                v.vertex.xyz+=v.normal*(.012+.035*_SwordEnhancement);
                o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(v.normal);o.local=v.vertex.xyz;return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float edge=pow(1-saturate(abs(dot(normalize(i.normal),normalize(_WorldSpaceCameraPos-i.world)))),2.5);
                float flow=.5+.5*sin(i.local.y*18-_Time.y*7+sin(i.local.x*14));
                return float4(_SwordEnhancementColor.rgb,edge*(.1+flow*.2)*_SwordEnhancement*_AuraColor.a);
            }
            ENDCG
        }
    }
}
