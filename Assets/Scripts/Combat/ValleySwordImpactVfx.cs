using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // 강아지 폭발에서 복제한 입자 프리팹을 재생합니다. 피해 판정은 만들지 않습니다.
    public sealed class ValleySwordImpactVfx : MonoBehaviour
    {
        public ParticleSystem flash, plumes, sparks, embers, smoke;
        [Range(.1f, 1)] public float size = .62f;
        public bool sweepBurst;
        public Color flameColor = new Color(1, .61f, .16f, 1);
        public Color sparkColor = new Color(1, .87f, .64f, 1);
        static ValleySwordImpactVfx prefab;
        static ValleySwordImpactVfx sweepPrefab;
        static readonly List<ValleySwordImpactVfx> active = new List<ValleySwordImpactVfx>();
        static readonly List<ValleySwordImpactVfx> activeSweeps = new List<ValleySwordImpactVfx>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetInstances()
        {
            active.Clear(); activeSweeps.Clear();
            prefab = null; sweepPrefab = null;
        }

        internal static void SpawnSweep(Vector3 point)
        {
            if (!sweepPrefab) sweepPrefab = Resources.Load<ValleySwordImpactVfx>("ValleySwordSweepBurst");
            if (!sweepPrefab) return;
            activeSweeps.RemoveAll(fx => !fx);
            // 궤적 폭발은 명중 폭발과 별도로 제한해 실제 타격 연출을 밀어내지 않습니다.
            if (activeSweeps.Count >= 32) return;
            var fx = Instantiate(sweepPrefab, point, Quaternion.identity);
            activeSweeps.Add(fx);
            fx.Play(point);
            Destroy(fx.gameObject, .7f);
        }

        internal static bool Spawn(Vector3 point, Vector3 direction)
        {
            if (!prefab) prefab = Resources.Load<ValleySwordImpactVfx>("ValleySwordImpact");
            if (!prefab) return false;
            active.RemoveAll(fx => !fx);
            // 휠윈드가 여러 적을 때려도 화면을 폭발로 가득 채우지 않도록 제한합니다.
            if (active.Count >= 16) return true;
            var fx = Instantiate(prefab, point, Quaternion.identity);
            active.Add(fx);
            fx.Play(point - direction.normalized * .08f);
            Destroy(fx.gameObject, 1.15f);
            return true;
        }

        void Play(Vector3 point)
        {
            if (sweepBurst)
            {
                // 검이 지난 위치에 작은 화염 덩어리가 터지고 불티와 잔연기가 빠르게 사라집니다.
                Burst(flash, point, 1, 0, 0, 1.9f, 1.9f, .10f, .10f, sparkColor);
                Burst(plumes, point, 5, 2.8f, 4.8f, .9f, 1.4f, .20f, .32f, flameColor);
                Burst(sparks, point, 8, 4.5f, 8, .035f, .065f, .16f, .30f, sparkColor);
                Burst(embers, point, 4, 1.5f, 3, .04f, .065f, .30f, .50f, sparkColor);
                Burst(smoke, point, 2, 1, 2.2f, .55f, .85f, .32f, .48f, new Color(.32f, .24f, .17f, .42f));
                return;
            }
            // 원본 폭발의 팽창·불티·잔연기를 유지하되 검 명중에 맞게 짧고 작게 재생합니다.
            Burst(flash, point, 1, 0, 0, 2.15f, 2.15f, .13f, .13f, flameColor);
            Burst(plumes, point, 8, 2.6f, 5, .85f, 1.45f, .30f, .50f, flameColor);
            Burst(sparks, point, 22, 4, 9, .025f, .055f, .20f, .40f, sparkColor);
            Burst(embers, point, 12, 1.4f, 3.6f, .025f, .05f, .48f, .85f, sparkColor);
            Burst(smoke, point, 5, 1.2f, 2.6f, .6f, 1.1f, .55f, .88f, new Color(.30f, .26f, .22f, .6f));
        }

        void Burst(ParticleSystem particles, Vector3 point, int count, float speedMin, float speedMax,
            float sizeMin, float sizeMax, float lifeMin, float lifeMax, Color tint)
        {
            if (!particles) return;
            for (int i = 0; i < count; i++)
            {
                float y = 1 - 2 * (i + .5f) / count;
                float angle = i * 2.399963f + Random.Range(-.16f, .16f);
                float radius = Mathf.Sqrt(1 - y * y);
                var direction = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                if (particles == embers || particles == smoke) direction.y = Mathf.Abs(direction.y) * .6f + .15f;
                var emit = new ParticleSystem.EmitParams {
                    position = point + direction * (.06f * size),
                    velocity = direction * (Random.Range(speedMin, speedMax) * size),
                    startSize = Random.Range(sizeMin, sizeMax) * size,
                    startLifetime = Random.Range(lifeMin, lifeMax), startColor = tint,
                    rotation = Random.Range(0, 360)
                };
                particles.Emit(emit, 1);
            }
        }
    }
}
