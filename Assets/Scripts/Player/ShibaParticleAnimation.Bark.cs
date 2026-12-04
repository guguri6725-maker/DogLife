using UnityEngine;

namespace DogLife
{
    public sealed partial class ShibaParticleAnimation
    {
        [Header("짖기 동작")]
        [SerializeField, Min(.1f)] float barkAnticipationDuration = .7f;
        [SerializeField, Min(.1f)] float barkRecoveryDuration = .25f;
        [SerializeField, Range(.05f, .25f)] float barkBodyLowering = .14f;
        static readonly int BarkJaw = Shader.PropertyToID("_BarkJaw");
        readonly Vector3[] barkPawTargets = new Vector3[4];
        readonly Vector3[] barkToeOffsets = new Vector3[4];
        readonly Quaternion[] barkAnkleRotations = new Quaternion[4];
        float barkElapsed, barkPoseWeight;
        bool barkPlaying;

        public bool IsBarking => barkPlaying;
        public float BarkReleaseTime => Mathf.Max(.1f, barkAnticipationDuration);
        public float BarkDuration => BarkReleaseTime + Mathf.Max(.1f, barkRecoveryDuration);
        public float BarkElapsed => barkElapsed;
        public float BarkJawWeight => BarkPulse(barkElapsed, BarkReleaseTime, BarkReleaseTime + .035f,
            BarkReleaseTime + .075f, BarkReleaseTime + .18f) * barkPoseWeight;

        void ResetBark()
        {
            barkPlaying = false;
            barkElapsed = barkPoseWeight = 0;
        }

        // 효과와 분리된 동작 진입점입니다. 짖음은 정확히 예고 시간이 끝난 뒤 시작합니다.
        public bool TryPlayBark(float startElapsed = 0)
        {
            if (!isActiveAndEnabled || dying || barkPlaying || barkPoseWeight > .01f
                || castPlaying || castPoseWeight > .01f || !motor || !motor.UsesValleyControls
                || !motor.Grounded || motor.Crouching || motor.IsDashing || motor.IsKnockedBack || motor.IsMantling
                || !skeleton || !particleRenderer || pixels == null || startElapsed >= BarkDuration) return false;
            barkElapsed = Mathf.Max(0, startElapsed);
            barkPoseWeight = 1;
            barkPlaying = true;
            motor.StopForBarkPose(this);
            ScheduleStretch();
            Select(Motion.Rest);
            return true;
        }

        public void CancelBark() { barkPlaying = false; }

        void AdvanceBark(bool grounded, bool dashing, bool attacking, bool dead)
        {
            if (dead || dying) { ResetBark(); return; }
            // 이동 입력은 동작을 취소하지 않습니다. 피격·낙하·다른 행동으로 중단되면 이동 잠금도 풀립니다.
            if (barkPlaying && (!grounded || dashing || attacking
                || motor && (motor.Crouching || motor.IsKnockedBack || motor.IsMantling)))
                barkPlaying = false;
            if (barkPlaying)
            {
                barkElapsed = Mathf.Min(barkElapsed + Time.deltaTime, BarkDuration);
                if (barkElapsed >= BarkDuration) barkPlaying = false;
            }
            else barkPoseWeight = Mathf.MoveTowards(barkPoseWeight, 0, Time.deltaTime / .10f);
        }

        static float BarkPulse(float t, float start, float peak, float release, float end)
            => CastRamp(t, start, peak) * (1 - CastRamp(t, release, end));

        void ApplyBarkPose()
        {
            if (barkPoseWeight <= 0 || dying) return;
            float t = barkElapsed, release = BarkReleaseTime;
            float settle = 1 - CastRamp(t, release + .08f, BarkDuration);
            float brace = CastRamp(t, 0, release * .22f) * settle * barkPoseWeight;
            float crouch = BarkPulse(t, 0, release * .56f, release * .60f, release) * barkPoseWeight;
            float inhale = CastRamp(t, release * .24f, release * .94f)
                * (1 - CastRamp(t, release, release + .10f)) * barkPoseWeight;
            float thrust = BarkPulse(t, release, release + .035f, release + .07f, BarkDuration) * barkPoseWeight;
            for (int leg = 0; leg < 4; leg++)
            {
                barkPawTargets[leg] = Joint(Legs[leg, 3]);
                barkToeOffsets[leg] = barkPawTargets[leg] - Joint(Legs[leg, 2]);
                barkAnkleRotations[leg] = skin[Legs[leg, 2]].rotation;
            }

            // 골격의 무게중심을 낮췄다가 되돌립니다. 캐릭터 루트나 콜라이더는 움직이지 않습니다.
            var shift = Matrix4x4.Translate(new Vector3(0, -barkBodyLowering * crouch - .045f * inhale,
                -.055f * inhale + .045f * thrust));
            var body = Around(new Vector3(0, .70f, -.15f), Quaternion.Euler(6 * crouch - 4 * inhale + 4 * thrust, 0, 0));
            for (int i = 0; i < skin.Length; i++) skin[i] = shift * body * skin[i];

            // 가슴→목→머리를 차례로 들고, 발동 순간 머리를 앞으로 내밉니다.
            var chest = Around(Joint(4), Quaternion.Euler(-5 * inhale + 4 * thrust, 0, 0));
            for (int i = 4; i <= 17; i++) skin[i] = chest * skin[i];
            var neck = Around(Joint(6), Quaternion.Euler(-13 * inhale + 8 * thrust - 5 * crouch, 0, 0));
            skin[6] = neck * skin[6]; skin[7] = neck * skin[7];
            var head = Around(Joint(7), Quaternion.Euler(-7 * inhale + 8 * thrust, 0, 0));
            skin[7] = head * skin[7];
            var tail = Around(Joint(18), Quaternion.Euler(-7 * brace, 0, 0));
            for (int i = 18; i <= 20; i++) skin[i] = tail * skin[i];

            // 앞발을 벌려 디딘 뒤 같은 접촉점을 유지하도록 다리 IK를 다시 풉니다.
            for (int leg = 0; leg < 4; leg++)
            {
                int upper = Legs[leg, 0], lower = Legs[leg, 1], ankle = Legs[leg, 2], toe = Legs[leg, 3];
                float spread = (leg % 2 == 0 ? 1 : -1) * (leg < 2 ? .05f : .022f) * brace;
                Vector3 target = barkPawTargets[leg] + new Vector3(spread, 0, leg < 2 ? .035f * brace : 0);
                Vector3 ankleTarget = target - barkToeOffsets[leg];
                SolveLeg(upper, lower, ankle, toe, ankleTarget - Joint(ankle), Vector3.up, 0);
                var keepPaw = Around(Joint(ankle), barkAnkleRotations[leg] * Quaternion.Inverse(skin[ankle].rotation));
                skin[ankle] = keepPaw * skin[ankle]; skin[toe] = keepPaw * skin[toe];
            }
        }
    }
}
