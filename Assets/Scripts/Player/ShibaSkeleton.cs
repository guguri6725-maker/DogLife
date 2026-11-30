using UnityEngine;
namespace DogLife
{
    // FBX의 기준 관절 위치와 기존 애니메이션 데이터를 함께 보관합니다.
    public sealed class ShibaSkeleton : ScriptableObject
    {
        public Texture2D motion;
        public Vector3[] joints;
    }
}
