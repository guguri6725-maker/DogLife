Shader "DogLife/Spring Valley/Bank Water"
{
    Properties
    {
        _Waves ("Capillary wave normals", 2D) = "gray" {}
        _Bank ("West bank reflection", Cube) = "" {}
        _Gorge ("Ravine reflection", Cube) = "" {}
        _Scatter ("Water scattering", Color) = (.075,.235,.205,1)
        _Absorb ("Extinction per metre", Vector) = (.98,.46,.34,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
        GrabPass { "_ValleyOpaqueScene" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            sampler2D _Waves, _ValleyOpaqueScene;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            samplerCUBE _Bank, _Gorge;
            float4 _Scatter, _Absorb;
            struct app { float4 vertex:POSITION;float3 normal:NORMAL;float4 data:TEXCOORD0;float2 depth:TEXCOORD1;float4 color:COLOR; };
            struct vout { float4 pos:SV_POSITION;float3 world:TEXCOORD0;float4 data:TEXCOORD1;float4 screen:TEXCOORD2;float4 grab:TEXCOORD3;float depth:TEXCOORD4;float alpha:COLOR;float3 normal:TEXCOORD7;SHADOW_COORDS(5) UNITY_FOG_COORDS(6) };
            vout vert(app v)
            {
                vout o;o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.pos=UnityObjectToClipPos(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal);o.data=v.data;o.depth=v.depth.x;o.alpha=v.color.a;o.screen=ComputeScreenPos(o.pos);o.grab=ComputeGrabScreenPos(o.pos);
                TRANSFER_SHADOW(o);UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float2 flowing(float2 pos,float2 flow,float t,float scale)
            {
                float a=frac(t),b=frac(t+.5);float blend=abs(2*a-1);
                float2 u=tex2D(_Waves,(pos-flow*(a-.5)*1.3)*scale).rg;
                float2 v=tex2D(_Waves,(pos-flow*(b-.5)*1.3)*scale).rg;
                return (lerp(u,v,blend)*2.-1.);
            }
            float3 localReflection(float3 world,float3 dir,float3 sky)
            {
                float3 origin=world+float3(0,.12,0);float travel=.5;
                [unroll] for(int j=0;j<10;j++){
                    travel=travel*1.39+.23;float3 sampleWorld=origin+dir*travel;
                    float4 clip=UnityWorldToClipPos(sampleWorld);if(clip.w<=0)break;
                    float4 screen=ComputeScreenPos(clip);float2 uv=screen.xy/screen.w;
                    if(any(uv<.008)||any(uv>.992))break;
                    float scene=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,uv));
                    float delta=-UnityWorldToViewPos(sampleWorld).z-scene;
                    if(delta>0&&delta<.34+travel*.042 && scene>0.1){
                        float4 gr=ComputeGrabScreenPos(clip);
                        float edge=saturate(13.*min(min(uv.x,uv.y),min(1.-uv.x,1.-uv.y)));
                        return lerp(sky,tex2D(_ValleyOpaqueScene,gr.xy/gr.w).rgb,edge*.68);
                    }
                }return sky;
            }
            fixed4 frag(vout i):SV_Target
            {
                // 경사면에서도 실제 표면 방향을 따라 같은 크기의 물결을 표시합니다.
                float3 baseNormal=normalize(i.normal);
                float2 p=float2(i.world.x,i.world.z+i.world.y*(1-abs(baseNormal.y)));float2 flow=i.data.xy;float speed=lerp(.56,.29,i.data.z);
                float t=_Time.y*speed;float depth=max(0.,i.depth);
                float2 broad=flowing(p,flow,t*.43,.115);
                float2 rot=float2(p.x*.75+p.y*.66,-p.x*.66+p.y*.75);
                float2 secondary=flowing(rot,float2(.71,-.48)+flow*.28,t*.76,.235);
                float2 fine=flowing(p+float2(11,7),flow+float2(-.24,.15),t,.54);
                float2 slope=(broad*.27+secondary*.13+fine*.075)*lerp(.62,1.18,saturate(i.data.w+depth*.38));
                float3 tangent=normalize(cross(baseNormal,float3(0,0,1))+float3(.0001,0,0));
                float3 bitangent=normalize(cross(tangent,baseNormal));
                float3 n=normalize(baseNormal+tangent*slope.x+bitangent*slope.y),V=normalize(_WorldSpaceCameraPos-i.world);
                float ndv=saturate(dot(n,V));float3 refl=reflect(-V,n);
                float3 sky=lerp(texCUBEbias(_Bank,float4(refl,1.2)).rgb,texCUBEbias(_Gorge,float4(refl,1.25)).rgb,i.data.z);
                // 화면 가장자리의 반복 반사 대신 안정적인 환경 반사를 사용합니다.
                float2 su=i.screen.xy/i.screen.w,gu=i.grab.xy/i.grab.w;
                float2 offset=slope*(.006*saturate(depth))*min(1.,9./max(i.screen.w,1.));
                float geometric=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,su+offset))-i.screen.w;
                if(geometric<0)offset=0;
                float actual=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,su))-i.screen.w;
                float thick=depth/max(.45,abs(dot(baseNormal,V)));if(actual>.006)thick=min(thick,actual);
                float3 bed=tex2D(_ValleyOpaqueScene,gu+offset).rgb;
                float3 trans=exp(-min(8.,thick)*_Absorb.rgb);float shadow=SHADOW_ATTENUATION(i);
                float3 lit=_Scatter.rgb*lerp(.67,1.08,shadow);
                float3 col=bed*trans+lit*(1.-trans);
                float fres=.025+.91*pow(1.-ndv,4.65);col=lerp(col,sky,fres);
                float3 L=normalize(_WorldSpaceLightPos0.xyz),H=normalize(L+V);
                float glint=pow(saturate(dot(n,H)),180.)*.64+pow(saturate(dot(n,H)),1100.)*1.7;
                col+=_LightColor0.rgb*glint*shadow*(.23+.77*fres);
                float eddy=smoothstep(.015,.38,broad.x+secondary.y*.75+fine.x*.62);
                float shallow=1.-smoothstep(.015,.18,depth);
                float flecks=saturate((i.data.w*.83+shallow*.18)*eddy)*smoothstep(-.12,.45,fine.y+secondary.x);
                col=lerp(col,float3(.79,.855,.825),flecks*.82);
                // 수심이 없는 가장자리는 투명하게 이어져 물판의 테두리가 뜨지 않습니다.
                // 실제 지형 깊이로 가장자리를 처리하여 격자와 벽 사이 틈을 숨깁니다.
                float contact=smoothstep(0.,.28,max(0.,actual));
                fixed4 o=fixed4(col,saturate(.22+depth*12)*contact*i.alpha);UNITY_APPLY_FOG(i.fogCoord,o);return o;
            }
            ENDCG
        }
    }
}

