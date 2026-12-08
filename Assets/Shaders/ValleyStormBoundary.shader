Shader "Valley/Storm/Boundary"
{
    Properties
    {
        _Tint ("Storm tint", Color) = (.90,.065,.10,1)
        _FlowTime ("Flow time", Float) = 0
        _Strength ("Visibility", Range(0,1)) = 1
        _WallHeight ("Wall height", Float) = 95
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; float4 screen:TEXCOORD2; };
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _Tint; float _FlowTime, _Strength, _WallHeight;

            float Hash(float3 p)
            {
                p=frac(p*.1031); p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float Noise(float3 p)
            {
                float3 cell=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(lerp(Hash(cell),Hash(cell+float3(1,0,0)),f.x),
                                 lerp(Hash(cell+float3(0,1,0)),Hash(cell+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(Hash(cell+float3(0,0,1)),Hash(cell+float3(1,0,1)),f.x),
                                 lerp(Hash(cell+float3(0,1,1)),Hash(cell+float3(1,1,1)),f.x),f.y),f.z);
            }
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.screen=ComputeScreenPos(o.pos); COMPUTE_EYEDEPTH(o.screen.z); return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // 월드 좌표의 겹친 안개가 흐르므로 원의 이음새나 반복 줄무늬가 드러나지 않습니다.
                float t=_FlowTime;
                float3 p=i.world*float3(.09,.11,.09)+float3(t*.018,-t*.085,-t*.012);
                float broad=Noise(p);
                float detail=Noise(p*2.17+float3(8.3,-t*.035,3.7)+broad*.65);
                float wisps=Noise(i.world*float3(.28,.055,.28)+float3(broad*1.4,-t*.12,detail*1.4));
                float density=broad*.64+detail*.36;
                float strands=smoothstep(.40,.75,wisps)*smoothstep(.18,.64,density);
                float filaments=pow(saturate(1-abs(wisps-.53)*22),2)*smoothstep(.38,.70,detail);
                float height=max(0,i.uv.y)*_WallHeight;
                float upperFade=pow(saturate(1-i.uv.y),1.35)*(1-smoothstep(.72,1,i.uv.y));
                // 얇은 바닥빛과 넓은 잔광을 분리하고, 지형과 겹치는 면은 깊이 차이로 부드럽게 섞습니다.
                float foot=exp(-height*1.5), groundHaze=exp(-height*.28);
                float sceneDepth=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)));
                float softContact=saturate((sceneDepth-i.screen.z)/.65);
                float nearFade=smoothstep(.12,1.15,distance(_WorldSpaceCameraPos,i.world));
                float alpha=((.025+smoothstep(.25,.75,density)*.18+strands*.25+filaments*.32)*upperFade
                    +groundHaze*(.045+detail*.035)+foot*.30)*softContact*nearFade;
                float3 color=_Tint.rgb*lerp(.68,1.07,density);
                color=lerp(color,float3(1,.28,.17),saturate(foot*.72+strands*.50+filaments));
                return fixed4(color,saturate(alpha*_Tint.a*_Strength));
            }
            ENDCG
        }
    }
}
