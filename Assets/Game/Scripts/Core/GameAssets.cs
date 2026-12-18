using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Central registry of authored/generated assets. Created by the editor setup
    /// (Tools > Bumbua > Setup Project) at Assets/Game/Resources/GameAssets.asset.
    /// </summary>
    public class GameAssets : ScriptableObject
    {
        [Header("Characters & vehicles")]
        public GameObject playerPrefab;
        public GameObject[] pedestrianPrefabs;
        public GameObject carPrefab;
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
