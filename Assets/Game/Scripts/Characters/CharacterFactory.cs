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
            float bindYaw = BuildModel(root, modelPrefab);
            root.transform.SetPositionAndRotation(position, rotation);
            var anim = root.AddComponent<ProceduralHumanAnimator>();
            anim.Init();
            anim.SeatYaw = bindYaw;
            return anim;
        }

        /// <summary>
        /// Adds the model as child "Model" of root (root should be upright). Returns the seat yaw used by the
        /// procedural seated pose (bind yaw for mocap rigs, 0 otherwise).
        /// </summary>
        public static float BuildModel(GameObject root, GameObject modelPrefab)
        {
            var model = Object.Instantiate(modelPrefab, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            var animator = model.GetComponentInChildren<Animator>();
            var bones = new HumanBones(model);
            if (animator != null) animator.applyRootMotion = false;
            // Mocap (humanoid Animator) always faces the Animator transform's +Z, so the model must stay unrotated.
            // The procedural pose works in a "Frame" aligned with the bind pose's facing instead.
            var assets = GameAssets.Instance;
            bool mocap = animator != null && animator.isHuman && assets != null && assets.locomotionController != null;
            var frame = new GameObject("Frame").transform;
            frame.SetParent(model.transform, false);
            float bindYaw = 0f;
            if (bones.Valid)
            {
                var l = bones.Get(HumanBodyBones.LeftUpperArm);
                var r = bones.Get(HumanBodyBones.RightUpperArm);
                if (l != null && r != null)
                {
                    Vector3 right = root.transform.InverseTransformDirection(r.position - l.position);
                    right.y = 0;
                    Vector3 fwd = Vector3.Cross(right.normalized, Vector3.up);
                    bindYaw = Vector3.SignedAngle(fwd, Vector3.forward, Vector3.up);
                    frame.localRotation = Quaternion.Euler(0, -bindYaw, 0); // frame +Z = bind-pose forward
                    if (!mocap) model.transform.localRotation = Quaternion.Euler(0, bindYaw, 0);
                }
                // Some hero exports exceed 2.4 m before transformation. Fit the torso to
                // the sedan and the standard controller once, so entering never resizes a driver.
                if (assets != null && assets.heroPrefabs != null && System.Array.IndexOf(assets.heroPrefabs, modelPrefab) >= 0)
                {
                    var head = bones.Get(HumanBodyBones.Head);
                    var hips = bones.Get(HumanBodyBones.Hips);
                    if (head != null && hips != null)
                    {
                        float torso = Vector3.Dot(head.position - hips.position, root.transform.up);
                        const float maxSeatedTorso = .664f;
                        if (torso > maxSeatedTorso)
                            model.transform.localScale = Vector3.one * (maxSeatedTorso / torso);
                    }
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
            return mocap ? bindYaw : 0f;
        }
    }
}
