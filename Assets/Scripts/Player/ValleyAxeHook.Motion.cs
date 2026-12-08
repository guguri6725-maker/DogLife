using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyAxeHook
    {
        float ReturnDuration => Mathf.Max(returnSeconds, LatchSeconds + activePullSeconds + .3f);
        const float ForwardDegreesPerMetre = 80;
        const float ReverseDegreesPerSecond = 1080;

        void WindupPose(float progress, out Vector3 head, out Quaternion rotation)
        {
            // 옆으로 크게 감은 뒤 뒤쪽 어깨까지 들어 올립니다. 끝까지 같은 속도로 미끄러지지 않습니다.
            float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress));
            var back = Chest + right * 1.3f - flatHeading * 1.35f + Vector3.up * 1.65f;
            head = Bezier(startHead, Chest + right * 2.65f + flatHeading * .2f + Vector3.up * 1.1f,
                Chest + right * 2.3f - flatHeading * 1.8f + Vector3.up * 1.7f, back, t);
            rotation = Quaternion.Slerp(startRotation, windupRotation, t);
            rotation = Quaternion.AngleAxis(-38 * Mathf.Sin(t * Mathf.PI), flatHeading) * rotation;
        }

        Quaternion FlightRotation(float distance)
        {
            // 앞으로 구르는 축으로 계속 회전합니다. 이동 거리와 연결해 출발 가속도 함께 보입니다.
            return Quaternion.AngleAxis(distance * ForwardDegreesPerMetre, right) * windupRotation;
        }

        void ReturnPose(float elapsed, out Vector3 head, out Quaternion rotation)
        {
            bool struck = caught;
            float hold = struck || LastBlocked ? LatchSeconds : 0;
            var impactRotation = Quaternion.AngleAxis(hold > 0 ? 24 : 0, right) * returnRotation;
            var impactHead = struck ? impactPoint - axe.SkillEdgeOffset(impactRotation) : returnStart;
            if (hold > 0 && elapsed < hold)
            {
                // 먼저 날로 짧게 찍습니다. 적을 당기는 힘은 이후 튕겨 나오는 반동에서 시작됩니다.
                float t = Mathf.SmoothStep(0, 1, elapsed / hold);
                rotation = Quaternion.Slerp(returnRotation, impactRotation, t);
                head = Vector3.Lerp(returnStart, impactHead, t);
                return;
            }
            float returningAge = Mathf.Max(0, elapsed - hold);
            float duration = ReturnDuration - hold;
            const float bounceSeconds = .18f;
            var home = Chest + right * 1.6f + flatHeading * .65f + Vector3.up * 1.35f;
            var homeRotation = BladeRotation((Vector3.up + right * .1f).normalized, flatHeading);
            var overshoot = home + right * .38f - flatHeading * .6f - Vector3.up * .2f;
            var rebound = impactHead - heading * 1.15f + Vector3.up * .9f + right * .16f;
            if (returningAge < bounceSeconds)
            {
                // 맞은 방향의 반대로 빠르게 튀어 나온 후 상승 끝에서 감속합니다.
                float t = returningAge / bounceSeconds;
                head = Vector3.Lerp(impactHead, rebound, 1 - (1 - t) * (1 - t));
            }
            else
            {
                float u = Mathf.Clamp01((returningAge - bounceSeconds) / (duration - bounceSeconds));
                if (u < .82f)
                {
                    float t = Mathf.SmoothStep(0, 1, u / .82f);
                    head = Bezier(rebound, rebound - heading * 1.6f + Vector3.up * .45f,
                        home + right * 1.35f + Vector3.up * .65f, overshoot, t);
                }
                else head = Vector3.Lerp(overshoot, home, Mathf.SmoothStep(0, 1, (u - .82f) / .18f));
            }
            // 왕복 회전 부호를 반대로 고정하고, 손에 돌아오는 마지막 부분만 부드럽게 정착시킵니다.
            var reverse = Quaternion.AngleAxis(-returningAge * ReverseDegreesPerSecond, right) * impactRotation;
            float settleRotation = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.83f, 1, returningAge / duration));
            rotation = Quaternion.Slerp(reverse, homeRotation, settleRotation);
        }

        void ShowPose(float age)
        {
            Vector3 head; Quaternion rotation;
            float returned = returning ? age - returnBeganAge : 0;
            if (!released) WindupPose(age / anticipation, out head, out rotation);
            else if (!returning) { head = FlightPoint(travelled); rotation = FlightRotation(travelled); }
            else ReturnPose(returned, out head, out rotation);
            axe.PoseSkill(head, rotation);
            float pull = returning ? Mathf.Clamp01(returned / ReturnDuration) : 0;
            float release = released ? Mathf.Clamp01((age - anticipation) / .24f) : 0;
            state.bodyAnimation.SetAxeHookPose(Mathf.Clamp01(age / anticipation), released, pull, release);
            ShowTether(head, pull); ShowWake(head);
            if (Time.time >= nextGlint)
            { EmitGlints(head, released ? 2 : 3); nextGlint = Time.time + .04f; }
        }
    }
}
