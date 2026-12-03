using UnityEngine;
using UnityEngine.Rendering;

namespace DogLife
{
    internal sealed class ValleySplitThread
    {
        readonly LineRenderer source, copy;
        readonly Vector3[] points = new Vector3[9];

        public ValleySplitThread(Transform owner, Material material)
        {
            source = Strand("Split thread – source", owner, material);
            copy = Strand("Split thread – copy", owner, material);
        }

        LineRenderer Strand(string name, Transform owner, Material material)
        {
            var node = new GameObject(name);
            node.transform.SetParent(owner, false);
            var line = node.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.positionCount = points.Length;
            line.startWidth = .075f;
            line.endWidth = .054f;
            line.startColor = new Color(1, .47f, .16f, .96f);
            line.endColor = new Color(1, .85f, .49f, 1);
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        public void Draw(Vector3 a, Vector3 b, Vector3 heading, float progress)
        {
            float recoil = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.50f, .80f, progress));
            if (recoil >= 1 || (b - a).sqrMagnitude < .0025f) { Hide(); return; }

            var side = Vector3.Cross(heading, b - a).normalized;
            float sag = Mathf.Min(.14f, Vector3.Distance(a, b) * .14f) * (1 - Mathf.Clamp01(progress * 2));
            DrawHalf(source, a, b, side, sag, recoil);
            DrawHalf(copy, b, a, -side, -sag, recoil);
        }

        void DrawHalf(LineRenderer line, Vector3 anchor, Vector3 other, Vector3 side, float sag, float recoil)
        {
            float curl = .13f * Mathf.Sin(Mathf.PI * recoil);
            for (int i = 0; i < points.Length; i++)
            {
                float u = i / (float)(points.Length - 1);
                float t = u * .5f * (1 - recoil);
                points[i] = Vector3.Lerp(anchor, other, t) + side *
                    (sag * Mathf.Sin(Mathf.PI * t) + curl * u * Mathf.Sin(u * 4.8f));
            }
            line.widthMultiplier = 1 - recoil;
            line.SetPositions(points);
            line.enabled = true;
        }

        public void Hide() { source.enabled = copy.enabled = false; }
    }
}
