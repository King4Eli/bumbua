using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Arcade-sim car: WheelCollider suspension and tyres, RWD torque curve, speed-sensitive steering,
    /// anti-roll bars, downforce, handbrake drift. When a TrafficDriver is active the body is kinematic
    /// and driven along lanes; hijacking or crashing turns it into a full physics car.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        public static readonly List<VehicleController> All = new List<VehicleController>();

        public float maxMotorTorque = 2600f, maxBrakeTorque = 5200f, maxSpeed = 62f;
        public float maxSteer = 34f, highSpeedSteer = 9f;
        public float antiRoll = 9000f, downforce = 2.2f;

        /// <summary>Target pelvis position in car-local metres.</summary>
        public Vector3 DriverSeatLocal { get; private set; }
        public Vector3 DriverExitLocal { get; private set; }
        public bool PlayerControlled { get; private set; }
        public float SpeedKmh => (m_Body.isKinematic && m_Traffic != null ? m_Traffic.CurrentSpeed : m_Body.linearVelocity.magnitude) * 3.6f;
        public float Condition { get; private set; } = 1f;
        public Rigidbody Body => m_Body;
        /// <summary>Exploded and burnt out: can't be driven or entered.</summary>
        public bool Wrecked { get; private set; }
        bool m_Detonating, m_ReportedDamage;
        float m_BurnUntil, m_FxTimer;
        static Material s_Burnt;

        /// <summary>Bullet / blast damage. At zero condition the car catches fire and explodes shortly after.</summary>
        public void TakeDamage(float amount, Team source)
        {
            if (Wrecked || m_Detonating || amount <= 0) return;
            Condition = Mathf.Clamp01(Condition - amount / 700f);
            if (!m_ReportedDamage && source == Team.Player && !PlayerControlled && Condition < .7f)
            {
                m_ReportedDamage = true;
                HunterManager.Instance?.ReportCrime(7f, -1f);
            }
            if (Condition <= 0f) StartCoroutine(Detonate(amount > 300f ? Random.Range(0.05f, 0.25f) : Random.Range(0.6f, 1.6f)));
        }

        System.Collections.IEnumerator Detonate(float delay)
        {
            m_Detonating = true;
            float end = Time.time + delay;
            while (Time.time < end)
            {
                EngineFire(0.6f);
                yield return null;
            }
            Wrecked = true;
            BecomePhysical();
            ReleaseControl();
            Explosion.Spawn(transform.TransformPoint(new Vector3(0, 0.8f, 0.6f)), 8f, 240f, gameObject, Team.Civilian);
            m_Body.AddForce(Vector3.up * m_Body.mass * Random.Range(5f, 8f), ForceMode.Impulse);
            m_Body.AddTorque(Random.onUnitSphere * m_Body.mass * 2f, ForceMode.Impulse);
            if (s_Burnt == null) s_Burnt = WeaponModels.Lit("BurntCar", new Color(0.035f, 0.032f, 0.03f), 0.12f, 0.3f);
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = s_Burnt;
                r.sharedMaterials = mats;
            }
            m_BurnUntil = Time.time + Random.Range(18f, 30f);
            Condition = 0;
        }

        void EngineFire(float intensity)
        {
            m_FxTimer -= Time.deltaTime;
            if (m_FxTimer > 0) return;
            m_FxTimer = 0.045f;
            Vector3 p = transform.TransformPoint(new Vector3(Random.Range(-0.5f, 0.5f), 1.0f, Random.Range(0.6f, 1.6f)));
            Fx.Emit(FxKind.Fire, p, Vector3.up * Random.Range(1.5f, 3f) + Random.insideUnitSphere * 0.5f, Random.Range(0.4f, 0.8f),
                0.5f * intensity, 1.1f * intensity, new Color(7f, 3.2f, 0.9f), new Color(1.5f, 0.3f, 0.04f), 1.5f, 1.5f);
            if (Random.value < 0.5f)
                Fx.Emit(FxKind.Smoke, p + Vector3.up * 0.8f, Vector3.up * Random.Range(2f, 3.5f) + Random.insideUnitSphere * 0.6f, Random.Range(3f, 5f),
                    0.8f, 3.2f, new Color(0.05f, 0.05f, 0.05f, 0.8f), new Color(0.12f, 0.12f, 0.12f, 0f), 0.3f, 0.6f);
        }

        // The Blender lamp assemblies each have a single emissive material. Change
        // their luminance only on state transitions, without duplicating paint assets.
        static readonly int Emission = Shader.PropertyToID("_EmissiveColor");
        static MaterialPropertyBlock s_Lamp;
        MeshRenderer m_Heads, m_Stops, m_Taxi;
        int m_SignSlot = -1;
        Light[] m_Beams;
        int m_Lighting = -1;
        float m_LastTrafficSpeed;

        void SetupDetails(Transform model, Material paint)
        {
            var body = model.Find("Body");
            if (body == null) return;
            m_Heads = body.Find("DrivingLights")?.GetComponent<MeshRenderer>();
            m_Stops = body.Find("StopLights")?.GetComponent<MeshRenderer>();
            var taxi = body.Find("Taxi");
            if (taxi != null)
            {
                taxi.gameObject.SetActive(paint != null && paint.name == "Paint_Yellow");
                if (taxi.gameObject.activeSelf && taxi.TryGetComponent(out m_Taxi))
                    m_SignSlot = System.Array.FindIndex(m_Taxi.sharedMaterials,
                        mat => mat != null && mat.name == "Car_HeadLight");
            }

            // The wheel arches, exterior glass, lamps and mirrors remain at distance.
            var fine = body.Find("FineTrim")?.GetComponent<Renderer>();
            var seats = body.Find("Cockpit")?.GetComponent<Renderer>();
            if (fine != null && seats != null)
            {
                var lod = model.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(.078f, new[] { fine, seats }) });
                lod.RecalculateBounds();
            }
        }

        void UpdateLamps()
        {
            if (m_Heads == null || m_Stops == null) return;
            var moving = m_Traffic != null && m_Traffic.enabled;
            bool running = !Wrecked && (moving || PlayerControlled);
            bool night = DayNightCycle.AfterDark || transform.position.y < -1;
            bool dim = night || CityWeather.Rain > .42f;
            float speed = moving ? m_Traffic.CurrentSpeed : 0;
            bool braking = running && (moving ? speed < .25f || speed < m_LastTrafficSpeed - .01f :
                m_Brake > .08f || m_Handbrake);
            m_LastTrafficSpeed = speed;
            int mode = (running ? 1 : 0) | (dim ? 2 : 0) | (braking ? 4 : 0) | (PlayerControlled ? 8 : 0) | (night ? 16 : 0);
            if (mode == m_Lighting) return;
            m_Lighting = mode;
            s_Lamp ??= new MaterialPropertyBlock();
            // HDRP expects linear luminance. Use vectors to avoid an sRGB conversion
            // of the HDR values and keep the small lenses readable at night.
            float head = night ? 60 : dim ? 1300 : 650;
            float tail = night ? 5 : 185;
            float stop = night ? 48 : 1700;
            float sign = night ? 4 : 420;
            s_Lamp.SetVector(Emission, new Vector4(1f, .96f, .89f, 1) * (running ? head : 0));
            m_Heads.SetPropertyBlock(s_Lamp);
            s_Lamp.SetVector(Emission, new Vector4(1, .028f, .009f, 1) *
                (braking ? stop : running && dim ? tail : 0));
            m_Stops.SetPropertyBlock(s_Lamp);
            if (m_SignSlot >= 0)
            {
                s_Lamp.SetVector(Emission, new Vector4(1, .86f, .52f, 1) * (running ? sign : 0));
                m_Taxi.SetPropertyBlock(s_Lamp, m_SignSlot);
            }

            // Only the player's pair casts beams. Traffic uses the lit lens meshes.
            bool on = running && dim && PlayerControlled;
            if (on && m_Beams == null)
            {
                m_Beams = new Light[2];
                for (int i = 0; i < 2; i++)
                {
                    var beam = new GameObject("Low beam");
                    beam.transform.SetParent(transform, false);
                    float side = i == 0 ? -1 : 1;
                    beam.transform.localPosition = new Vector3(.6f * side, .64f, 2.42f);
                    beam.transform.localRotation = Quaternion.Euler(5, side * 5, 0);
                    var light = beam.AddComponent<Light>();
                    light.type = LightType.Spot;
                    beam.AddComponent<HDAdditionalLightData>();
                    light.color = new Color(1,.96f,.9f);
                    light.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
                    light.intensity = 1650;
                    light.spotAngle = 54;
                    light.innerSpotAngle = 24;
                    light.range = 39;
                    light.shadows = LightShadows.None;
                    m_Beams[i] = light;
                }
            }
            if (m_Beams != null) foreach (var beam in m_Beams) beam.enabled = on;
        }

        void LateUpdate()
        {
            UpdateLamps();
            if (Wrecked)
            {
                if (Time.time < m_BurnUntil) EngineFire(1f);
            }
            else if (Condition < 0.35f && !m_Detonating)
            {
                m_FxTimer -= Time.deltaTime;
                if (m_FxTimer <= 0)
                {
                    m_FxTimer = Mathf.Lerp(0.05f, 0.25f, Condition / 0.35f);
                    Vector3 p = transform.TransformPoint(new Vector3(Random.Range(-0.4f, 0.4f), 0.95f, 1.5f));
                    float g = Mathf.Lerp(0.08f, 0.45f, Condition / 0.35f);
                    Fx.Emit(FxKind.Smoke, p, Vector3.up * 1.6f + Random.insideUnitSphere * 0.4f, 2.5f, 0.3f, 1.6f,
                        new Color(g, g, g, 0.55f), new Color(g, g, g, 0f), 0.4f, 0.8f);
                }
            }
        }

        struct Wheel
        {
            public WheelCollider col;
            public Transform visual;
            public Quaternion visualOffset;
            public bool front, left;
        }

        Wheel[] m_Wheels;
        Rigidbody m_Body;
        TrafficDriver m_Traffic;
        float m_Steer, m_Throttle, m_Brake;
        bool m_Handbrake;
        internal void AttachDriver(TrafficDriver driver) => m_Traffic = driver;

        public static VehicleController Create(GameObject modelPrefab, Material paint, Vector3 pos, Quaternion rot)
        {
            var root = new GameObject("Car");
            root.layer = Layers.Vehicles;
            var model = Instantiate(modelPrefab, root.transform);
            model.name = "Model";

            // Orient model so its front faces +Z regardless of export axes.
            Transform fl = Find(model.transform, "Wheel_FL"), fr = Find(model.transform, "Wheel_FR");
            Transform rl = Find(model.transform, "Wheel_RL"), rr = Find(model.transform, "Wheel_RR");
            if (fl && fr && rl && rr)
            {
                Vector3 front = (fl.position + fr.position) * 0.5f, rear = (rl.position + rr.position) * 0.5f;
                Vector3 fwd = Vector3.ProjectOnPlane(front - rear, Vector3.up).normalized;
                model.transform.localRotation = Quaternion.Euler(0, Vector3.SignedAngle(fwd, Vector3.forward, Vector3.up), 0);
                // re-centre the (now rotated) model between its axles
                Vector3 centre = (fl.position + fr.position + rl.position + rr.position) * 0.25f;
                model.transform.localPosition = -new Vector3(centre.x, 0, centre.z);
            }

            foreach (var t in model.GetComponentsInChildren<Transform>()) t.gameObject.layer = Layers.Vehicles;
            if (paint != null)
            {
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] != null && mats[i].name.StartsWith("Paint")) mats[i] = paint;
                    r.sharedMaterials = mats;
                }
            }

            // Collision: a box for the lower body plus a smaller one for the cabin.
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            var shell = model.transform.Find("Body")?.GetComponent<MeshRenderer>();
            if (shell != null) bounds = shell.bounds;
            else
            {
                // Fallback for imports without a separate shell mesh.
                bool init = false;
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.name.StartsWith("Wheel")) continue;
                    if (!init) { bounds = r.bounds; init = true; } else bounds.Encapsulate(r.bounds);
                }
            }
            Vector3 c = root.transform.InverseTransformPoint(bounds.center);
            var lower = root.AddComponent<BoxCollider>();
            lower.center = new Vector3(c.x, 0.62f, c.z);
            lower.size = new Vector3(bounds.size.x * 0.98f, 0.62f, bounds.size.z * 0.98f);
            var cabin = root.AddComponent<BoxCollider>();
            cabin.center = new Vector3(c.x, 1.13f, c.z + 0.1f);
            cabin.size = new Vector3(bounds.size.x * 0.82f, 0.45f, bounds.size.z * 0.5f);

            // Measure in local space, then spawn physics at the final pose. Otherwise the
            // interpolated body can snap to the origin and be recycled as distant traffic.
            root.transform.SetPositionAndRotation(pos, rot);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1450f;
            rb.linearDamping = 0.02f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.centerOfMass = new Vector3(0, 0.42f, 0.05f);

            var vc = root.AddComponent<VehicleController>();
            vc.SetupWheels(fl, fr, rl, rr);
            vc.SetupDetails(model.transform, paint);
            return vc;
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name == name || t.name.StartsWith(name + ".")) return t;
            return null;
        }

        void SetupWheels(Transform fl, Transform fr, Transform rl, Transform rr)
        {
            m_Body = GetComponent<Rigidbody>();
            var list = new List<Wheel>();
            foreach (var (t, front, left) in new[] { (fl, true, true), (fr, true, false), (rl, false, true), (rr, false, false) })
            {
                if (t == null) continue;
                float radius = 0.345f;
                var rend = t.GetComponentInChildren<MeshRenderer>();
                if (rend != null) radius = rend.bounds.extents.y;
                var go = new GameObject("WC_" + t.name);
                go.layer = Layers.Vehicles;
                go.transform.SetParent(transform, false);
                const float susp = 0.22f;
                go.transform.position = t.position + transform.up * susp * 0.5f;
                var wc = go.AddComponent<WheelCollider>();
                wc.radius = radius;
                wc.mass = 22f;
                wc.suspensionDistance = susp;
                wc.forceAppPointDistance = 0.12f;
                wc.suspensionSpring = new JointSpring { spring = 38000f, damper = 4200f, targetPosition = 0.45f };
                wc.forwardFriction = new WheelFrictionCurve { extremumSlip = 0.35f, extremumValue = 1.0f, asymptoteSlip = 0.8f, asymptoteValue = 0.6f, stiffness = 1.6f };
                wc.sidewaysFriction = new WheelFrictionCurve { extremumSlip = 0.22f, extremumValue = 1.0f, asymptoteSlip = 0.6f, asymptoteValue = 0.75f, stiffness = front ? 2.0f : 2.2f };
                list.Add(new Wheel { col = wc, visual = t, visualOffset = Quaternion.Inverse(transform.rotation) * t.rotation, front = front, left = left });
            }
            m_Wheels = list.ToArray();

            // Driver seat on the left (wheel with left=true has the smaller local X).
            float leftX = fl != null ? transform.InverseTransformPoint(fl.position).x : -0.8f;
            float side = Mathf.Sign(leftX);
            // The sedan's front seat backs are at z = -0.15. Sit just in front of them.
            DriverSeatLocal = new Vector3(side * 0.38f, 0.42f, 0f);
            DriverExitLocal = new Vector3(side * 1.55f, 0.1f, -0.1f);

        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Awake()
        {
            m_Body = GetComponent<Rigidbody>();
            m_Traffic = GetComponent<TrafficDriver>();
        }

        public static VehicleController FindNearest(Vector3 pos, float maxDist)
        {
            VehicleController best = null;
            float bestD = maxDist * maxDist;
            foreach (var v in All)
            {
                if (v.Wrecked) continue;
                Vector3 closest = v.transform.TransformPoint(v.DriverExitLocal);
                float d = Mathf.Min((closest - pos).sqrMagnitude, (v.transform.position - pos).sqrMagnitude);
                if (d < bestD) { bestD = d; best = v; }
            }
            return best;
        }

        /// <summary>Player hijacks / enters the car.</summary>
        public void TakeControl()
        {
            if (m_Traffic != null && m_Traffic.enabled) HunterManager.Instance?.ReportCrime(12f, -2f);
            BecomePhysical();
            PlayerControlled = true;
        }

        public void ReleaseControl()
        {
            PlayerControlled = false;
            m_Handbrake = false;
            m_Throttle = 0; m_Steer = 0; m_Brake = 1;
        }

        /// <summary>Switch from kinematic traffic to simulated rigidbody (crash, hijack).</summary>
        public void BecomePhysical()
        {
            if (m_Traffic == null) m_Traffic = GetComponent<TrafficDriver>();
            Vector3 v = m_Traffic != null && m_Traffic.enabled ? transform.forward * m_Traffic.CurrentSpeed : m_Body.linearVelocity;
            if (m_Traffic != null && m_Traffic.enabled) m_Traffic.Stop();
            if (m_Body.isKinematic)
            {
                m_Body.isKinematic = false;
                m_Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                m_Body.linearVelocity = v;
            }
        }

        void Update()
        {
            if (!PlayerControlled || Wrecked || Time.timeScale == 0) return;
            m_Handbrake = false;
            var kb = Keyboard.current;
            var gp = Gamepad.current;
            float steer = 0, throttle = 0, brake = 0;
            if (kb != null)
            {
                if (kb.aKey.isPressed) steer -= 1;
                if (kb.dKey.isPressed) steer += 1;
                if (kb.wKey.isPressed) throttle += 1;
                if (kb.sKey.isPressed) brake += 1;
                m_Handbrake = kb.spaceKey.isPressed;
            }
            if (gp != null)
            {
                if (Mathf.Abs(gp.leftStick.x.ReadValue()) > 0.1f) steer = gp.leftStick.x.ReadValue();
                throttle = Mathf.Max(throttle, gp.rightTrigger.ReadValue());
                brake = Mathf.Max(brake, gp.leftTrigger.ReadValue());
                m_Handbrake |= gp.buttonEast.isPressed;
            }
            m_Steer = Mathf.MoveTowards(m_Steer, steer, Time.deltaTime * (Mathf.Abs(steer) > 0.01f ? 3.5f : 5f));
            // S = brake while moving forward, reverse when (nearly) stopped
            float fwdSpeed = Vector3.Dot(m_Body.linearVelocity, transform.forward);
            if (brake > 0 && throttle > 0) { m_Throttle = 0; m_Brake = brake; }
            else if (brake > 0 && fwdSpeed < 1.0f) { m_Throttle = -brake * 0.6f; m_Brake = 0; }
            else if (throttle > 0 && fwdSpeed < -1.0f) { m_Throttle = 0; m_Brake = throttle; }
            else { m_Throttle = throttle; m_Brake = brake; }
        }

        void FixedUpdate()
        {
            if (m_Body.isKinematic) { SpinWheelsKinematic(); return; }
            float speed = m_Body.linearVelocity.magnitude;
            float fwdSpeed = Vector3.Dot(m_Body.linearVelocity, transform.forward);
            float steerAngle = m_Steer * Mathf.Lerp(maxSteer, highSpeedSteer, Mathf.Clamp01(speed / 40f));
            float torqueCurve = Mathf.Clamp01(1f - Mathf.Abs(fwdSpeed) / maxSpeed) * (fwdSpeed < 8f ? 1.15f : 1f);
            bool idle = !PlayerControlled;

            for (int i = 0; i < m_Wheels.Length; i++)
            {
                var w = m_Wheels[i];
                if (w.front) w.col.steerAngle = steerAngle;
                w.col.motorTorque = (!w.front && !idle) ? m_Throttle * maxMotorTorque * 0.5f * torqueCurve * Mathf.Lerp(0.45f, 1, Condition) : 0f;
                float brake = (idle ? 0.3f : m_Brake) * maxBrakeTorque * (w.front ? 0.6f : 0.4f);
                if (m_Handbrake && !w.front) brake = maxBrakeTorque * 2f;
                w.col.brakeTorque = brake;
                var sf = w.col.sidewaysFriction;
                float grip = Mathf.Lerp(1f, .82f, CityWeather.Rain);
                var ff = w.col.forwardFriction;
                ff.stiffness = 1.6f * grip;
                w.col.forwardFriction = ff;
                sf.stiffness = grip * ((!w.front && m_Handbrake) ? 0.9f : (w.front ? 2.0f : 2.2f));
                w.col.sidewaysFriction = sf;
            }

            ApplyAntiRoll(0, 1);
            ApplyAntiRoll(2, 3);
            m_Body.AddForce(-transform.up * downforce * speed * speed);
            SyncVisuals();

        }

        void ApplyAntiRoll(int a, int b)
        {
            if (m_Wheels.Length <= b) return;
            WheelCollider l = m_Wheels[a].col, r = m_Wheels[b].col;
            float travelL = 1f, travelR = 1f;
            bool gl = l.GetGroundHit(out var hl), gr = r.GetGroundHit(out var hr);
            if (gl) travelL = (-l.transform.InverseTransformPoint(hl.point).y - l.radius) / l.suspensionDistance;
            if (gr) travelR = (-r.transform.InverseTransformPoint(hr.point).y - r.radius) / r.suspensionDistance;
            float force = (Mathf.Clamp01(travelL) - Mathf.Clamp01(travelR)) * antiRoll;
            if (gl) m_Body.AddForceAtPosition(l.transform.up * -force, l.transform.position);
            if (gr) m_Body.AddForceAtPosition(r.transform.up * force, r.transform.position);
        }

        void SyncVisuals()
        {
            foreach (var w in m_Wheels)
            {
                w.col.GetWorldPose(out var pos, out var rot);
                w.visual.SetPositionAndRotation(pos, rot * w.visualOffset);
            }
        }

        float m_KinematicSpin;
        void SpinWheelsKinematic()
        {
            if (m_Traffic == null) m_Traffic = GetComponent<TrafficDriver>();
            if (m_Wheels == null || m_Traffic == null) return;
            float r = m_Wheels.Length > 0 ? m_Wheels[0].col.radius : 0.34f;
            m_KinematicSpin += m_Traffic.CurrentSpeed / r * Mathf.Rad2Deg * Time.fixedDeltaTime;
            foreach (var w in m_Wheels)
            {
                Quaternion steer = w.front ? Quaternion.AngleAxis(m_Traffic.SteerAngle, Vector3.up) : Quaternion.identity;
                Vector3 p = w.col.transform.position - transform.up * (w.col.suspensionDistance * 0.5f);
                w.visual.SetPositionAndRotation(p, transform.rotation * steer * Quaternion.AngleAxis(m_KinematicSpin, Vector3.right) * w.visualOffset);
            }
        }

        void OnCollisionEnter(Collision c)
        {
            float impact = c.impulse.magnitude / Mathf.Max(1, m_Body.mass);
            if (!Wrecked && !m_Detonating)
            {
                Condition = Mathf.Clamp01(Condition - Mathf.Max(0, impact - 4f) * 0.02f);
                if (Condition <= 0f) StartCoroutine(Detonate(Random.Range(1.5f, 3f)));
            }
            // A real impact turns parked/traffic cars into simulated wrecks.
            if (m_Body.isKinematic && c.relativeVelocity.magnitude > 3.5f && c.rigidbody != null && !c.rigidbody.isKinematic)
                BecomePhysical();
        }
    }
}
