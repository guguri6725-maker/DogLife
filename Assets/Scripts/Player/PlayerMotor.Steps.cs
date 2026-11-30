using UnityEngine;
namespace DogLife
{
    public sealed partial class PlayerMotor
    {
        float stepTop, stepExpires;
        Vector3 stepDirection;

        // 낮은 턱 위의 평평한 착지면과 머리 공간을 먼저 확인합니다. 공중/넉백 중에는 발동하지 않습니다.
        float ResolveStep(Vector3 movement)
        {
            if (IsKnockedBack || AttackMovementLocked || (waterMovement && waterMovement.Submerged) || movement.sqrMagnitude < .001f)
            { stepExpires = 0; return 0; }
            var bounds = capsule.bounds;
            var feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var direction = movement.normalized;
            if (Time.time < stepExpires)
            {
                if (Vector3.Dot(direction, stepDirection) < .7f) { stepExpires=0; return 0; }
                float remaining = stepTop - feet.y;
                if (remaining > .005f)
                {
                    Grounded=true; GroundNormal=Vector3.up;
                    return Mathf.Min(2.5f, remaining / Time.fixedDeltaTime);
                }
                stepExpires=0;
                // 턱을 다 오른 뒤 남은 상승 속도로 튀어 오르지 않게 합니다.
                Grounded=true; GroundNormal=Vector3.up;
            }
            if (!Grounded || maximumStepHeight <= 0) return 0;
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z);
            float reach = radius + Mathf.Max(.08f, movement.magnitude * Time.fixedDeltaTime);
            int mask = groundMask.value | 1;
            RaycastHit wall;
            if (!Physics.Raycast(feet+Vector3.up*.04f,direction,out wall,reach,mask,QueryTriggerInteraction.Ignore)
                || !IsGroundCollider(wall.collider) || wall.normal.y >= GroundNormalY) return 0;
            RaycastHit top;
            var probe = feet + direction * (wall.distance+.06f) + Vector3.up*(maximumStepHeight+.03f);
            if (!Physics.Raycast(probe,Vector3.down,out top,maximumStepHeight+.03f,mask,QueryTriggerInteraction.Ignore)
                || !IsGroundCollider(top.collider) || top.normal.y < GroundNormalY) return 0;
            float rise = top.point.y-feet.y+.015f;
            if (rise < .025f || rise > maximumStepHeight+.015f) return 0;
            // 천장까지의 경로와 들어 올린 몸통이 앞으로 나아갈 공간을 확인합니다.
            foreach (var hit in body.SweepTestAll(Vector3.up,rise,QueryTriggerInteraction.Ignore))
                if (IsGroundCollider(hit.collider) && hit.distance < rise) return 0;
            var offset = Vector3.up*(rise+.015f);
            var bottom = feet + Vector3.up*radius + offset;
            var upper = new Vector3(feet.x,bounds.max.y-radius,feet.z)+offset;
            foreach(var hit in Physics.CapsuleCastAll(bottom,upper,radius*.96f,direction,reach,~0,QueryTriggerInteraction.Ignore))
                if(IsGroundCollider(hit.collider)) return 0;
            stepTop=feet.y+rise; stepDirection=direction; stepExpires=Time.time+.25f;
            GroundNormal=Vector3.up;
            return Mathf.Min(2.5f,rise/Time.fixedDeltaTime);
        }
    }
}
