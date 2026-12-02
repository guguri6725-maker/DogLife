// 표면과 털이 같은 피격 색을 사용하며 평소 색과 투명도는 그대로 유지합니다.
float4 _CoatTint;
float _HitFlash;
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
float shibaEye(float3 p)
{
    // 별도로 추가했던 눈 입자 표현을 끄고 일반 털로 표시합니다.
    return 0;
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
    return colour;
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
