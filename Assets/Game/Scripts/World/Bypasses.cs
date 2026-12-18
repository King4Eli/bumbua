using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    public partial class CityGenerator
    {
        static void LightFixture(Transform parent, Vector3 local, float range)
        {
            var go = new GameObject("Ceiling light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            go.AddComponent<HDAdditionalLightData>();
            light.lightUnit = LightUnit.Lumen;
            light.intensity = 10500;
            light.spotAngle = 136;
            light.range = range;
            light.color = new Color(.93f, .94f, 1);
            light.shadows = LightShadows.None;
        }

        void BuildBypasses()
        {
            BuildBypass(layout.Highway, false);
            BuildBypass(layout.Tunnel, true);
        }

        // Both routes run along local +Z. Their end junctions meet the penultimate grid streets.
        void BuildBypass(Vector3 centre, bool tunnel)
        {
            var road = new MeshBuilder(4);
            var detail = new MeshBuilder(3);
            float Height(float z) => centre.y * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(712, 536, Mathf.Abs(z)));
            for (int z = -752; z < 752; z += 8)
            {
                float a = Height(z), b = Height(z + 8);
                road.Quad(0, new Vector3(-8,a,z), new Vector3(8,a,z), new Vector3(8,b,z+8), new Vector3(-8,b,z+8),
                    new Vector2(0,z/14f), new Vector2(1,z/14f), new Vector2(1,(z+8)/14f), new Vector2(0,(z+8)/14f));
                if (z < -712 || z >= 712) continue;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    // Exposed barriers on each ramp and full-height retaining walls below grade.
                    float x = sign * 8;
                    float h0 = tunnel ? 1 : a + 1, h1 = tunnel ? 1 : b + 1;
                    Vector3 p0 = new Vector3(x, a - .8f, z), p1 = new Vector3(x, b - .8f, z+8);
                    Vector3 p2 = new Vector3(x, h1, z+8), p3 = new Vector3(x, h0, z);
                    road.Quad(1, p0, p1, p2, p3, Vector2.zero, Vector2.right*2, new Vector2(2,(p2.y-p1.y)/4), Vector2.up*((p3.y-p0.y)/4));
                    road.Quad(1, p1, p0, p3, p2, Vector2.zero, Vector2.right*2, new Vector2(2,(p3.y-p0.y)/4), Vector2.up*((p2.y-p1.y)/4));
                    float top = tunnel ? 1 : Mathf.Max(a,b) + 1;
                    detail.Box(0,0,new Vector3(x-.18f,top-.35f,z),new Vector3(x+.18f,top,z+8),2,true);
                }
                if (!tunnel)
                {
                    road.Quad(1, new Vector3(-8,a-.8f,z), new Vector3(-8,b-.8f,z+8), new Vector3(8,b-.8f,z+8), new Vector3(8,a-.8f,z),
                        Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                    if (z % 48 == 0 && Mathf.Min(a,b) > 1)
                    {
                        road.Box(1,1,new Vector3(-1.5f,-.2f,z),new Vector3(1.5f,Mathf.Min(a,b)-.55f,z+2),3);
                        road.Box(1,1,new Vector3(-6,Mathf.Min(a,b)-1.25f,z),new Vector3(6,Mathf.Min(a,b)-.68f,z+2),3,true);
                    }
                }
            }
            int direction = tunnel ? -1 : 1;
            foreach (int sign in new[] { -1, 1 })
            {
                float z = layout.RoadCenter(layout.blocks - 1) * sign;
                float end = direction * (CityLayout.Bypass - layout.Extent * .5f);
                road.FloorQuad(2, Mathf.Min(end, direction * 8), z-7, Mathf.Max(end, direction * 8), z+7, 0, 14);
                // Reflective marker boards at each turn.
                for (int i = -2; i <= 2; i++)
                {
                    float x = i * 3;
                    road.Box(1,1,new Vector3(x-1.45f,0,sign*750-.3f),new Vector3(x+1.45f,1.1f,sign*750+.3f),2);
                    detail.Box(2,2,new Vector3(x-.55f,.38f,sign*750-.34f),new Vector3(x+.55f,.85f,sign*750+.34f),1);
                }
            }
            if (tunnel)
            {
                // Eight metres of clearance and a walkable, grass-covered surface above.
                road.Box(1,1,new Vector3(-8,-4,-536),new Vector3(8,.08f,536),4,true);
                road.FloorQuad(3,-8,-536,8,536,.1f,6);
                for (int z = -528; z < 536; z += 12)
                {
                    detail.Box(1,1,new Vector3(-4,-4.18f,z),new Vector3(4,-4,z+.42f),1,true);
                    for (int s = -1; s <= 1; s += 2)
                        detail.Box(2,2,new Vector3(7.9f*s-.05f,-10.6f,z),new Vector3(7.9f*s+.05f,-10.2f,z+10),2);
                }
            }
            var go = MakeObject(tunnel ? "East Tunnel" : "North Expressway", road.Build("Bypass"),
                new[] { m_Assets.roadMaterial, m_Assets.rooftopMaterial, m_Assets.intersectionMaterial, m_Assets.grassMaterial }, m_Root);
            go.transform.SetPositionAndRotation(new Vector3(centre.x,0,centre.z), Quaternion.Euler(0,tunnel ? 0 : 90,0));
            go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            MakeObject("Railings", detail.Build("Railings"), new[] { m_Assets.propMetalMaterial, m_Assets.lampHeadMaterial, m_Assets.hydrantMaterial }, go.transform);
            if (tunnel)
                for (int z = -504; z <= 504; z += 36) LightFixture(go.transform, new Vector3(0,-4.25f,z), 28);
        }
    }
}
