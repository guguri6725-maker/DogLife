using UnityEngine;
using UnityEngine.Rendering;

namespace DogLife
{
    // The same mesh, scale and resting materials as the equipped spirit sword.
    // Only the two blades participating in a split use the translucent material.
    internal sealed class ValleySplitBladeVisual
    {
        readonly Transform pivot;
        readonly MeshRenderer solid, echo;
        readonly Material[] resting, splitting;
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        readonly Vector3 middleToTip;
        readonly TrailRenderer trail;
        bool translucent;

        internal Vector3 Centre => pivot.position;
        internal Vector3 Tip => pivot.TransformPoint(middleToTip);
        internal Vector3 Heel => trail.transform.position;

        internal ValleySplitBladeVisual(Transform owner, MeshFilter model, Vector3 meshTip, Material[] resting,
            Material[] splitting, Material trailMaterial)
        {
            this.resting = resting;
            this.splitting = splitting;
            pivot = new GameObject("Split blade").transform;
            pivot.SetParent(owner, false);
            var mesh = model.sharedMesh;
            var rotation = Quaternion.Inverse(model.transform.root.rotation) * model.transform.rotation;
            var scale = model.transform.lossyScale;
            solid = MakeMesh("Sword", mesh, rotation, scale, resting);
            echo = MakeMesh("Split afterimage", mesh, rotation, scale, splitting);
            echo.shadowCastingMode = ShadowCastingMode.Off;
            middleToTip = rotation * Vector3.Scale(meshTip - mesh.bounds.center, scale);
            var heel = new GameObject("Sword wake").transform;
            heel.SetParent(pivot, false);
            heel.localPosition = -middleToTip * .84f;
            trail = heel.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = trailMaterial;
            trail.textureMode = LineTextureMode.Stretch;
            trail.numCornerVertices = 2;
            trail.endWidth = 0;
            trail.startColor = new Color(1, .87f, .61f, .95f);
            trail.endColor = new Color(1, .35f, .17f, 0);
            trail.minVertexDistance = .035f;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
            echo.enabled = false;
            Hide();
        }

        MeshRenderer MakeMesh(string name, Mesh mesh, Quaternion rotation, Vector3 scale, Material[] materials)
        {
            var part = new GameObject(name);
            part.transform.SetParent(pivot, false);
            part.transform.localRotation = rotation;
            part.transform.localScale = scale;
            part.transform.localPosition = -(rotation * Vector3.Scale(mesh.bounds.center, scale));
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        internal void Aim(Vector3 position, Vector3 direction) => Aim(position, direction, pivot.rotation);
        internal void SetSize(float size) => pivot.localScale = Vector3.one * size;

        internal void Aim(Vector3 position, Vector3 direction, Quaternion referenceRotation, float alignment = 1)
        {
            var rotation = Quaternion.FromToRotation(referenceRotation * middleToTip.normalized, direction) * referenceRotation;
            pivot.SetPositionAndRotation(position, alignment >= 1 ? rotation : Quaternion.Slerp(referenceRotation, rotation, alignment));
            if (!pivot.gameObject.activeSelf) { pivot.gameObject.SetActive(true); trail.Clear(); }
        }

        internal void Blur(float strength, Vector3 separation, bool moving)
        {
            bool blur = strength > .005f;
            if (blur != translucent)
            {
                solid.sharedMaterials = blur ? splitting : resting;
                solid.SetPropertyBlock(null);
                translucent = blur;
            }
            echo.enabled = blur;
            if (blur)
            {
                float alpha = 1 - .64f * strength;
                SetTint(solid, alpha);
                SetTint(echo, strength * .36f);
                echo.transform.position = solid.transform.position - separation * (.14f * strength);
            }
            trail.emitting = moving;
        }

        internal void BeginFlight()
        {
            trail.Clear();
            trail.startWidth = .30f;
            trail.time = .16f;
            trail.emitting = true;
            trail.AddPosition(Heel);
        }

        internal float FinishFlight()
        {
            trail.AddPosition(Heel);
            trail.emitting = false;
            solid.enabled = false;
            return trail.time;
        }

        void SetTint(Renderer renderer, float alpha)
        {
            var bone = resting[0].color;
            bone.a *= alpha;
            var aura = resting[1].GetColor("_AuraColor");
            aura.a *= alpha;
            tint.SetColor("_Color", bone);
            tint.SetColor("_AuraColor", aura);
            renderer.SetPropertyBlock(tint);
        }

        internal void Hide()
        {
            Blur(0, Vector3.zero, false);
            trail.Clear();
            trail.startWidth = .12f;
            trail.time = .10f;
            solid.enabled = true;
            SetSize(1);
            pivot.gameObject.SetActive(false);
        }
    }
}
