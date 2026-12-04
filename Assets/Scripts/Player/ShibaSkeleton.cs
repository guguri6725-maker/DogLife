using UnityEngine;
namespace DogLife
{
    // FBX의 기준 관절 위치와 기존 애니메이션 데이터를 함께 보관합니다.
    public sealed class ShibaSkeleton : ScriptableObject
    {
        public Texture2D motion;
        public Vector3[] joints;
        [Min(0), Tooltip("0이면 기본 전환 시간을 사용합니다. 앉고 일어설 때만 적용됩니다.")]
        public float sittingTransitionSeconds;
    }
}
