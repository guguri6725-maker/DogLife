using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyAxeHook
    {
        readonly Vector3[] tetherPoints = new Vector3[24], wakePoints = new Vector3[18];
        int wakeCount;
        void ShowTether(Vector3 head, float returned)
        {
            if (!tether) return;
            tether.enabled = released && (!returning || (caught && returned < .85f));
            if (!tether.enabled) return;
            var start = Chest + right * .5f;
            var end = head;
            // 연결선도 상대 몸 중심이 아니라 실제로 걸린 도끼까지 이어집니다.
            float slack = returning ? .035f : .18f;
            for (int i = 0; i < tetherPoints.Length; i++)
            {
                float t = i / (float)(tetherPoints.Length - 1);
                tetherPoints[i] = Vector3.Lerp(start, end, t) - Vector3.up * Mathf.Sin(t * Mathf.PI) * slack
                    + right * Mathf.Sin(t * 18 - Time.time * 20) * Mathf.Sin(t * Mathf.PI) * .025f;
            }
            tether.positionCount = tetherPoints.Length; tether.SetPositions(tetherPoints);
            tether.widthMultiplier = returning ? .06f * (1 - returned) : .035f;
        }
        void ShowWake(Vector3 point)
        {
            if (!wake) return;
            wake.enabled = released || Age > anticipation * .28f;
            if (!wake.enabled) { wakeCount = 0; return; }
            wake.widthMultiplier = released ? .14f : .045f;
            if (wakeCount == 0 || (wakePoints[0] - point).sqrMagnitude > .012f)
            {
                for (int i = Mathf.Min(wakeCount, wakePoints.Length - 1); i > 0; i--) wakePoints[i] = wakePoints[i - 1];
                wakePoints[0] = point; wakeCount = Mathf.Min(wakeCount + 1, wakePoints.Length);
            }
            wake.positionCount = wakeCount;
            for (int i = 0; i < wakeCount; i++) wake.SetPosition(i, wakePoints[i]);
        }
        void EmitGlints(Vector3 point, int count)
        {
            if (!glints) return;
            if (!glints.isPlaying) glints.Play(false);
            for (int i = 0; i < count; i++)
            {
                var radial = Random.onUnitSphere;
                glints.Emit(new ParticleSystem.EmitParams {
                    position = point + radial * (released ? .18f : .38f),
                    velocity = released ? heading * (returning ? 1.2f : -1.2f) + radial * .6f : -radial * 1.8f,
                    startSize = Random.Range(.035f, .07f), startLifetime = .22f,
                    startColor = new Color(1, .75f, .3f, .9f)
                }, 1);
            }
        }
        void EmitCatch(Vector3 point, bool accepted)
        {
            if (!catchSparks) return;
            if (!catchSparks.isPlaying) catchSparks.Play(false);
            for (int i = 0; i < (accepted ? 24 : 10); i++)
            {
                float a = i * 2.399963f;
                var radial = right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                catchSparks.Emit(new ParticleSystem.EmitParams {
                    position = point + radial * .16f, velocity = radial * Random.Range(1.2f, 3.0f),
                    startSize = Random.Range(.04f, .09f), startLifetime = Random.Range(.18f, .35f),
                    startColor = new Color(1, .82f, .43f, .95f)
                }, 1);
            }
        }
    }
}
