using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Central registry of authored/generated assets. Created by the editor setup
    /// (Tools > AlterHero > Setup Project) at Assets/Game/Resources/GameAssets.asset.
    /// </summary>
    public class GameAssets : ScriptableObject
    {
        [Header("Third-party CC0 assets (Tools > AlterHero > Import Third-Party Assets)")]
        [Tooltip("Converted Poly Haven models, one FBX per asset; children are modules with LODGroups.")]
        public GameObject[] thirdPartyModels;
        [Tooltip("Scanned PBR ground surfaces: asphalt, sidewalk concrete, brick paving.")]
        public Material pbrAsphalt, pbrSidewalk, pbrPaving;

        /// <summary>A converted third-party model by asset id, or null when it has not been imported.</summary>
        public GameObject ThirdParty(string id)
        {
            if (thirdPartyModels != null)
                foreach (var m in thirdPartyModels) if (m != null && m.name == id) return m;
            return null;
        }

        [Header("Characters & vehicles")]
        public GameObject playerPrefab;
        public GameObject[] pedestrianPrefabs;
        [Tooltip("Playable heroes and villains (Hero_* / Villain_* characters), matched by name.")]
        public GameObject[] heroPrefabs;
        public GameObject carPrefab;
        public RuntimeAnimatorController locomotionController;
        [Tooltip("Blend-tree speed of the fastest clip (m/s); faster movement speeds the animation up.")]
        public float locomotionTopSpeed = 4f;
        public Material[] carPaints;

        [Header("City materials")]
        public Material[] facadeMaterials;
        public Material roofMaterial;
        public Material roadMaterial;          // asphalt with lane markings (u across road, v along)
        public Material intersectionMaterial;  // plain asphalt
        public Material sidewalkMaterial;
        public Material curbMaterial;
        public Material crosswalkMaterial;
        public Material grassMaterial;
        public Material lampPoleMaterial;
        public Material lampHeadMaterial;
        public Material trunkMaterial;
        public Material leavesMaterial;
        public Material rooftopMaterial;
        public Material storefrontMaterial;
        public Material trimMaterial;          // ledges / cornices
        public Material propMetalMaterial;     // traffic lights, bins, bench frames
        public Material benchWoodMaterial;
        public Material hydrantMaterial;
        public Material signalRedMaterial, signalGreenMaterial;

        /// <summary>Runtime copy with instanced materials so play mode never edits the saved assets.</summary>
        public GameAssets CreateRuntimeCopy()
        {
            var copy = Instantiate(this);
            if (facadeMaterials != null)
                for (int i = 0; i < facadeMaterials.Length; i++) copy.facadeMaterials[i] = new Material(facadeMaterials[i]);
            if (roadMaterial != null) copy.roadMaterial = new Material(roadMaterial);
            if (intersectionMaterial != null) copy.intersectionMaterial = new Material(intersectionMaterial);
            if (leavesMaterial != null)
            {
                // Preserve the canopy normals on the back of every alpha-clipped leaf card.
                copy.leavesMaterial = new Material(leavesMaterial);
                copy.leavesMaterial.SetFloat("_DoubleSidedNormalMode", 2);
                copy.leavesMaterial.SetFloat("_Smoothness", .12f);
                copy.leavesMaterial.SetFloat("_TransmissionMask", .18f);
                copy.leavesMaterial.SetColor("_BaseColor", new Color(1.1f, 1.65f, 1.05f));
                HDMaterial.ValidateMaterial(copy.leavesMaterial);
            }
            if (lampHeadMaterial != null) copy.lampHeadMaterial = new Material(lampHeadMaterial);
            if (storefrontMaterial != null) copy.storefrontMaterial = new Material(storefrontMaterial);
            return copy;
        }

        [Header("Combat (optional: generated at runtime when missing)")]
        public Material fxFireMaterial;
        public Material fxSparkMaterial;
        public Material fxSmokeMaterial;
        public Material fxBloodMaterial;
        public Material decalBloodMaterial;
        public Material decalScorchMaterial;
        public Material decalBulletMaterial;
        public Material gunMetalMaterial;
        public Material gunPolymerMaterial;

        [Header("Terrain")]
        public TerrainLayer[] terrainLayers;

        [Header("Rendering")]
        public DiffusionProfileSettings skinDiffusionProfile;
        public DiffusionProfileSettings foliageDiffusionProfile;

        static GameAssets s_Instance;
        public static GameAssets Instance
        {
            get
            {
                if (s_Instance == null) s_Instance = Resources.Load<GameAssets>("GameAssets");
                return s_Instance;
            }
        }
    }
}
