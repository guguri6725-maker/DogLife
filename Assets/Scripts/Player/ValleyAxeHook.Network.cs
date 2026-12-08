using Fusion;
using UnityEngine;

namespace DogLife
{
    // 충돌 결과와 왕복 경로를 함께 보내 원격 화면에서 별도의 명중 판정을 하지 않습니다.
    public struct ValleyAxeHookState : INetworkStruct
    {
        public int Phase;
        public float Age, Travel, ReturnAge, PullSeconds;
        public Vector3 Heading, FlatHeading, Right, Start, Release, Launch, Return, Impact;
        public Quaternion StartRotation, WindupRotation, ReturnRotation;
        public NetworkBool Caught, Blocked;
    }

    public sealed partial class ValleyAxeHook
    {
        internal ValleyAxeHookState CaptureNetworkState() => new ValleyAxeHookState {
            Phase = !casting ? 0 : returning ? 3 : released ? 2 : 1,
            Age = Age, Travel = travelled, ReturnAge = returnBeganAge, PullSeconds = activePullSeconds,
            Heading = heading, FlatHeading = flatHeading, Right = right, Start = startHead,
            Release = releaseHead, Launch = launchHead, Return = returnStart, Impact = impactPoint,
            StartRotation = startRotation, WindupRotation = windupRotation, ReturnRotation = returnRotation,
            Caught = caught, Blocked = LastBlocked
        };

        internal void ApplyNetworkState(ValleyAxeHookState snapshot, float age)
        {
            bool impact = snapshot.Phase == 3 && !returning;
            bool throwSound = snapshot.Phase >= 2 && !released;
            networkAge = Mathf.Max(snapshot.Age, age);
            released = snapshot.Phase >= 2; returning = snapshot.Phase == 3;
            travelled = snapshot.Travel; returnBeganAge = snapshot.ReturnAge; activePullSeconds = snapshot.PullSeconds;
            heading = snapshot.Heading; flatHeading = snapshot.FlatHeading; right = snapshot.Right;
            startHead = snapshot.Start; releaseHead = snapshot.Release; launchHead = snapshot.Launch;
            returnStart = snapshot.Return; impactPoint = snapshot.Impact;
            startRotation = snapshot.StartRotation; windupRotation = snapshot.WindupRotation;
            returnRotation = snapshot.ReturnRotation; caught = snapshot.Caught; LastBlocked = snapshot.Blocked;
            if (throwSound) GameAudio.WeaponAttack(castWeapon, 0, releaseHead);
            if (!impact || (!caught && !LastBlocked)) return;
            EmitCatch(caught ? impactPoint : returnStart, caught);
            if (!caught) return;
            GameAudio.WeaponHit(castWeapon, impactPoint);
            // 명중 반동은 공격한 소유자의 카메라에만 재생합니다.
            if (actor && actor.IsLocal && weapons.aimCamera)
            {
                var camera = weapons.aimCamera.GetComponent<PlayerCamera>();
                if (camera) camera.WeaponContact(transform, .8f);
            }
        }
    }
}
