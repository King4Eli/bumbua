using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Spawns AI traffic on the road grid around the player, recycles cars that drift too far away,
    /// and arbitrates intersections (one car at a time inside an intersection box).
    /// </summary>
    public class TrafficManager : MonoBehaviour
    {
        public int carCount = 36;
        public int parkedCount = 45;
        readonly List<VehicleController> m_Parked = new List<VehicleController>();
        public float spawnMin = 70f, spawnMax = 280f, despawn = 360f;

        CityLayout m_Layout;
        GameAssets m_Assets;
        Transform m_Player;
        readonly Dictionary<int, TrafficDriver> m_Locks = new Dictionary<int, TrafficDriver>();
        readonly List<TrafficDriver> m_Cars = new List<TrafficDriver>();
        float m_Timer;

        public CityLayout Layout => m_Layout;
        public float Setback => m_Layout.roadWidth * 0.5f + 1.5f;

        public void Init(CityLayout layout, GameAssets assets, Transform player)
        {
            m_Layout = layout;
            m_Assets = assets;
            m_Player = player;
            StartCoroutine(Populate());
        }

        bool populating = true;
        System.Collections.IEnumerator Populate()
        {
            for (int i = 0; i < Mathf.Max(carCount, parkedCount); i++)
            {
                while (Time.timeScale == 0) yield return null;
                if (i < carCount) SpawnCar(true);
                if (i < parkedCount) SpawnParked(true);
                if (i % 2 == 1) yield return null;
            }
            populating = false;
        }

        public int NodeId(int i, int j) => i * m_Layout.Nodes + j;
        public Vector3 NodePos(int id) => m_Layout.Node(id / m_Layout.Nodes, id % m_Layout.Nodes);

        public List<int> Neighbours(int id)
        {
            int i = id / m_Layout.Nodes, j = id % m_Layout.Nodes, n = m_Layout.Nodes;
            var list = new List<int>(4);
            if (i > 0) list.Add(NodeId(i - 1, j));
            if (i < n - 1) list.Add(NodeId(i + 1, j));
            if (j > 0) list.Add(NodeId(i, j - 1));
            if (j < n - 1) list.Add(NodeId(i, j + 1));
            return list;
        }

        public Vector3 LaneStart(int a, int b)
        {
            Vector3 pa = NodePos(a), pb = NodePos(b), d = (pb - pa).normalized;
            return pa + d * Setback + Right(d) * m_Layout.laneOffset;
        }

        public Vector3 LaneEnd(int a, int b)
        {
            Vector3 pa = NodePos(a), pb = NodePos(b), d = (pb - pa).normalized;
            return pb - d * Setback + Right(d) * m_Layout.laneOffset;
        }

        public static Vector3 Right(Vector3 d) => new Vector3(d.z, 0, -d.x);

        public bool TryLock(int node, TrafficDriver car)
        {
            if (m_Locks.TryGetValue(node, out var owner) && owner != null && owner != car && owner.isActiveAndEnabled) return false;
            m_Locks[node] = car;
            return true;
        }

        public void Unlock(int node, TrafficDriver car)
        {
            if (m_Locks.TryGetValue(node, out var owner) && owner == car) m_Locks.Remove(node);
        }

        void SpawnCar(bool initial)
        {
            if (m_Assets.carPrefab == null) return;
            // pick a random lane whose start is in the spawn ring around the player
            Vector3 centre = m_Player != null ? m_Player.position : Vector3.zero;
            centre.y = 0;
            for (int attempt = 0; attempt < 30; attempt++)
            {
                int a = NodeId(m_Layout.NearbyIndex(centre.x, spawnMax, true), m_Layout.NearbyIndex(centre.z, spawnMax, true));
                var nb = Neighbours(a);
                int b = nb[Random.Range(0, nb.Count)];
                Vector3 s = LaneStart(a, b), e = LaneEnd(a, b);
                Vector3 p = Vector3.Lerp(s, e, Random.Range(0.1f, 0.9f));
                float d = Vector3.Distance(p, centre);
                if (d < (initial ? 25f : spawnMin) || d > spawnMax) continue;
                if (Physics.CheckSphere(p + Vector3.up, 3.5f, Layers.MaskVehicles | (1 << Layers.Player))) continue;

                var paint = m_Assets.carPaints != null && m_Assets.carPaints.Length > 0 ? m_Assets.carPaints[Random.Range(0, m_Assets.carPaints.Length)] : null;
                var car = VehicleController.Create(m_Assets.carPrefab, paint, p, Quaternion.LookRotation(e - s));
                car.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                car.Body.isKinematic = true;
                var driver = car.gameObject.AddComponent<TrafficDriver>();
                driver.Begin(this, a, b, p);
                m_Cars.Add(driver);
                return;
            }
        }

        /// <summary>Parks a car at the kerb on the right-hand side of a random street segment.</summary>
        void SpawnParked(bool initial)
        {
            if (m_Assets.carPrefab == null) return;
            Vector3 centre = m_Player != null ? m_Player.position : Vector3.zero;
            centre.y = 0;
            for (int attempt = 0; attempt < 30; attempt++)
            {
                int a = NodeId(m_Layout.NearbyIndex(centre.x, spawnMax, true), m_Layout.NearbyIndex(centre.z, spawnMax, true));
                var nb = Neighbours(a);
                int b = nb[Random.Range(0, nb.Count)];
                Vector3 pa = NodePos(a), pb = NodePos(b), d = (pb - pa).normalized;
                float len = Vector3.Distance(pa, pb);
                float t = Random.Range(Setback + 6f, len - Setback - 6f);
                Vector3 p = pa + d * t + Right(d) * (m_Layout.roadWidth * 0.5f - 1.2f);
                float dist = Vector3.Distance(p, centre);
                if (dist < (initial ? 12f : 90f) || dist > 260f) continue;
                if (Physics.CheckSphere(p + Vector3.up, 3.2f, Layers.MaskVehicles | (1 << Layers.Player))) continue;
                var paint = m_Assets.carPaints[Random.Range(0, m_Assets.carPaints.Length)];
                var car = VehicleController.Create(m_Assets.carPrefab, paint, p + Vector3.up * 0.02f, Quaternion.LookRotation(d));
                car.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                car.Body.isKinematic = true;
                m_Parked.Add(car);
                return;
            }
        }

        void Update()
        {
            if (populating || Time.timeScale == 0) return;
            m_Timer -= Time.deltaTime;
            if (m_Timer > 0 || m_Player == null) return;
            m_Timer = 1f;
            if (PlayerController.Instance?.Powers?.InVeil == true) return;
            Vector3 centre = m_Player.position;
            centre.y = 0;

            // recycle far away cars (drivers) and abandoned wrecks
            for (int i = m_Cars.Count - 1; i >= 0; i--)
            {
                var d = m_Cars[i];
                if (d == null) { m_Cars.RemoveAt(i); continue; }
                var vc = d.GetComponent<VehicleController>();
                if (vc.PlayerControlled) { m_Cars.RemoveAt(i); continue; } // hijacked: no longer traffic
                if (Vector3.Distance(d.transform.position, centre) > despawn)
                {
                    d.ReleaseLocks();
                    Destroy(d.gameObject);
                    m_Cars.RemoveAt(i);
                }
            }
            // Destroy triggers OnDisable, which unregisters the vehicle immediately.
            for (int i = VehicleController.All.Count - 1; i >= 0; i--)
            {
                var v = VehicleController.All[i];
                if (v != null && !v.PlayerControlled && v.Body != null && !v.Body.isKinematic && Vector3.Distance(v.transform.position, centre) > despawn)
                    Destroy(v.gameObject);
            }

            for (int i = m_Parked.Count - 1; i >= 0; i--)
            {
                var p = m_Parked[i];
                if (p == null || p.PlayerControlled || !p.Body.isKinematic) { m_Parked.RemoveAt(i); continue; } // taken or wrecked
                if (Vector3.Distance(p.transform.position, centre) > despawn) { Destroy(p.gameObject); m_Parked.RemoveAt(i); }
            }
            for (int k = 0; k < 3 && m_Parked.Count < parkedCount; k++) SpawnParked(false);

            int active = 0;
            foreach (var d in m_Cars) if (d != null && d.enabled) active++;
            for (int k = active; k < carCount && k < active + 3; k++) SpawnCar(false);
        }
    }
}
