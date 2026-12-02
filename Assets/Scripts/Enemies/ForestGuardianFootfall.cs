using UnityEngine;

namespace DogLife
{
    // 걷기 클립의 접지 이벤트를 받아 기존 Hierarchy의 입자 시스템을 재사용합니다.
    public sealed class ForestGuardianFootfall : MonoBehaviour
    {
        public Transform frontLeft, frontRight, hindLeft, hindRight;
        public ParticleSystem dust, stones, petals;
        [Min(0)] public float nearShake = .07f;
        [Min(1)] public float shakeDistance = 40f;
        public BoxCollider bossGround;
        public ForestGuardianEncounter encounter;
        [Range(0, 1)] public float distantShakeRatio = .3f;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly float[] lastContact = { -100, -100, -100, -100 };
        readonly float[] scrapeUntil = new float[2];
        readonly float[] nextScrape = new float[2];
        PlayerCamera playerCamera;

        public void GuardianFootContact(AnimationEvent contact)
        {
            if (!isActiveAndEnabled || contact.animatorClipInfo.weight < .5f) return;
            // 멈춘 자세와 걷기 전환 잔여 프레임에서는 발소리·진동을 반복하지 않습니다.
            if (encounter && !encounter.Walking) return;
            Land(contact.intParameter);
        }

        // 테스트와 실제 애니메이션이 동일한 접지 처리를 사용합니다.
        public void Land(int index, bool playAudio = true)
        {
            if (index < 0 || index > 3 || Time.time - lastContact[index] < .5f) return;
            Transform foot = Foot(index);
            Vector3 point;
            if (!foot || !Ground(foot, out point)) return;
            lastContact[index] = Time.time;
            var net=GetComponent<ValleyNetworkBoss>();if(net)net.FootContact(index,playAudio);
            bool front = index < 2;
            Emit(dust, point, front ? 48 : 14, 0);
            if (front)
            {
                Emit(stones, point, 13, 1);
                Emit(petals, point, 18, 2);
                scrapeUntil[index] = Time.time + .65f;
                nextScrape[index] = Time.time + .2f;
            }
            if (playAudio) GameAudio.Play("Golem_Footstep", point, front ? .48f : .2f,
                Random.Range(.68f, .76f), minimumInterval: .12f, spatialRange: 24);
            if (front && playAudio) GameAudio.Play("Scarecrow_Footstep", point, .17f, .75f,
                minimumInterval: .15f, spatialRange: 16);
            if (!front) return;
            if (!playerCamera || !playerCamera.isActiveAndEnabled)
                foreach (var candidate in FindObjectsByType<PlayerCamera>(FindObjectsSortMode.None))
                    if (candidate.isActiveAndEnabled && candidate.readInput) { playerCamera = candidate; break; }
            if (!playerCamera || !playerCamera.isActiveAndEnabled || !playerCamera.readInput) return;
            var listener = playerCamera.target ? playerCamera.target : playerCamera.transform;
            float distance = Vector3.Distance(listener.position, point);
            // 보스 땅에서는 거리별로 약해지되, 먼 가장자리에도 접지감을 남깁니다.
            if (bossGround)
            {
                var local = bossGround.transform.InverseTransformPoint(listener.position);
                if (!new Bounds(bossGround.center, bossGround.size).Contains(local)) return;
                float fade = Mathf.SmoothStep(0, 1, Mathf.Clamp01(distance / shakeDistance));
                playerCamera.AddImpactShake(nearShake * Mathf.Lerp(1, distantShakeRatio, fade), .16f);
            }
            else if (distance < shakeDistance)
                playerCamera.AddImpactShake(nearShake * (1 - distance / shakeDistance), .16f);
        }

        // 돌진 제동은 새 입자를 만들지 않고 기존 흙먼지와 돌조각을 재사용합니다.
        public void Drag(int index)
        {
            if (index < 0 || index > 1 || Time.time < nextScrape[index]) return;
            nextScrape[index] = Time.time + .12f;
            Vector3 point;
            if (!Foot(index) || !Ground(Foot(index), out point)) return;
            Emit(dust, point, 9, 3); Emit(stones, point, 2, 1);
        }

        void LateUpdate()
        {
            // 짚은 손이 몸을 끌어오는 짧은 구간에만 소량의 흙을 긁습니다.
            for (int i = 0; i < 2; i++)
                if (Time.time < scrapeUntil[i] && Time.time >= nextScrape[i])
                {
                    nextScrape[i] = Time.time + .15f;
                    Vector3 point;
                    if (Foot(i) && Ground(Foot(i), out point)) Emit(dust, point, 5, 3);
                }
        }

        Transform Foot(int index)
        { return index == 0 ? frontLeft : index == 1 ? frontRight : index == 2 ? hindLeft : hindRight; }

        bool Ground(Transform foot, out Vector3 point)
        {
            point = foot.position;
            int count = Physics.RaycastNonAlloc(point + Vector3.up * .6f, Vector3.down,
                hits, 3.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.transform.IsChildOf(transform) || hit.normal.y < .5f || hit.distance >= nearest) continue;
                if (hit.collider.GetComponentInParent<CombatHealth>()) continue;
                nearest = hit.distance; point = hit.point + Vector3.up * .045f;
            }
            return nearest < float.MaxValue;
        }

        void Emit(ParticleSystem system, Vector3 point, int count, int kind)
        {
            if (!system) return;
            if (!system.isPlaying) system.Play(false);
            for (int i = 0; i < count; i++)
            {
                float angle = Random.value * Mathf.PI * 2;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                bool rock = kind == 1, petal = kind == 2, scrape = kind == 3;
                float speed = rock ? Random.Range(.6f, 1.4f) : petal ? Random.Range(.5f, 1.15f) : Random.Range(.45f, .95f);
                var p = new ParticleSystem.EmitParams
                {
                    position = point + radial * Random.Range(.3f, scrape ? .5f : .95f) + Vector3.up * (rock || petal ? .08f : .25f),
                    velocity = radial * speed + Vector3.up * (rock ? Random.Range(1.3f, 2f) : petal ? Random.Range(.65f, 1.1f) : Random.Range(.18f, .35f)),
                    startLifetime = rock ? .75f : petal ? Random.Range(1.3f, 1.8f) : Random.Range(1.15f, 1.65f),
                    startSize = rock ? Random.Range(.08f, .15f) : petal ? Random.Range(.14f, .23f) : Random.Range(.75f, scrape ? .9f : 1.55f),
                    rotation = Random.Range(0f, 360f),
                    angularVelocity = petal ? Random.Range(-150f, 150f) : rock ? 90f : Random.Range(-15f, 15f),
                    startColor = rock ? new Color(.40f, .34f, .27f, 1) : petal ? new Color(1, .60f, .76f, 1) : new Color(1, .95f, .85f, scrape ? .6f : .95f)
                };
                system.Emit(p, 1);
            }
        }

        void OnDisable()
        {
            // 재입장할 때 이전 입자와 접지 대기 상태가 남지 않도록 정리합니다.
            for (int i = 0; i < 2; i++) scrapeUntil[i] = 0;
            for (int i = 0; i < 4; i++) lastContact[i] = -100;
            if (dust) dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (stones) stones.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (petals) petals.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
