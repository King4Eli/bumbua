using UnityEngine;

namespace Bumbua
{
    /// <summary>Grid city description shared by the generator, traffic and pedestrians.</summary>
    public class CityLayout
    {
        public int blocks = 9;
        public float blockSize = 84f;
        public float roadWidth = 14f;
        public float sidewalkWidth = 4.5f;
        public float curbHeight = 0.15f;
        public float laneOffset = 3.4f;
        public bool[,] isPark;

        public float Pitch => blockSize + roadWidth;
        public float Extent => blocks * Pitch + roadWidth;
        public int Nodes => blocks + 1;

        public float RoadCenter(int i) => -Extent * 0.5f + roadWidth * 0.5f + i * Pitch;
        public Vector3 Node(int i, int j) => new Vector3(RoadCenter(i), 0, RoadCenter(j));

        public Vector3 Checkpoint(int completed) => (completed % 4) switch
        {
            0 => Node(5, 5),
            1 => Node(7, 5),
            2 => Node(7, 3),
            _ => Node(4, 3)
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
