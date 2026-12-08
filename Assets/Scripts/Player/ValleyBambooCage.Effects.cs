using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyBambooCage
    {
        [Tooltip("프리팹 Hierarchy에서 만든 소환용 파티클을 연결합니다.")]
        public ParticleSystem summonDust, earthChips, stemLeaves;
        bool[] rootBurst, crownBurst;

        void ResetSummonEffects(float age)
        {
            ClearSummonEffects();
            rootBurst = new bool[StemCount]; crownBurst = new bool[StemCount];
            // 이미 세워진 감옥을 뒤늦게 수신했을 때 소환 먼지가 다시 폭발하지 않습니다.
            for (int i = 0; i < StemCount; i++)
            { rootBurst[i] = age > .3f; crownBurst[i] = age > .8f; }
        }

        void ClearSummonEffects()
        {
            if (summonDust) summonDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (earthChips) earthChips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (stemLeaves) stemLeaves.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void UpdateSummonEffects(float age)
        {
            if (rootBurst == null) return;
            for (int i = 0; i < StemCount; i++)
            {
                float delay = (i % 4) * .025f;
                if (!rootBurst[i] && age >= delay + .025f)
                {
                    rootBurst[i] = true;
                    // 원 전체를 평면으로 덮지 않고 각 줄기의 실제 발밑에서 흙이 튑니다.
                    var floor = stems[i].position + Vector3.up * .08f;
                    EmitAround(summonDust, floor, i, 6, .2f, .65f, .22f);
                    EmitAround(earthChips, floor, i, 3, .13f, 1.1f, 1.65f);
                    EmitAround(stemLeaves, floor, i, 2, .14f, .45f, 1.9f);
                }
                if (!crownBurst[i] && age >= delay + growSeconds * .72f)
                {
                    crownBurst[i] = true;
                    EmitAround(stemLeaves, stems[i].TransformPoint(Vector3.up * 2.2f),
                        i + 16, 3, .18f, .8f, .65f);
                }
            }
        }

        void PlayBreakEffects()
        {
            for (int i = 0; i < StemCount; i++)
            {
                var joint = stems[i].TransformPoint(topPositions[i]);
                EmitAround(stemLeaves, joint, i + 32, 2, .12f, 1.1f, .8f);
                EmitAround(earthChips, joint, i + 48, 2, .08f, .7f, .65f);
            }
        }

        static void EmitAround(ParticleSystem system, Vector3 center, int seed, int count,
            float radius, float outwardSpeed, float lift)
        {
            if (!system) return;
            // 기존 파티클에 위치·속도만 전달합니다. 크기·색·수명은 Inspector에서 조절합니다.
            for (int j = 0; j < count; j++)
            {
                float angle = Variation(seed * 7 + j, 14) * Mathf.PI * 2;
                var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var emit = new ParticleSystem.EmitParams
                {
                    position = center + radial * radius * Variation(seed + j, 15),
                    velocity = radial * outwardSpeed + Vector3.up * lift * Mathf.Lerp(.65f, 1.2f, Variation(seed + j, 16)),
                    rotation = Variation(seed + j, 17) * 360
                };
                system.Emit(emit, 1);
            }
        }
    }
}
