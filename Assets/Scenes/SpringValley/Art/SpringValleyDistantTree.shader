Shader "DogLife/Spring Valley/Distant Tree"
{
    Properties
    {
        _MainTex ("Canopy views", 2D) = "white" {}
        _Center ("Tree center", Vector) = (0,4,0,0)
        _Span ("Frame width", Float) = 14
    }
    SubShader
    {
        Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout" "DisableBatching"="True"}
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _Center; float _Span;
            struct Input {float4 vertex:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct Output {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;UNITY_FOG_COORDS(1) UNITY_VERTEX_INPUT_INSTANCE_ID};
            Output vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                float3 look=normalize(mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1.)).xyz-_Center.xyz);
                float3 right=normalize(cross(look,float3(.0001,1,0)));
                float3 up=normalize(cross(right,look));
                float3 p=_Center.xyz+_Span*((v.uv.x-.5)*right+(v.uv.y-.5)*up);
                o.pos=UnityObjectToClipPos(float4(p,1));
                float index=fmod(floor(atan2(look.x,look.z)*1.27323954+.5)+8.,8.)+8.*step(.47,look.y);
                o.uv=(float2(fmod(index,4.),floor(index*.25))+lerp(.002,.998,v.uv))*.25;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            fixed4 frag(Output i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_APPLY_DITHER_CROSSFADE(i.pos.xy);
                fixed4 c=tex2D(_MainTex,i.uv);clip(c.a-.34);UNITY_APPLY_FOG(i.fogCoord,c);return c;
            }
            ENDCG
        }
    }
}
