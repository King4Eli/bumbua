using UnityEngine;

namespace Bumbua
{
    public static class CharacterFactory
    {
        /// <summary>
        /// Instantiates a humanoid character model under a fresh root, auto-orients it so it faces +Z
        /// (independent of DCC export axes) and attaches the procedural animator.
        /// </summary>
        public static ProceduralHumanAnimator Spawn(GameObject modelPrefab, Vector3 position, Quaternion rotation, string name)
        {
            var root = new GameObject(name);
            var model = Object.Instantiate(modelPrefab, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            var animator = model.GetComponentInChildren<Animator>();
            var bones = new HumanBones(model);
            if (animator != null) animator.applyRootMotion = false;
            if (bones.Valid)
            {
                var l = bones.Get(HumanBodyBones.LeftUpperArm);
                var r = bones.Get(HumanBodyBones.RightUpperArm);
                if (l != null && r != null)
                {
                    Vector3 right = r.position - l.position;
                    right.y = 0;
                    Vector3 fwd = Vector3.Cross(right.normalized, Vector3.up);
                    model.transform.localRotation = Quaternion.Euler(0, Vector3.SignedAngle(fwd, Vector3.forward, Vector3.up), 0);
                }
                // feet on the ground: lowest foot at y = 0
                var lf = bones.Get(HumanBodyBones.LeftFoot);
                if (lf != null)
                {
                    float soleOffset = 0.06f; // ankle joint height above sole
                    float footY = root.transform.InverseTransformPoint(lf.position).y;
                    if (footY > 0.25f || footY < 0f) model.transform.localPosition = new Vector3(0, -(footY - soleOffset), 0);
                }
            }

            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.updateWhenOffscreen = false;
                smr.skinnedMotionVectors = true;
            }

            root.transform.SetPositionAndRotation(position, rotation);
            var anim = root.AddComponent<ProceduralHumanAnimator>();
            anim.Init();
            return anim;
        }
    }
}
