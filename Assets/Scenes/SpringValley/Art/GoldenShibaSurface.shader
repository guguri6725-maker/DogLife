Shader "DogLife/Spring Valley/Golden Shiba Surface"
{
    Properties
    {
        _CoatTint ("Coat tint", Vector) = (.67,.40,.19,1)
        [Toggle] _UseMeshCoat ("Use character UV coat", Float) = 0
        _CoatMap ("Character coat", 2D) = "white" {}
        [Toggle] _ShibaEyes ("Shiba eyes", Float) = 0
        _EyeLeft ("Left eye centre", Vector) = (-.123,1.252,.621,0)
        _EyeRight ("Right eye centre", Vector) = (.089,1.252,.663,0)
        _EyeSize ("Eye width height depth", Vector) = (.038,.028,.035,0)
        _Ember ("Shadow amber", Color) = (.43,.235,.16,1)
        _Amber ("Honey", Color) = (1,.655,.41,1)
        _Light ("Gold glints", Color) = (1,.875,.665,1)
        [HideInInspector] _HitFlash ("Hit flash", Range(0,1)) = 0
        [HideInInspector] _BarkJaw ("Bark jaw", Range(0,1)) = 0
        _GrainSize ("Grain radius", Range(.001,.01)) = .0032
        _Density ("Opacity", Range(.1,1.5)) = .9
        _SurfaceOpacity ("Surface Opacity", Range(0,1)) = 1
        [HideInInspector] _DashSurfaceHidden ("Dash surface hidden", Float) = 0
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
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "DisableBatching"="True" }
        Pass
        {
            // 털과 몸 표면이 동일한 방향광 정보를 사용하도록 조명 패스를 맞춥니다.
            Tags { "LightMode"="ForwardBase" "PassFlags"="OnlyDirectional" }
            Cull Off ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "ShibaCoat.cginc"
            float4 _Ember,_Amber,_Light,_Motion,_Response,_Glide,_DashPath,_StrikePath;
            float _GrainSize,_Density,_AnimBlend,_SurfaceOpacity,_DashSurfaceHidden;
            float _UseSkinMatrices;
            float4x4 _SkinMatrices[29];
            sampler2D _BoneMotion;
            float4 _BoneMotion_TexelSize,_AnimFrames,_AnimPrevious;
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float4 uv:TEXCOORD0; float4 bones:TEXCOORD1; float4 weights:TEXCOORD2; float2 coatUV:TEXCOORD3; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 tint:TEXCOORD1; UNITY_FOG_COORDS(2) float3 dissolvePosition:TEXCOORD3; float2 coatUV:TEXCOORD4; float lighting:TEXCOORD5; };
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
            void animate(inout float3 p,inout float3 n,float4 bones,float4 weights)
            {
                // 원본 FBX의 뼈대 행렬을 보간하여 입자의 위치와 표면 방향을 함께 움직입니다.
                float3 result=0,normal=0;
                [unroll] for(int i=0;i<4;i++)
                {
                    if(_UseSkinMatrices>.5)
                    {
                        result+=weights[i]*mul(_SkinMatrices[(int)bones[i]],float4(p,1)).xyz;
                        normal+=weights[i]*mul((float3x3)_SkinMatrices[(int)bones[i]],n);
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
                }
                p=result;n=normalize(normal);
            }
            float3 pose(float3 p,float seed)
            {
                // 보행은 FBX가 담당하고 입자 효과만 별도로 적용합니다.
                float torso=smoothstep(.45,.85,p.y);
                // 일부 입자만 윤곽을 벗어나게 하여 강아지 형태를 유지합니다.
                float fringe=smoothstep(.93,1,seed);
                p+=fringe*.002*float3(sin(_Time.y+seed*81),sin(_Time.y*1.3+seed*43),cos(_Time.y*.9+seed*67));
                p.xz+=_Response.zw*torso*.15;
                float3 centre=float3(0,.70,0);
                // 가로로 흩어지고 모이는 변형은 입자 셰이더에만 적용합니다.
                // 표면은 대쉬가 끝나면 축소 없이 원래 자세로 다시 나타납니다.
                // 기존 공격·사망 효과의 타이밍을 그대로 사용합니다.
                p=lerp(p,centre+(p-centre)*.3+_StrikePath.xyz*seed,_Motion.y*.85);
                return p;
            }
            v2f vert(appdata v)
            {
                v2f o;
                float seed=v.uv.z;
                float tail=tailWeight(v.vertex.xyz);
                float3 p=v.vertex.xyz,n=v.normal;
                // 카메라가 움직여도 몸의 같은 부분에서 해체가 이어지도록 원본 좌표를 사용합니다.
                o.dissolvePosition=p;
                float3 coat=shibaCoat(p,n);
                float3 jawDirection=n;
                shibaBarkJaw(p,n,jawDirection);
                animate(p,n,v.bones,v.weights);
                p=pose(p,seed);
                // 아직 해체되지 않은 표면은 출발 위치에 남아 부분적으로 흩어집니다.
                p-=_DashPath.xyz*(1-step(.0001,_DashPath.w));
                // 입자와 같은 뼈대/효과 변형을 적용하되 원본 삼각형 표면을 그대로 그립니다.
                o.pos=UnityObjectToClipPos(float4(p,1));o.uv=v.uv.xy;
                float3 toEye=normalize(mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz-p);
                float facing=dot(n,toEye);
                float front=saturate(facing);
                float upper=saturate(n.y*.5+.5);
                float3 colour=shibaLighting(coat,n);
                o.coatUV=v.coatUV;
                o.lighting=shibaLighting(float3(1,1,1),n).r;
                float rim=pow(1-saturate(abs(facing)),2);
                float opacity=_Density*(.19+.70*front+.1*upper);
                float tailOpacity=_Density*(.12+.45*front+.80*rim)*lerp(.12,1,smoothstep(-.15,.15,facing));
                // 표면만 점묘 방식으로 투명해집니다. 겉면 입자 재질의 밝기와 밀도는 유지합니다.
                o.tint=float4(colour,(1-_Motion.w)*_SurfaceOpacity);
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            half4 frag(v2f i):SV_Target
            {
                // 표면을 작은 조각 단위로 해체하고 입자가 모이면 같은 조각을 복원합니다.
                float3 cell=floor(i.dissolvePosition*55);
                float grain=frac(sin(dot(cell,float3(12.9898,78.233,37.719)))*43758.5453);
                float dissolve=shibaSpiritRelease(i.dissolvePosition,_DashSurfaceHidden);
                clip(grain-dissolve+0.0001-0.0002*step(.9999,dissolve));
                // 사망 시 입자와 같은 시점에 표면도 서서히 사라집니다.
                float noise=frac(52.9829189*frac(dot(floor(i.pos.xy),float2(.06711056,.00583715))));
                clip(i.tint.a-noise-.001);
                float3 colour=i.tint.rgb;
                if (_UseMeshCoat > .5) colour=spiritTextureCoat(tex2D(_CoatMap,i.coatUV).rgb,i.dissolvePosition)*i.lighting;
                // 정점 밀도와 관계없이 매끈한 눈 윤곽을 표면 픽셀에서 계산합니다.
                colour=lerp(colour,shibaEyeColour(i.dissolvePosition)*i.lighting,shibaEye(i.dissolvePosition));
                half4 c=half4(shibaHitFlash(colour),1);
                UNITY_APPLY_FOG(i.fogCoord,c);return c;
            }
            ENDCG
        }
    }
}
