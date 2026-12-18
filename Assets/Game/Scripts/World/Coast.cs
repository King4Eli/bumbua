using UnityEngine;

namespace Bumbua
{
    public partial class CityGenerator
    {
        void BuildBeach()
        {
            float edge = -layout.Extent * .5f;
            var sand = new Material(m_Assets.rooftopMaterial) { name = "Dune sand" };
            sand.SetColor("_BaseColor", new Color(1f, .78f, .49f));
            sand.SetFloat("_Smoothness", .15f);

            // Vary the fall of the shore along its length to form shallow coves.
            var beach = new MeshBuilder();
            Vector3 Shore(float x, float depth) => new Vector3(x, .012f - Mathf.Max(0, depth - 22) *
                (.041f + .016f * Mathf.Sin(.016f * x)), edge-depth);
            for (int x = -960; x < 960; x += 16)
            {
                foreach (var depth in new[] { 0f, 22f })
                {
                    float end = depth == 0 ? 22 : 146;
                    beach.Quad(0, Shore(x,end), Shore(x+16,end), Shore(x+16,depth), Shore(x,depth),
                        new Vector2(x,end)/5, new Vector2(x+16,end)/5, new Vector2(x+16,depth)/5, new Vector2(x,depth)/5);
                }
            }
            var shore = MakeObject("South Beach", beach.Build("Sand"), new[] { sand }, m_Root, false);
            shore.AddComponent<MeshCollider>().sharedMesh = shore.GetComponent<MeshFilter>().sharedMesh;

            var ocean = new Material(m_Assets.rooftopMaterial) { name = "South Bay" };
            ocean.SetColor("_BaseColor", new Color(.024f,.26f,.32f));
            ocean.SetFloat("_Smoothness", .89f);
            var sea = new MeshBuilder();
            // Denser wave geometry in the shallows. Match sample points along strip boundaries.
            Vector3 Wave(float x, float distance)
            {
                float ripple = .054f * Mathf.Sin(distance * .8f + Mathf.Cos(.05f*x)) + .03f*Mathf.Sin(x*.27f + distance*.35f);
                return new Vector3(x, -1.5f + ripple, edge-distance);
            }
            for (int x = -2048; x < 2048; x += 8)
            for (int row = 0; row < 26; row++)
            {
                int d = 34 + row * 4;
                int next = row == 25 ? 3400 : d+4;
                sea.Quad(0, Wave(x,next), Wave(x+8,next), Wave(x+8,d), Wave(x,d),
                    new Vector2(x,next)/12, new Vector2(x+8,next)/12, new Vector2(x+8,d)/12, new Vector2(x,d)/12);
            }
            MakeObject("South Bay", sea.Build("Sea"), new[] { ocean }, m_Root, false);

            var pier = new MeshBuilder(2);
            for (int x = -490; x <= 490; x += 490)
            {
                pier.Box(0,0,new Vector3(x-4,-.13f,edge-150), new Vector3(x+4,.12f,edge-8), 2,true);
                for (int side = -1; side <= 1; side += 2)
                {
                    float post = x + side * 3.85f;
                    for (int d = 12; d <= 150; d += 6)
                        pier.Box(0,0,new Vector3(post-.14f,-14,edge-d-.14f),new Vector3(post+.14f,1.1f,edge-d+.14f),2);
                    pier.Box(1,1,new Vector3(post-.14f,.95f,edge-150),new Vector3(post+.14f,1.12f,edge-12),2,true);
                }
            }
            var docks = MakeObject("Fishing piers",pier.Build("Piers"),new[] {m_Assets.benchWoodMaterial,m_Assets.propMetalMaterial},m_Root);
            docks.AddComponent<MeshCollider>().sharedMesh = docks.GetComponent<MeshFilter>().sharedMesh;

            var shade = new MeshBuilder(3);
            Cylinder(shade,0,Vector3.zero,Vector3.up*2.7f,.05f,.05f,8,1);
            var apex = Vector3.up*2.82f;
            for (int k=0; k<12; k++)
            {
                var a = Quaternion.Euler(0,30*k,0)*Vector3.forward*1.8f+Vector3.up*2.25f;
                var b = Quaternion.Euler(0,30*(k+1),0)*Vector3.forward*1.8f+Vector3.up*2.25f;
                shade.Quad(1+k%2,b,a,apex,apex,Vector2.zero,Vector2.right,Vector2.up,Vector2.up);
                shade.Quad(1+k%2,a,b,apex,apex,Vector2.zero,Vector2.right,Vector2.up,Vector2.up);
            }
            var parasol = shade.Build("Parasol");
            var mats = new[] { m_Assets.benchWoodMaterial, m_Assets.hydrantMaterial, m_Assets.sidewalkMaterial };
            for (int x = -800; x <= 800; x+= 20)
            {
                if (Mathf.Abs(x % 490) < 10) continue;
                var sunshade = MakeObject("Parasol", parasol, mats, m_Root);
                sunshade.transform.position = Shore(x, 14 + 6*Mathf.Cos(x));
                var pole = sunshade.AddComponent<CapsuleCollider>();
                pole.height = 2.7f;
                pole.radius = .07f;
                pole.center = Vector3.up * 1.35f;
                WorldDamage.Register(sunshade, 10);
            }
        }
    }
}
