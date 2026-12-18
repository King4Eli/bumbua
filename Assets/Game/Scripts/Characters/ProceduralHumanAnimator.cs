using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Rig-agnostic procedural locomotion for humanoid characters (idle / walk / run / air / seated).
    /// Every rotation is authored in *character space* (X = right, Y = up, Z = forward) and converted
    /// to each bone's local frame using its bind pose, so it works with any humanoid skeleton
    /// (MPFB game_engine, Mixamo, UE mannequin...) without per-rig tuning.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class ProceduralHumanAnimator : MonoBehaviour
    {
        [Tooltip("Planar speed in m/s, written by the controller.")] public float speed;
        public bool grounded = true;
        public bool seated;
        public float turnRate; // deg/s, for leaning into turns

        [Header("Style")] public float armHang = 14f;
        public float walkCycleLength = 1.55f; // metres per full stride cycle
        public float runCycleLength = 2.7f;

        Animator m_Animator;
        HumanBones m_Bones;
        Transform m_Root;

        class Bone
        {
            public Transform t;
            public Quaternion bindLocal;
            public Quaternion bindRootRel;
            public Vector3 dir; // direction to child in root space (bind)
            public bool thumb;
        }

        Bone hips, spine, chest, upperChest, neck, head;
        Bone lShoulder, rShoulder, lUpperArm, lLowerArm, lHand, rUpperArm, rLowerArm, rHand;
        Bone lToes, rToes;
        Bone lUpperLeg, lLowerLeg, lFoot, rUpperLeg, rLowerLeg, rFoot;
        Bone[] lFingers, rFingers;
        Vector3 hipsBindRootPos;
        Quaternion lArmRest, rArmRest;
        float m_Phase, m_Speed, m_Air, m_Seat, m_Time, m_Lean;
        bool m_Ready;
        bool m_UseMocap;
        float m_TopSpeed = 4f;
        static readonly int SpeedId = Animator.StringToHash("Speed");

        /// <summary>True when a mocap locomotion controller drives the skeleton (procedural poses for jumping and seating).</summary>
        public bool UsesMocap => m_UseMocap;
        /// <summary>Model yaw that makes the bind pose face the root's +Z (applied only while the procedural seated pose is active).</summary>
        public float SeatYaw { get; set; }
        Transform m_Model;

        public Vector3 RootForSeat(Vector3 seat)
        {
            // In the seated pose, SeatYaw aligns the bind frame with the player root.
            // Include the model's foot correction and the rig's fore/aft pelvis offset.
            Vector3 pelvis = m_Model == null ? hipsBindRootPos :
                m_Model.localPosition + Vector3.Scale(m_Model.localScale, hipsBindRootPos);
            return seat - pelvis;
        }

        void Awake() => Init();

        /// <summary>Upper limit for speeding up the mocap clips (speedsters run far faster than the run clip).</summary>
        public float maxAnimSpeed = 1.3f;

        /// <summary>Re-reads the skeleton after the model was swapped.</summary>
        public void Rebind(float seatYaw)
        {
            m_Ready = m_UseMocap = false;
            m_Seat = m_Air = m_Lean = m_Speed = 0;
            Init();
            SeatYaw = seatYaw;
        }

        public void Init()
        {
            if (m_Ready) return;
            m_Animator = GetComponentInChildren<Animator>();
            m_Bones = new HumanBones(gameObject);
            if (!m_Bones.Valid) { enabled = false; return; }
            var assets = GameAssets.Instance;
            if (m_Animator != null && m_Animator.isHuman && assets != null && assets.locomotionController != null)
            {
                // Motion-captured locomotion through Unity humanoid retargeting.
                m_UseMocap = true;
                m_TopSpeed = assets.locomotionTopSpeed;
                m_Animator.runtimeAnimatorController = assets.locomotionController;
                m_Animator.applyRootMotion = false;
                m_Animator.enabled = true;
            }
            else if (m_Animator != null) m_Animator.enabled = false; // procedural fallback drives the skeleton
            m_Model = transform.Find("Model");
            var frame = m_Model != null ? m_Model.Find("Frame") : null;
            m_Root = frame != null ? frame : transform; // character space: +Z = bind-pose forward

            hips = Get(HumanBodyBones.Hips, HumanBodyBones.Spine);
            spine = Get(HumanBodyBones.Spine, HumanBodyBones.Chest);
            chest = Get(HumanBodyBones.Chest, HumanBodyBones.Neck);
            upperChest = Get(HumanBodyBones.UpperChest, HumanBodyBones.Neck);
            neck = Get(HumanBodyBones.Neck, HumanBodyBones.Head);
            head = Get(HumanBodyBones.Head, HumanBodyBones.LastBone);
            lShoulder = Get(HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm);
            rShoulder = Get(HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm);
            lUpperArm = Get(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
            lLowerArm = Get(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            lHand = Get(HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal);
            rUpperArm = Get(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
            rLowerArm = Get(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            rHand = Get(HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal);
            lUpperLeg = Get(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg);
            lLowerLeg = Get(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            lFoot = Get(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            rUpperLeg = Get(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg);
            rLowerLeg = Get(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            rFoot = Get(HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
            lToes = Get(HumanBodyBones.LeftToes, HumanBodyBones.LastBone);
            rToes = Get(HumanBodyBones.RightToes, HumanBodyBones.LastBone);
            lFingers = Fingers(true);
            rFingers = Fingers(false);

            if (hips != null) hipsBindRootPos = m_Root.InverseTransformPoint(hips.t.position);

            // Rotation that brings the bind-pose arm (T or A pose) down to a relaxed hang.
            lArmRest = ArmRest(lUpperArm, -1);
            rArmRest = ArmRest(rUpperArm, 1);
            m_Phase = Random.value * Mathf.PI * 2;
            m_Ready = true;
        }

        Bone Get(HumanBodyBones b, HumanBodyBones child)
        {
            var t = m_Bones.Get(b);
            if (t == null) return null;
            var bone = new Bone { t = t, bindLocal = t.localRotation, bindRootRel = Quaternion.Inverse(m_Root.rotation) * t.rotation };
            Transform c = m_Bones.Get(child);
            if (c == null && t.childCount > 0) c = t.GetChild(0);
            bone.dir = c != null ? m_Root.InverseTransformDirection(c.position - t.position).normalized : Vector3.up;
            return bone;
        }

        Bone[] Fingers(bool left)
        {
            var list = new System.Collections.Generic.List<Bone>();
            int start = left ? (int)HumanBodyBones.LeftIndexProximal : (int)HumanBodyBones.RightIndexProximal;
            int thumbStart = left ? (int)HumanBodyBones.LeftThumbProximal : (int)HumanBodyBones.RightThumbProximal;
            for (int i = 0; i < 12; i++)
            {
                var b = Get((HumanBodyBones)(start + i), HumanBodyBones.LastBone);
                if (b != null) list.Add(b);
            }
            for (int i = 0; i < 3; i++)
            {
                var b = Get((HumanBodyBones)(thumbStart + i), HumanBodyBones.LastBone);
                if (b != null) { b.thumb = true; list.Add(b); }
            }
            return list.ToArray();
        }

        Quaternion ArmRest(Bone upper, float side)
        {
            if (upper == null) return Quaternion.identity;
            Vector3 cur = upper.dir;
            Vector3 target = new Vector3(side * Mathf.Sin(armHang * Mathf.Deg2Rad), -Mathf.Cos(armHang * Mathf.Deg2Rad), 0.05f).normalized;
            return Quaternion.FromToRotation(cur, target);
        }

        // Apply a character-space rotation delta to a bone (relative to its bind pose).
        void Set(Bone b, Quaternion delta)
        {
            if (b == null) return;
            b.t.localRotation = b.bindLocal * (Quaternion.Inverse(b.bindRootRel) * delta * b.bindRootRel);
        }

        // Rotation that swings a limb whose bind direction is 'dir' towards character-forward by 'deg'.
        static Quaternion Flex(Vector3 dir, float deg)
        {
            Vector3 axis = Vector3.Cross(dir, Vector3.forward);
            if (axis.sqrMagnitude < 1e-4f) axis = Vector3.right;
            return Quaternion.AngleAxis(deg, axis.normalized);
        }

        bool flying;
        float pitch, bank;
        Vector3 modelOrigin;
        public Vector3 FlightUp => m_Model != null ? m_Model.up : transform.up;

        public void SetFlight(float targetPitch, float targetBank, float dt)
        {
            if (!flying) modelOrigin = m_Model.localPosition;
            flying = true;
            float blend = 1 - Mathf.Exp(-dt * 8);
            pitch = Mathf.Lerp(pitch, targetPitch, blend);
            bank = Mathf.Lerp(bank, targetBank, blend);
        }

        public void ClearFlight()
        {
            if (!flying) return;
            flying = false;
            pitch = bank = 0;
            m_Model.localPosition = modelOrigin;
            m_Model.localRotation = m_UseMocap ? Quaternion.identity : Quaternion.Inverse(m_Root.localRotation);
        }

        // Power-specific arm IK must run after both the flight pose and normal locomotion.
        public event System.Action PoseEvaluated;
        void LateUpdate()
        {
            EvaluatePose(Time.deltaTime);
            PoseEvaluated?.Invoke();
        }

        public void EvaluatePose(float dt)
        {
            if (!m_Ready) return;
            if (m_UseMocap)
            {
                if (!flying && !seated && grounded && m_Seat <= 0 && m_Air <= 0)
                {
                    if (m_Model != null) m_Model.localRotation = Quaternion.identity;
                    if (!m_Animator.enabled) m_Animator.enabled = true;
                    m_Animator.SetFloat(SpeedId, speed, 0.12f, dt);
                    m_Animator.speed = Mathf.Clamp(speed / m_TopSpeed, 1f, maxAnimSpeed); // faster than the top clip: speed up a little, accept some stride stretch
                    m_Speed = speed;
                    return;
                }
                if (m_Animator.enabled)
                {
                    m_Animator.enabled = false;
                    // Do not carry the last running stride into a procedural pose.
                    Set(lShoulder, Quaternion.identity);
                    Set(rShoulder, Quaternion.identity);
                    Set(lHand, Quaternion.identity);
                    Set(rHand, Quaternion.identity);
                    Set(lToes, Quaternion.identity);
                    Set(rToes, Quaternion.identity);
                }
                if (m_Model != null) m_Model.localRotation = Quaternion.Euler(0, SeatYaw, 0);
            }
            // Rotate the visible skeleton about its pelvis. The collision capsule stays upright.
            if (flying && m_Model != null)
            {
                var tilt = Quaternion.Euler(pitch, 0, bank);
                var pivot = Vector3.Scale(m_Model.localScale, hipsBindRootPos);
                m_Model.localPosition = modelOrigin + pivot - tilt * pivot;
                m_Model.localRotation = tilt * Quaternion.Inverse(m_Root.localRotation);
            }
            m_Time += dt;
            m_Speed = Mathf.Lerp(m_Speed, seated ? 0 : speed, 1 - Mathf.Exp(-dt * 8f));
            m_Air = Mathf.MoveTowards(m_Air, grounded || seated ? 0 : 1, dt * 5f);
            m_Seat = Mathf.MoveTowards(m_Seat, seated ? 1 : 0, dt * 4f);
            m_Lean = Mathf.Lerp(m_Lean, Mathf.Clamp(turnRate * m_Speed * 0.01f, -12f, 12f), 1 - Mathf.Exp(-dt * 6f));

            float walk = Mathf.Clamp01(m_Speed / 1.2f) * (1 - m_Air) * (1 - m_Seat);
            float run = Mathf.Clamp01((m_Speed - 2.0f) / 3.0f);
            float cycle = Mathf.Lerp(walkCycleLength, runCycleLength, run);
            m_Phase += m_Speed / cycle * Mathf.PI * 2f * dt;
            float s = Mathf.Sin(m_Phase), c = Mathf.Cos(m_Phase);
            float breathe = Mathf.Sin(m_Time * 1.6f);
            float ground = 1 - m_Seat;

            // ---- legs ----
            float thighAmp = Mathf.Lerp(24f, 42f, run) * walk;
            float kneeBase = Mathf.Lerp(4f, 14f, run) * walk + 3f;
            float kneeAmp = Mathf.Lerp(42f, 95f, run) * walk;
            float lThigh = s * thighAmp, rThigh = -s * thighAmp;               // + = forward
            float lKnee = kneeBase + kneeAmp * Mathf.Pow(Mathf.Max(0, c), 1.5f);
            float rKnee = kneeBase + kneeAmp * Mathf.Pow(Mathf.Max(0, -c), 1.5f);
            // airborne: tuck legs
            lThigh = Mathf.Lerp(lThigh, 25f, m_Air); rThigh = Mathf.Lerp(rThigh, 10f, m_Air);
            lKnee = Mathf.Lerp(lKnee, 45f, m_Air); rKnee = Mathf.Lerp(rKnee, 30f, m_Air);
            // Raise the knees and extend the shins towards the pedals above the sedan floor.
            lThigh = Mathf.Lerp(lThigh, 109f, m_Seat); rThigh = Mathf.Lerp(rThigh, 109f, m_Seat);
            lKnee = Mathf.Lerp(lKnee, 42f, m_Seat); rKnee = Mathf.Lerp(rKnee, 42f, m_Seat);

            if (lUpperLeg != null) Set(lUpperLeg, Flex(lUpperLeg.dir, lThigh));
            if (rUpperLeg != null) Set(rUpperLeg, Flex(rUpperLeg.dir, rThigh));
            if (lLowerLeg != null) Set(lLowerLeg, Flex(lLowerLeg.dir, -lKnee));
            if (rLowerLeg != null) Set(rLowerLeg, Flex(rLowerLeg.dir, -rKnee));
            // keep feet roughly parallel to the ground (rotate about character right axis)
            float lFootA = (lThigh - lKnee) * 0.85f, rFootA = (rThigh - rKnee) * 0.85f;
            if (lFoot != null) Set(lFoot, Quaternion.AngleAxis(lFootA, Vector3.right));
            if (rFoot != null) Set(rFoot, Quaternion.AngleAxis(rFootA, Vector3.right));

            // ---- hips / spine ----
            if (hips != null)
            {
                float bob = (Mathf.Cos(2 * m_Phase) - 1f) * Mathf.Lerp(0.018f, 0.045f, run) * walk;
                float idleSway = Mathf.Sin(m_Time * 0.7f) * 0.008f * (1 - walk) * ground;
                Vector3 p = hipsBindRootPos + new Vector3(idleSway, bob - 0.02f * run * ground, 0);
                hips.t.position = m_Root.TransformPoint(p);
                Quaternion hipRot = Quaternion.AngleAxis(-s * 7f * walk * ground, Vector3.up) * Quaternion.AngleAxis(m_Lean * ground, Vector3.forward);
                Set(hips, hipRot);
            }
            float lean = Mathf.Lerp(2f, 13f, run) * walk * ground + m_Air * 6f - m_Seat * 8f;
            Quaternion spineQ = Quaternion.AngleAxis(lean * 0.5f + breathe * 0.6f, Vector3.right) * Quaternion.AngleAxis(s * 9f * walk * ground, Vector3.up);
            Set(spine, spineQ);
            Set(chest, Quaternion.AngleAxis(lean * 0.35f + breathe * 0.8f, Vector3.right) * Quaternion.AngleAxis(s * 4f * walk * ground, Vector3.up));
            Set(upperChest, Quaternion.AngleAxis(breathe * 0.5f, Vector3.right));
            Set(neck, Quaternion.AngleAxis(-lean * 0.4f, Vector3.right));
            Set(head, Quaternion.AngleAxis(-lean * 0.35f + Mathf.Sin(m_Time * 0.37f) * 2f * (1 - walk), Vector3.right) *
                      Quaternion.AngleAxis(Mathf.Sin(m_Time * 0.23f) * 6f * (1 - walk) * ground, Vector3.up));

            // ---- arms ----
            float armAmp = Mathf.Lerp(20f, 55f, run) * walk;
            float lSwing = -s * armAmp, rSwing = s * armAmp; // + = forward
            float elbow = Mathf.Lerp(12f, 85f, run) * walk + 8f + breathe * 1.5f;
            // seated: hands on the steering wheel
            lSwing = Mathf.Lerp(lSwing, 48f, m_Seat); rSwing = Mathf.Lerp(rSwing, 48f, m_Seat);
            float lElbow = Mathf.Lerp(elbow + Mathf.Max(0, lSwing) * 0.4f, 50f, m_Seat);
            float rElbow = Mathf.Lerp(elbow + Mathf.Max(0, rSwing) * 0.4f, 50f, m_Seat);
            float armOut = m_Air * 25f;
            if (lUpperArm != null)
                Set(lUpperArm, Quaternion.AngleAxis(-lSwing, Vector3.right) * Quaternion.AngleAxis(-armOut, Vector3.forward) * lArmRest);
            if (rUpperArm != null)
                Set(rUpperArm, Quaternion.AngleAxis(-rSwing, Vector3.right) * Quaternion.AngleAxis(armOut, Vector3.forward) * rArmRest);
            if (lLowerArm != null) Set(lLowerArm, Flex(lLowerArm.dir, lElbow));
            if (rLowerArm != null) Set(rLowerArm, Flex(rLowerArm.dir, rElbow));

            if (flying)
            {
                float stream = Mathf.InverseLerp(10, 68, pitch);
                Set(neck, Quaternion.Euler(-28 * stream, 0, 0));
                Set(head, Quaternion.Euler(-33 * stream, 0, 0));
                Set(lUpperLeg, Quaternion.Euler(Mathf.Lerp(-12, 3, stream), 0, 0));
                Set(rUpperLeg, Quaternion.Euler(6, 0, 0));
                Set(lLowerLeg, Quaternion.Euler(Mathf.Lerp(25, 5, stream), 0, 0));
                Set(rLowerLeg, Quaternion.Euler(8, 0, 0));
                Set(lFoot, Quaternion.Euler(38, 0, 0));
                Set(rFoot, Quaternion.Euler(38, 0, 0));
                Set(lUpperArm, Quaternion.Euler(12, 0, -10 * (1 - stream)) * lArmRest);
                Set(rUpperArm, Quaternion.Euler(12, 0, 10 * (1 - stream)) * rArmRest);
            }

            // relaxed finger curl
            CurlFingers(lFingers, -1, Mathf.Lerp(18f, 55f, Mathf.Max(run, m_Seat)));
            CurlFingers(rFingers, 1, Mathf.Lerp(18f, 55f, Mathf.Max(run, m_Seat)));
        }

        void CurlFingers(Bone[] fingers, float side, float deg)
        {
            if (fingers == null) return;
            foreach (var f in fingers)
            {
                // Curl towards the palm: in bind (T/A pose) palms face down, so rotate around character forward.
                Set(f, Quaternion.AngleAxis(side * -deg * (f.thumb ? 0.25f : 1f), Vector3.forward));
            }
        }
    }
}
