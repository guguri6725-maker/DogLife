using UnityEngine;
namespace DogLife
{
    public sealed partial class ShibaParticleAnimation
    {
        [Header("발 접지 보정")]
        [SerializeField] ShibaSkeleton skeleton;
        [SerializeField] MeshRenderer particleRenderer;
        [SerializeField] bool footGrounding = true;
        [SerializeField, Range(0,.35f)] float maximumFootOffset = .22f;
        [SerializeField, Range(0,35)] float maximumBodyTilt = 25;
        [SerializeField, Range(1,30)] float groundFollowSpeed = 14;
        static readonly int SkinMatrices = Shader.PropertyToID("_SkinMatrices");
        static readonly int UseSkinMatrices = Shader.PropertyToID("_UseSkinMatrices");
        readonly Matrix4x4[] skin = new Matrix4x4[29];
        // 현재 보행과 발 IK에 사용한 행렬로 공격 오라의 방출 위치를 맞춥니다.
        internal void SampleAuraSurface(ref Vector3 position,ref Vector3 normal,Vector4 bones,Vector4 weights)
        {
            if(pixels==null)return;
            Vector3 p=Vector3.zero,n=Vector3.zero;
            for(int i=0;i<4;i++)
            {
                int bone=Mathf.Clamp((int)bones[i],0,skin.Length-1);
                p+=skin[bone].MultiplyPoint3x4(position)*weights[i];
                n+=skin[bone].MultiplyVector(normal)*weights[i];
            }
            position=p;normal=n.normalized;
        }
        readonly Matrix4x4[] transitionPose = new Matrix4x4[29];
        bool hasTransitionPose;
        readonly Vector3[] footOffsets = new Vector3[4];
        readonly Vector3[] footNormals = new Vector3[4];
        readonly RaycastHit[] groundHits = new RaycastHit[16];
        // 어깨/골반, 팔꿈치/무릎, 발목, 발가락 순서입니다.
        static readonly int[,] Legs = { {9,10,11,12}, {14,15,16,17}, {21,22,23,24}, {25,26,27,28} };
        Color[] pixels;
        PlayerMotor motor;
        CapsuleCollider capsule;
        ValleyPotionUse potionUse;
        Quaternion bodyTilt = Quaternion.identity;
        ShibaSkeleton characterSkeleton;
        ShibaSkeleton ActiveSkeleton => characterSkeleton ? characterSkeleton : skeleton;

        // 선택한 동물의 관절 위치와 구운 모션을 사용하고 시바 기본값은 그대로 남깁니다.
        public void UseCharacterSkeleton(ShibaSkeleton value)
        {
            if (characterSkeleton == value) return;
            characterSkeleton = value;
            ResetGrounding();
        }

        void ResetGrounding()
        {
            motor=GetComponent<PlayerMotor>();capsule=GetComponent<CapsuleCollider>();potionUse=GetComponent<ValleyPotionUse>();
            bodyTilt=Quaternion.identity;
            hasTransitionPose=false;
            for(int i=0;i<4;i++){footOffsets[i]=Vector3.zero;footNormals[i]=Vector3.up;}
            pixels = null;
            var active = ActiveSkeleton;
            if(active&&active.motion&&active.motion.isReadable)pixels=active.motion.GetPixels();
        }
        Matrix4x4 ReadBone(int bone,Vector4 frame)
        {
            int a=(int)frame.x*128+bone*3,b=(int)frame.y*128+bone*3;
            var m=Matrix4x4.identity;
            for(int row=0;row<3;row++)m.SetRow(row,Color.LerpUnclamped(pixels[a+row],pixels[b+row],frame.z));
            return m;
        }
        Vector3 Joint(int bone) => skin[bone].MultiplyPoint3x4(ActiveSkeleton.joints[bone]);
        void CaptureTransitionPose()
        {
            if(pixels==null)return;
            float blend=Mathf.SmoothStep(0,1,transition);
            // 접지 보정 전 자세를 저장해 발 IK가 다음 전환에 두 번 적용되지 않게 합니다.
            for(int i=0;i<transitionPose.Length;i++)
            {
                var next=ReadBone(i,currentFrame);
                var previous=hasTransitionPose ? transitionPose[i] : ReadBone(i,previousFrame);
                for(int row=0;row<3;row++)next.SetRow(row,Vector4.LerpUnclamped(previous.GetRow(row),next.GetRow(row),blend));
                transitionPose[i]=next;
            }
            hasTransitionPose=true;
        }
        static Matrix4x4 Around(Vector3 point,Quaternion rotation)
            => Matrix4x4.TRS(point,rotation,Vector3.one)*Matrix4x4.Translate(-point);

        void ApplyGrounding(MaterialPropertyBlock properties)
        {
            var active = ActiveSkeleton;
            if(!active||!particleRenderer||pixels==null||active.joints.Length!=29)return;
            float blend=Mathf.SmoothStep(0,1,transition);
            for(int i=0;i<skin.Length;i++)
            {
                skin[i]=ReadBone(i,currentFrame);
                if(blend<.999f)
                {
                    var previous=hasTransitionPose ? transitionPose[i] : ReadBone(i,previousFrame);
                    for(int row=0;row<3;row++)skin[i].SetRow(row,Vector4.LerpUnclamped(previous.GetRow(row),skin[i].GetRow(row),blend));
                }
            }
            ApplyCastAnticipationPose();
            ApplyBarkPose();
            ApplyBambooShovePose();
            ApplyAxeHookPose();
            bool eligible=footGrounding&&motor.Grounded&&!motor.IsDashing&&!motor.IsKnockedBack&&!dying
                &&current!=Motion.Crouch&&current!=Motion.Stretch;
            var root=particleRenderer.transform;
            float follow=1-Mathf.Exp(-groundFollowSpeed*Time.deltaTime);
            var desired=eligible ? Quaternion.FromToRotation(Vector3.up,root.InverseTransformDirection(motor.GroundNormal)) : Quaternion.identity;
            // 앞발을 짚을 때 가슴을 들고, 뒷발이 올라오면 몸통을 다시 수평으로 돌립니다.
            if(eligible&&motor.IsMantling)
                desired=Quaternion.Euler(-24*Mathf.Sin(motor.MantleProgress*Mathf.PI),0,0);
            desired=Quaternion.RotateTowards(Quaternion.identity,desired,maximumBodyTilt);
            bodyTilt=eligible ? Quaternion.Slerp(bodyTilt,desired,follow) : Quaternion.identity;
            var tilt=Around(new Vector3(0,.65f,0),bodyTilt);
            for(int i=0;i<skin.Length;i++)skin[i]=tilt*skin[i];
            for(int leg=0;leg<4;leg++)
            {
                int upper=Legs[leg,0],lower=Legs[leg,1],ankle=Legs[leg,2],toe=Legs[leg,3];
                Vector3 paw=Joint(toe),normal=Vector3.up,targetOffset=Vector3.zero;
                bool found=false;
                float footLift=0;
                if(eligible)
                {
                    Vector3 world=root.TransformPoint(paw);
                    if(motor.IsMantling)
                    {
                        bool front=leg<2;
                        float side=(leg%2==0)?.22f:-.16f;
                        var goal=motor.MantlePawTarget(front,side);
                        var offset=Vector3.ClampMagnitude(root.InverseTransformVector(goal-world),.75f);
                        footOffsets[leg]=Vector3.Lerp(footOffsets[leg],offset,follow);
                        SolveLeg(upper,lower,ankle,toe,footOffsets[leg],Vector3.up,1);
                        continue;
                    }
                    float lift=Mathf.Clamp((Quaternion.Inverse(bodyTilt)*(paw-new Vector3(0,.65f,0))).y+.65f-active.joints[toe].y,0,.24f);
                    footLift=lift;
                    int count=Physics.RaycastNonAlloc(world+Vector3.up*.75f,Vector3.down,groundHits,1.5f,
                        motor.groundMask.value|1,QueryTriggerInteraction.Ignore);
                    float nearest=float.MaxValue;
                    for(int h=0;h<count;h++)
                    {
                        var hit=groundHits[h];var c=hit.collider;
                        if(!c||c.transform.IsChildOf(transform)||c.GetComponentInParent<CombatHealth>()||hit.normal.y<.55f||
                            Physics.GetIgnoreLayerCollision(gameObject.layer,c.gameObject.layer)||Physics.GetIgnoreCollision(capsule,c)||hit.distance>=nearest)continue;
                        nearest=hit.distance;found=true;normal=root.InverseTransformDirection(hit.normal);
                        // 들어 옮기는 발의 높이는 살려 두고 바닥 기준 높이만 옮깁니다.
                        var goal=hit.point+Vector3.up*(.075f+lift);
                        targetOffset=Vector3.ClampMagnitude(root.InverseTransformVector(goal-world),maximumFootOffset);
                    }
                }
                if(!eligible){footOffsets[leg]=Vector3.zero;continue;}
                footOffsets[leg]=Vector3.Lerp(footOffsets[leg],targetOffset,follow);
                footNormals[leg]=Vector3.Slerp(footNormals[leg],normal,follow);
                float soleWeight=found ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.03f,.16f,footLift)) : 0;
                SolveLeg(upper,lower,ankle,toe,footOffsets[leg],footNormals[leg],soleWeight);
            }
            // 마실 때만 목·머리를 작게 들어 올리고 기존 보행과 발 접지는 그대로 유지합니다.
            float drink = potionUse ? potionUse.DrinkPoseWeight : 0;
            if (drink > 0 && !dying)
            {
                var nod = Around(Joint(6), Quaternion.Euler((-8f + Mathf.Sin(Time.time * 16f) * 1.2f) * drink, 0, 0));
                skin[6] = nod * skin[6]; skin[7] = nod * skin[7];
            }
            properties.SetMatrixArray(SkinMatrices,skin);
            properties.SetFloat(UseSkinMatrices,1);
        }
        internal Vector3 AnimatedMouthPosition(Vector3 bindWorld)
        {
            if (!particleRenderer || pixels == null) return bindWorld;
            // 실제 주둥이 메시의 머리/목 웨이트와 같은 비율로 병 입구도 따라갑니다.
            var point = particleRenderer.transform.InverseTransformPoint(bindWorld);
            point = skin[7].MultiplyPoint3x4(point) * .87f + skin[6].MultiplyPoint3x4(point) * .13f;
            return particleRenderer.transform.TransformPoint(point);
        }
        void SolveLeg(int upper,int lower,int ankle,int toe,Vector3 offset,Vector3 normal,float soleBlend)
        {
            Vector3 hip=Joint(upper),knee=Joint(lower),foot=Joint(ankle);
            float a=Vector3.Distance(hip,knee),b=Vector3.Distance(knee,foot);
            if(a<.001f||b<.001f)return;
            Vector3 direction=foot+offset-hip;
            float distance=Mathf.Clamp(direction.magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);
            direction.Normalize();
            Vector3 bend=Vector3.ProjectOnPlane(knee-hip,direction).normalized;
            if(bend.sqrMagnitude<.01f)return;
            float along=(a*a-b*b+distance*distance)/(2*distance);
            Vector3 nextKnee=hip+direction*along+bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            var upperChange=Around(hip,Quaternion.FromToRotation(knee-hip,nextKnee-hip));
            var movedFoot=upperChange.MultiplyPoint3x4(foot);
            var lowerChange=Around(nextKnee,Quaternion.FromToRotation(movedFoot-nextKnee,hip+direction*distance-nextKnee))*upperChange;
            skin[upper]=upperChange*skin[upper];skin[lower]=lowerChange*skin[lower];
            skin[ankle]=lowerChange*skin[ankle];skin[toe]=lowerChange*skin[toe];
            // 발목 주변에서만 바닥 기울기를 따르며 과한 꺾임을 제한합니다.
            var rotate=Quaternion.FromToRotation(skin[toe].MultiplyVector(Vector3.up).normalized,normal);
            rotate=Quaternion.RotateTowards(Quaternion.identity,rotate,25);
            var sole=Around(Joint(ankle),Quaternion.Slerp(Quaternion.identity,rotate,soleBlend));
            skin[ankle]=sole*skin[ankle];skin[toe]=sole*skin[toe];
        }
    }
}
