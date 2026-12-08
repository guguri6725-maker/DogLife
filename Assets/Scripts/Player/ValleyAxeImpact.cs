using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // Hierarchy에서 제작한 도끼 전용 입자를 재생합니다. 이펙트에는 피해 판정이 없습니다.
    public sealed class ValleyAxeImpact : MonoBehaviour
    {
        public ParticleSystem core, chips, sparks, smoke, ring, scar, embers;
        [Min(.1f), Tooltip("강화 폭발의 크기와 불티 확산만 조절합니다. 피해 판정에는 영향을 주지 않습니다.")]
        public float enhancementExplosionScale = 1f;
        static readonly List<ValleyAxeImpact> sweeps = new List<ValleyAxeImpact>();

        public static void Contact(BasicWeaponCombat combat, Vector3 point, Vector3 direction, float power, bool enhanced = false)
        {
            if (!combat || !combat.floatingAxePrefab) return;
            var prefab = combat.floatingAxePrefab.impactPrefab;
            if (prefab) Instantiate(prefab, point, Quaternion.identity).Burst(direction, power >= 1.4f, false, enhanced);
            combat.AxeContactFeedback(power >= 1.4f);
        }

        // 기본 공격의 실제 날 경로에만 작은 폭발을 남깁니다. 피해나 카메라 반동은 추가하지 않습니다.
        internal static void Sweep(ValleyAxeImpact prefab, Vector3 point, Vector3 direction, bool heavy)
        {
            if (!prefab) return;
            sweeps.RemoveAll(fx => !fx);
            if (sweeps.Count >= 24) return;
            var fx = Instantiate(prefab, point, Quaternion.identity);
            sweeps.Add(fx);
            fx.EnhancedFlare(point, direction, heavy ? .66f : .53f, true);
            Destroy(fx.gameObject, .9f);
        }

        public void Burst(Vector3 direction, bool heavy, bool ground, bool enhanced = false)
        {
            float scale = heavy ? 1.38f : 1f;
            var forward = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            var origin = transform.position + Vector3.up * (ground ? .08f : 0);
            // 첫 섬광은 짧게 터지고, 후속 먼지는 조금 늦게 퍼져 명중 지점을 가리지 않습니다.
            Emit(core, origin, Vector3.zero, (ground ? 2.35f : 1.95f) * scale, .11f, new Color(.85f, .92f, 1f, .8f));
            if (ground)
            {
                Emit(ring, origin, Vector3.zero, 4.6f * scale, .32f, new Color(.67f, .79f, .92f, .34f));
                Emit(scar, transform.position + Vector3.up * .025f, Vector3.zero, 2.8f * scale, .75f,
                    new Color(.2f, .15f, .11f, .58f), Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg);
            }
            for (int i = 0; i < (ground ? 20 : heavy ? 12 : 8); i++)
            {
                var outward = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * forward;
                var velocity = outward * Random.Range(.9f, 3.0f) + Vector3.up * Random.Range(1.0f, 3.4f);
                if (!ground) velocity = velocity * .65f + forward * Random.Range(1.6f, 3.4f);
                // 몸의 명중 파편은 작고 밝게, 지면의 파편은 묵직하게 구분합니다.
                var chipColor = ground
                    ? Color.Lerp(new Color(.24f, .25f, .25f, 1), new Color(.68f, .70f, .67f, 1), Random.value)
                    : Color.Lerp(new Color(.65f, .59f, .48f, 1), new Color(1f, .86f, .64f, 1), Random.value);
                Emit(chips, origin + outward * .12f, velocity * scale,
                    Random.Range(ground ? .09f : .065f, ground ? .22f : .17f) * scale,
                    Random.Range(.34f, .58f), chipColor);
            }
            for (int i = 0; i < (heavy ? 36 : 24); i++)
            {
                var scatter = Random.onUnitSphere;
                if (ground) scatter.y = Mathf.Abs(scatter.y) * .65f;
                Emit(sparks, origin, (scatter * Random.Range(2.2f, 5.8f) + forward) * scale,
                    Random.Range(.035f, .085f) * scale, Random.Range(.18f, .34f), new Color(.88f, .94f, 1f, .85f));
            }
            StartCoroutine(Aftershock(origin, forward, scale, ground));
            if (enhanced) EnhancedFlare(origin, forward, scale, false);
            Destroy(gameObject, 1.4f);
        }

        void EnhancedFlare(Vector3 origin, Vector3 direction, float scale, bool sweep)
        {
            // 궤적·명중·내려찍기의 강화 폭발을 같은 비율로 넓힙니다.
            scale *= enhancementExplosionScale;
            // 도끼 전용 압력 섬광을 여러 덩어리로 터뜨려 기존 파편·먼지 위에 강화 폭발을 얹습니다.
            var forward = direction.sqrMagnitude > .01f ? direction.normalized : Vector3.forward;
            Emit(core, origin, Vector3.zero, 2.25f * scale, .14f, new Color(1f, .82f, .42f, .95f));
            for (int i = 0; i < (sweep ? 4 : 7); i++)
            {
                var outward = Random.onUnitSphere;
                Emit(core, origin + outward * .16f * scale,
                    (outward * Random.Range(1.4f, 2.6f) + forward * .45f) * scale,
                    Random.Range(.8f, 1.3f) * scale, Random.Range(.16f, .25f),
                    new Color(1f, Random.Range(.36f, .58f), .08f, .65f));
            }
            for (int i = 0; i < (sweep ? 9 : 24); i++)
            {
                var outward = Random.onUnitSphere;
                Emit(sparks, origin, (outward * Random.Range(3f, 6.5f) + forward) * scale,
                    Random.Range(.04f, .075f) * scale, Random.Range(.18f, .32f), new Color(1f, .82f, .4f, 1));
                if (i % 3 == 0)
                    Emit(embers, origin, (outward * 1.6f + Vector3.up) * scale,
                        .06f * scale, .55f, new Color(1f, .48f, .08f, .85f));
            }
            if (sweep)
                Emit(smoke, origin, Vector3.up * .5f, 1.1f * scale, .45f, new Color(.34f, .24f, .14f, .3f));
        }

        IEnumerator Aftershock(Vector3 origin, Vector3 forward, float scale, bool ground)
        {
            yield return new WaitForSeconds(.045f);
            for (int i = 0; i < (ground ? 18 : 7); i++)
            {
                var outward = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * forward;
                var color = ground ? new Color(.46f, .39f, .30f, .42f) : new Color(.37f, .33f, .29f, .25f);
                Emit(smoke, origin + outward * Random.Range(.15f, .42f),
                    (outward * Random.Range(.6f, 1.8f) + Vector3.up * Random.Range(.20f, .75f)) * scale,
                    Random.Range(.75f, 1.35f) * scale, Random.Range(.55f, .95f), color);
                Emit(embers, origin + outward * .18f,
                    outward * Random.Range(.35f, 1.8f) + Vector3.up * Random.Range(.4f, 1.4f),
                    Random.Range(.035f, .075f) * scale, Random.Range(.55f, 1.05f), new Color(1f, .72f, .42f, .8f));
            }
        }

        static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float size, float life, Color color, float? angle = null)
        {
            if (!system) return;
            if (!system.isPlaying) system.Play(false);
            system.Emit(new ParticleSystem.EmitParams {
                position = position, velocity = velocity, startSize = size, startLifetime = life,
                startColor = color, rotation = angle ?? Random.Range(0, 360)
            }, 1);
        }
    }
}
