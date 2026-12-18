using UnityEngine;

namespace Bumbua
{
    /// <summary>Builds a physics ragdoll on a humanoid skeleton at runtime.</summary>
    public static class Ragdoll
    {
        public static void Activate(GameObject character, Vector3 velocity)
        {
            var bones = new HumanBones(character);
            if (!bones.Valid) return;
            var anim = character.GetComponentInChildren<Animator>();
            if (anim != null) anim.enabled = false;
            Rigidbody Part(HumanBodyBones bone, HumanBodyBones child, float radiusScale, float mass, Rigidbody parent, bool box = false)
            {
                var t = bones.Get(bone);
                if (t == null) return parent;
                var c = bones.Get(child);
                float len = c != null ? Vector3.Distance(t.position, c.position) : 0.22f;
                Vector3 localDir = c != null ? t.InverseTransformPoint(c.position).normalized : Vector3.up;
                t.gameObject.layer = Layers.Ragdoll;
                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = mass;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.linearVelocity = velocity * Random.Range(0.85f, 1.05f);
                rb.angularDamping = 0.8f;
                if (box)
                {
                    var bc = t.gameObject.AddComponent<BoxCollider>();
                    bc.center = localDir * len * 0.5f;
                    bc.size = new Vector3(len * 1.5f, len, len * 0.9f);
                }
                else if (c == null)
                {
                    var sc = t.gameObject.AddComponent<SphereCollider>();
                    sc.radius = 0.11f * radiusScale;
                    sc.center = new Vector3(0, 0.09f, 0.0f);
                }
                else
                {
                    var cc = t.gameObject.AddComponent<CapsuleCollider>();
                    Vector3 ad = new Vector3(Mathf.Abs(localDir.x), Mathf.Abs(localDir.y), Mathf.Abs(localDir.z));
                    cc.direction = ad.x > ad.y && ad.x > ad.z ? 0 : (ad.y > ad.z ? 1 : 2);
                    cc.center = localDir * len * 0.5f;
                    cc.radius = len * 0.18f * radiusScale;
                    cc.height = len + cc.radius;
                }
                if (parent != null)
                {
                    var j = t.gameObject.AddComponent<CharacterJoint>();
                    j.connectedBody = parent;
                    j.enablePreprocessing = false;
                    j.lowTwistLimit = new SoftJointLimit { limit = -40f };
                    j.highTwistLimit = new SoftJointLimit { limit = 40f };
                    j.swing1Limit = new SoftJointLimit { limit = 50f };
                    j.swing2Limit = new SoftJointLimit { limit = 30f };
                }
                return rb;
            }

            var hips = Part(HumanBodyBones.Hips, HumanBodyBones.Spine, 1f, 12f, null, true);
            var chest = Part(HumanBodyBones.Spine, HumanBodyBones.Neck, 1f, 14f, hips, true);
            Part(HumanBodyBones.Head, HumanBodyBones.LastBone, 1f, 5f, chest);
            var lua = Part(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 1f, 2.5f, chest);
            Part(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.9f, 2f, lua);
            var rua = Part(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 1f, 2.5f, chest);
            Part(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.9f, 2f, rua);
            var lul = Part(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 1.1f, 8f, hips);
            Part(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.9f, 4f, lul);
            var rul = Part(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 1.1f, 8f, hips);
            Part(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.9f, 4f, rul);
        }
    }
}
