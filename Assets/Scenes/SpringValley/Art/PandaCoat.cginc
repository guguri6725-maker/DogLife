// 원본 금빛 반사광과 실제 무늬를 분리합니다. 변형 전 좌표를 써서 보행 중에도 털과 표면이 일치합니다.
float3 spiritTextureCoat(float3 source, float3 p)
{
    float side = abs(p.x);
    float shoulderHeight = smoothstep(.75,1.10,p.y);
    float bandBack = .10-.12*shoulderHeight;
    float bandFront = .42-.18*shoulderHeight;
    float shoulder = smoothstep(bandBack-.025,bandBack+.025,p.z)
        * (1-smoothstep(bandFront-.03,bandFront+.03,p.z));
    float frontLegs = smoothstep(.12,.22,p.z) * (1-smoothstep(.77,.88,p.y));
    float rearShape = length((float3(side,p.y,p.z)-float3(.32,.25,-.51))/float3(.25,.46,.34));
    float rearLegs = (1-smoothstep(.92,1.08,rearShape))*smoothstep(.10,.20,side);
    // 원본 머리가 조금 돌아가 있으므로 양쪽 귀의 실제 위치를 각각 사용합니다.
    float rightEar = length((p-float3(.15,1.23,.55))/float3(.14,.16,.14));
    float leftEar = length((p-float3(-.27,1.22,.475))/float3(.145,.15,.14));
    float ears = 1-smoothstep(.88,1.06,min(rightEar,leftEar));

    // 눈·코·입의 작은 디테일만 원본 UV에서 읽고, 몸의 반짝임은 검은 무늬로 해석하지 않습니다.
    float brightness = dot(source,float3(.5,.35,.15));
    float face = smoothstep(.58,.68,p.z)*smoothstep(.76,.84,p.y);
    float faceMarkings = (1-smoothstep(.25,.64,brightness))*face;
    // 턱 아래와 뒷다리 경계는 직선으로 잘리지 않게 몸의 둥근 형태를 따릅니다.
    float head = 1-smoothstep(.90,1.05,length((p-float3(-.04,1.02,.64))/float3(.34,.29,.31)));
    float bodyMarkings = max(max(shoulder,frontLegs),rearLegs)*(1-head);
    float dark = saturate(max(bodyMarkings,max(ears,faceMarkings)));

    // 선택 색을 바꿔도 밝은 몸통과 짙은 판다 무늬의 대비는 유지합니다.
    float3 tint = saturate(_CoatTint.rgb);
    float3 pale = lerp(float3(.92,.88,.78),tint,.18);
    float3 charcoal = lerp(float3(.22,.23,.24),tint*.30,.25);
    return lerp(pale,charcoal,dark) * lerp(.98,1.02,saturate(brightness));
}
