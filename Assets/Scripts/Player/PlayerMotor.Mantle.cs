using UnityEngine;
namespace DogLife
{
    public sealed partial class PlayerMotor
    {
        [Header("낮은 사물 올라타기")]
        [Range(.4f,1.2f)] public float maximumMantleHeight = .85f;
        [Range(.5f,1.5f)] public float mantleDuration = .85f;
        public bool IsMantling { get; private set; }
        public float MantleProgress { get; private set; }
        Vector3 mantleStart, mantleEnd, mantleFeetStart, mantleFeetEnd, mantleForward;
        Collider mantleSupport;
        float mantleTravelTime, mantleRadius, mantleEdgeDistance;

        // 정지 구간 없이 몸을 들면서 모서리를 돌아 전진합니다. 충돌 검사는 계속 유지합니다.
        bool UpdateMantle()
        {
            if (!IsMantling && !TryBeginMantle()) return false;
            if (!mantleSupport || !mantleSupport.enabled || IsKnockedBack || (waterMovement && waterMovement.Submerged))
            { CancelMantle(); return false; }
            MantleProgress=Mathf.Min(1,MantleProgress+Time.fixedDeltaTime/mantleTravelTime);
            var goal=MantleBodyTarget(MantleProgress);
            var delta=goal-body.position;
            foreach(var hit in body.SweepTestAll(delta.normalized,delta.magnitude,QueryTriggerInteraction.Ignore))
                if(IsGroundCollider(hit.collider)&&Vector3.Dot(delta,hit.normal)<-.001f&&hit.distance<delta.magnitude-.01f)
                { CancelMantle();body.linearVelocity=Vector3.zero;return true; }
            body.linearVelocity=delta/Time.fixedDeltaTime;
            Grounded=true;GroundNormal=Vector3.up;wallNormals.Clear();
            if(MantleProgress>=1)IsMantling=false;
            return true;
        }

        Vector3 MantleBodyTarget(float progress)
        {
            // 초반부터 상승하고, 정상 높이에 가까워질수록 수직 이동만 부드럽게 줄입니다.
            float t=Mathf.Clamp01(progress/.62f);
            float lift=1-(1-t)*(1-t);
            float rise=mantleEnd.y-mantleStart.y;
            float distance=Vector3.ProjectOnPlane(mantleEnd-mantleStart,Vector3.up).magnitude;
            float advance=distance*progress;
            // 캡슐의 둥근 하단이 모서리를 통과할 수 있는 만큼만 앞으로 이동합니다.
            // 높이가 부족한 상태에서 돌 안으로 파고드는 것을 막습니다.
            float cornerHeight=rise*(1-lift);
            if(cornerHeight>0)
            {
                float aboveCorner=Mathf.Max(0,mantleRadius-cornerHeight);
                float clearance=Mathf.Sqrt(Mathf.Max(0,mantleRadius*mantleRadius-aboveCorner*aboveCorner));
                advance=Mathf.Min(advance,Mathf.Max(0,mantleEdgeDistance-clearance-.015f));
            }
            return mantleStart+mantleForward*advance+Vector3.up*(rise*lift);
        }
        bool TryBeginMantle()
        {
            if(!Grounded||IsDashing||IsKnockedBack||Crouching||AttackPostureLocked||AttackMovementLocked||
                (attackCombo&&(attackCombo.IsAttacking||attackCombo.IsCharging))||
                (waterMovement&&waterMovement.Submerged)||MoveDirection.sqrMagnitude<.1f) return false;
            var direction=MoveDirection.normalized;
            // 뒤/옆걸음에서는 갑자기 방향을 돌려 올라타지 않습니다.
            if(Vector3.Dot(Facing,direction)<.5f)return false;
            var b=capsule.bounds;float radius=Mathf.Min(b.extents.x,b.extents.z);
            var feet=new Vector3(b.center.x,b.min.y,b.center.z);
            RaycastHit obstacle,top;int mask=groundMask.value|1;
            if(!Physics.Raycast(feet+Vector3.up*.12f,direction,out obstacle,radius+.24f,mask,QueryTriggerInteraction.Ignore)
                ||!IsGroundCollider(obstacle.collider)||obstacle.collider is TerrainCollider) return false;
            var landing=feet+direction*(obstacle.distance+radius+.12f);
            if(!Physics.Raycast(landing+Vector3.up*(maximumMantleHeight+.04f),Vector3.down,out top,
                maximumMantleHeight+.04f,mask,QueryTriggerInteraction.Ignore)||!IsGroundCollider(top.collider)||top.normal.y<.82f)return false;
            float rise=top.point.y-feet.y;
            if(rise<=maximumStepHeight+.05f||rise>maximumMantleHeight)return false;
            landing.y=top.point.y+.025f;
            // 충분히 넓은 착지면과 천장 여유가 필요합니다. 높은 외곽벽은 높이 검사에서 제외됩니다.
            var bottom=landing+Vector3.up*radius;
            var upper=landing+Vector3.up*(b.size.y-radius);
            foreach(var c in Physics.OverlapCapsule(bottom,upper,radius*.96f,~0,QueryTriggerInteraction.Ignore))
                if(IsGroundCollider(c))return false;
            foreach(var hit in body.SweepTestAll(Vector3.up,rise+.03f,QueryTriggerInteraction.Ignore))
                if(IsGroundCollider(hit.collider)&&hit.normal.y<-.1f)return false;
            CancelMeleeApproach();stepExpires=0;FaceForAttack(direction);
            mantleStart=body.position;mantleEnd=body.position+(landing-feet);
            mantleFeetStart=feet;mantleFeetEnd=landing;mantleForward=direction;mantleSupport=top.collider;
            mantleRadius=radius;mantleEdgeDistance=obstacle.distance;
            // 낮은 돌과 달리기에서는 짧게 올라타되, 큰 장애물은 발을 짚을 시간을 확보합니다.
            float heightRatio=Mathf.Clamp01(rise/maximumMantleHeight);
            mantleTravelTime=Mathf.Max(.3f,mantleDuration*Mathf.Lerp(.55f,.8f,heightRatio)*(IsSprinting?.85f:1));
            MantleProgress=0;IsMantling=true;return true;
        }
        public Vector3 MantlePawTarget(bool front,float side)
        {
            var right=Vector3.Cross(Vector3.up,mantleForward);
            var start=mantleFeetStart+right*side+mantleForward*(front?.28f:-.48f)+Vector3.up*.08f;
            // 몸의 전진에 맞춰 앞발을 먼저 짚고 뒷발도 일찍 따라 올라오게 합니다.
            float frontReach=Mathf.Lerp(-.35f,.20f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.3f,1,MantleProgress)));
            var end=mantleFeetEnd+right*side+mantleForward*(front?frontReach:-.25f)+Vector3.up*.08f;
            float t=Mathf.InverseLerp(front?0:.2f,front?.22f:.95f,MantleProgress);
            return Vector3.Lerp(start,end,Mathf.SmoothStep(0,1,t))+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.12f);
        }
        void CancelMantle(){IsMantling=false;MantleProgress=0;mantleSupport=null;}
    }
}
