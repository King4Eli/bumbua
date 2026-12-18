using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bumbua
{
    /// <summary>Small helper for building multi-submesh procedural meshes.</summary>
    public class MeshBuilder
    {
        readonly List<Vector3> m_V = new List<Vector3>();
        readonly List<Vector3> m_N = new List<Vector3>();
        readonly List<Vector2> m_UV = new List<Vector2>();
        readonly List<List<int>> m_Sub = new List<List<int>>();

        public int VertexCount => m_V.Count;

        public MeshBuilder(int submeshes = 1)
        {
            for (int i = 0; i < submeshes; i++) m_Sub.Add(new List<int>());
        }

        /// <summary>Quad from 4 corners in counter-clockwise order when seen from the front.</summary>
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = Vector3.Cross(d - a, b - a).normalized;
            int i = m_V.Count;
            m_V.Add(a); m_V.Add(b); m_V.Add(c); m_V.Add(d);
            m_N.Add(n); m_N.Add(n); m_N.Add(n); m_N.Add(n);
            m_UV.Add(ua); m_UV.Add(ub); m_UV.Add(uc); m_UV.Add(ud);
            var t = m_Sub[sub];
            t.Add(i); t.Add(i + 3); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 1);
        }

        /// <summary>Horizontal quad facing up, UVs from world XZ / uvScale.</summary>
        public void FloorQuad(int sub, float x0, float z0, float x1, float z1, float y, float uvScale)
        {
            Quad(sub, new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1),
                new Vector2(x0, z0) / uvScale, new Vector2(x1, z0) / uvScale, new Vector2(x1, z1) / uvScale, new Vector2(x0, z1) / uvScale);
        }

        /// <summary>Axis-aligned box (all 6 faces), side UVs in metres / uvScale.</summary>
        public void Box(int topSub, int sideSub, Vector3 min, Vector3 max, float uvScale, bool bottom = false)
        {
            FloorQuadTop(topSub, min, max, uvScale);
            Vector3 a = new Vector3(min.x, min.y, min.z), b = new Vector3(max.x, min.y, min.z), c = new Vector3(max.x, min.y, max.z), d = new Vector3(min.x, min.y, max.z);
            Vector3 up = new Vector3(0, max.y - min.y, 0);
            Wall(sideSub, a, b, up, 0, uvScale);
            Wall(sideSub, b, c, up, 0, uvScale);
            Wall(sideSub, c, d, up, 0, uvScale);
            Wall(sideSub, d, a, up, 0, uvScale);
            if (bottom) Quad(topSub, a, d, c, b, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
        }

        void FloorQuadTop(int sub, Vector3 min, Vector3 max, float uvScale) => FloorQuad(sub, min.x, min.z, max.x, max.z, max.y, uvScale);

        /// <summary>Vertical wall from p0 to p1 (outward normal on the right of p0->p1 seen from above), height 'up'.</summary>
        public float Wall(int sub, Vector3 p0, Vector3 p1, Vector3 up, float uStart, float uvScaleU, float uvScaleV = -1, float vOrigin = 0)
        {
            if (uvScaleV < 0) uvScaleV = uvScaleU;
            float len = Vector3.Distance(p0, p1);
            float v0 = (p0.y - vOrigin) / uvScaleV, v1 = (p0.y + up.y - vOrigin) / uvScaleV;
            float u0 = uStart / uvScaleU, u1 = (uStart + len) / uvScaleU;
            Quad(sub, p0, p1, p1 + up, p0 + up, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
            return uStart + len;
        }

        public void Append(Mesh mesh, Matrix4x4 m, int sub)
        {
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var tris = mesh.triangles;
            int baseIndex = m_V.Count;
            for (int i = 0; i < v.Length; i++)
            {
                m_V.Add(m.MultiplyPoint3x4(v[i]));
                m_N.Add(m.MultiplyVector(n.Length > i ? n[i] : Vector3.up).normalized);
                m_UV.Add(uv.Length > i ? uv[i] : Vector2.zero);
            }
            foreach (var t in tris) m_Sub[sub].Add(baseIndex + t);
        }

        public void AddRaw(int sub, Vector3 v, Vector3 n, Vector2 uv) { m_V.Add(v); m_N.Add(n); m_UV.Add(uv); }
        public void Tri(int sub, int a, int b, int c) { m_Sub[sub].Add(a); m_Sub[sub].Add(b); m_Sub[sub].Add(c); }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if (m_V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(m_V);
            mesh.SetNormals(m_N);
            mesh.SetUVs(0, m_UV);
            mesh.subMeshCount = m_Sub.Count;
            for (int i = 0; i < m_Sub.Count; i++) mesh.SetTriangles(m_Sub[i], i);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return mesh;
        }
    }
}
