Shader "DogLife/Spring Valley/Spirit filaments"
{
    Properties
    {
        [NoScaleOffset] _Field ("Spirit density", 3D) = "" {}
        _Opacity ("Visibility", Range(0,1)) = 1
        _Charge ("Attack charge", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Back ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler3D _Field;
            float _Charge, _Opacity;
            struct inputVertex { float4 vertex:POSITION; float3 normal:NORMAL; half4 color:COLOR; };
            struct outputVertex
            {
                float4 pos:SV_POSITION; float3 local:TEXCOORD0; float3 normal:TEXCOORD1;
                half4 color:COLOR; UNITY_FOG_COORDS(2)
            };
            outputVertex vert(inputVertex v)
            {
                outputVertex o;
                float3 p=v.vertex.xyz;
                float3 phase=_Time.y*float3(.91,.73,-.62);
                float drift=.007+.017*smoothstep(-.09,.31,p.y);
                p -= drift*sin(p.yzx*float3(17,13,15)+phase+p.zxy*4);
                p += v.color.g*.012*sin(phase+v.color.b*18.4+float3(0,1,3));
                o.local=p;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.pos=UnityObjectToClipPos(float4(p,1));o.color=v.color;UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            half4 frag(outputVertex i):SV_Target
            {
                float3 world=mul(unity_ObjectToWorld,float4(i.local,1)).xyz;
                float3 view=normalize(lerp(_WorldSpaceCameraPos-world,UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
                float3 localView=normalize(mul((float3x3)unity_WorldToObject,view));
                // Attenuate fine strands behind the luminous interior, including against its far rim.
                float extinction=0;
                [unroll] for(int k=0;k<8;k++)
                {
                    half4 f=tex3Dlod(_Field,float4(i.local+.5+localView*((k+.5)*.052),0));
                    extinction+=f.r*.68+f.b*1.6;
                }
                float transmit=exp(-extinction*.83);
                float facing=saturate(dot(normalize(i.normal),view));
                half3 tint=lerp(half3(.99,.73,.40),half3(1,.978,.86),i.color.r*.51+facing*.46);
                float alpha=i.color.a*transmit*(.35+.65*sqrt(facing));
                alpha*=lerp(1.,.86+.14*sin(_Time.y*2.3+i.color.b*13.),i.color.g);
                half4 c=half4(tint*(1.+_Charge*.12),alpha*_Opacity);
                UNITY_APPLY_FOG(i.fogCoord,c);return c;
            }
            ENDCG
        }
    }
}
