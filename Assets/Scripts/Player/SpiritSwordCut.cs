using UnityEngine;

namespace DogLife
{
    // The same world-space curve supplies the windup target, the hit line and its ribbon.
    internal readonly struct SpiritSwordCut
    {
        const int Samples = 49;
        // Average cosine over the equally spaced samples of a semicircle.
        static readonly float MeanBow = 1f / (Samples * Mathf.Tan(Mathf.PI / (2f * (Samples - 1))));
        readonly Vector3 basePoint, bowAxis, sweepAxis, edgeAxis;

        internal SpiritSwordCut(Bounds player, Vector3 heading, float range, int stage, bool second)
        {
            var forward = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            Vector2 direction;
            float span;
            float height;
            float dip = 0f;
            switch (stage)
            {
                case 0: direction = Vector2.left; span = .62f; height = .13f; break;
                case 1: direction = new Vector2(.70f, .72f); span = .81f; height = .28f; break;
                case 2: direction = new Vector2(second ? .77f : -.77f, -.64f); span = .78f; height = .24f; break;
                case 3: direction = Vector2.right; span = .95f; height = -.10f; dip = .16f; break;
                default: direction = Vector2.down; span = .89f; height = .46f; break;
            }
            var centre = player.center + Vector3.up * height;
            var axis = (right * direction.x + Vector3.up * direction.y).normalized;
            float clearance = Mathf.Max(.10f, centre.y - player.min.y - .13f);
            float halfSpan = Mathf.Min(range * span, clearance / Mathf.Max(.01f, 1.20f * Mathf.Abs(axis.y)));
            // Approach from beside the caster, but still pass through the original aiming point at mid-cut.
            var outset = stage == 4 ? right * Mathf.Min(.46f, range * .24f) : Vector3.zero;
            edgeAxis = right * direction.x * Mathf.Min(.72f, range * .37f);
            basePoint = centre + outset + forward * (range * .56f);
            bowAxis = forward * (range * .44f) - outset - Vector3.up * dip;
            sweepAxis = axis * halfSpan;
        }

        internal Vector3 SwingDirection => sweepAxis.normalized;

        internal Vector3 Point(float u)
        {
            float angle = (Mathf.Clamp01(u) - .5f) * Mathf.PI;
            float bow = Mathf.Cos(angle);
            return basePoint + bowAxis * bow + (sweepAxis + edgeAxis * (1f - bow)) * Mathf.Sin(angle);
        }

        internal void RibbonEntry(bool finisher, out Vector3 tip, out Vector3 tangent)
        {
            float sample = SpiritSwordRibbon.EntryU * (Samples - 1);
            int i = (int)sample;
            var centre = basePoint + bowAxis * MeanBow;
            var a = SpiritSwordRibbon.FanPoint(Point(i / (float)(Samples - 1)), centre, finisher);
            var b = SpiritSwordRibbon.FanPoint(Point((i + 1f) / (Samples - 1)), centre, finisher);
            tangent = b - a;
            tip = a + tangent * (sample - i);
        }

        internal Vector3[] Sample()
        {
            var points = new Vector3[Samples];
            for (int i = 0; i < points.Length; i++) points[i] = Point(i / (float)(points.Length - 1));
            return points;
        }
    }
}
