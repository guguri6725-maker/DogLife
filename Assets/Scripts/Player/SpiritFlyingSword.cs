using UnityEngine;

namespace DogLife
{
    [DefaultExecutionOrder(320)]
    public sealed class SpiritFlyingSword : MonoBehaviour
    {
        Vector3 authoredScale, tipLocal, middleLocal, flightStartOffset, cutPivot, cutDirection;
        Quaternion flightStartRotation;
        SpiritSwordRibbon trail;
        Vector3 entryOffset;
        Quaternion entryRotation;
        float entryTime;
        PlayerSpiritVisual owner;
        int targetStage;
        bool targetSecond, tracing, releasing;
        float reach, arrivalTime, flightStarted, flightDuration, visibility;
        float chargeGrains;
        bool heavyControlled;
        internal Vector3 HeavyTip => transform.TransformPoint(tipLocal);
        internal Vector3 HeavyMiddle => transform.TransformPoint(middleLocal);
        internal void BeginHeavyPose() { heavyControlled = true; trail = null; tracing = releasing = false; }
        internal void PoseHeavy(Vector3 tip, Quaternion rotation)
        {
            // 실제 칼끝을 궤적에 맞춰 고정하므로 모델 크기와 판정이 따로 놀지 않습니다.
            transform.SetPositionAndRotation(tip - rotation * Vector3.Scale(transform.lossyScale, tipLocal), rotation);
        }
        internal Vector3 HeavyRootOffset(Quaternion rotation)
            => rotation * Vector3.Scale(transform.lossyScale, -tipLocal);
        internal void EndHeavyPose() { if (!heavyControlled) return; heavyControlled = false; Release(); }

        void Awake()
        {
            authoredScale = transform.localScale;
            var filter = GetComponentInChildren<MeshFilter>();
            var bounds = filter.sharedMesh.bounds;
            middleLocal = transform.InverseTransformPoint(filter.transform.TransformPoint(bounds.center));
            tipLocal = transform.InverseTransformPoint(filter.transform.TransformPoint(bounds.center + Vector3.up * bounds.extents.y));
        }

        Vector3 Right => Vector3.Cross(Vector3.up, owner.SwordFacing);
        internal static Vector3 RestCentre(PlayerSpiritVisual spirit, Vector3 heading) => spirit.SwordCentre
            + Vector3.Cross(Vector3.up, heading) * 1.32f + heading * .43f + Vector3.up * .28f;
        internal static Quaternion RestPose(Vector3 facing) => Quaternion.LookRotation(facing) * Quaternion.Euler(-12f, 0f, 70f);
        Vector3 Home => RestCentre(owner, owner.RestingSwordFacing);
        Quaternion RestRotation => RestPose(owner.RestingSwordFacing);

        internal void ShowEquipped(PlayerSpiritVisual spirit)
        {
            owner = spirit;
            if (gameObject.activeSelf && visibility > 0f) return;
            // 공격 시작 위치에 같은 검을 띄워 두고 다음 공격으로 그대로 이어 갑니다.
            gameObject.SetActive(true);
            visibility = 1f;
            transform.localScale = authoredScale * owner.RestingSwordSize;
            trail = null;
            tracing = releasing = targetSecond = false;
            targetStage = -1;
            var rotation = RestRotation;
            transform.SetPositionAndRotation(Home - rotation * Vector3.Scale(transform.lossyScale, middleLocal), rotation);
            BeginFlight(.015f);
        }
        Vector3 SidePivot(Vector3 swingDirection)
            => owner.SwordCentre + Right * (Vector3.Dot(swingDirection, Right) > .1f ? -.76f : .76f);

        Quaternion BladeRotation(Vector3 tip, Vector3 tangent, Vector3 pivot, Vector3 swingDirection)
        {
            var radial = (tip - pivot).normalized;
            // Keep the blade readable from behind even where the tip curves toward the camera.
            var axis = (radial * .22f + tangent.normalized * .82f + swingDirection * .52f).normalized;
            float length = Mathf.Max(.01f, tipLocal.magnitude * authoredScale.x);
            float rise = Mathf.Clamp01((tip.y - owner.SwordFloor - .12f) / length);
            if (axis.y > rise)
                axis = Vector3.ProjectOnPlane(axis, Vector3.up).normalized * Mathf.Sqrt(1f - rise * rise) + Vector3.up * rise;
            var normal = Vector3.ProjectOnPlane(Vector3.Cross(radial, tangent), axis).normalized;
            if (normal.sqrMagnitude < .001f)
                normal = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized;
            return Quaternion.LookRotation(normal, Vector3.Cross(normal, axis)) * Quaternion.AngleAxis(26f, Vector3.right);
        }

        internal void Prepare(PlayerSpiritVisual spirit, float range, int stage, float duration)
        {
            owner = spirit;
            reach = range;
            if (gameObject.activeSelf && !releasing && visibility > 0f && targetStage == stage && !targetSecond)
            {
                // The preceding cut has already sent this sword towards this entry.
                arrivalTime = Time.time + duration;
                if (!tracing) flightDuration = Mathf.Min(flightDuration, arrivalTime - flightStarted);
                return;
            }
            if (!gameObject.activeSelf || visibility <= 0f)
            {
                gameObject.SetActive(true);
                transform.localScale = Vector3.zero;
                transform.SetPositionAndRotation(Home, RestRotation);
            }
            releasing = false;
            tracing = false;
            trail = null;
            targetStage = stage;
            targetSecond = false;
            arrivalTime = Time.time + duration;
            BeginFlight(duration);
        }

        internal void Trace(SpiritSwordRibbon ribbon, int followingStage, bool second, float untilNextHit)
        {
            entryTime = Time.time;
            entryRotation = transform.rotation;
            bool wasVisible = visibility > 0f;
            visibility = 1f;
            transform.localScale = authoredScale;
            entryOffset = wasVisible && ribbon.TryGetBladeHead(out var entry, out _)
                ? transform.TransformPoint(tipLocal) - entry : Vector3.zero;
            trail = ribbon;
            tracing = true;
            cutDirection = owner.Cut(owner.SwordFacing, reach, targetStage, targetSecond).SwingDirection;
            cutPivot = SidePivot(cutDirection);
            targetStage = followingStage;
            targetSecond = second;
            arrivalTime = Time.time + untilNextHit;
        }

        void BeginFlight(float duration)
        {
            flightStartOffset = transform.TransformPoint(middleLocal) - owner.SwordCentre;
            flightStartRotation = transform.rotation;
            flightStarted = Time.time;
            flightDuration = Mathf.Max(.015f, duration);
        }

        internal void Release()
        {
            if (!gameObject.activeSelf) return;
            trail = null;
            tracing = false;
            releasing = true;
            targetStage = -1;
            BeginFlight(.22f);
        }

        internal void Stow()
        {
            heavyControlled = false;
            trail = null;
            tracing = false;
            releasing = false;
            visibility = 0f;
            gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!owner || !owner.isActiveAndEnabled) { Stow(); return; }
            if (heavyControlled) return;
            // 공격 종료 뒤에는 작아져 사라지지 않고 원래 대기 위치로 돌아옵니다.
            visibility = Mathf.MoveTowards(visibility, 1f, Time.deltaTime * 14f);
            float size = targetStage < 0 && !tracing ? owner.RestingSwordSize : 1;
            transform.localScale = authoredScale * (visibility * size);
            var scale = transform.lossyScale;
            if (tracing)
            {
                if (trail && trail.TryGetBladeHead(out var tip, out var tangent))
                {
                    var rotation = BladeRotation(tip, tangent, cutPivot, cutDirection);
                    float carry = 1f - Mathf.SmoothStep(0f, 1f, (Time.time - entryTime) / .055f);
                    if (entryOffset.sqrMagnitude > .0001f)
                    {
                        tip += entryOffset * carry;
                        rotation = Quaternion.Slerp(rotation, entryRotation, carry);
                    }
                    transform.SetPositionAndRotation(tip - rotation * Vector3.Scale(scale, tipLocal), rotation);
                    if (!trail.BladeAtEnd) return;
                }
                tracing = false;
                trail = null;
                BeginFlight(targetStage < 0 ? .31f : Mathf.Min(.39f, arrivalTime - Time.time));
            }
            FlyToEntry(scale);
            // 마지막 내려베기 진입 중에만 입자를 모읍니다. 프레임률과 무관하게 방출합니다.
            if (!releasing && targetStage == 4)
            {
                chargeGrains += Mathf.Min(Time.deltaTime, .05f) * 100f;
                while (chargeGrains >= 1f)
                {
                    owner.EmitSwordCharge(transform.TransformPoint(tipLocal));
                    chargeGrains -= 1f;
                }
            }
            else chargeGrains = 0f;
        }

        void FlyToEntry(Vector3 scale)
        {
            Vector3 destination = Home;
            Quaternion rotation = RestRotation;
            if (targetStage >= 0)
            {
                var cut = owner.Cut(owner.SwordFacing, reach, targetStage, targetSecond);
                cut.RibbonEntry(targetStage == 4, out var tip, out var tangent);
                rotation = BladeRotation(tip, tangent, SidePivot(cut.SwingDirection), cut.SwingDirection);
                destination = tip - rotation * Vector3.Scale(scale, tipLocal - middleLocal);
            }

            var start = owner.SwordCentre + flightStartOffset;
            float u = Mathf.SmoothStep(0f, 1f, (Time.time - flightStarted) / flightDuration);
            // Carry the blade's centre around the spirit; turning about the grip would sweep it through the body.
            float bow = 4f * u * (1f - u) * Mathf.Min(1f, Vector3.Distance(start, destination));
            var arcFacing = targetStage < 0 ? owner.RestingSwordFacing : owner.SwordFacing;
            var middle = Vector3.Lerp(start, destination, u)
                + (arcFacing * .52f + Vector3.Cross(Vector3.up, arcFacing) * .21f + Vector3.up * .25f) * bow;
            var turn = Quaternion.Slerp(flightStartRotation, rotation, u);
            transform.SetPositionAndRotation(middle - turn * Vector3.Scale(scale, middleLocal), turn);
        }
    }
}
