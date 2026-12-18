using UnityEngine;

namespace Bumbua
{
    /// <summary>Grid city description shared by the generator, traffic and pedestrians.</summary>
    public class CityLayout
    {
        public int blocks = 17;
        public const int DowntownBlocks = 9;
        public float blockSize = 84f;
        public float roadWidth = 14f;
        public float sidewalkWidth = 4.5f;
        public float curbHeight = 0.15f;
        public float laneOffset = 3.4f;
        public bool[,] isPark;

        public float Pitch => blockSize + roadWidth;
        public float Extent => blocks * Pitch + roadWidth;
        public int Nodes => blocks + 1;

        // Sample near the player's ground projection, even when the player is flying.
        public int NearbyIndex(float coordinate, float radius, bool node)
        {
            float v = (coordinate + Random.Range(-radius, radius) - RoadCenter(0)) / Pitch;
            return node ? Mathf.Clamp(Mathf.RoundToInt(v), 0, blocks) : Mathf.Clamp(Mathf.FloorToInt(v), 0, blocks - 1);
        }

        public float RoadCenter(int i) => -Extent * 0.5f + roadWidth * 0.5f + i * Pitch;
        public Vector3 Node(int i, int j) => new Vector3(RoadCenter(i), 0, RoadCenter(j));

        public int Middle => blocks / 2;
        public bool InCore(int x, int z) => Mathf.Abs(x - Middle) <= DowntownBlocks / 2 &&
            Mathf.Abs(z - Middle) <= DowntownBlocks / 2;

        public Vector3 HomeEntrance => Entrance(Middle - 5, Middle);
        public Vector3 GarageEntrance => Entrance(Middle - 1, Middle);
        public Vector3 ShopEntrance => Entrance(Middle + 1, Middle);
        public Vector3 Entrance(int x, int z)
        {
            var lot = BlockRect(x, z);
            return new Vector3(lot.center.x, curbHeight, lot.yMin + 18);
        }

        // Align the tunnel portals to the terrain's 8 m sample grid.
        public const float Bypass = 896f;
        public Vector3 Highway => new Vector3(0, 13f, Bypass);
        public Vector3 Tunnel => new Vector3(Bypass, -12f, 0);
        public Vector3 Beach => new Vector3(0, 0, -Extent * .5f - 40f);

        public string District(Vector3 p)
        {
            if (p.z < -Extent * .5f) return "South Beach";
            if (Mathf.Abs(p.x - Bypass) < 9 && p.y < -.5f) return "East Tunnel";
            if (Mathf.Abs(p.z - Bypass) < 9 && Mathf.Abs(p.x) < 750) return "North Expressway";
            if (!InsideCity(p)) return "Highlands";
            if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < 4.5f * Pitch)
                return p.sqrMagnitude < 180f * 180f ? "Downtown" : "Midtown";
            if (p.z < -5.5f * Pitch) return "Seafront";
            if (p.z > 5.5f * Pitch) return "North Heights";
            return p.x < 0 ? "West Gardens" : "East Terrace";
        }

        public Vector3 Checkpoint(int completed) => (completed % 4) switch
        {
            0 => Node(Middle + 1, Middle + 1),
            1 => Node(Middle + 3, Middle + 1),
            2 => Node(Middle + 3, Middle - 1),
            _ => Node(Middle, Middle - 1)
        };

        public Rect BlockRect(int bx, int bz)
        {
            float x0 = RoadCenter(bx) + roadWidth * 0.5f, z0 = RoadCenter(bz) + roadWidth * 0.5f;
            return new Rect(x0, z0, blockSize, blockSize);
        }

        /// <summary>Sidewalk centre-line corner of a block (0=SW,1=SE,2=NE,3=NW).</summary>
        public Vector3 SidewalkCorner(int bx, int bz, int corner)
        {
            var r = BlockRect(bx, bz);
            float i = sidewalkWidth * 0.5f;
            switch (corner & 3)
            {
                case 0: return new Vector3(r.xMin + i, curbHeight, r.yMin + i);
                case 1: return new Vector3(r.xMax - i, curbHeight, r.yMin + i);
                case 2: return new Vector3(r.xMax - i, curbHeight, r.yMax - i);
                default: return new Vector3(r.xMin + i, curbHeight, r.yMax - i);
            }
        }

        public bool BlockAt(Vector3 p, out int bx, out int bz)
        {
            float local = p.x + Extent * 0.5f - roadWidth;
            bx = Mathf.FloorToInt((p.x + Extent * 0.5f - roadWidth) / Pitch);
            bz = Mathf.FloorToInt((p.z + Extent * 0.5f - roadWidth) / Pitch);
            if (bx < 0 || bz < 0 || bx >= blocks || bz >= blocks) return false;
            return BlockRect(bx, bz).Contains(new Vector2(p.x, p.z));
        }

        public float GroundHeight(Vector3 p) => BlockAt(p, out _, out _) ? curbHeight : 0f;
        public bool InsideCity(Vector3 p) => Mathf.Abs(p.x) < Extent * 0.5f && Mathf.Abs(p.z) < Extent * 0.5f;
    }
}
