using System.Collections;
using UnityEngine;

namespace DogLife
{
    // Hierarchy에 배치한 강공격 전용 입자를 재생합니다. 큰 연출에 추가 피해 판정은 없습니다.
    public sealed class ValleyHeavyAttackVfx : MonoBehaviour
    {
        public ParticleSystem core, chips, sparks, smoke, ring, scar, embers;
        BasicWeaponCombat combat;
        CombatFeedback feedback;
        float nextContact;

        void Awake()
        {
            combat = GetComponentInParent<BasicWeaponCombat>();
            feedback = GetComponentInParent<CombatFeedback>();
        }

        void OnEnable() { if (feedback) feedback.OutgoingContact += Contact; }
        void OnDisable() { if (feedback) feedback.OutgoingContact -= Contact; StopAllCoroutines(); }

        void Contact(Vector3 point, Vector3 direction)
        {
            if (!combat || !combat.HeavyRunning || Time.time < nextContact) return;
            nextContact = Time.time + .07f;
            Emit(core, point, Vector3.zero, 4.3f, .16f, new Color(1, .93f, .7f, .9f));
            Scatter(point, direction, 28, 8f, 1f);
        }

        public void Cut(Vector3 point, Vector3 direction, bool second, bool axe)
        {
            float scale = (axe ? 1.2f : 1f) * (second ? 1.15f : 1f);
            Emit(core, point, direction * .9f, 2.5f * scale, .15f, new Color(1, .78f, .36f, .8f));
            // 빛만 바꾸지 않고 불꽃 덩어리와 빠른 파편이 칼날 뒤로 흩어집니다.
            for (int i = 0; i < 3; i++)
            {
                var spread = Random.onUnitSphere;
                Emit(core, point + spread * .15f, spread * 2.1f, 1.15f * scale, .23f,
                    new Color(1, .35f, .055f, .48f));
                Emit(embers, point, spread * 3f + Vector3.up, .11f * scale, .48f,
                    new Color(1, .63f, .16f, .95f));
            }
            Scatter(point, direction, 8, 5.5f, scale);
        }

        public void Slam(Vector3 point, Vector3 direction, bool axe)
        {
            float scale = axe ? 1.18f : 1f;
            var origin = point + Vector3.up * .09f;
            Emit(core, origin + Vector3.up * .3f, Vector3.zero, 6.5f * scale, .18f,
                new Color(1, .92f, .65f, .95f));
            Emit(ring, origin, Vector3.zero, 9f * scale, .44f, new Color(1, .65f, .22f, .72f));
            Emit(scar, origin, Vector3.zero, 4.5f * scale, .85f, new Color(.25f, .14f, .07f, .6f));
            Scatter(origin, direction, 72, 10f, scale);
            for (int i = 0; i < 18; i++)
            {
                var outward = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * direction;
                Emit(chips, origin, (outward * Random.Range(2f, 5f) + Vector3.up * Random.Range(2f, 5f)) * scale,
                    Random.Range(.12f, .27f), Random.Range(.45f, .8f), new Color(.55f, .43f, .28f, 1));
            }
            StartCoroutine(Aftershock(origin, direction, scale));
        }

        IEnumerator Aftershock(Vector3 origin, Vector3 direction, float scale)
        {
            // 이중 충격파와 낮게 퍼지는 먼지를 약간 늦춰 내려찍기의 무게를 강조합니다.
            yield return new WaitForSeconds(.07f);
            Emit(ring, origin + Vector3.up * .025f, Vector3.zero, 11f * scale, .5f,
                new Color(1, .4f, .07f, .36f));
            for (int i = 0; i < 16; i++)
            {
                var outward = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * direction;
                Emit(smoke, origin + outward * .6f, outward * Random.Range(2f, 3.8f) + Vector3.up * .4f,
                    Random.Range(1.4f, 2.3f) * scale, Random.Range(.5f, .85f), new Color(.42f, .32f, .2f, .33f));
                Emit(embers, origin, (outward * 4f + Vector3.up * Random.Range(.7f, 2f)) * scale,
                    .12f, .7f, new Color(1, .55f, .12f, 1));
            }
        }

        void Scatter(Vector3 point, Vector3 direction, int count, float speed, float scale)
        {
            for (int i = 0; i < count; i++)
            {
                var scatter = Random.onUnitSphere;
                scatter.y = Mathf.Abs(scatter.y) * .8f;
                Emit(sparks, point, (scatter * Random.Range(speed * .45f, speed) + direction) * scale,
                    Random.Range(.065f, .13f) * scale, Random.Range(.2f, .43f), new Color(1, .84f, .48f, .95f));
            }
        }

        static void Emit(ParticleSystem ps, Vector3 point, Vector3 velocity, float size, float life, Color color)
        {
            if (!ps) return;
            if (!ps.isPlaying) ps.Play(false);
            ps.Emit(new ParticleSystem.EmitParams {
                position = point, velocity = velocity, startSize = size, startLifetime = life,
                startColor = color, rotation = Random.Range(0, 360)
            }, 1);
        }
    }
}
