using UnityEngine;

namespace DogLife
{
    // FBX에서 추출한 실제 뼈대 동작을 입자 머티리얼에 전달합니다.
    [DisallowMultipleComponent]
    public sealed partial class ShibaParticleAnimation : MonoBehaviour
    {
        [SerializeField, Min(5), Tooltip("기지개 사이의 최소 대기 시간(초)")] float idleMinimum = 20;
        [SerializeField, Min(5), Tooltip("기지개 사이의 최대 대기 시간(초)")] float idleMaximum = 35;
        [SerializeField, Range(.08f,.5f), Tooltip("동작 전환 시간(초)")] float transitionDuration = .22f;
        [SerializeField, Min(.1f), Tooltip("달리기 동작으로 전환하는 실제 속도")] float runThreshold = 3.2f;
        static readonly int Frames = Shader.PropertyToID("_AnimFrames");
        static readonly int Previous = Shader.PropertyToID("_AnimPrevious");
        static readonly int Blend = Shader.PropertyToID("_AnimBlend");
        enum Motion { Rest, Walk, Run, Crouch, Stretch, Death }
        Motion current;
        float elapsed, transition, stillTime, nextStretch, deathTime, blendSeconds;
        bool dying;
        Vector4 previousFrame = new Vector4(289,289,0,0);
        Vector4 currentFrame = new Vector4(289,289,0,0);
        public float DeathDuration => 1.3f;
        public float DeathFade => dying ? Mathf.Clamp01((deathTime-DeathDuration-.4f)/.8f) : 0;

        void OnEnable()
        {
            current=Motion.Rest; elapsed=stillTime=deathTime=0; transition=1; dying=false;
            blendSeconds=transitionDuration;
            previousFrame=currentFrame=new Vector4(289,289,0,0);
            ScheduleStretch();
            ResetGrounding();
            ResetCastAnticipation();
            ResetBark();
            ClearBambooShovePose();
        }
        void ScheduleStretch()
        {
            stillTime=0;
            nextStretch=Random.Range(Mathf.Max(5,idleMinimum),Mathf.Max(idleMinimum,idleMaximum));
        }
        void Select(Motion next)
        {
            if(next==current)return;
            // 연속해서 방향을 바꿔도 직전의 혼합된 자세에서 다음 동작을 시작합니다.
            CaptureTransitionPose();
            // 판다의 앉기 전환만 여유를 주고 다른 동작과 캐릭터의 속도는 유지합니다.
            blendSeconds=ActiveSkeleton && ActiveSkeleton.sittingTransitionSeconds>0
                && (next==Motion.Crouch || current==Motion.Crouch)
                ? ActiveSkeleton.sittingTransitionSeconds : transitionDuration;
            previousFrame=currentFrame; current=next; elapsed=transition=0;
        }
        public void BeginDeath()
        {
            if(dying)return;
            ResetCastAnticipation();
            ResetBark();
            ClearBambooShovePose();
            dying=true; deathTime=0; Select(Motion.Death);
        }
        // 미리 배치한 테스트 시체는 재생 첫 프레임부터 사망 동작의 마지막 자세를 씁니다.
        public void WriteCorpsePose(MaterialPropertyBlock properties)
        {
            BeginDeath(); deathTime = DeathDuration; transition = 1;
            currentFrame = previousFrame = Sample(419, 40, DeathDuration, false);
            Write(properties);
        }
        public void Advance(MaterialPropertyBlock properties, Vector3 localVelocity,
            bool grounded, bool crouching, bool dashing, bool attacking, bool dead)
        {
            if(dead)BeginDeath();
            AdvanceCastAnticipation(grounded, dashing, attacking, dead);
            AdvanceBark(grounded, dashing, attacking, dead);
            // 올라타기는 보행 주기를 멈추고 네 발의 목표점을 순서대로 짚습니다.
            if(!dying && motor && motor.IsMantling)
            {
                Select(Motion.Rest);currentFrame=new Vector4(289,289,0,0);
                transition=Mathf.Min(1,transition+Time.deltaTime/blendSeconds);
                Write(properties);return;
            }
            float speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            float dt=dying ? Time.unscaledDeltaTime : Time.deltaTime;
            if(dying) deathTime+=dt;
            else
            {
                bool moving=speed>.12f;
                bool available=grounded&&!dashing&&!attacking&&!crouching&&!moving&&!IsCastAnticipating&&!IsBarking&&!IsBambooShoving;
                if(!available)ScheduleStretch();
                else stillTime+=dt;
                Motion next=Motion.Rest;
                // 제공된 Crouch는 제자리 앉기이므로 이동할 때 반복해 미끄러지지 않게 합니다.
                if(crouching&&!moving)next=Motion.Crouch;
                else if(moving)
                {
                    float runningThreshold=runThreshold+(current==Motion.Run ? -.2f : .2f);
                    next = !crouching && speed > runningThreshold ? Motion.Run : Motion.Walk;
                }
                else if(available && (current==Motion.Stretch || stillTime>=nextStretch))next=Motion.Stretch;
                if(current==Motion.Stretch && elapsed>=4.3f){next=Motion.Rest;ScheduleStretch();}
                // 시전 예고는 한 번만 재생하고, 끝나면 기존 보행 선택으로 돌아갑니다.
                if(IsCastAnticipating||IsBarking)next=Motion.Rest;
                // 점프·대시는 제공된 보행을 억지로 반복하지 않고 현재 자세를 유지합니다.
                if(grounded&&!dashing)Select(next);
                if(!grounded||dashing){Write(properties);return;}
            }
            float rate=1;
            if(current==Motion.Walk)rate=Mathf.Clamp(speed/2f,.55f,1.6f);
            if(current==Motion.Run)rate=Mathf.Clamp(speed/4f,.65f,1.6f);
            elapsed+=dt*rate;
            transition=Mathf.Min(1,transition+dt/blendSeconds);
            switch(current)
            {
                case Motion.Walk: currentFrame=Sample(0,81,elapsed,true);break;
                case Motion.Run: currentFrame=Sample(179,23,elapsed,true);break;
                case Motion.Crouch: currentFrame=Sample(202,87,elapsed,true);break;
                case Motion.Stretch: currentFrame=Sample(289,130,elapsed,false);break;
                case Motion.Death: currentFrame=Sample(419,40,deathTime,false);break;
                default: currentFrame=new Vector4(289,289,0,0);break;
            }
            Write(properties);
        }
        static Vector4 Sample(int start,int count,float seconds,bool loop)
        {
            float frame=loop ? Mathf.Repeat(seconds*30,count-1) : Mathf.Min(seconds*30,count-1);
            int first=Mathf.FloorToInt(frame);
            return new Vector4(start+first,start+Mathf.Min(first+1,count-1),frame-first,0);
        }
        void Write(MaterialPropertyBlock properties)
        {
            properties.SetVector(Frames,currentFrame);
            properties.SetVector(Previous,previousFrame);
            properties.SetFloat(Blend,Mathf.SmoothStep(0,1,transition));
            properties.SetFloat(BarkJaw, BarkJawWeight);
            ApplyGrounding(properties);
        }
    }
}
