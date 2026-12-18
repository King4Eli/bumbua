using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    // A separate pocket of walkable geometry beyond the city's far plane.
    // Coordinates are relative so the portal can always send the player back to the same street.
    sealed class VeilRealm
    {
        static readonly Vector3 Origin = new Vector3(9500, 240, 0);
        static readonly Vector3[] Stones = {
            Vector3.zero, new Vector3(4,.3f,7), new Vector3(1,.6f,13), new Vector3(-4,.4f,19),
            new Vector3(-3,.1f,26), new Vector3(2,.4f,31), new Vector3(0,.6f,38)
        };
        Vector3 returnPoint;
        GameObject root;
        Material basalt, light;
        bool claimed;
        public bool Active => root != null && root.activeSelf;

        void Stone(Vector3 offset, Vector3 size, float yaw, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.layer = Layers.World;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = offset;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
        }

        void Build()
        {
            root = new GameObject("The Veil");
            root.transform.position = Origin;
            basalt = WeaponModels.Lit("Obsidian", new Color(.04f,.025f,.12f), .85f, .65f);
            light = WeaponModels.Lit("Rune", new Color(1,.38f,.06f), .55f, .25f);
            light.SetColor("_EmissiveColor", new Color(6,2,.2f));
            light.SetFloat("_EmissiveExposureWeight", 0);
            HDMaterial.ValidateMaterial(light);
            for (int i = 0; i < Stones.Length; i++)
            {
                var p = Stones[i];
                float span = i == 0 || i == Stones.Length - 1 ? 11 : 5.8f;
                Stone(p - Vector3.up, new Vector3(span,2,span), 18, basalt);
                Stone(p - Vector3.up * .32f, new Vector3(span+.06f,.08f,span+.06f), 18, light);
                Stone(p - Vector3.up * 4, new Vector3(span*.64f,6,span*.64f), 45, basalt);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 tower = p + Vector3.right * side * (13 + i % 3 * 4);
                    float height = 20 + i % 4 * 11;
                    Stone(tower, new Vector3(3,height,3), 45, basalt);
                    Stone(tower, new Vector3(3.15f, .15f, 3.15f), 45, light);
                }
            }
            Vector3 gate = Stones[Stones.Length - 1] + Vector3.up * 2.1f;
            for (int i = 0; i < 24; i++)
            {
                Quaternion spin = Quaternion.Euler(0,0,15*i);
                Stone(gate + spin * Vector3.up * 2, new Vector3(.45f,.16f,.22f), 0, light);
                root.transform.GetChild(root.transform.childCount - 1).localRotation = spin;
            }
        }

        public void Enter(PlayerController player)
        {
            if (root == null) Build();
            returnPoint = player.transform.position;
            root.SetActive(true);
            player.Teleport(Origin + Vector3.up * .1f);
            player.Cam?.FaceNorth();
            Hud.Toast("Veil   /   Reach the golden ring or press R to return");
        }

        public void Tick(PlayerController player)
        {
            Vector3 local = player.transform.position - Origin;
            if (local.y < -8) player.Teleport(Origin + Vector3.up * .1f);
            if (Vector3.Distance(local, Stones[Stones.Length - 1]) > 1.85f) return;
            if (!claimed)
            {
                claimed = true;
                HeroLife.Award(500);
                Hud.Toast("Veil crossed   +$500");
            }
            Leave(player);
        }

        public void Leave(PlayerController player)
        {
            root.SetActive(false);
            player.Teleport(returnPoint);
        }

        public void Dispose()
        {
            if (root != null) Object.Destroy(root);
            if (basalt != null) Object.Destroy(basalt);
            if (light != null) Object.Destroy(light);
        }
    }
}
