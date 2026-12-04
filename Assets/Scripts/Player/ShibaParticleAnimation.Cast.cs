using UnityEngine;

namespace DogLife
{
    public sealed partial class ShibaParticleAnimation
    {
        [Header("시전 예고 동작")]
        [SerializeField, Range(.3f, 1f)] float castAnticipationDuration = .48f;
        [SerializeField, Range(.05f, .3f)] float castBodyLowering = .22f;
        [SerializeField, Range(.05f, .25f)] float castPawLift = .16f;
        [SerializeField, Range(0, .15f)] float castForwardStep = .09f;
        readonly Vector3[] castPawTargets = new Vector3[4];
        readonly Vector3[] castToeOffsets = new Vector3[4];
        readonly Quaternion[] castAnkleRotations = new Quaternion[4];
        float castElapsed, castPoseWeight;
        bool castPlaying;

        public bool IsCastAnticipating => castPlaying;
        public float CastAnticipationDuration => Mathf.Max(.3f, castAnticipationDuration);
        public float CastAnticipationProgress => Mathf.Clamp01(castElapsed / Mathf.Max(.3f, castAnticipationDuration));

        void ResetCastAnticipation()
        {
            castPlaying = false;
            castElapsed = castPoseWeight = 0;
        }

        // 무기·피해·마나와 분리된 몸 동작입니다. 실제 스킬에서도 이 진입점을 재사용합니다.
        public bool TryPlayCastAnticipation(float startElapsed = 0)
        {
            if (!isActiveAndEnabled || dying || castPlaying || castPoseWeight > .01f || barkPlaying || barkPoseWeight > .01f
                || !motor || !motor.UsesValleyControls || !motor.Grounded || motor.Crouching
                || motor.IsDashing || motor.IsKnockedBack || motor.IsMantling
                || !skeleton || !particleRenderer || pixels == null || startElapsed >= CastAnticipationDuration) return false;
            castPlaying = true;
            // 늦게 받은 네트워크 시전도 검과 같은 지점에서 예고 동작을 재생합니다.
            castElapsed = Mathf.Max(0, startElapsed);
            castPoseWeight = 1;
            ScheduleStretch();
            Select(Motion.Rest);
            return true;
        }

        void AdvanceCastAnticipation(bool grounded, bool dashing, bool attacking, bool dead)
        {
            if (dead || dying) { ResetCastAnticipation(); return; }
            // 미리보기 도중 이동·대시·점프·피격이 시작되면 기본 동작이 우선합니다.
            bool moving = motor && (motor.MoveInput.sqrMagnitude > .01f
                || Vector3.ProjectOnPlane(motor.LocomotionVelocity, Vector3.up).sqrMagnitude > .09f);
            if (castPlaying && (!grounded || dashing || attacking || moving
                || motor && (motor.Crouching || motor.IsKnockedBack || motor.IsMantling)))
                castPlaying = false;
            if (castPlaying)
            {
                castElapsed = Mathf.Min(castElapsed + Time.deltaTime, castAnticipationDuration);
                if (castElapsed >= castAnticipationDuration) castPlaying = false;
            }
            else castPoseWeight = Mathf.MoveTowards(castPoseWeight, 0, Time.deltaTime / .08f);
        }

        static float CastRamp(float t, float from, float to)
            => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));
        static float CastPulse(float t, float start, float peak, float release, float end)
            => CastRamp(t, start, peak) * (1 - CastRamp(t, release, end));

        void ApplyCastAnticipationPose()
        {
            if (castPoseWeight <= 0 || dying) return;
            float t = CastAnticipationProgress;
            float load = CastPulse(t, 0, .27f, .59f, 1) * castPoseWeight;
            float lift = CastPulse(t, .27f, .45f, .59f, .79f) * castPoseWeight;
            float step = CastPulse(t, .62f, .78f, .85f, 1) * castPoseWeight;
            float settle = CastPulse(t, .77f, .82f, .87f, 1) * castPoseWeight;
            for (int leg = 0; leg < 4; leg++)
            {
                castPawTargets[leg] = Joint(Legs[leg, 3]);
                castToeOffsets[leg] = castPawTargets[leg] - Joint(Legs[leg, 2]);
                castAnkleRotations[leg] = skin[Legs[leg, 2]].rotation;
            }

            // 몸을 압축 스케일하지 않고 골격을 낮춰, 팔꿈치와 무릎이 실제로 접히게 합니다.
            var weightShift = Matrix4x4.Translate(new Vector3(0, -castBodyLowering * load - .018f * settle, -.055f * load));
            var brace = Around(new Vector3(0, .67f, -.08f), Quaternion.Euler(7 * load, -4 * lift, -2 * lift));
            for (int i = 0; i < skin.Length; i++) skin[i] = weightShift * brace * skin[i];

            // 시선은 전방에 남겨 두고, 들어 올릴 앞발만 몸 가까이 접습니다.
            var look = Around(Joint(6), Quaternion.Euler(-7 * load, 2 * lift, 0));
            skin[6] = look * skin[6];
            skin[7] = look * skin[7];
            for (int leg = 0; leg < 4; leg++)
            {
                int upper = Legs[leg, 0], lower = Legs[leg, 1], ankle = Legs[leg, 2], toe = Legs[leg, 3];
                float spread = (leg % 2 == 0 ? 1 : -1) * (leg < 2 ? .035f : .018f) * load;
                Vector3 target = castPawTargets[leg] + Vector3.right * spread;
                if (leg == 0) target += new Vector3(0, castPawLift * lift, .025f * lift + castForwardStep * step);
                // 발끝 목표를 발목 목표로 바꿔 풀어야 무릎을 접을 때 발이 옆으로 밀리지 않습니다.
                var curl = Quaternion.Euler(leg == 0 ? -22 * lift : 0, 0, 0);
                Vector3 ankleTarget = target - curl * castToeOffsets[leg];
                SolveLeg(upper, lower, ankle, toe, ankleTarget - Joint(ankle), Vector3.up, 0);
                var keepPaw = Around(Joint(ankle), curl * castAnkleRotations[leg] * Quaternion.Inverse(skin[ankle].rotation));
                skin[ankle] = keepPaw * skin[ankle];
                skin[toe] = keepPaw * skin[toe];
            }
        }
    }
}
