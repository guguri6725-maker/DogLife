// 표면과 털이 같은 피격 색을 사용하며 평소 색과 투명도는 그대로 유지합니다.
float4 _CoatTint;
float _HitFlash;
float _BarkJaw;
// 다른 동물은 원본 UV의 무늬를 쓰고, 시바는 기존 절차형 무늬를 유지합니다.
float _UseMeshCoat;
sampler2D _CoatMap;
float _ShibaEyes;
float4 _EyeLeft, _EyeRight, _EyeSize;
#include "PandaCoat.cginc"
// 턱 관절이 없는 메시에서 아래 주둥이만 작게 회전합니다. 표면과 털에 같은 변형을 적용합니다.
float shibaBarkLip(float3 p)
{
    float lipHeight = 1.115 + (p.z - .65) * .10;
    return (1 - smoothstep(.012,.034,abs(p.y-lipHeight))) * smoothstep(.56,.68,p.z)
        * (1 - smoothstep(.14,.22,abs(p.x-.025)));
}
void shibaBarkJaw(inout float3 p,inout float3 n,inout float3 groom)
{
    if (_UseMeshCoat > .5) return;
    float lipHeight = 1.115 + (p.z - .65) * .10;
    float weight = (1 - smoothstep(lipHeight-.025,lipHeight+.015,p.y)) * smoothstep(.53,.65,p.z)
        * (1 - smoothstep(.16,.23,abs(p.x-.025)));
    float angle = saturate(_BarkJaw) * weight * .40;
    float s,c; sincos(angle,s,c);
    float3 pivot = float3(.025,1.11,.55);
    float2 jaw = p.yz-pivot.yz;
    p.yz = float2(c*jaw.x-s*jaw.y,s*jaw.x+c*jaw.y)+pivot.yz;
    n.yz = float2(c*n.y-s*n.z,s*n.y+c*n.z);
    groom.yz = float2(c*groom.y-s*groom.z,s*groom.y+c*groom.z);
}
float3 shibaHitFlash(float3 colour)
{
    return lerp(colour, float3(1.15,1.12,1.06), saturate(_HitFlash)*.92);
}
// 원래 자세의 좌표로 무늬를 계산하므로 걸을 때 몸통과 털의 색이 함께 움직입니다.
float shibaPatch(float3 p,float3 centre,float3 radius)
{
    float d=length((p-centre)/radius);
    return 1-smoothstep(.72,1,d);
}
float2 shibaEyeUV(float3 p, out float depth)
{
    // 원본 머리의 좌우 눈구멍은 약간 비대칭입니다. 변형 전 좌표로 눈을 얼굴에 고정합니다.
    bool left = p.x < 0;
    float3 delta = p - (left ? _EyeLeft.xyz : _EyeRight.xyz);
    float3 tangent = left ? float3(.76,0,.65) : float3(.90,0,-.44);
    float3 outward = left ? float3(-.65,0,.76) : float3(.44,0,.90);
    depth = dot(delta,outward) / max(.001,_EyeSize.z);
    return float2(dot(delta,tangent),delta.y) / max(float2(.001,.001),_EyeSize.xy);
}
float shibaEye(float3 p)
{
    float depth;
    float2 uv = shibaEyeUV(p,depth);
    return (1-smoothstep(.82,1.04,length(uv))) * (1-smoothstep(.65,1,abs(depth)))
        * saturate(_ShibaEyes) * (1-step(.5,_UseMeshCoat));
}
float3 shibaEyeColour(float3 p)
{
    float depth;
    float2 uv = shibaEyeUV(p,depth);
    // 검은 동공에 아주 작은 반사점만 더해 털색을 바꿔도 눈이 읽히게 합니다.
    float iris = (1-smoothstep(.58,.88,length(uv))) * smoothstep(-.2,.6,-uv.y);
    float glint = 1-smoothstep(.11,.22,length(uv-float2(-.22,.30)));
    return lerp(float3(.010,.008,.006)+float3(.055,.027,.009)*iris,float3(.66,.69,.67),glint);
}
float shibaEyeFurMask(float3 p)
{
    float depth;
    float2 uv = shibaEyeUV(p,depth);
    // 눈 바깥에서 시작한 털끝도 동공 위를 가로지르지 않도록 작은 여유를 둡니다.
    return (1-smoothstep(1.18,1.62,length(uv))) * (1-smoothstep(.8,1.5,abs(depth)))
        * saturate(_ShibaEyes) * (1-step(.5,_UseMeshCoat));
}
float3 shibaCoat(float3 p,float3 n)
{
    float3 tan=_CoatTint.rgb;
    float3 cream=float3(.91,.83,.65);
    float belly=(1-smoothstep(.53,.78,p.y))*(1-smoothstep(.2,.34,abs(p.x)));
    float chest=shibaPatch(p,float3(0,.76,.38),float3(.30,.40,.24));
    float cheeks=shibaPatch(p,float3(0,1.04,.63),float3(.34,.20,.30));
    float paws=1-smoothstep(.13,.25,p.y);
    float tail= smoothstep(1.06,1.34,p.y)*(1-smoothstep(-.38,-.15,p.z));
    float white=max(max(belly,chest),max(cheeks,max(paws,tail)));
    float3 colour=lerp(tan,cream,white);
    // 등 중앙에는 약한 짙은 갈색을 더해 털 덩어리의 입체감을 살립니다.
    float saddle=smoothstep(.78,1.03,p.y)*(1-smoothstep(.03,.32,p.z))*(1-smoothstep(.1,.3,abs(p.x)));
    colour*=1-.18*saddle;
    // 짖는 순간 벌어진 입 가장자리만 어둡게 하고 원래 털 무늬는 그대로 둡니다.
    return lerp(colour,float3(.045,.016,.012),shibaBarkLip(p)*saturate(_BarkJaw));
}
// 표면과 입자가 같은 원본 좌표·진행률을 사용해 부위별로 함께 해체됩니다.
float shibaSpiritRelease(float3 restPosition,float progress)
{
    float3 cell=floor(restPosition*32);
    float grain=frac(sin(dot(cell,float3(12.9898,78.233,37.719)))*43758.5453);
    float height=saturate((restPosition.y-.08)/1.35);
    float start=.03+(1-height)*.66+grain*.10;
    return smoothstep(start,start+.20,saturate(progress));
}
float3 shibaLighting(float3 colour,float3 normal)
{
    // 카메라 방향이나 시간에 따른 금빛 발광 대신 장면 주광을 따릅니다.
    float3 wn=UnityObjectToWorldNormal(normal);
    float diffuse=saturate(dot(wn,normalize(_WorldSpaceLightPos0.xyz)));
    return colour*(.52+.48*diffuse);
}
