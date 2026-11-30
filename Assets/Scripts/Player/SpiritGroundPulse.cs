using UnityEngine;

namespace DogLife
{
    // Hierarchy에 배치한 평면을 재사용해 검격과 같은 결의 바닥 파동을 재생합니다.
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class SpiritGroundPulse : MonoBehaviour
    {
        MeshRenderer surface;
        MaterialPropertyBlock properties;
        Vector3 centre;
        Quaternion orientation;
        float began = float.NegativeInfinity, diameter;
        static readonly int Progress = Shader.PropertyToID("_Progress");

        void Awake()
        {
            surface = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
            surface.enabled = false;
        }

        public void Play(Vector3 point, Vector3 normal, float radius)
        {
            centre = point + normal * .055f;
            orientation = Quaternion.FromToRotation(Vector3.forward, normal);
            diameter = radius * 2.3f;
            began = Time.time;
            Draw(0f);
        }

        void LateUpdate()
        {
            float age = (Time.time - began) / .38f;
            if (age >= 1f) { surface.enabled = false; return; }
            Draw(age);
        }

        void Draw(float age)
        {
            // 親 플레이어가 이동해도 충격파는 타격 지점에 남습니다.
            transform.SetPositionAndRotation(centre, orientation);
            var parentScale = transform.parent ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(diameter / Mathf.Max(.001f, Mathf.Abs(parentScale.x)),
                diameter / Mathf.Max(.001f, Mathf.Abs(parentScale.y)), diameter / Mathf.Max(.001f, Mathf.Abs(parentScale.z)));
            properties.SetFloat(Progress, Mathf.Clamp01(age));
            surface.SetPropertyBlock(properties);
            surface.enabled = true;
        }

        void OnDisable() { if (surface) surface.enabled = false; began = float.NegativeInfinity; }
    }
}
