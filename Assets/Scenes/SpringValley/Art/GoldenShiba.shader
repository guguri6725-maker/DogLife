Shader "DogLife/Spring Valley/Golden Shiba"
{
    Properties
    {
        _CoatTint ("Coat tint", Vector) = (.67,.40,.19,1)
        [Toggle] _UseMeshCoat ("Use character UV coat", Float) = 0
        _CoatMap ("Character coat", 2D) = "white" {}
        _Ember ("Shadow amber", Color) = (.43,.235,.16,1)
        _Amber ("Honey", Color) = (1,.655,.41,1)
        _Light ("Gold glints", Color) = (1,.875,.665,1)
        [HideInInspector] _HitFlash ("Hit flash", Range(0,1)) = 0
        [HideInInspector] _BarkJaw ("Bark jaw", Range(0,1)) = 0
        _GrainSize ("Grain radius", Range(.001,.01)) = .0032
        _FurLength ("Fur Length", Range(.005,.06)) = .025
        _FurWidth ("Fur Width", Range(.0005,.004)) = .0013
        _DashParticleWidth ("Released particle width", Range(0,.01)) = 0
        _FurContrast ("Fur Contrast", Range(0,1)) = .7
        _Density ("Opacity", Range(.1,1.5)) = .9
        _Motion ("Speed strike dash fade", Vector) = (0,0,0,0)
        _Response ("Charge air lag", Vector) = (0,0,0,0)
        _Glide ("Velocity and dash heading", Vector) = (0,0,0,1)
        _DashPath ("Dash travel", Vector) = (0,0,0,0)
        _StrikePath ("Strike travel", Vector) = (0,0,0,1)
        _BoneMotion ("FBX bone animation", 2D) = "black" {}
        _AnimFrames ("Current frames", Vector) = (289,289,0,0)
        _AnimPrevious ("Previous frames", Vector) = (289,289,0,0)
        _AnimBlend ("Motion blend", Range(0,1)) = 1
        _UseSkinMatrices ("Ground adjusted bones", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "ShibaCoat.cginc"
            float4 _Ember,_Amber,_Light,_Motion,_Response,_Glide,_DashPath,_StrikePath;
            float _GrainSize,_Density,_AnimBlend,_FurLength,_FurWidth,_FurContrast,_DashParticleWidth;
            float _UseSkinMatrices;
            float4x4 _SkinMatrices[29];
            sampler2D _BoneMotion;
            float4 _BoneMotion_TexelSize,_AnimFrames,_AnimPrevious;
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float4 uv:TEXCOORD0; float4 bones:TEXCOORD1; float4 weights:TEXCOORD2; float2 coatUV:TEXCOORD3; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 tint:TEXCOORD1; float eyeParticle:TEXCOORD3; UNITY_FOG_COORDS(2) };
            float2 turn(float2 p,float angle)
            {
                float s,c;sincos(angle,s,c);return float2(c*p.x-s*p.y,s*p.x+c*p.y);
            }
            float tailWeight(float3 p)
            {
                // 등과 연결되는 밑동은 고정하고 말린 꼬리 부분만 구분합니다.
                return smoothstep(.94,1.22,p.y)*(1-smoothstep(-.30,-.10,p.z));
            }
            float4 boneRow(float bone,float row,float4 frames)
            {
                float x=(bone*3+row+.5)*_BoneMotion_TexelSize.x;
                float4 a=tex2Dlod(_BoneMotion,float4(x,(frames.x+.5)*_BoneMotion_TexelSize.y,0,0));
                float4 b=tex2Dlod(_BoneMotion,float4(x,(frames.y+.5)*_BoneMotion_TexelSize.y,0,0));
                return lerp(a,b,frames.z);
            }
            void animate(inout float3 p,inout float3 n,inout float3 groom,float4 bones,float4 weights)
            {
                // 원본 FBX의 뼈대 행렬을 보간하여 입자의 위치와 표면 방향을 함께 움직입니다.
                float3 result=0,normal=0,direction=0;
                [unroll] for(int i=0;i<4;i++)
                {
                    if(_UseSkinMatrices>.5)
                    {
                        result+=weights[i]*mul(_SkinMatrices[(int)bones[i]],float4(p,1)).xyz;
                        normal+=weights[i]*mul((float3x3)_SkinMatrices[(int)bones[i]],n);
                        direction+=weights[i]*mul((float3x3)_SkinMatrices[(int)bones[i]],groom);
                        continue;
                    }
                    float4 r0=boneRow(bones[i],0,_AnimFrames);
                    float4 r1=boneRow(bones[i],1,_AnimFrames);
                    float4 r2=boneRow(bones[i],2,_AnimFrames);
                    if(_AnimBlend<.999)
                    {
                        r0=lerp(boneRow(bones[i],0,_AnimPrevious),r0,_AnimBlend);
                        r1=lerp(boneRow(bones[i],1,_AnimPrevious),r1,_AnimBlend);
                        r2=lerp(boneRow(bones[i],2,_AnimPrevious),r2,_AnimBlend);
                    }
                    result+=weights[i]*float3(dot(r0,float4(p,1)),dot(r1,float4(p,1)),dot(r2,float4(p,1)));
                    normal+=weights[i]*float3(dot(r0.xyz,n),dot(r1.xyz,n),dot(r2.xyz,n));
                    direction+=weights[i]*float3(dot(r0.xyz,groom),dot(r1.xyz,groom),dot(r2.xyz,groom));
                }
                p=result;n=normalize(normal);groom=normalize(direction);
            }
            float3 pose(float3 p,float seed,float scatter)
            {
                // 보행은 FBX가 담당하고 입자 효과만 별도로 적용합니다.
                float torso=smoothstep(.45,.85,p.y);
                // 일부 입자만 윤곽을 벗어나게 하여 강아지 형태를 유지합니다.
                float fringe=smoothstep(.93,1,seed);
                p+=fringe*.002*float3(sin(_Time.y+seed*81),sin(_Time.y*1.3+seed*43),cos(_Time.y*.9+seed*67));
                p.xz+=_Response.zw*torso*.15;
                float3 centre=float3(0,.70,0);
                // 뒤로 쏘는 꼬리 대신 위로 솟는 아치를 만들고 아래로 모읍니다.
                float2 heading=_Glide.zw;
                heading=dot(heading,heading)>.001?normalize(heading):float2(0,1);
                float2 side=float2(heading.y,-heading.x);
                float radius=lerp(.22,.65,frac(seed*47.31));
                float angle=seed*73+_DashPath.w*5.4+_Time.y*1.8;
                // 출발점에서 도착점까지 시간에 따라 진행하는 포물선입니다.
                float travel=saturate((_DashPath.w+1)*.5);
                float arc=4*travel*(1-travel);
                // 작은 몸체로 축소하지 않고 입자마다 다른 위치의 구름으로 퍼뜨립니다.
                float3 cloud=float3(sin(angle)*radius,
                    (frac(seed*91.17)-.5)*.75,cos(angle)*radius);
                float3 stream=p-_DashPath.xyz*(1-travel);
                stream+=cloud*arc;
                stream.y+=arc*(1.8+radius*.45);
                // 표면과 동일하게 출발점에 남은 부위에서 입자가 떨어져 나옵니다.
                float3 attached=p-_DashPath.xyz*(1-step(.0001,_DashPath.w));
                p=lerp(attached,stream,scatter);
                // 기존 공격·사망 효과의 타이밍을 그대로 사용합니다.
                p=lerp(p,centre+(p-centre)*.3+_StrikePath.xyz*seed,_Motion.y*.85);
                return p;
            }
            v2f vert(appdata v)
            {
                v2f o;
                float seed=v.uv.z;
                float tail=tailWeight(v.vertex.xyz)*(1-_UseMeshCoat);
                float3 p=v.vertex.xyz,n=v.normal;
                float localRelease=shibaSpiritRelease(v.vertex.xyz,_Motion.z);
                float3 coat=shibaCoat(p,n);
                if (_UseMeshCoat > .5) coat=spiritTextureCoat(tex2Dlod(_CoatMap,float4(v.coatUV,0,0)).rgb,p);
                float eyeParticle=step(.15,shibaEye(p));
                o.eyeParticle=eyeParticle;
                // 몸통은 뒤쪽, 다리는 아래쪽으로 빗은 결을 뼈대와 함께 움직입니다.
                float3 comb=lerp(float3(0,-1,-.15),float3(0,-.2,-1),smoothstep(.35,.75,p.y));
                comb=lerp(comb,float3(p.x*.5,.4,-.65),tail);
                float3 tangent=comb-n*dot(comb,n);
                float3 groom=normalize(tangent+n*.65);
                float lip=shibaBarkLip(p)*saturate(_BarkJaw);
                shibaBarkJaw(p,n,groom);
                animate(p,n,groom,v.bones,v.weights);
                // 초기의 짧고 표면에 밀착된 털로 되돌립니다. 눈 입자는 아래에서 별도 처리합니다.
                float strandLength=_FurLength*lerp(.7,1.2,frac(seed*47.3));
                strandLength*=1-lip*.95;
                float3 root=pose(p+n*.002,seed,localRelease);
                float3 tip=pose(p+n*.002+groom*strandLength,seed,localRelease);
                float3 eyeRoot=UnityObjectToViewPos(root);
                float3 eyeTip=UnityObjectToViewPos(tip);
                float along=v.uv.y*.5+.5;
                // 원근을 반영한 화면상 길이를 사용하고, 털끝을 바라봐도 짧은 결은 남깁니다.
                float rootDepth=max(.12,-eyeRoot.z),tipDepth=max(.12,-eyeTip.z);
                float depthRatio=lerp(rootDepth/tipDepth,1,unity_OrthoParams.w);
                float2 projected=eyeTip.xy*depthRatio-eyeRoot.xy;
                float projectedLength=length(projected);
                float minimumLength=length(eyeTip-eyeRoot)*.38;
                // 거의 정면인 털의 방향은 빗질 방향으로 보완해 수직선으로 갑자기 바뀌지 않게 합니다.
                float3 combView=mul((float3x3)UNITY_MATRIX_MV,groom-n*dot(groom,n));
                float2 fallback=combView.xy+eyeRoot.xy*(combView.z/rootDepth)*(1-unity_OrthoParams.w);
                fallback=dot(fallback,fallback)>1e-8?normalize(fallback):float2(0,1);
                float endOn=1-smoothstep(0,max(1e-5,minimumLength*.25),projectedLength);
                float2 direction=projected+fallback*(minimumLength*.08*endOn);
                float2 axis=dot(direction,direction)>1e-12?normalize(direction):fallback;
                float2 corrected=axis*max(projectedLength,minimumLength);
                eyeTip.xy+=(corrected-projected)/depthRatio;
                float3 eye=lerp(eyeRoot,eyeTip,along);
                float pixel=2*lerp(max(.12,-eye.z),1,unity_OrthoParams.w)/(_ScreenParams.y*UNITY_MATRIX_P._m11);
                // 가는 띠의 끝을 좁혀 둥근 점 대신 짧은 털로 보이게 합니다.
                float width=max(_FurWidth,pixel*.38)*lerp(1,.12,along);
                // 경량 캐릭터는 흩어진 입자만 조금 넓혀 적은 수로도 대시 궤적이 보이게 합니다.
                width=max(width,_DashParticleWidth*localRelease*lerp(.8,.25,along));
                eye.xy+=float2(-axis.y,axis.x)*v.uv.x*width;
                // 눈 부분은 짧은 털 대신 작은 원형 입자로 모양을 만듭니다.
                if(eyeParticle>.5)
                {
                    eye=UnityObjectToViewPos(pose(p+n*.012,seed,localRelease));
                    eye.xy+=v.uv.xy*max(.0105*lerp(.9,1.1,frac(seed*73)),pixel*.65);
                }
                o.pos=mul(UNITY_MATRIX_P,float4(eye,1));o.uv=v.uv.xy;
                float3 toEye=normalize(mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz-p);
                float facing=dot(n,toEye);
                float front=saturate(facing);
                float upper=saturate(n.y*.5+.5);
                float3 colour=shibaLighting(coat,n);
                // 털마다 약한 명암 차이만 주어 검은 줄무늬처럼 보이지 않게 합니다.
                float strand=frac(seed*137.31);
                colour*=lerp(1,lerp(.72,1.16,strand),_FurContrast);
                colour=lerp(colour,float3(.014,.010,.008)*lerp(.8,1.5,strand),eyeParticle);
                // 대시 입자는 캐릭터의 선택 색을 따르며, 같은 색상 안에서 빛의 밝기만 높입니다.
                float3 spirit=max(_CoatTint.rgb,0);
                float brightest=max(spirit.r,max(spirit.g,spirit.b));
                spirit=lerp(spirit/max(.12,brightest),float3(1,1,1),.10)*1.15;
                // 판다는 밝은 털과 검은 무늬의 실제 색을 유지해 대시 중에도 금빛으로 바뀌지 않습니다.
                // coat에 캐릭터 선택 색도 이미 반영되어 있으므로 별도 색상 연결은 필요하지 않습니다.
                if (_UseMeshCoat > .5) spirit=coat*1.20;
                colour=lerp(colour,spirit,localRelease*.75);
                // 옆·뒤에서도 같은 밀도를 유지하며 각도에 따른 투명도 변화는 작게 둡니다.
                float opacity=_Density*(.62+.12*front+.10*upper);
                opacity=lerp(opacity,max(opacity,.85),localRelease*step(.0001,_DashParticleWidth));
                o.tint=float4(colour,lerp(opacity,1,eyeParticle)*(1-_Motion.w));
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            half4 frag(v2f i):SV_Target
            {
                float along=i.uv.y*.5+.5;
                float mask=(1-smoothstep(.35,1,abs(i.uv.x)))*smoothstep(0,.12,along)*(1-smoothstep(.75,1,along));
                mask=lerp(mask,1-smoothstep(.45,1,dot(i.uv,i.uv)),i.eyeParticle);
                // 밑동은 어둡고 끝은 밝게 하여 털의 길이 방향을 드러냅니다.
                float shading=lerp(1,lerp(.8,1.12,along),_FurContrast);
                half4 c=half4(shibaHitFlash(i.tint.rgb*shading),saturate(i.tint.a)*mask);
                UNITY_APPLY_FOG(i.fogCoord,c);return c;
            }
            ENDCG
        }
    }
}
