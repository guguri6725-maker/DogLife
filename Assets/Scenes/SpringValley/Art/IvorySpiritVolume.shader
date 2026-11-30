Shader "DogLife/Spring Valley/Ivory Spirit Volume"
{
    Properties
    {
        [NoScaleOffset] _Field ("Vapour, folds, core and sparks", 3D) = "" {}
        _Mist ("Outer amber", Color) = (.77,.48,.23,1)
        _Fold ("Lit folds", Color) = (1,.83,.57,1)
        _Core ("Ivory light", Color) = (1,.979,.875,1)
        _Density ("Vapour density", Range(6,30)) = 17
        _Opacity ("Visibility", Range(0,1)) = 1
        _Charge ("Attack charge", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            sampler3D _Field;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            half4 _Mist, _Fold, _Core;
            float _Density, _Opacity, _Charge;

            struct interpolator
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 screen : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            interpolator vert(float4 position : POSITION)
            {
                interpolator o;
                o.position = UnityObjectToClipPos(position);
                o.world = mul(unity_ObjectToWorld, position).xyz;
                o.screen = ComputeScreenPos(o.position);
                UNITY_TRANSFER_FOG(o,o.position);
                return o;
            }

            float opaqueEyeDepth(float2 uv)
            {
                float raw = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv);
                if (unity_OrthoParams.w < .5) return LinearEyeDepth(raw);
                #if defined(UNITY_REVERSED_Z)
                    raw = 1 - raw;
                #endif
                return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
            }

            half4 frag(interpolator i) : SV_Target
            {
                float3 cameraForward = -UNITY_MATRIX_V[2].xyz;
                float3 fromCamera = i.world - _WorldSpaceCameraPos;
                float3 ray = normalize(lerp(fromCamera, cameraForward, unity_OrthoParams.w));
                float3 origin = lerp(_WorldSpaceCameraPos, i.world - cameraForward * dot(fromCamera,cameraForward), unity_OrthoParams.w);
                float3 ro = mul(unity_WorldToObject, float4(origin,1)).xyz;
                float3 rd = mul((float3x3)unity_WorldToObject, ray);
                float3 inverse = lerp(-1.0,1.0,step(0.0,rd)) / max(abs(rd), .00001);
                float3 a = (-.5-ro)*inverse, b = (.5-ro)*inverse;
                float3 lo = min(a,b), hi = max(a,b);
                float rayCos = max(.0001,dot(ray,cameraForward));
                float entry = max(max(lo.x,max(lo.y,lo.z)), _ProjectionParams.y/rayCos);
                float end = min(hi.x,min(hi.y,hi.z));
                float depth = opaqueEyeDepth(i.screen.xy/i.screen.w);
                end = min(end,depth/rayCos);
                if (end <= entry) discard;

                const int samples = 44;
                float stepT = (end-entry)/samples;
                float3 dp = rd * stepT;
                float dist = length(dp);
                float3 p = ro + rd*(entry+.5*stepT);
                float t = _Time.y;
                float3 phase = float3(t*.91, t*.73, -t*.62);
                float3 towardLight = normalize(mul((float3x3)unity_WorldToObject, _WorldSpaceLightPos0.xyz) + .0001);
                half3 rgb = 0;
                float trans = 1;
                [loop] for (int k=0;k<samples;k++,p+=dp)
                {
                    float drift = .007 + .017*smoothstep(-.09,.31,p.y);
                    float3 uvw = p + .5 + drift*sin(p.yzx*float3(17,13,15)+phase+p.zxy*4);
                    half4 f = tex3Dlod(_Field,float4(uvw,0));
                    if (f.r+f.b+f.a < .008) continue;
                    // Sample toward the scene light so folds on the far side are more muted.
                    half cover = tex3Dlod(_Field,float4(uvw+towardLight*.065,0)).r;
                    half light = saturate(.68 + 1.65*(f.r-cover));
                    half3 mist = lerp(_Mist.rgb*.72,_Fold.rgb*.97,light*.46 + .53*saturate(f.g*2.8));
                    half hot = saturate(f.b*2.15 + f.g*.68 + f.a*3.5 + _Charge*f.b*.55);
                    half3 color = lerp(mist,_Core.rgb,hot);
                    float extinction = _Density*(.54*f.r + .75*f.g + 2.0*f.b + f.a*2.6);
                    float opacity = 1-exp(-extinction*dist);
                    rgb += trans*(color*opacity + _Core.rgb*(f.b*6.2 + f.g*f.g*2.05 + f.a*10.5)*dist);
                    trans *= 1-opacity;
                    if (trans < .009) break;
                }
                float alpha = 1-trans;
                if (alpha < .002) discard;
                half3 fogged = rgb / max(.002,alpha);
                UNITY_APPLY_FOG(i.fogCoord,fogged);
                return half4(fogged*alpha,alpha)*_Opacity;
            }
            ENDCG
        }
    }
}
