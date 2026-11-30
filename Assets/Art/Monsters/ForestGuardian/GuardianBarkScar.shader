Shader "DogLife/Guardian Bark Scar"
{
 Properties { _Color("Exposed wood",Color)=(.65,.43,.22,1) }
 SubShader {
 Tags { "Queue"="Transparent+2" "RenderType"="Transparent" }
 ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha Offset -1,-1
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 float4 _Color;
 struct v { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
 v vert(appdata_base a) { v o;o.pos=UnityObjectToClipPos(a.vertex);o.uv=a.texcoord.xy;return o; }
 fixed4 frag(v i):SV_Target {
 // 세 줄의 비대칭 목재 긁힘과 가늘게 갈라지는 끝을 표시합니다.
 float2 p=i.uv-.5;float bend=p.y*.2+sin(p.y*35)*.008;
 float cut=min(abs(p.x-bend),min(abs(p.x-bend-.12),abs(p.x-bend+.11)));
 float taper=saturate(1-abs(p.y)*2.2);float a=(1-smoothstep(.008,.035*taper+.009,cut))*taper;
 return fixed4(_Color.rgb,_Color.a*a);
 }
 ENDCG
 }
 }
}
