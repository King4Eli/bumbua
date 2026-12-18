using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Humanoid bone lookup that uses the Animator's avatar when available and falls back to the
    /// MPFB "game_engine" (Unreal-style) bone names, so characters still animate if Unity's
    /// humanoid auto-mapping ever fails on import.
    /// </summary>
    public class HumanBones
    {
        static readonly Dictionary<HumanBodyBones, string> s_Names = new Dictionary<HumanBodyBones, string>
        {
            { HumanBodyBones.Hips, "pelvis" }, { HumanBodyBones.Spine, "spine_01" }, { HumanBodyBones.Chest, "spine_02" },
            { HumanBodyBones.UpperChest, "spine_03" }, { HumanBodyBones.Neck, "neck_01" }, { HumanBodyBones.Head, "head" },
            { HumanBodyBones.LeftShoulder, "clavicle_l" }, { HumanBodyBones.LeftUpperArm, "upperarm_l" }, { HumanBodyBones.LeftLowerArm, "lowerarm_l" }, { HumanBodyBones.LeftHand, "hand_l" },
            { HumanBodyBones.RightShoulder, "clavicle_r" }, { HumanBodyBones.RightUpperArm, "upperarm_r" }, { HumanBodyBones.RightLowerArm, "lowerarm_r" }, { HumanBodyBones.RightHand, "hand_r" },
            { HumanBodyBones.LeftUpperLeg, "thigh_l" }, { HumanBodyBones.LeftLowerLeg, "calf_l" }, { HumanBodyBones.LeftFoot, "foot_l" }, { HumanBodyBones.LeftToes, "ball_l" },
            { HumanBodyBones.RightUpperLeg, "thigh_r" }, { HumanBodyBones.RightLowerLeg, "calf_r" }, { HumanBodyBones.RightFoot, "foot_r" }, { HumanBodyBones.RightToes, "ball_r" },
            { HumanBodyBones.LeftThumbProximal, "thumb_01_l" }, { HumanBodyBones.LeftThumbIntermediate, "thumb_02_l" }, { HumanBodyBones.LeftThumbDistal, "thumb_03_l" },
            { HumanBodyBones.LeftIndexProximal, "index_01_l" }, { HumanBodyBones.LeftIndexIntermediate, "index_02_l" }, { HumanBodyBones.LeftIndexDistal, "index_03_l" },
            { HumanBodyBones.LeftMiddleProximal, "middle_01_l" }, { HumanBodyBones.LeftMiddleIntermediate, "middle_02_l" }, { HumanBodyBones.LeftMiddleDistal, "middle_03_l" },
            { HumanBodyBones.LeftRingProximal, "ring_01_l" }, { HumanBodyBones.LeftRingIntermediate, "ring_02_l" }, { HumanBodyBones.LeftRingDistal, "ring_03_l" },
            { HumanBodyBones.LeftLittleProximal, "pinky_01_l" }, { HumanBodyBones.LeftLittleIntermediate, "pinky_02_l" }, { HumanBodyBones.LeftLittleDistal, "pinky_03_l" },
            { HumanBodyBones.RightThumbProximal, "thumb_01_r" }, { HumanBodyBones.RightThumbIntermediate, "thumb_02_r" }, { HumanBodyBones.RightThumbDistal, "thumb_03_r" },
            { HumanBodyBones.RightIndexProximal, "index_01_r" }, { HumanBodyBones.RightIndexIntermediate, "index_02_r" }, { HumanBodyBones.RightIndexDistal, "index_03_r" },
            { HumanBodyBones.RightMiddleProximal, "middle_01_r" }, { HumanBodyBones.RightMiddleIntermediate, "middle_02_r" }, { HumanBodyBones.RightMiddleDistal, "middle_03_r" },
            { HumanBodyBones.RightRingProximal, "ring_01_r" }, { HumanBodyBones.RightRingIntermediate, "ring_02_r" }, { HumanBodyBones.RightRingDistal, "ring_03_r" },
            { HumanBodyBones.RightLittleProximal, "pinky_01_r" }, { HumanBodyBones.RightLittleIntermediate, "pinky_02_r" }, { HumanBodyBones.RightLittleDistal, "pinky_03_r" },
        };

        readonly Animator m_Animator;
        readonly Dictionary<string, Transform> m_ByName = new Dictionary<string, Transform>();

        public HumanBones(GameObject root)
        {
            m_Animator = root.GetComponentInChildren<Animator>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!m_ByName.ContainsKey(t.name)) m_ByName[t.name] = t;
        }

        public bool Valid => Get(HumanBodyBones.Hips) != null && Get(HumanBodyBones.LeftUpperArm) != null;

        public Transform Get(HumanBodyBones bone)
        {
            if (bone == HumanBodyBones.LastBone) return null;
            if (m_Animator != null && m_Animator.isHuman)
            {
                var t = m_Animator.GetBoneTransform(bone);
                if (t != null) return t;
            }
            return s_Names.TryGetValue(bone, out var n) && m_ByName.TryGetValue(n, out var tr) ? tr : null;
        }
    }
}
