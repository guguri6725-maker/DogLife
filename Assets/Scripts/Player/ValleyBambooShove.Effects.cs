using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyBambooShove
    {
        [Tooltip("Hierarchy에서 제작한 준비·돌풍·지면·명중 이펙트입니다.")]
        public ParticleSystem chargeLeaves, pushGust, groundWake, impactBurst;
        public LineRenderer[] windAccents;
        float nextWakeDistance;

        void BeginShoveEffects()
        {
            ClearShoveEffects();
            if (chargeLeaves) chargeLeaves.Play();
        }

        void ReleaseShoveEffects()
        {
            if (chargeLeaves) chargeLeaves.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (pushGust) pushGust.Play();
            nextWakeDistance = previousDistance;
        }

        void UpdateWindAccents(float age, float fade)
        {
            if (windAccents == null) return;
            float prepare = Mathf.Clamp01(age / anticipation);
            float strength = released ? fade * .62f : prepare * prepare * .18f;
            for (int i = 0; i < windAccents.Length; i++)
            {
                var line = windAccents[i];
                if (!line) continue;
                line.enabled = age > .12f && age < anticipation + strikeSeconds + .2f;
                line.transform.localScale = Vector3.one * (released ? 1 + (age - anticipation) * .55f : Mathf.Lerp(1.12f, .94f, prepare));
                properties.Clear(); properties.SetFloat("_Strength", strength);
                line.SetPropertyBlock(properties);
            }
        }

        void UpdateGroundWake(float travel)
        {
            if (!groundWake || !released) return;
            // 이동 거리에 맞춰 발산하므로 프레임 속도와 관계없이 짧은 흙먼지 자국을 남깁니다.
            var right = Vector3.Cross(Vector3.up, direction);
            while (nextWakeDistance <= travel)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var point = releaseOrigin + direction * nextWakeDistance + right * side * width * .38f;
                    RaycastHit floor;
                    if (Physics.Raycast(point + Vector3.up, Vector3.down, out floor, 4, 1 << 8, QueryTriggerInteraction.Ignore))
                    {
                        var emit = new ParticleSystem.EmitParams
                        {
                            position = floor.point + Vector3.up * .08f,
                            velocity = direction * .8f + right * side * .5f + Vector3.up * .15f
                        };
                        groundWake.Emit(emit, 2);
                    }
                }
                nextWakeDistance += .24f;
            }
        }

        void EmitImpactBurst(Vector3 point)
        {
            if (!impactBurst) return;
            var right = Vector3.Cross(Vector3.up, direction);
            for (int i = 0; i < 9; i++)
            {
                float angle = i * Mathf.PI * 2 / 9;
                var spread = right * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);
                var emit = new ParticleSystem.EmitParams
                { position = point, velocity = direction * 1.1f + spread * 2.4f, rotation = angle * Mathf.Rad2Deg };
                impactBurst.Emit(emit, 1);
            }
        }

        void ClearShoveEffects()
        {
            if (chargeLeaves) chargeLeaves.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (pushGust) pushGust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (groundWake) groundWake.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactBurst) impactBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
