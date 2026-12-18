using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Kinematic lane-following driver: follows its lane, takes smooth Bezier turns through
    /// intersections (after reserving them), keeps distance to anything in front (cars, player,
    /// pedestrians) and never stays deadlocked forever.
    /// </summary>
    public class TrafficDriver : MonoBehaviour
    {
        public float cruiseSpeed = 12f;
        public float CurrentSpeed { get; private set; }
        public float SteerAngle { get; private set; }

        TrafficManager m_Mgr;
        Rigidbody m_Body;
        readonly List<Vector3> m_Path = new List<Vector3>();
        int m_Seg;              // index of current polyline segment
        int m_From, m_To;       // current lane nodes
        int m_Next = -1;        // node after m_To (chosen when approaching)
        bool m_InTurn;
        int m_LockedNode = -1;
        float m_Blocked;
        Vector3 m_Pos;
        float m_Yaw;

        public void Begin(TrafficManager mgr, int from, int to, Vector3 pos)
        {
            m_Mgr = mgr;
            m_Body = GetComponent<Rigidbody>();
            GetComponent<VehicleController>().AttachDriver(this);
            m_From = from; m_To = to;
            m_Pos = pos;
            cruiseSpeed = Random.Range(10f, 14f);
            CurrentSpeed = cruiseSpeed * 0.6f;
            m_Path.Clear();
            m_Path.Add(pos);
            m_Path.Add(mgr.LaneEnd(from, to));
            m_Seg = 0;
            m_InTurn = false;
            m_Yaw = transform.eulerAngles.y;
        }

        public void Stop()
        {
            ReleaseLocks();
            CurrentSpeed = 0;
            enabled = false;
        }

        public void ReleaseLocks()
        {
            if (m_LockedNode >= 0 && m_Mgr != null) m_Mgr.Unlock(m_LockedNode, this);
            m_LockedNode = -1;
        }

        void OnDisable() => ReleaseLocks();

        void FixedUpdate()
        {
            if (m_Mgr == null || m_Body == null || !m_Body.isKinematic) return;
            float dt = Time.fixedDeltaTime;

            // ---- path progress ----
            if (m_Seg >= m_Path.Count - 1) AdvancePath();
            Vector3 target = m_Path[Mathf.Min(m_Seg + 1, m_Path.Count - 1)];

            // ---- desired speed ----
            float desired = m_InTurn ? Mathf.Min(cruiseSpeed, 6.5f) : cruiseSpeed;
            // approaching end of lane: need the intersection
            if (!m_InTurn && m_Seg == m_Path.Count - 2)
            {
                float toEnd = Vector3.Distance(m_Pos, m_Path[m_Path.Count - 1]);
                if (toEnd < 22f) desired = Mathf.Min(desired, Mathf.Lerp(6.5f, cruiseSpeed, toEnd / 22f));
                if (toEnd < 8f && !m_Mgr.TryLock(m_To, this))
                    desired = Mathf.Min(desired, Mathf.Max(0, (toEnd - 1.5f) * 1.2f));
            }

            // obstacle ahead (cars, player, pedestrians) — box cast from the front bumper
            float look = 5f + CurrentSpeed * 1.3f;
            Vector3 fwd = transform.forward;
            Vector3 origin = transform.position + Vector3.up * 0.9f + fwd * 2.7f;
            bool obstructed = false;
            if (Physics.BoxCast(origin, new Vector3(0.85f, 0.5f, 0.1f), fwd, out var hit, transform.rotation, look, Layers.MaskTrafficObstacles, QueryTriggerInteraction.Collide)
                && hit.collider.attachedRigidbody != m_Body)
            {
                obstructed = true;
                float free = hit.distance - 2.0f;
                desired = Mathf.Min(desired, Mathf.Max(0, free * 0.9f));
            }

            if (desired < 0.3f) m_Blocked += dt; else m_Blocked = 0;
            if (!obstructed && m_Blocked > 8f) { desired = 3f; } // break deadlocks by creeping on

            float accel = desired > CurrentSpeed ? 3.0f : 9.0f;
            CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, desired, accel * dt);

            // ---- move along polyline ----
            float travel = CurrentSpeed * dt;
            int guard = 0;
            while (travel > 0 && guard++ < 8)
            {
                if (m_Seg >= m_Path.Count - 1) AdvancePath();
                Vector3 b = m_Path[m_Seg + 1];
                Vector3 to = b - m_Pos;
                float d = to.magnitude;
                if (d <= travel) { m_Pos = b; travel -= d; m_Seg++; }
                else { m_Pos += to / d * travel; travel = 0; }
            }

            // heading: look a bit ahead along the path for smooth steering
            Vector3 aim = m_Path[Mathf.Min(m_Seg + 1, m_Path.Count - 1)] - m_Pos;
            if (aim.sqrMagnitude > 0.01f)
            {
                float yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
                float newYaw = Mathf.MoveTowardsAngle(m_Yaw, yaw, 140f * dt);
                SteerAngle = Mathf.Clamp(Mathf.DeltaAngle(m_Yaw, newYaw) / Mathf.Max(dt, 1e-4f) * 0.25f, -30f, 30f);
                m_Yaw = newYaw;
            }
            m_Body.MovePosition(new Vector3(m_Pos.x, 0f, m_Pos.z));
            m_Body.MoveRotation(Quaternion.Euler(0, m_Yaw, 0));
        }

        void AdvancePath()
        {
            if (!m_InTurn)
            {
                // reached end of lane -> build turn through intersection m_To towards a new node
                var nb = m_Mgr.Neighbours(m_To);
                if (nb.Count > 1) nb.Remove(m_From);
                m_Next = nb[Random.Range(0, nb.Count)];
                m_Mgr.TryLock(m_To, this);
                m_LockedNode = m_To;
                Vector3 p0 = m_Mgr.LaneEnd(m_From, m_To);
                Vector3 p2 = m_Mgr.LaneStart(m_To, m_Next);
                Vector3 d0 = (m_Mgr.NodePos(m_To) - m_Mgr.NodePos(m_From)).normalized;
                Vector3 d1 = (m_Mgr.NodePos(m_Next) - m_Mgr.NodePos(m_To)).normalized;
                Vector3 ctrl = LineIntersect(p0, d0, p2, d1, out bool ok) ? LineIntersectPoint(p0, d0, p2, d1) : (p0 + p2) * 0.5f;
                m_Path.Clear();
                const int steps = 10;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    m_Path.Add((1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * ctrl + t * t * p2);
                }
                m_Seg = 0;
                m_InTurn = true;
            }
            else
            {
                // left the intersection -> follow the new lane
                ReleaseLocks();
                m_From = m_To; m_To = m_Next;
                m_Path.Clear();
                m_Path.Add(m_Pos);
                m_Path.Add(m_Mgr.LaneEnd(m_From, m_To));
                m_Seg = 0;
                m_InTurn = false;
            }
        }

        static bool LineIntersect(Vector3 p, Vector3 d, Vector3 q, Vector3 e, out bool ok)
        {
            float den = d.x * e.z - d.z * e.x;
            ok = Mathf.Abs(den) > 1e-3f;
            return ok;
        }

        static Vector3 LineIntersectPoint(Vector3 p, Vector3 d, Vector3 q, Vector3 e)
        {
            float den = d.x * e.z - d.z * e.x;
            Vector3 w = q - p;
            float t = (w.x * e.z - w.z * e.x) / den;
            return p + d * t;
        }
    }
}
