Shader "DogLife/Forest Guardian/Living heart"
{
 Properties { _Tint ("Spirit teal", Color)=(.12,.85,.62,1) _Life ("Core life", Range(0,1))=1 }
 SubShader
 {
  Tags { "RenderType"="Opaque" }
  Pass
  {
   Cull Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   float4 _Tint;
   float _Life;
   struct v2f { float4 pos:SV_POSITION; float3 local:TEXCOORD0; float3 normal:TEXCOORD1; float3 world:TEXCOORD2; float beat:TEXCOORD3; UNITY_FOG_COORDS(4) };
   v2f vert(appdata_base v)
   {
    v2f o;
    // 두 번 뛰고 잠시 쉬는 심장 박동에 크기와 빛을 함께 맞춥니다.
    float phase=frac(_Time.y*.86);
    float beat=(exp(-pow((phase-.16)*25,2))+.65*exp(-pow((phase-.34)*28,2)))*_Life;
    v.vertex.xyz*=1+.055*beat;
    o.pos=UnityObjectToClipPos(v.vertex);o.local=v.vertex.xyz;
    o.normal=UnityObjectToWorldNormal(v.normal);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.beat=beat;
    UNITY_TRANSFER_FOG(o,o.pos);return o;
   }
   half4 frag(v2f i):SV_Target
   {
    float3 n=normalize(i.normal), view=normalize(_WorldSpaceCameraPos-i.world);
    float rim=pow(1-saturate(abs(dot(n,view))),2.2);
    float veins=pow(saturate(1-abs(sin(i.local.y*29+sin(i.local.x*20)*2+i.local.z*13)) ),12);
    float flow=.5+.5*sin(i.local.y*23-_Time.y*3+sin(i.local.x*14));
    float core=exp(-dot(i.local.xy,i.local.xy)*12);
    float3 c=_Tint.rgb*(.3+flow*.22+core*.8+i.beat*.7);
    c+=float3(.55,1,.78)*(rim*.85+veins*(.25+i.beat*.55));
    // 사망 시 박동과 빛을 함께 없애고 어두운 결정 형태만 남깁니다.
    c=lerp(float3(.035,.055,.048)*(0.65+abs(n.y)*.35),c,_Life);
    half4 col=half4(c,1);UNITY_APPLY_FOG(i.fogCoord,col);return col;
   }
   ENDCG
  }
 }
}
